// SPDX-License-Identifier: MIT
using Kiln;
using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

namespace EmbervaleMinimap;

public sealed class EmbervaleMinimapMod : Mod
{
    private sealed record MapRender(uint World, Vector2 Center, float Radius, FogWindow? Fog,
        HollowHallView? Interior, ulong Revision, int TerrainGeneration);
    private sealed record TerrainContent(GameTerrain Terrain, MapAnnotations Annotations);
    private sealed record MapImage(UiImage Image, MapRender Map, long FirstFrame);
    private sealed record MapMarks(uint World, Annotation[] Rows, MapPoint? Waypoint = null, Annotation? Tracked = null);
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
    private Task<TerrainContent?>? _terrainLoad;
    private HollowHallLayout? _hallLayout;
    private readonly HollowHallExploration _hallExploration = new();
    private readonly CancellationTokenSource _floorCancellation = new();
    private Task<DungeonFloorResult>? _floorLoad;
    private DungeonExplorationStore? _dungeonStore;
    private string? _hallSaveIdentity, _observedCharacter;
    private long _characterFallbackAt;
    private (RosterReply Source, byte Hall, RosterPlayer[] Players)? _hallRoster;
    private string _dungeonStatus = "Preparing local dungeon floors.";
    private int _activeHall = -1, _terrainGeneration;
    private long _nextTerrainLoad;
    private bool _reportedTerrainPending;
    private MinimapSettings _layout = new();
    private MinimapArtwork? _artwork;
#if EMBERVALE_KILN_PACKAGE
    private MinimapPreferences? _preferences;
    private MinimapAppearance? _appearance;
    private readonly KilnLoreProgress _kilnLoreProgress = new();
#else
    private ModConfig<MinimapSettings>? _config;
#endif
    private MapAnnotations? _annotations;
    private readonly HashSet<LoreProgressKey> _collectedLore = [];
    private readonly LoreProgressTrace _loreProgressTrace = new();
    private MapMarks _marks = new(0, []);
    private IDisposable? _playerPoseProgram;
    private IDisposable? _survivorProgram;
    private readonly ConcurrentDictionary<EntityId, SurvivorSample> _survivors = new();
    private bool _canReadDialogueName, _canReadLocationName;
    private PlayerPose? _playerPose;
    private MinimapRoster? _roster;
    private ExplorationSharing? _exploration;
    private WorldLootChestRelay? _chestRelay;
    private DungeonPickupRelay? _dungeonPickups;
    private AnimalMarkerRelay? _animalMarkers;
    private QuestMarkers? _questMarkers;
    private string _activeCharacter = "";
    private EnvironmentDisplay _environment = new("", 0);
    private volatile bool _labelsHeld;
    private MapImage? _shown, _pending;
#if EMBERVALE_KILN_PACKAGE
    private readonly MinimapCanvas _kilnCanvas = new();
    private Action<string> _canvasLog = _ => { };
    private MapRender? _canvasMap;
#endif
    private volatile bool _visible = true;
    private bool _stopping;
    private long _nextTick;
    private MapRender? _submitted;
    private MapRender? _rasterInput;
    private Task<byte[]>? _rasterTask;
    private ulong _fogRevision;
    private readonly Dictionary<uint, string> _artifactNames = [];
    private string? _artifactLanguage;
    private long _drawFrame;
    private float _radius = 225;
    private int _baseRadius = 225;
    private float _dungeonRadius = 45;
    private int _baseDungeonRadius = 45;
    private IDisposable? _discoveryRangeOverride;
    private int _appliedDiscoveryRange = MinimapSettings.DefaultDiscoveryRangePercent;
    private long _nextDiscoveryRangeAttempt;
    private uint _session;
    private int _loggedRevisions;
    private bool _loggedMarkers, _loggedEnvironment, _loggedCharacter, _loggedFacing, _loggedFogUnavailable;
    private bool _loggedCameraProjection, _loggedLiveCenter;
    private bool _loggedSurvivors;
    private long _nextMarkers, _nextName;

    public override void OnLoad()
    {
        _dungeonStore = new(Path.Combine(Context.DataDirectory, "dungeon-exploration"));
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
        {
            _roster = new MinimapRoster(Context, () => Volatile.Read(ref _activeCharacter),
                () => Volatile.Read(ref _layout).ShareWaypoint);
            _exploration = new ExplorationSharing(Context);
        }
        _chestRelay = new(Context, () => _visible ? Volatile.Read(ref _layout).ChestRange : 0);
        _dungeonPickups = new(Context, hasLocalClient: true);
        _animalMarkers = new(Context, message => Log.Info(message), hasLocalClient: true);
        _questMarkers = new(Context, () => _visible && Volatile.Read(ref _layout).ShowQuestObjectives);
        _modDirectory = Context.Info.Directory;
        LoadTerrain();
        LoadDungeonFloors();
#if EMBERVALE_KILN_PACKAGE
        _artwork = new MinimapArtwork(Context.Files.Open);
        _appearance = new MinimapAppearance(Context, _preferences, _artwork, () => Volatile.Read(ref _dungeonStatus));
        _canvasLog = message => Log.Warn(message);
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
        _floorCancellation.Cancel();
        _dungeonStore?.Leave(_hallExploration, _layout.SaveDungeonExploration);
        _playerPoseProgram?.Dispose();
        _survivorProgram?.Dispose();
        _roster?.Dispose();
        _exploration?.Dispose();
        _chestRelay?.Dispose();
        _dungeonPickups?.Dispose();
        _animalMarkers?.Dispose();
        _questMarkers?.Dispose();
#if EMBERVALE_KILN_PACKAGE
        _appearance?.Dispose();
        _kilnLoreProgress.Reset();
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
#if EMBERVALE_KILN_PACKAGE
        Func<string, Stream> open = Context.Files.Open;
#else
        Func<string, Stream> open = path => File.OpenRead(Path.Combine(directory, path));
#endif
        _terrainLoad = Task.Run(() => GameTerrain.Load(directory) is { } terrain
            ? new TerrainContent(terrain, new MapAnnotations(terrain.Catalog, open))
            : null);
    }

    private void LoadDungeonFloors()
    {
        string directory = _modDirectory;
#if EMBERVALE_KILN_PACKAGE
        string data = Context.DataDirectory;
        string game = Path.GetDirectoryName(Environment.ProcessPath) ?? "";
        Func<string, Stream> open = Context.Files.Open;
        var cancellation = _floorCancellation.Token;
        _floorLoad = Task.Run(() => DungeonFloorCache.Load(data, game, GameTerrain.LegacyHallsPath(directory), open, cancellation));
#else
        _floorLoad = Task.Run(() => new DungeonFloorResult(HollowHallLayout.Load(GameTerrain.LegacyHallsPath(directory)),
            "Dungeon floors loaded from the local file."));
#endif
    }

    private void PollTerrain(long now)
    {
        if (_terrain is not null) return;
        if (_terrainLoad is { IsCompleted: true } load)
        {
            _terrainLoad = null;
            if (load.IsCompletedSuccessfully && load.Result is { } content)
            {
                _terrain = content.Terrain.Pixels;
                _annotations = content.Annotations;
                Log.Info($"Minimap loaded terrain from {content.Terrain.Source}.");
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
        if (!Client.InGame) return;
        if (Volatile.Read(ref _activeHall) >= 0)
            Volatile.Write(ref _dungeonRadius, Math.Clamp(Volatile.Read(ref _dungeonRadius) * factor,
                MinimapSettings.MinimumDungeonZoom, MinimapSettings.MaximumDungeonZoom));
        else Volatile.Write(ref _radius, Math.Clamp(Volatile.Read(ref _radius) * factor, 40, 1200));
    }

    private void ClearImages()
    {
#if EMBERVALE_KILN_PACKAGE
        _kilnCanvas.Close();
        Volatile.Write(ref _canvasMap, null);
#endif
        _shown?.Image.Dispose();
        _pending?.Image.Dispose();
        _shown = _pending = null;
    }

    private void ChangeTerrain(int hall)
    {
        if (_activeHall == hall) return;
        _activeHall = hall;
        _terrainGeneration++;
        _submitted = null;
        _nextMarkers = 0;
        Volatile.Write(ref _marks, new(_session, []));
        lock (_display) ClearImages();
        if (hall >= 0) Log.Info("Minimap switched to the local Hollow Hall floor plan.");
    }

    private void OnTick(in TickInfo _)
    {
        var now = Environment.TickCount64;
        if (_floorLoad is { IsCompleted: true } load)
        {
            _floorLoad = null;
            var result = load.IsCompletedSuccessfully ? load.Result :
                new(null, $"Dungeon floors could not be prepared. {load.Exception?.GetBaseException().Message}");
            _hallLayout = result.Layout;
            Volatile.Write(ref _dungeonStatus, result.Status);
            if (_hallLayout is not null) Log.Info(result.Status);
            else Log.Warn(result.Status);
        }
        if (!Client.InGame)
        {
            if (_hallSaveIdentity is not null && Client.ClientWorldSession != _session)
            {
                _dungeonStore?.Leave(_hallExploration, _layout.SaveDungeonExploration);
                _hallSaveIdentity = null;
            }
            return;
        }
        if (now < _nextTick) return;
        _nextTick = now + RefreshMs;
#if EMBERVALE_KILN_PACKAGE
        _preferences?.PollInBackground(now);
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
        if (settings.DungeonZoom != _baseDungeonRadius)
        {
            _baseDungeonRadius = settings.DungeonZoom;
            Volatile.Write(ref _dungeonRadius, _baseDungeonRadius);
        }
        uint session = Client.ClientWorldSession;
        if (_session != session)
        {
            _session = session;
            _activeHall = -1;
            _terrainGeneration++;
            _dungeonStore?.Leave(_hallExploration, settings.SaveDungeonExploration);
            _hallExploration.Reset();
            _hallSaveIdentity = _observedCharacter = null;
            _characterFallbackAt = now + 5000;
            _fogRevision = 0;
            _submitted = null;
            _nextMarkers = 0;
            _nextName = 0;
            _loggedMarkers = _loggedEnvironment = _loggedCharacter = _loggedFacing = _loggedFogUnavailable = false;
            _loggedSurvivors = false;
            _loreProgressTrace.Reset();
            _collectedLore.Clear();
#if EMBERVALE_KILN_PACKAGE
            _kilnLoreProgress.Reset();
#endif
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
#if EMBERVALE_KILN_PACKAGE
        if (!settings.ShowLore) _kilnLoreProgress.Reset();
#endif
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
                _observedCharacter = character;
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
        _exploration?.Poll(session, settings.ShareExploration, pose is null ? null :
            new WorldPosition(pose.Current.Center.X, pose.Height, pose.Current.Center.Y), now);
        _chestRelay?.Poll(session);
        _questMarkers?.Poll(session);
        PollTerrain(now);
        HollowHallView? interior = null;
        if (pose is not null)
        {
            if (_hallLayout is { } layout)
            {
                if (settings.SaveDungeonExploration)
                {
                    if (_hallSaveIdentity is null)
                    {
                        Guid character = _roster?.Latest(session)?.SelfCharacterId ?? Guid.Empty;
                        if (character != Guid.Empty) _hallSaveIdentity = "id:" + character.ToString("N");
                        else if (now >= _characterFallbackAt && _observedCharacter is { Length: > 0 } name)
                            _hallSaveIdentity = "name:" + name;
                    }
                    _dungeonStore?.Poll(_hallSaveIdentity, layout, _hallExploration, now);
                }
                else _dungeonStore?.Leave(_hallExploration, save: false);
                interior = _hallExploration.Track(layout, pose.Current.Center, pose.Height, settings.DungeonExploration);
            }
            ChangeTerrain(interior?.Floor.Hall ?? -1);
        }
        _dungeonPickups?.Poll(session, _visible && interior.HasValue && (settings.ShowBarrierRunes || settings.ShowArtifacts), now);
        _animalMarkers?.Poll(session, _visible && pose is not null && !interior.HasValue
            ? settings.AnimalMarkers : AnimalMarkerKind.None, settings.SpeciesMask, now);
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
        if (_rasterTask is not null && now < _nextMarkers) return;
        if (pose is null) return;
        if (interior is { } hall)
        {
            UpdateHallMap(session, now, pose, Volatile.Read(ref _dungeonRadius), settings, hall);
            return;
        }
        if (!MapFog.CanRead ||
            MapFog.Grid is not { Width: FogMapRaster.AtlasSide, Height: FogMapRaster.AtlasSide,
                TexelMetres: FogMapRaster.TexelMetres, WorldDepth: FogMapRaster.WorldMetres })
        {
            if (!_loggedFogUnavailable)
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
        var previousFog = last?.Fog;
#if EMBERVALE_KILN_PACKAGE
        if (settings.UseKilnCanvasForOverworld) previousFog = Volatile.Read(ref _canvasMap)?.Fog ?? previousFog;
#endif
        bool sameFog = previousFog is not null && previousFog.Column == mask.Column && previousFog.Row == mask.Row &&
            previousFog.Width == mask.Width && previousFog.Height == mask.Height && mask.Texels.SequenceEqual(previousFog.Pixels);
        var fog = sameFog ? previousFog! : FogWindow.FromMask(mask);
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
                marks = marks.Concat(ReadNearbyLore(annotations, center, radius, fog));
            marks = marks.Concat(annotations.NearbyFeatures(center, radius * 1.42f + 24, fog, settings));
            if (settings.AnimalMarkers != AnimalMarkerKind.None && _animalMarkers is { } animals)
                marks = marks.Concat(animals.Visible(session, now, animal =>
                        (settings.AnimalMarkers & animal.Kind) != 0 && AnimalMarker.Enabled(settings.SpeciesMask, animal.Species) &&
                        FogMapRaster.Explored(fog, animal.Point.X, animal.Point.Z))
                    .Select(animal => animal.Kind == AnimalMarkerKind.Pet
                        ? new Annotation(animal.Point.X, animal.Point.Z, new(MapAnnotations.PetSprite, "Pet", ""),
                            animal.Name, new Color(138, 222, 221), Species: animal.Species)
                        : new Annotation(animal.Point.X, animal.Point.Z, new(MapAnnotations.TameableAnimalSprite, "Tameable Animal", ""),
                            animal.Name, new Color(247, 202, 123), Species: animal.Species)));
            var waypoint = settings.ShowLocalWaypoint ? _roster?.Latest(session)?.LocalWaypoint : null;
            var tracked = waypoint is { } point ? MapAnnotations.TrackedMarker(point, live) : null;
            Volatile.Write(ref _marks, new(session, marks.ToArray(), waypoint, tracked));
        }

#if EMBERVALE_KILN_PACKAGE
        if (settings.UseKilnCanvasForOverworld)
        {
            Volatile.Write(ref _canvasMap, new MapRender(session, center, radius, fog, null, _fogRevision, _terrainGeneration));
            if (_kilnCanvas.Drawing) return;
        }
        else if (Volatile.Read(ref _canvasMap) is not null) Volatile.Write(ref _canvasMap, null);
#endif
        bool sameRasterFog = ReferenceEquals(last?.Fog, fog);
        if (_rasterTask is not null || sameRasterFog && last!.Radius == radius && Vector2.DistanceSquared(center, last.Center) < 16)
            return;
        if (!sameRasterFog) _fogRevision++;
        SubmitMap(new(session, center, radius, fog, null, _fogRevision, _terrainGeneration), terrain);
    }

    private void UpdateHallMap(uint session, long now, PlayerPose pose, float radius, MinimapSettings settings, HollowHallView hall)
    {
        var center = pose.Current.Center;
        if (now >= _nextMarkers)
        {
            _nextMarkers = now + 500;
            var annotations = _annotations;
            var collected = _dungeonPickups?.Latest(session, now) ?? [];
            IEnumerable<Annotation> marks = annotations is not null && settings.ChestRange > 0
                ? annotations.NearbyChests(center, Math.Max(settings.ChestRange, settings.DungeonProximity) + 24)
                    .Where(marker => marker.Chest is { } chest &&
                        hall.ShowsChest(chest, center, pose.Height, settings.DungeonProximity, settings.ChestRange))
                : [];
            if (settings.ShowLore && annotations is not null)
                marks = marks.Concat(ReadNearbyLore(annotations, center, radius, null, hall));
            if (settings.ShowDungeonBeacons)
                marks = marks.Concat(hall.Layout.Beacons(hall.Floor.Hall).Where(hall.ShowsBeacon).Select(beacon =>
                    new Annotation(beacon.X, beacon.Z, new(MapAnnotations.BeaconSprite, "Return Beacon", ""),
                        "Return Beacon", new Color(249, 210, 137), PlacementHeight: beacon.Height)));
            if (settings.ShowBarrierRunes)
            {
                float range = radius * 1.42f + 24;
                var runes = hall.Layout.Runes(hall.Floor.Hall)
                    .Where(rune => Vector2.DistanceSquared(center, new(rune.Point.X, rune.Point.Z)) <= range * range && hall.ShowsRune(rune))
                    .Select(rune => rune.Point)
                    .Select(rune => new Annotation(rune.X, rune.Z, new(MapAnnotations.BarrierRuneSprite, "Barrier Rune", ""),
                        "Barrier Rune", new Color(159, 241, 176), PlacementHeight: rune.Height,
                        DungeonPickupCollected: collected.Any(new DungeonPickup(rune.X, rune.Height, rune.Z, false).Matches)));
                marks = runes.Concat(marks);
            }
            if (settings.ShowArtifacts)
            {
                string? language = Content.TextLanguage;
                if (_artifactLanguage != language)
                {
                    _artifactLanguage = language;
                    _artifactNames.Clear();
                }
                float range = radius * 1.42f + 24;
                var artifacts = hall.Layout.Artifacts(hall.Floor.Hall)
                    .Where(artifact => Vector2.DistanceSquared(center, new(artifact.Point.X, artifact.Point.Z)) <= range * range &&
                        hall.ShowsArtifact(artifact))
                    .Select(artifact =>
                    {
                        var (loca, english) = artifact.Title;
                        string name = english;
                        if (language is not null && !_artifactNames.TryGetValue(loca, out name!))
                        {
                            string? localized = Content.Text(loca);
                            name = string.IsNullOrWhiteSpace(localized) ? english : localized;
                            _artifactNames.Add(loca, name);
                        }
                        return new Annotation(artifact.Point.X, artifact.Point.Z, new(MapAnnotations.ArtifactSprite, name, ""),
                            name, new Color(219, 179, 244), PlacementHeight: artifact.Point.Height,
                            DungeonPickupCollected: collected.Any(new DungeonPickup(artifact.Point.X, artifact.Point.Height,
                                artifact.Point.Z, true).Matches));
                    });
                marks = artifacts.Concat(marks);
            }
            Volatile.Write(ref _marks, new(session, marks.ToArray()));
        }

        var last = _submitted;
        if (_rasterTask is not null ||
            last?.Interior is { } previous && ReferenceEquals(previous.Visited, hall.Visited) &&
            previous.Floor.Height == hall.Floor.Height && last.Radius == radius &&
            Vector2.DistanceSquared(center, last.Center) < 4) return;
        SubmitMap(new(session, center, radius, null, hall, 0, _terrainGeneration), null);
    }

    private IEnumerable<Annotation> ReadNearbyLore(MapAnnotations annotations, Vector2 center, float radius,
        FogWindow? fog, HollowHallView? hall = null)
    {
        var keys = annotations.LoreKeys;
        bool ready;
        string reader = "Client Support";
#if EMBERVALE_KILN_PACKAGE
        var status = _kilnLoreProgress.Read(keys, _collectedLore);
        if (status == LoreReadStatus.Unavailable)
            ready = ClientDetails.CollectedLore(keys, _collectedLore);
        else
        {
            reader = "Kiln LocalJournal";
            ready = status == LoreReadStatus.Ready;
        }
#else
        ready = ClientDetails.CollectedLore(keys, _collectedLore);
#endif
        if (ready && _loreProgressTrace.Observe(keys, _collectedLore) is { } change)
        {
            var (explicitPlayer, defaultQuery, initial) = change;
            Log.Info($"Client journal lore {(initial ? "baseline" : "change")} ({Client.State}, session {_session}): " +
                $"explicit-player {explicitPlayer.Collected}/{explicitPlayer.Requested} collected (+{explicitPlayer.Added}/-{explicitPlayer.Removed}); " +
                $"default {defaultQuery.Collected}/{defaultQuery.Requested} collected (+{defaultQuery.Added}/-{defaultQuery.Removed}). Reader: {reader}.");
        }
        return annotations.NearbyLore(center, radius * 1.42f + 24, fog, _collectedLore, hall);
    }

    private void SubmitMap(MapRender map, byte[]? terrain)
    {
        _rasterInput = _submitted = map;
        _rasterTask = Task.Run(() =>
        {
            int side = FogMapRaster.SourceSide;
            int length = side * side * 4;
            byte[] pixels = ArrayPool<byte>.Shared.Rent(length);
            try
            {
                var image = pixels.AsSpan(0, length);
                if (map.Interior is { } hall) hall.Draw(map.Center, map.Radius, image);
                else FogMapRaster.DrawSource(map.Center, map.Fog!, terrain, image, map.Radius);
                return PngImage.Encode(image, side, side);
            }
            finally { ArrayPool<byte>.Shared.Return(pixels); }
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
        if (map is null || map.World != session || map.TerrainGeneration != _terrainGeneration) return;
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
        if (!_visible || e.Screen.Hud != HudScreen.InGame || e.MenuOpen || e.Capturing || e.Width <= 0 || e.Height <= 0)
        {
#if EMBERVALE_KILN_PACKAGE
            lock (_display) _kilnCanvas.Close();
#endif
            return;
        }
        uint world = Client.ClientWorldSession;
        lock (_display)
        {
            if (_stopping) return;
            ++_drawFrame;
            if (_pending is { } next && next.Map.World == world && _drawFrame >= next.FirstFrame)
            {
                var last = _shown;
                _shown = next;
                _pending = null;
                last?.Image.Dispose();
                if (next.Map.Interior is { } hall && last?.Map.Interior is null)
                    Log.Info($"Minimap drew the Hollow Hall floor plan at {next.Map.Radius:0} m radius ({hall.Visited.Count} explored cells this session).");
                if (next.Map.Interior is null && _loggedRevisions < 2 && last?.Map.Revision != next.Map.Revision)
                {
                    _loggedRevisions++;
                    Log.Info($"Native fog revision {next.Map.Revision} uploaded for the Kiln terrain minimap.");
                }
            }
            var shown = _shown?.Map.World == world ? _shown : null;
            var settings = Volatile.Read(ref _layout);
            var roster = _roster?.Latest(world);
            var environment = Volatile.Read(ref _environment);
            // The render frame includes Kiln's UI size setting. Overlay status reports the display scale alone.
            float displayScale = settings.FollowKilnHudScale ? 1 : Ui.Status.Scale;
            var box = MapLayout.Fit(settings, e.Width, e.Height, e.Scale, environment.Text.Length > 0, displayScale);
            var pose = PoseFor(world);
            var map = shown?.Map;
            bool useCanvas = false;
            var shape = settings.Shape;
            Vector2 canvasCenter = default;
            float canvasRadius = 0;
#if EMBERVALE_KILN_PACKAGE
            if (box.Side > 0 && e.PlayHudShown && settings.UseKilnCanvasForOverworld && pose is not null &&
                Volatile.Read(ref _canvasMap) is { } candidate && candidate.World == world)
            {
                var at = pose.Current.CenterAt(pose.Previous, Stopwatch.GetTimestamp());
                if (_kilnCanvas.Update(new(box, at, candidate.Radius, shape), new(e.Width, e.Height), _canvasLog) is { } canvas)
                {
                    useCanvas = true;
                    map = candidate;
                    box = canvas.Box;
                    shape = canvas.Shape;
                    canvasCenter = canvas.Center;
                    canvasRadius = canvas.Radius;
                }
            }
            else _kilnCanvas.Close();
#endif
            if (box.Side <= 0 || map is null) return;
            if (settings.UseVanillaIcons) _artwork?.PrepareVanillaIcons(_modDirectory, _drawFrame);
            float x = box.Left + box.Side / 2, y = box.Top + box.Side / 2;
            float cameraHeading = e.Camera.Valid ? (float)(e.Camera.Heading * (Math.PI / 180)) : float.NaN;
            bool cameraUp = settings.Orientation == MinimapOrientation.CameraUp && float.IsFinite(cameraHeading);
            var view = new MapView(shape, useCanvas ? canvasRadius : map.Radius, cameraUp ? cameraHeading : 0);
            var origin = map.Center;
            var center = useCanvas ? canvasCenter : pose is null ? origin :
                view.CoveredCenter(pose.Current.CenterAt(pose.Previous, Stopwatch.GetTimestamp()), origin);
            if (!useCanvas && shown is not null)
            {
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
            var tracked = marks.World == world && marks.Waypoint == roster?.LocalWaypoint && settings.ShowLocalWaypoint
                ? marks.Tracked : null;
            if (marks.World == world)
                DrawMarkers(e.Draw, box, center, view, settings, marks.Rows, map.Fog, pose,
                    _chestRelay?.Latest(world) ?? [], tracked);
            if (roster is not null) DrawRoster(e.Draw, box, center, view, settings, roster, map.Interior, pose?.Height, tracked);
            float playerSize = settings.SizeOfPlayer(box, local: true);
            float rotation = view.PlayerArrowRotation(settings.PlayerArrowFacing, pose?.Current.Heading ?? float.NaN, cameraHeading);
            if (float.IsFinite(rotation))
            {
                // Kiln's cached player icon points east in its texture.
                bool vanillaArrow = settings.UseVanillaIcons && _artwork?.VanillaIcon(e.Draw, VanillaMapIcons.Player,
                    new(x, y), playerSize, _drawFrame, angle: rotation - MathF.PI / 2) == true;
                if (!vanillaArrow && _artwork?.PlayerArrow(e.Draw, x, y, playerSize, rotation) != true)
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
        Annotation[] markers, FogWindow? fog, PlayerPose? player, WorldLootChest[] looted, Annotation? tracked)
    {
        int drawn = 0, loreDrawn = 0, featuresDrawn = 0, labelCount = 0, chestHeightLabels = 0, loreHeightLabels = 0;
        int collectibleHeightLabels = 0, animalDrawn = 0;
        int chestRange = settings.ChestRange;
        bool labelsHeld = _labelsHeld;
        bool labels = settings.ShowMarkerLabels || labelsHeld;
        foreach (var marker in markers)
        {
            if (tracked is { } target && marker == target) continue;
            bool quest = marker.IsQuest && settings.ShowQuestObjectives;
            int icon = marker.Symbol.Sprite;
            bool lore = icon == MapAnnotations.LoreSprite;
            bool beacon = icon == MapAnnotations.BeaconSprite;
            bool rune = icon == MapAnnotations.BarrierRuneSprite;
            bool artifact = icon == MapAnnotations.ArtifactSprite;
            bool dungeonMarker = beacon || rune || artifact;
            bool animal = icon is MapAnnotations.PetSprite or MapAnnotations.TameableAnimalSprite;
            bool feature = marker.Feature != MapFeature.None;
            if (lore)
            {
                if (loreDrawn >= 12 || fog is not null && !marker.ShowWithFog(fog, false)) continue;
            }
            else if (feature ? featuresDrawn >= 16 : animal ? animalDrawn >= 16 : drawn >= 32) continue;
            if (marker.Chest is { } chest)
            {
                if (!settings.ShowsChest(chest.Kind) || player is null ||
                    !(fog is null ? MapAnnotations.ChestInRange(chest, player.Current.Center, Math.Max(chestRange, settings.DungeonProximity)) :
                        MapAnnotations.ShowChest(chest, player.Current.Center, chestRange, fog))) continue;
            }
            else if (feature)
            {
                if (fog is null || !settings.ShowsFeature(marker.Feature) || !marker.ShowWithFog(fog, false)) continue;
                if (MapFeatures.Of(marker.Feature).NearbyOnly && (player is null ||
                    Vector2.DistanceSquared(player.Current.Center, new(marker.X, marker.Z)) >
                    MapFeatures.TraversalRange * MapFeatures.TraversalRange)) continue;
            }
            else if ((!lore && !dungeonMarker && fog is null) || !settings.ShowsMarker(icon)) continue;
            if (animal && (player is null || Vector2.DistanceSquared(player.Current.Center, new(marker.X, marker.Z)) >
                AnimalMarkerRelay.Range * AnimalMarkerRelay.Range)) continue;
            bool offMapArrow = quest && settings.QuestArrows;
            bool onMap = MapAnnotations.OnMap(view, marker.X - center.X, marker.Z - center.Y, out var offset, clamp: offMapArrow);
            if (!onMap && !offMapArrow) continue;
            float size = settings.SizeOfMarker(marker, box, offMap: !onMap);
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
                marker.LoreCollected ? settings.CollectedLoreAlpha :
                marker.DungeonPickupCollected ? (byte)110 : byte.MaxValue;
            if (visibility == 0) continue;
            if (visibility < byte.MaxValue && iconTint is { } color)
                iconTint = new Color(color.R, color.G, color.B, visibility);
            Color tint = iconTint ?? new Color(248, 217, 142);
            if (beacon) DrawReturnBeacon(draw, at, size, tint);
            if (rune) DrawBarrierRune(draw, at, size, tint);
            if (artifact) DrawArtifact(draw, at, size, tint);
            if (animal && (!settings.UseSpeciesIcons || _artwork?.AnimalIcon(draw, at, size, tint, marker.Species) != true))
                DrawAnimalMarker(draw, at, size, tint, icon == MapAnnotations.PetSprite);
            Color? vanillaTint = marker.Chest.HasValue ? new Color(visibility, visibility, visibility) :
                lore ? new Color(255, 255, 255, visibility) : iconTint;
            bool vanillaDrawn = settings.UseVanillaIcons && !dungeonMarker && !animal && _artwork?.VanillaIcon(draw,
                VanillaMapIcons.For(marker), at, size, _drawFrame, vanillaTint,
                useColorMask: !marker.Chest.HasValue && !lore && iconTint.HasValue) == true;
            bool iconDrawn = dungeonMarker || animal || vanillaDrawn || (lore ? _artwork?.LoreScroll(draw, at, size, visibility) == true :
                marker.Chest is { } loot ? _artwork?.LootChest(draw, loot.Kind, at, size, visibility) == true :
                _artwork?.Symbol(draw, icon, at.X, at.Y, size, iconTint, marker.Feature) == true);
            if (!iconDrawn)
                draw.FillCircle(at.X, at.Y, size * 4 / 18, tint);
            if (marker.IsCompletedShroudSite) DrawCompletionBadge(draw, at, size, settings.UseVanillaIcons);
            double? elevation = marker.ElevationFrom(player?.Height);
            bool showHeightLabel = elevation.HasValue && (labelsHeld || (artifact || feature) && labels);
            if (elevation is { } difference)
            {
                int direction = Annotation.ElevationDirection(difference);
                if (direction != 0) DrawMarkerElevation(draw, at, size, direction, tint);
                if (showHeightLabel &&
                    (feature ? collectibleHeightLabels++ : lore || artifact ? loreHeightLabels++ : chestHeightLabels++) < 8)
                {
                    string height = Annotation.ElevationLabel(difference);
                    DrawLabel(draw, box, at, $"{marker.Label} · {height}", tint, settings.LabelScale, size, height);
                }
            }
            if (!showHeightLabel && labels && labelCount++ < 8 && marker.Label.Length > 0)
                DrawLabel(draw, box, at, marker.Label, tint, settings.LabelScale, size);
            if (lore) loreDrawn++;
            else if (feature) featuresDrawn++;
            else if (animal) animalDrawn++;
            else drawn++;
        }
    }

    private void DrawCompletionBadge(RenderDraw draw, Vector2 at, float size, bool vanillaIcons)
    {
        var badge = at + new Vector2(size * 0.25f);
        if (vanillaIcons && _artwork?.VanillaIcon(draw, VanillaMapIcons.Completed, badge, size * 0.5f, _drawFrame) == true)
            return;
        var start = badge + new Vector2(-0.14f, 0) * size;
        var bend = badge + new Vector2(-0.03f, 0.11f) * size;
        var end = badge + new Vector2(0.17f, -0.14f) * size;
        Color outline = new(25, 25, 26);
        Color ink = new(134, 236, 214);
        draw.Line(start, bend, outline, size * 0.14f);
        draw.Line(bend, end, outline, size * 0.14f);
        draw.Line(start, bend, ink, size * 0.08f);
        draw.Line(bend, end, ink, size * 0.08f);
    }

    private static void DrawAnimalMarker(RenderDraw draw, Vector2 at, float size, Color tint, bool pet)
    {
        draw.FillCircle(at.X, at.Y, size * 0.42f, new Color(30, 37, 34));
        if (pet)
        {
            draw.FillCircle(at.X, at.Y + size * 0.12f, size * 0.15f, tint);
            draw.FillCircle(at.X - size * 0.21f, at.Y - size * 0.03f, size * 0.07f, tint);
            draw.FillCircle(at.X + size * 0.21f, at.Y - size * 0.03f, size * 0.07f, tint);
            draw.FillCircle(at.X - size * 0.08f, at.Y - size * 0.17f, size * 0.075f, tint);
            draw.FillCircle(at.X + size * 0.08f, at.Y - size * 0.17f, size * 0.075f, tint);
            return;
        }
        var leftEar = at + new Vector2(-0.22f, -0.24f) * size;
        var rightEar = at + new Vector2(0.22f, -0.24f) * size;
        var brow = at + new Vector2(0, -0.10f) * size;
        var snout = at + new Vector2(0, 0.25f) * size;
        float stroke = size * 0.065f;
        draw.Line(leftEar, brow, tint, stroke);
        draw.Line(brow, rightEar, tint, stroke);
        draw.Line(leftEar, snout, tint, stroke);
        draw.Line(rightEar, snout, tint, stroke);
        draw.FillCircle(at.X, at.Y + size * 0.02f, size * 0.065f, tint);
    }

    private static void DrawArtifact(RenderDraw draw, Vector2 at, float size, Color tint)
    {
        draw.FillCircle(at.X, at.Y, size * 0.42f, new Color(39, 24, 46, tint.A));
        var crown = at + new Vector2(0, -0.3f) * size;
        var left = at + new Vector2(-0.22f, -0.03f) * size;
        var right = at + new Vector2(0.22f, -0.03f) * size;
        var tip = at + new Vector2(0, 0.28f) * size;
        draw.Line(crown, left, tint, size * 0.07f);
        draw.Line(crown, right, tint, size * 0.07f);
        draw.Line(left, tip, tint, size * 0.07f);
        draw.Line(right, tip, tint, size * 0.07f);
        draw.Line(left, right, tint, size * 0.07f);
    }

    private static void DrawBarrierRune(RenderDraw draw, Vector2 at, float size, Color tint)
    {
        draw.FillCircle(at.X, at.Y, size * 0.39f, new Color(27, 43, 36, tint.A));
        var bottom = at + new Vector2(-0.09f, 0.24f) * size;
        var top = at + new Vector2(-0.09f, -0.24f) * size;
        var tip = at + new Vector2(0.17f, -0.06f) * size;
        draw.Line(bottom, top, tint, size * 0.09f);
        draw.Line(top, tip, tint, size * 0.09f);
        draw.Line(tip, at + new Vector2(-0.09f, 0.07f) * size, tint, size * 0.09f);
    }

    private static void DrawReturnBeacon(RenderDraw draw, Vector2 at, float size, Color tint)
    {
        draw.FillCircle(at.X, at.Y, size * 0.30f, new Color(29, 23, 19));
        draw.Circle(at.X, at.Y, size * 0.24f, tint, size * 0.06f, 16);
        draw.FillCircle(at.X, at.Y, size * 0.08f, tint);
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
        RosterReply roster, HollowHallView? interior, double? playerHeight, Annotation? tracked)
    {
        void Waypoint(MapPoint point, bool local, Color color, Annotation? target = null)
        {
            bool inside = MapAnnotations.OnMap(view, point.X - center.X, point.Z - center.Y,
                out var direction, clamp: settings.WaypointArrows);
            if (!inside && !settings.WaypointArrows) return;
            if (target is { } marker)
            {
                float targetSize = settings.SizeOfWaypoint(box, local, !inside, marker);
                var targetCenter = box.MarkerCenter(direction, targetSize, view.Shape);
                if (DrawTrackedIcon(draw, targetCenter, targetSize, settings, marker, color)) return;
            }
            float size = settings.SizeOfWaypoint(box, local, !inside);
            var at = box.MarkerCenter(direction, size, view.Shape);
            if (!inside)
            {
                MinimapArtwork.DirectionArrow(draw, at, direction, size, color);
            }
            else
            {
                bool vanilla = settings.UseVanillaIcons && _artwork?.VanillaIcon(draw, VanillaMapIcons.Waypoint,
                    at, size, _drawFrame, color, useColorMask: true) == true;
                if (!vanilla && _artwork?.Symbol(draw, local ? 14 : 15, at.X, at.Y, size, color) != true)
                    draw.Circle(at.X, at.Y, size / 4, color, size / 10);
            }
        }

        if (settings.ShowLocalWaypoint && roster.LocalWaypoint is { } local)
            Waypoint(local, true, settings.WaypointColor(local: true), tracked);
        Color team = new(100, 221, 205);
        Color sharedWaypoint = settings.WaypointColor(local: false);
        var players = roster.Players;
        if (settings.HideTeammatesOutsideDungeon && interior is { } hall)
        {
            byte current = hall.Floor.Hall;
            if (_hallRoster is not { } filtered || !ReferenceEquals(filtered.Source, roster) || filtered.Hall != current)
                _hallRoster = (roster, current, roster.Players.Where(player =>
                    hall.Layout.HallOf(player.Position, player.Height) == current).ToArray());
            players = _hallRoster.Value.Players;
        }
        foreach (var player in players)
        {
            float dx = player.Position.X - center.X, dz = player.Position.Z - center.Y;
            bool inside = MapAnnotations.OnMap(view, dx, dz, out var direction, clamp: settings.PlayerArrows);
            if (settings.ShowPlayers && (inside || settings.PlayerArrows))
            {
                float size = settings.SizeOfPlayer(box, local: false, offMap: !inside);
                var at = box.MarkerCenter(direction, size, view.Shape);
                if (!inside)
                {
                    float angle = MathF.Atan2(direction.Y, direction.X);
                    if (_artwork?.OffMap(draw, 17, at.X, at.Y, size, angle) != true)
                        draw.Arrow(at, angle, size * 0.8f, team);
                }
                else if (_artwork?.Symbol(draw, 13, at.X, at.Y, size) != true)
                    draw.FillCircle(at.X, at.Y, size * 4 / 18, team);
                if (inside && interior is not null && playerHeight is { } origin && player.Height is { } height)
                {
                    int vertical = Annotation.ElevationDirection(height - origin);
                    if (vertical != 0) DrawMarkerElevation(draw, at, size, vertical, team);
                }
                var name = settings.ShowPlayerNames ? player.Name : "";
                if (settings.ShowPlayerDistance) name = (name + $" {MathF.Sqrt(dx * dx + dz * dz):0} m").Trim();
                if (name.Length > 0) DrawLabel(draw, box, at, name, team, settings.LabelScale, size);
            }
            if (settings.ShowTeamWaypoints && player.Waypoint is { } waypoint) Waypoint(waypoint, false, sharedWaypoint);
        }
    }

    private bool DrawTrackedIcon(RenderDraw draw, Vector2 at, float size, MinimapSettings settings, Annotation marker, Color waypoint)
    {
        if (_artwork is null) return false;
        Color? tint = marker.IsPersonalPin ? marker.Tint : marker.IsQuest ? settings.QuestColor(marker.Quest) : null;
        float iconSize = size * 0.76f;
        bool vanilla = settings.UseVanillaIcons && _artwork.VanillaIcon(draw, VanillaMapIcons.For(marker), at,
            iconSize, _drawFrame, tint, useColorMask: tint.HasValue);
        if (!vanilla && (marker.Symbol.Sprite == 11 || !_artwork.Symbol(draw, marker.Symbol.Sprite, at.X, at.Y, iconSize, tint)))
            return false;
        Color highlight = marker.IsPersonalPin ? marker.Tint ?? waypoint : waypoint;
        draw.Circle(at.X, at.Y, size * 0.45f, new Color(25, 25, 26), size * 0.1f, 24);
        draw.Circle(at.X, at.Y, size * 0.45f, highlight, size * 0.05f, 24);
        if (marker.IsCompletedShroudSite) DrawCompletionBadge(draw, at, iconSize, settings.UseVanillaIcons);
        return true;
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
