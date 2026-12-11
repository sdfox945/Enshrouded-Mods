// SPDX-License-Identifier: MIT
using Kiln;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

namespace EmbervaleMinimap;

public sealed class EmbervaleMinimapMod : Mod
{
    private sealed record MapRender(uint World, Vector2 Center, float Radius, FogWindow Fog, ulong Revision);
    private sealed record MapImage(UiImage Image, MapRender Map, long FirstFrame);
    private sealed record MapMarks(uint World, Annotation[] Rows);
    private sealed record EnvironmentDisplay(string Text, uint Weather);
    private sealed record PlayerPose(uint World, EntityId Player, MapPose Previous, MapPose Current, double Height);
    private readonly record struct SurvivorSample(uint World, long ObservedAt, SurvivorMarker Marker);
    private const string RenderTransformName = "RenderTransform";
    private const string NpcDialogName = "NpcDialog";
    private const string LocationTagName = "LocaTagComponent";
    private const int RenderTransformSize = 176;
    private const int OrientationOffset = 24;
    private const int NpcDialogSize = 120;
    private const int DialogResourceOffset = 20;
    private const double PositionUnits = 4294967296d; // The game's 32.32 fixed-point metres.

    [StructLayout(LayoutKind.Explicit, Size = RenderTransformSize)]
    private struct RenderTransform
    {
        [FieldOffset(0)] public long East;
        [FieldOffset(8)] public long Height;
        [FieldOffset(16)] public long North;
        [FieldOffset(OrientationOffset)] public Quaternion Orientation;
    }

    [StructLayout(LayoutKind.Explicit, Size = NpcDialogSize)]
    private struct NpcDialog
    {
        [FieldOffset(DialogResourceOffset)] public uint Headline;
    }

    private const int RefreshMs = 200;
    private readonly object _display = new();
    private byte[]? _terrain;
    private string _modDirectory = "";
    private Task<GameTerrain?>? _terrainLoad;
    private long _nextTerrainLoad;
    private bool _reportedTerrainPending;
    private MinimapSettings _layout = new();
    private MinimapArtwork? _artwork;
#if EMBERVALE_KILN_PACKAGE
    private MinimapPreferences? _preferences;
    private MinimapAppearance? _appearance;
#else
    private ModConfig<MinimapSettings>? _config;
#endif
    private MapAnnotations? _annotations;
    private readonly HashSet<LoreProgressKey> _collectedLore = [];
    private MapMarks _marks = new(0, []);
    private IDisposable? _playerPoseProgram;
    private IDisposable? _survivorProgram;
    private readonly ConcurrentDictionary<EntityId, SurvivorSample> _survivors = new();
    private bool _canReadDialogueName, _canReadLocationName;
    private PlayerPose? _playerPose;
    private MinimapRoster? _roster;
    private WorldLootChestRelay? _chestRelay;
    private QuestMarkers? _questMarkers;
    private string _activeCharacter = "";
    private EnvironmentDisplay _environment = new("", 0);
    private volatile bool _labelsHeld;
    private MapImage? _shown, _pending;
    private volatile bool _visible = true;
    private bool _stopping;
    private long _nextTick;
    private MapRender? _submitted;
    private MapRender? _rasterInput;
    private Task<byte[]>? _rasterTask;
    private ulong _fogRevision;
    private long _drawFrame;
    private float _radius = 225;
    private int _baseRadius = 225;
    private IDisposable? _discoveryRangeOverride;
    private int _appliedDiscoveryRange = MinimapSettings.DefaultDiscoveryRangePercent;
    private long _nextDiscoveryRangeAttempt;
    private uint _session;
    private int _loggedRevisions;
    private bool _loggedMarkers, _loggedEnvironment, _loggedCharacter, _loggedFacing, _loggedFogUnavailable;
    private bool _loggedCameraProjection, _loggedLiveCenter;
    private bool _loggedSurvivors;
    private int _loggedLoreCount = -1;
    private long _nextMarkers, _nextName;

    public override void OnLoad()
    {
        string configPath = Path.Combine(Config.Directory, Context.Info.Id + "-client.json");
        try
        {
            ChestConfigUpgrade.Apply(configPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
        {
            Log.Warn($"Could not carry over the world loot chest setting: {e.Message}");
        }
#if EMBERVALE_KILN_PACKAGE
        _preferences = new(configPath);
        _preferences.Poll(Environment.TickCount64);
        _layout = _preferences.Value;
#else
        _config = Config.Register<MinimapSettings>(ConfigKind.Client);
        _layout = _config.Value;
#endif
        if (Network.Available)
            _roster = new MinimapRoster(Context, () => Volatile.Read(ref _activeCharacter),
                () => Volatile.Read(ref _layout).ShareWaypoint);
        _chestRelay = new(Context, () => _visible ? Volatile.Read(ref _layout).ChestRange : 0);
        _questMarkers = new(Context, () => _visible && Volatile.Read(ref _layout).ShowQuestObjectives);
        _modDirectory = Context.Info.Directory;
        LoadTerrain();
#if EMBERVALE_KILN_PACKAGE
        _artwork = new MinimapArtwork(Context.Files.Open);
        _appearance = new MinimapAppearance(Context, _preferences, _artwork);
#else
        _artwork = new MinimapArtwork(path => File.OpenRead(Path.Combine(_modDirectory, path)));
#endif
        KeyBindings.Register("kiln-fog-minimap.toggle", "F6", () => _visible = !_visible, "Show or hide the minimap");
        KeyBindings.Register("kiln-fog-minimap.zoom-in", "PageUp", () => Zoom(0.8f), "Zoom the minimap in");
        KeyBindings.Register("kiln-fog-minimap.zoom-out", "PageDown", () => Zoom(1.25f), "Zoom the minimap out");
        var labels = KeyBindings.Register("kiln-fog-minimap.labels", "Home", () => _labelsHeld = true,
            "Hold to show map marker labels");
        labels.OnRelease = () => _labelsHeld = false;
        if (Client.IsClientThread) BindPlayerPose();
        else Client.Post(BindPlayerPose);
        Client.Tick += OnTick;
        Events.On<RenderFrameEvent>(OnFrame);
        Log.Info("Kiln minimap initialized. F6 toggles visibility.");
    }

    public override void OnUnload()
    {
        Client.Tick -= OnTick;
        _playerPoseProgram?.Dispose();
        _survivorProgram?.Dispose();
        _roster?.Dispose();
        _chestRelay?.Dispose();
        _questMarkers?.Dispose();
#if EMBERVALE_KILN_PACKAGE
        _appearance?.Dispose();
#endif
        lock (_display)
        {
            _stopping = true;
            _discoveryRangeOverride?.Dispose();
            _discoveryRangeOverride = null;
            ClearImages();
            _artwork?.Dispose();
            _artwork = null;
        }
    }

    private void LoadTerrain()
    {
        string directory = _modDirectory;
        _terrainLoad = Task.Run(() => GameTerrain.Load(directory));
    }

    private void PollTerrain(long now)
    {
        if (_terrain is not null) return;
        if (_terrainLoad is { IsCompleted: true } load)
        {
            _terrainLoad = null;
            if (load.IsCompletedSuccessfully && load.Result is { } atlas)
            {
                _terrain = atlas.Pixels;
#if EMBERVALE_KILN_PACKAGE
                _annotations = new MapAnnotations(atlas.Catalog, Context.Files.Open);
#else
                _annotations = new MapAnnotations(atlas.Catalog, path => File.OpenRead(Path.Combine(_modDirectory, path)));
#endif
                Log.Info($"Minimap loaded terrain from {atlas.Source}.");
                return;
            }
            if (!_reportedTerrainPending)
            {
                Log.Warn("Waiting for Kiln's local map art. Check Settings → Game art.");
                if (load.Exception is { } failure) Log.Warn(failure.GetBaseException().Message);
                _reportedTerrainPending = true;
            }
            _nextTerrainLoad = now + 5000;
        }
        if (_terrainLoad is null && now >= _nextTerrainLoad) LoadTerrain();
    }

    private void BindPlayerPose()
    {
        if (!Capabilities.Is(EcsPrograms.ClientWorldCapability))
        {
            Log.Warn($"Minimap character transform is unavailable: {Capabilities.Why(EcsPrograms.ClientWorldCapability)}");
            return;
        }
        // Check the same client layout as Kiln's camera follow sampler before using the copied bytes.
        var component = GameTypes.Find("keen::ecs::RenderTransform");
        if (component is not { Size: RenderTransformSize } ||
            component.Field("transform") is not { Offset: 0 } transform ||
            transform.Type.Resolved.Field("position") is not { Offset: 0, Type.Size: 24 } ||
            transform.Type.Resolved.Field("orientation") is not { Offset: OrientationOffset } orientation ||
            orientation.Type.Resolved is not { QualifiedName: "keen::Quaternion", Size: 16 })
        {
            Log.Warn("Minimap character transform is unavailable: the client transform layout was not validated.");
            return;
        }
        var binding = EcsPrograms.TryBind("minimap_facing", SamplePlayerPose, WorldKind.Client);
        _playerPoseProgram = binding.Handle;
        if (!binding.Ok) Log.Warn($"Minimap character transform is unavailable: {binding.Reason}");
        BindSurvivors();
    }

    private void BindSurvivors()
    {
        _canReadDialogueName = GameTypes.Find("keen::ecs::NpcDialog") is { Size: NpcDialogSize } dialog &&
            dialog.Field("dialogResource") is { Offset: DialogResourceOffset } resource &&
            resource.Type.Resolved.Field("headline") is { Offset: 0, Type.Size: 4 };
        _canReadLocationName = GameTypes.Find("keen::ecs::LocaTagComponent") is { Size: 16 } location &&
            location.Field("locaTag") is { Offset: 0, Type.Size: 16 };
        var binding = EcsPrograms.TryBind("minimap_survivors", SampleSurvivor, WorldKind.Client);
        _survivorProgram = binding.Handle;
        if (!binding.Ok) Log.Warn($"Minimap survivor markers are unavailable: {binding.Reason}");
    }

    private void SampleSurvivor(EcsProgramContext context)
    {
        uint world = Client.ClientWorldSession;
        if (!_visible || world == 0 || !context.TryRead(RenderTransformName, out RenderTransform transform)) return;
        uint headline = _canReadDialogueName && context.TryRead(NpcDialogName, out NpcDialog dialog, template: true)
            ? dialog.Headline : 0;
        Guid location = _canReadLocationName && context.TryRead(LocationTagName, out Guid tag, template: true)
            ? tag : Guid.Empty;
        var marker = new SurvivorMarker((float)(transform.East / PositionUnits), (float)(transform.North / PositionUnits),
            headline, location);
        _survivors[context.Entity] = new(world, Environment.TickCount64, marker);
    }

    private List<SurvivorMarker> SurvivorSnapshot(uint world, long now)
    {
        var markers = new List<SurvivorMarker>();
        foreach (var entry in _survivors)
        {
            if (entry.Value.World == world && now - entry.Value.ObservedAt < 1000)
                markers.Add(entry.Value.Marker);
            else
                _survivors.TryRemove(entry);
        }
        return markers;
    }

    private void SamplePlayerPose(EcsProgramContext context)
    {
        var player = Client.LocalPlayer;
        uint world = Client.ClientWorldSession;
        if (world == 0 || player.IsNone || !context.TryReadOther(player, RenderTransformName, out RenderTransform transform))
        {
            if (Volatile.Read(ref _playerPose) is not null) Volatile.Write(ref _playerPose, null);
            return;
        }
        var center = new Vector2((float)(transform.East / PositionUnits), (float)(transform.North / PositionUnits));
        var current = new MapPose(center, MapView.CharacterHeading(transform.Orientation), Stopwatch.GetTimestamp());
        var previous = Volatile.Read(ref _playerPose);
        var prior = previous is not null && previous.World == world && previous.Player == player ? previous.Current : current;
        Volatile.Write(ref _playerPose, new(world, player, prior, current, transform.Height / PositionUnits));
    }

    private PlayerPose? PoseFor(uint world)
    {
        var pose = Volatile.Read(ref _playerPose);
        return pose is not null && pose.World == world && pose.Player == Client.LocalPlayer ? pose : null;
    }

    private void Zoom(float factor)
    {
        if (Client.InGame) Volatile.Write(ref _radius, Math.Clamp(Volatile.Read(ref _radius) * factor, 40, 1200));
    }

    private void ClearImages()
    {
        _shown?.Image.Dispose();
        _pending?.Image.Dispose();
        _shown = _pending = null;
    }

    private void OnTick(in TickInfo _)
    {
        var now = Environment.TickCount64;
        if (!Client.InGame || now < _nextTick) return;
        _nextTick = now + RefreshMs;
#if EMBERVALE_KILN_PACKAGE
        _preferences?.Poll(now);
        var settings = _preferences?.Value ?? _layout;
#else
        var settings = _config?.Value ?? _layout;
#endif
        Volatile.Write(ref _layout, settings);
        if (settings.RadiusMetres != _baseRadius)
        {
            _baseRadius = settings.RadiusMetres;
            Volatile.Write(ref _radius, Math.Clamp(_baseRadius, 40, 1200));
        }
        float radius = Volatile.Read(ref _radius);
        uint session = Client.ClientWorldSession;
        if (_session != session)
        {
            _session = session;
            _fogRevision = 0;
            _submitted = null;
            _nextMarkers = 0;
            _nextName = 0;
            _loggedMarkers = _loggedEnvironment = _loggedCharacter = _loggedFacing = _loggedFogUnavailable = false;
            _loggedSurvivors = false;
            _loggedLoreCount = -1;
            Volatile.Write(ref _marks, new(session, []));
            Volatile.Write(ref _activeCharacter, settings.CharacterName ?? "");
            lock (_display)
            {
                ClearImages();
                _loggedRevisions = 0;
                _loggedCameraProjection = false;
                _loggedLiveCenter = false;
            }
        }
        var pose = PoseFor(session);
        if (!_loggedFacing && pose is not null && float.IsFinite(pose.Current.Heading))
        {
            Log.Info("Character facing received from the client world for the minimap arrow.");
            _loggedFacing = true;
        }
        if (now >= _nextName)
        {
            _nextName = now + 500;
            if (ClientDetails.CharacterName() is { } character)
            {
                Volatile.Write(ref _activeCharacter, character);
                if (!_loggedCharacter)
                {
                    Log.Info("Selected character name read from the game.");
                    _loggedCharacter = true;
                }
            }
            else if (!_loggedCharacter)
            {
                Volatile.Write(ref _activeCharacter, settings.CharacterName ?? "");
            }
        }
        _roster?.Poll(session);
        _chestRelay?.Poll(session);
        _questMarkers?.Poll(session);
        PollTerrain(now);
        if (!_visible || _terrain is not { } terrain) return;
        int minutes = ClientTime.TryGetState(out var clock) ? Math.Clamp((int)(clock.Hours * 60), 0, 1439) : -1;
        uint weather = ClientDetails.Weather();
        if ((minutes >= 0 || weather != 0) && !_loggedEnvironment)
        {
            Log.Info($"Native minimap environment ready (clock: {minutes >= 0}, local weather: {weather != 0}).");
            _loggedEnvironment = true;
        }
        Volatile.Write(ref _environment, EnvironmentLabel(settings, _roster?.Latest(session), minutes, weather));

        UploadTerrain(session);
        if (pose is null || !MapFog.CanRead ||
            MapFog.Grid is not { Width: FogMapRaster.AtlasSide, Height: FogMapRaster.AtlasSide,
                TexelMetres: FogMapRaster.TexelMetres, WorldDepth: FogMapRaster.WorldMetres })
        {
            if (pose is not null && !_loggedFogUnavailable)
            {
                Log.Warn("Kiln's exploration fog is unavailable or has a different terrain grid.");
                _loggedFogUnavailable = true;
            }
            return;
        }
        var center = pose.Current.Center;
        MapFogMask? mask;
        try
        {
            double extent = radius * FogMapRaster.SourceSide / FogMapRaster.TextureSide + FogMapRaster.TexelMetres;
            mask = MapFog.Read(new WorldPosition(center.X, 0, center.Y), extent);
        }
        catch (KilnUnavailableException e)
        {
            if (!_loggedFogUnavailable) Log.Warn($"Exploration fog could not be read: {e.Message}");
            _loggedFogUnavailable = true;
            return;
        }
        if (mask is null) return;
        var last = _submitted;
        bool sameFog = last is not null && last.Fog.Column == mask.Column && last.Fog.Row == mask.Row &&
            last.Fog.Width == mask.Width && last.Fog.Height == mask.Height && mask.Texels.SequenceEqual(last.Fog.Texels);
        var fog = sameFog ? last!.Fog : new FogWindow(mask.Column, mask.Row, mask.Width, mask.Height, mask.Texels.ToArray());
        if (now >= _nextMarkers && _annotations is { } annotations)
        {
            _nextMarkers = now + 500;
            var live = annotations.Read(SurvivorSnapshot(session, now), _questMarkers, session);
            if (!_loggedMarkers && live.Length != 0)
            {
                Log.Info($"Native map marker snapshot received ({live.Length} entries).");
                _loggedMarkers = true;
            }
            if (!_loggedSurvivors && live.Any(row => row.Symbol.Sprite == MapAnnotations.SurvivorSprite))
            {
                Log.Info("Survivor markers matched to replicated NPCs in the client world.");
                _loggedSurvivors = true;
            }
            var marks = live.Where(row => row.ShowWithFog(fog, settings.ShowQuestObjectives));
            // Leave room for movement between marker refreshes. The HUD enforces the exact range each frame.
            if (settings.ChestRange > 0) marks = marks.Concat(annotations.NearbyChests(center, settings.ChestRange + 24));
            if (settings.ShowLore)
            {
                if (ClientDetails.CollectedLore(annotations.LoreKeys, _collectedLore) &&
                    _loggedLoreCount != _collectedLore.Count)
                {
                    Log.Info($"Client journal lore progress read ({_collectedLore.Count} collected).");
                    _loggedLoreCount = _collectedLore.Count;
                }
                marks = marks.Concat(annotations.NearbyLore(center, radius * 1.42f + 24, fog, _collectedLore));
            }
            Volatile.Write(ref _marks, new(session, marks.ToArray()));
        }

        if (_rasterTask is not null || sameFog && last!.Radius == radius && Vector2.DistanceSquared(center, last.Center) < 16)
            return;
        if (!sameFog) _fogRevision++;
        _rasterInput = _submitted = new MapRender(session, center, radius, fog, _fogRevision);
        _rasterTask = Task.Run(() =>
        {
            int side = FogMapRaster.SourceSide;
            var pixels = new byte[side * side * 4];
            FogMapRaster.DrawSource(center, fog, terrain, pixels, radius);
            return PngImage.Encode(pixels, side, side);
        });
    }

    private void UploadTerrain(uint session)
    {
        if (_rasterTask is not { IsCompleted: true } job) return;
        var map = _rasterInput;
        _rasterTask = null;
        _rasterInput = null;
        if (!job.IsCompletedSuccessfully)
        {
            Log.Warn($"Minimap terrain preparation failed: {job.Exception?.GetBaseException().Message}");
            _submitted = null;
            return;
        }
        if (map is null || map.World != session) return;
        lock (_display)
        {
            if (_stopping) return;
            var image = Ui.LoadImage(job.Result);
            if (image is not null)
            {
                _pending?.Image.Dispose();
                // Stock Kiln exposes the handle immediately and uploads it on the overlay thread.
                _pending = new(image, map, _drawFrame + 2);
            }
            else _submitted = null;
        }
    }

    private void OnFrame(RenderFrameEvent e)
    {
#if EMBERVALE_KILN_PACKAGE
        UpdateDiscoveryRange(_preferences?.Value.DiscoveryRange ?? MinimapSettings.DefaultDiscoveryRangePercent);
#else
        UpdateDiscoveryRange(_config?.Value.DiscoveryRange ?? MinimapSettings.DefaultDiscoveryRangePercent);
#endif
        if (!_visible || e.Screen.Hud != HudScreen.InGame || e.MenuOpen || e.Capturing) return;
        uint world = Client.ClientWorldSession;
        lock (_display)
        {
            ++_drawFrame;
            if (_pending is { } next && next.Map.World == world && _drawFrame >= next.FirstFrame)
            {
                var last = _shown;
                _shown = next;
                _pending = null;
                last?.Image.Dispose();
                if (_loggedRevisions < 2 && last?.Map.Revision != next.Map.Revision)
                {
                    _loggedRevisions++;
                    Log.Info($"Native fog revision {next.Map.Revision} uploaded for the Kiln terrain minimap.");
                }
            }
            if (_shown is not { } shown || shown.Map.World != world) return;
            var settings = Volatile.Read(ref _layout);
            var roster = _roster?.Latest(world);
            var environment = Volatile.Read(ref _environment);
            // The render frame includes Kiln's UI size setting. Overlay status reports the display scale alone.
            float displayScale = settings.FollowKilnHudScale ? 1 : Ui.Status.Scale;
            var box = MapLayout.Fit(settings, e.Width, e.Height, e.Scale, environment.Text.Length > 0, displayScale);
            if (box.Side <= 0) return;
            float x = box.Left + box.Side / 2, y = box.Top + box.Side / 2;
            var shape = settings.Shape;
            float cameraHeading = e.Camera.Valid ? (float)(e.Camera.Heading * (Math.PI / 180)) : float.NaN;
            bool cameraUp = settings.Orientation == MinimapOrientation.CameraUp && float.IsFinite(cameraHeading);
            var view = new MapView(shape, shown.Map.Radius, cameraUp ? cameraHeading : 0);
            var origin = shown.Map.Center;
            var pose = PoseFor(world);
            var center = pose is null ? origin :
                view.CoveredCenter(pose.Current.CenterAt(pose.Previous, Stopwatch.GetTimestamp()), origin);
            int vertices = view.Outline.Length;
            Span<Vector2> points = stackalloc Vector2[vertices], samples = stackalloc Vector2[vertices];
            view.ProjectTerrain(new(x, y), box.Side / 2, points, samples, center - origin);
            // A fan for an even number of vertices is drawn as pairs of triangles.
            for (int i = 1; i < vertices - 2; i += 2)
                e.Draw.ImageQuad(shown.Image, points[0], points[i], points[i + 1], points[i + 2],
                    samples[0], samples[i], samples[i + 1], samples[i + 2]);
            if (pose is not null && center != origin && !_loggedLiveCenter)
            {
                Log.Info("Minimap tracks the character between terrain uploads.");
                _loggedLiveCenter = true;
            }
            if (cameraUp && !_loggedCameraProjection)
            {
                Log.Info("Camera-up terrain is drawn with the render frame's heading.");
                _loggedCameraProjection = true;
            }
            if (_artwork?.Frame(e.Draw, box, shape) != true)
            {
                Color brass = new(173, 139, 91);
                if (shape == MinimapShape.Round) e.Draw.Circle(x, y, box.Side / 2, brass, 2 * box.Scale, 96);
                else e.Draw.Rect(box.Left, box.Top, box.Left + box.Side, box.Top + box.Side, brass, 2 * box.Scale);
            }
            var (sine, cosine) = MathF.SinCos(view.Heading);
            float divisor = shape == MinimapShape.Round ? 1 : MathF.Max(MathF.Abs(sine), MathF.Abs(cosine));
            float northRadius = box.Side * 0.45f / divisor;
            float northX = x - sine * northRadius, northY = y - cosine * northRadius;
            Color parchment = new(250, 224, 168);
            if (_artwork?.North(e.Draw, northX, northY, box.Side * 0.117f) != true)
                e.Draw.Text(northX, northY, "N", parchment, 15 * box.Scale, TextAlign.Center, TextStyle.Shadow, middle: true);
            var marks = Volatile.Read(ref _marks);
            if (marks.World == world)
                DrawMarkers(e.Draw, box, center, view, settings, marks.Rows, shown.Map.Fog, pose,
                    _chestRelay?.Latest(world) ?? []);
            if (roster is not null) DrawRoster(e.Draw, box, center, view, settings, roster);
            float playerSize = box.MarkerSize(16, settings.MarkerScale);
            float rotation = view.PlayerArrowRotation(settings.PlayerArrowFacing, pose?.Current.Heading ?? float.NaN, cameraHeading);
            if (float.IsFinite(rotation))
            {
                if (_artwork?.PlayerArrow(e.Draw, x, y, playerSize, rotation) != true)
                {
                    var (sin, cos) = MathF.SinCos(rotation);
                    var tip = new Vector2(x + sin * playerSize / 3, y - cos * playerSize / 3);
                    e.Draw.Arrow(tip, rotation - MathF.PI / 2, playerSize * 2 / 3, parchment);
                }
            }
            else
                e.Draw.FillCircle(x, y, playerSize * 3 / 16, parchment);
            if (environment.Text.Length > 0)
                _artwork?.Plate(e.Draw, box, shape, environment.Text, environment.Weather, settings.TextScale);
        }
    }

    private void UpdateDiscoveryRange(int percent)
    {
        const int normal = MinimapSettings.DefaultDiscoveryRangePercent;
        if (percent == _appliedDiscoveryRange) return;
        long now = Environment.TickCount64;
        if (now < _nextDiscoveryRangeAttempt && _discoveryRangeOverride is null) return;
        lock (_display)
        {
            if (_stopping || percent == _appliedDiscoveryRange) return;
            _discoveryRangeOverride?.Dispose();
            _discoveryRangeOverride = null;
            _appliedDiscoveryRange = normal;
            // The default leaves Kiln's discovery range alone, including any other mod's override.
            if (percent == normal) return;

            _nextDiscoveryRangeAttempt = now + 1000;
            if (!MapFog.CanReveal) return;
            try
            {
                _discoveryRangeOverride = MapFog.ScaleDiscoveryRange(percent / 100f);
                _appliedDiscoveryRange = percent;
                Log.Info($"Discovery Range set to {percent}%.");
            }
            catch (KilnUnavailableException) { } // The capability can change between the check and the call.
        }
    }

    private void DrawMarkers(RenderDraw draw, MapLayout box, Vector2 center, MapView view, MinimapSettings settings,
        Annotation[] markers, FogWindow fog, PlayerPose? player, WorldLootChest[] looted)
    {
        int drawn = 0, loreDrawn = 0, labelCount = 0, chestHeightLabels = 0, loreHeightLabels = 0;
        int chestRange = settings.ChestRange;
        bool labelsHeld = _labelsHeld;
        bool labels = settings.ShowMarkerLabels || labelsHeld;
        foreach (var marker in markers)
        {
            bool quest = marker.IsQuest && settings.ShowQuestObjectives;
            int icon = marker.Symbol.Sprite;
            bool lore = icon == MapAnnotations.LoreSprite;
            if (lore ? loreDrawn >= 12 || !marker.ShowWithFog(fog, false) : drawn >= 32) continue;
            if (marker.Chest is { } chest)
            {
                if (!settings.ShowsChest(chest.Kind) || player is null ||
                    !MapAnnotations.ShowChest(chest, player.Current.Center, chestRange, fog)) continue;
            }
            else if (!settings.ShowsMarker(icon)) continue;
            bool offMapArrow = quest && settings.QuestArrows;
            bool onMap = MapAnnotations.OnMap(view, marker.X - center.X, marker.Z - center.Y, out var offset, clamp: offMapArrow);
            if (!onMap && !offMapArrow) continue;
            float size = onMap ? settings.SizeOfMarker(icon, box, marker.Chest.HasValue) :
                box.MarkerSize(23, settings.OffMapArrowScale);
            var at = box.MarkerCenter(offset, size, view.Shape);
            Color? iconTint = quest ? settings.QuestColor(marker.Quest) : marker.Tint;
            if (!onMap)
            {
                MinimapArtwork.DirectionArrow(draw, at, offset, size, iconTint ?? MinimapSettings.DefaultQuestTint);
                drawn++;
                continue;
            }
            bool empty = marker.Chest is { } placement && MapAnnotations.IsLooted(placement, looted);
            byte visibility = empty ? settings.LootedChestBrightness :
                marker.LoreCollected ? settings.CollectedLoreAlpha : byte.MaxValue;
            if (visibility == 0) continue;
            if (visibility < byte.MaxValue && iconTint is { } color)
                iconTint = new Color(color.R, color.G, color.B, visibility);
            Color tint = iconTint ?? new Color(248, 217, 142);
            bool iconDrawn = lore ? _artwork?.LoreScroll(draw, at, size, visibility) == true :
                marker.Chest is { } loot ? _artwork?.LootChest(draw, loot.Kind, at, size, visibility) == true :
                _artwork?.Symbol(draw, icon, at.X, at.Y, size, iconTint) == true;
            if (!iconDrawn)
                draw.FillCircle(at.X, at.Y, size * 4 / 18, tint);
            double? elevation = marker.ElevationFrom(player?.Height);
            if (elevation is { } difference)
            {
                int direction = Annotation.ElevationDirection(difference);
                if (direction != 0) DrawMarkerElevation(draw, at, size, direction, tint);
                if (labelsHeld && (lore ? loreHeightLabels++ : chestHeightLabels++) < 8)
                {
                    string height = Annotation.ElevationLabel(difference);
                    DrawLabel(draw, box, at, $"{marker.Label} · {height}", tint, settings.LabelScale, size, height);
                }
            }
            if ((elevation is null || !labelsHeld) && labels && labelCount++ < 8 && marker.Label.Length > 0)
                DrawLabel(draw, box, at, marker.Label, tint, settings.LabelScale, size);
            if (lore) loreDrawn++;
            else drawn++;
        }
    }

    private static void DrawMarkerElevation(RenderDraw draw, Vector2 at, float size, int direction, Color tint)
    {
        // Keep the screen-aligned chevron inside the marker's reserved space in both map shapes.
        var center = at + new Vector2(size * 0.32f, size * -0.31f);
        var tip = center + new Vector2(0, -direction * size * 0.12f);
        var left = center + new Vector2(size * -0.12f, direction * size * 0.02f);
        var right = center + new Vector2(size * 0.12f, direction * size * 0.02f);
        Color outline = new(22, 17, 12, tint.A);
        draw.Line(left, tip, outline, size * 0.12f);
        draw.Line(tip, right, outline, size * 0.12f);
        draw.Line(left, tip, tint, size * 0.065f);
        draw.Line(tip, right, tint, size * 0.065f);
    }

    private void DrawRoster(RenderDraw draw, MapLayout box, Vector2 center, MapView view, MinimapSettings settings,
        RosterReply roster)
    {
        void Waypoint(MapPoint point, int symbol, Color color)
        {
            bool inside = MapAnnotations.OnMap(view, point.X - center.X, point.Z - center.Y,
                out var direction, clamp: settings.WaypointArrows);
            if (!inside && !settings.WaypointArrows) return;
            float size = box.MarkerSize(20, inside ? settings.MarkerScale : settings.OffMapArrowScale);
            var at = box.MarkerCenter(direction, size, view.Shape);
            if (!inside)
            {
                MinimapArtwork.DirectionArrow(draw, at, direction, size, color);
            }
            else if (_artwork?.Symbol(draw, symbol, at.X, at.Y, size, color) != true)
                draw.Circle(at.X, at.Y, size / 4, color, size / 10);
        }

        if (settings.ShowLocalWaypoint && roster.LocalWaypoint is { } local) Waypoint(local, 14, settings.WaypointColor(local: true));
        Color team = new(100, 221, 205);
        Color sharedWaypoint = settings.WaypointColor(local: false);
        foreach (var player in roster.Players)
        {
            float dx = player.Position.X - center.X, dz = player.Position.Z - center.Y;
            bool inside = MapAnnotations.OnMap(view, dx, dz, out var direction, clamp: settings.PlayerArrows);
            if (settings.ShowPlayers && (inside || settings.PlayerArrows))
            {
                float size = box.MarkerSize(inside ? 18 : 20, inside ? settings.MarkerScale : settings.OffMapArrowScale);
                var at = box.MarkerCenter(direction, size, view.Shape);
                if (!inside)
                {
                    float angle = MathF.Atan2(direction.Y, direction.X);
                    if (_artwork?.OffMap(draw, 17, at.X, at.Y, size, angle) != true)
                        draw.Arrow(at, angle, size * 0.8f, team);
                }
                else if (_artwork?.Symbol(draw, 13, at.X, at.Y, size) != true)
                    draw.FillCircle(at.X, at.Y, size * 4 / 18, team);
                var name = settings.ShowPlayerNames ? player.Name : "";
                if (settings.ShowPlayerDistance) name = (name + $" {MathF.Sqrt(dx * dx + dz * dz):0} m").Trim();
                if (name.Length > 0) DrawLabel(draw, box, at, name, team, settings.LabelScale, size);
            }
            if (settings.ShowTeamWaypoints && player.Waypoint is { } waypoint) Waypoint(waypoint, 15, sharedWaypoint);
        }
    }

    private static void DrawLabel(RenderDraw draw, MapLayout box, Vector2 at, string text, Color color,
        float labelScale, float markerSize, string? compactText = null)
    {
        float size = box.LabelSize(labelScale);
        float available = box.Side * 0.9f;
        float width = draw.MeasureText(text, size).Width;
        if (width * 0.75f > available && compactText is not null)
        {
            text = compactText;
            width = draw.MeasureText(text, size).Width;
        }
        if (width > available)
        {
            size = MathF.Max(size * 0.75f, size * available / width);
            width = draw.MeasureText(text, size).Width;
            if (width > available && text.Length > 1)
            {
                int length = Math.Clamp((int)(text.Length * available / width) - 2, 1, text.Length - 1);
                if (char.IsHighSurrogate(text[length - 1])) --length;
                text = text[..length] + "…";
                width = draw.MeasureText(text, size).Width;
            }
        }
        float half = MathF.Min(box.Side * 0.49f, width / 2 + 2 * box.Scale);
        float x = Math.Clamp(at.X, box.Left + half, box.Left + box.Side - half);
        float below = at.Y + markerSize / 2 + box.Scale;
        float above = at.Y - markerSize / 2 - size * 1.2f - box.Scale;
        float lastLine = MathF.Max(box.Top, box.Top + box.Side - size * 1.2f);
        float y = Math.Clamp(below <= lastLine ? below : above, box.Top, lastLine);
        draw.Text(x, y, text, color, size, TextAlign.Center, TextStyle.Outline);
    }

    private static EnvironmentDisplay EnvironmentLabel(MinimapSettings settings, RosterReply? roster, int minutes, uint localWeather)
    {
        minutes = minutes >= 0 ? minutes : roster?.Minute ?? -1;
        uint kind = localWeather != 0 ? localWeather : roster?.Weather ?? 0;
        string time = settings.ShowTime && minutes >= 0 ? $"{minutes / 60:00}:{minutes % 60:00}" : "";
        string weather = settings.ShowWeather ? kind switch
        {
            1 => "Clear", 2 => "Cloudy", 3 => "Rain", 4 => "Snow", 5 => "Blizzard", _ => ""
        } : "";
        return new(time.Length == 0 ? weather : weather.Length == 0 ? time : $"{time}   ·   {weather}",
            weather.Length == 0 ? 0 : kind);
    }
}
