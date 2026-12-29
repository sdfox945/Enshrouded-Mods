using System.Collections.Concurrent;
using System.Numerics;
using Kiln;
using Ecs = Kiln.Ecs;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    private const double RenderUnits = 4294967296.0; // client 32.32 fixed-point metres
    private ArcaneConfig? EffectsOptions => _appearance?.Value.LanternVisualEffects;
    private ProgramWrap? _renderPose, _teleportPose, _modelProbe;
    private long _nextPoseAttempt, _motionUntil, _probeUntil;
    private sealed record GroundTarget(ArcaneView View, bool Core);
    // Immutable after publication. World programs can run on multiple workers.
    private Dictionary<EntityId, GroundTarget> _groundTargets = new();
    private readonly ConcurrentDictionary<EntityId, ArcaneView> _arcane = new();
    private sealed record Eye(WorldPosition Position, long Time);
    private Eye? _eye;
    private string _viewerSource = "owner";
    private long _nextViewerSample;
    private long _arcaneTime;
    private DisplayEntry[]? _seenDisplay;
    private bool _arcaneFault;

    private sealed class ArcaneView(LanternTier tier, WorldPosition? anchor)
    {
        public readonly LanternTier Tier = tier;
        public bool EffectsFailed;
        public readonly WorldPosition? Ground = anchor;
        public readonly ArcaneMotion Motion = new();
        public readonly ArcaneEmitters Fx = new();
        public Eye? Wearer;
        public bool Visible;
        public long BodyStep, CoreStep, CheckAt;
        public float ModelBody = float.NaN, ModelCore = float.NaN;
        public int ModelSamples;
        public int PoseRejected;
        public EntityId LastModel;
        public float LastLightHeight;
    }


    // Kiln manages wraps on its service tick (a separate thread on hosts).
    // Only the client world's presentation systems are eligible here.
    private void UpdateArcaneBindings(in TickInfo tick)
    {
        long now = Environment.TickCount64;
        if (now >= Volatile.Read(ref _motionUntil) || !Client.InGame)
        {
            if (_renderPose is not null || _teleportPose is not null || _modelProbe is not null)
                ReleaseGroundBindings();
            return;
        }
        if (now < _nextPoseAttempt || !Capabilities.Is("systems.wraps.client"))
            return;
        if (_renderPose is null && _teleportPose is null)
        {
            _renderPose = BindRenderStage("render_transform");
            _teleportPose = BindRenderStage("render_transform_with_teleport");
            if (_renderPose is null && _teleportPose is null)
            {
                _nextPoseAttempt = now + 5000;
                return;
            }
        }
        if (now < Volatile.Read(ref _probeUntil))
        {
            if (_modelProbe is null)
            {
                _modelProbe = BindRenderStage("move_model", probe: true);
                if (_modelProbe is null)
                    Volatile.Write(ref _probeUntil, 0);
            }
        }
        else if (_modelProbe is not null)
        {
            _modelProbe.Dispose();
            _modelProbe = null;
        }
    }

    private ProgramWrap? BindRenderStage(string program, bool probe = false)
    {
        ProgramWrap? wrap = null;
        try
        {
            var binding = Systems.Wrap(program, new WrapOptions { World = WorldKind.Client });
            if (!binding.Ok || binding.Wrap is null)
            {
                Log.Warn($"Arcanist {program} unavailable: {binding.Reason}");
                return null;
            }
            wrap = binding.Wrap;
            wrap.Disabled += e => Log.Warn($"Arcanist {e.Program} disabled: {e.Reason}");
            if (probe)
                wrap.BeforeEach(ObserveModelPose);
            else
                wrap.AfterEach(ApplyGroundPose);
            return wrap;
        }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException or ArgumentException)
        {
            wrap?.Dispose();
            Log.Warn($"Arcanist {program} unavailable: {e.Message}");
            return null;
        }
    }

    private void ReleaseGroundBindings()
    {
        _modelProbe?.Dispose();
        _teleportPose?.Dispose();
        _renderPose?.Dispose();
        _modelProbe = _renderPose = _teleportPose = null;
        _nextPoseAttempt = 0;
    }

    private void SampleViewer(long now)
    {
        if (now < _nextViewerSample)
            return;
        _nextViewerSample = now + 80;
        if (Ui.Available && Render.Camera is { Valid: true } camera && camera.Position != default)
        {
            _eye = new Eye(camera.Position, now);
            _viewerSource = "camera";
            return;
        }
        if (Client.IsClientThread && Capabilities.Is(ClientItems.ReadCapability))
        {
            try
            {
                if (ClientItems.Position(Client.LocalPlayer) is { } feet)
                {
                    _eye = new Eye(feet, now);
                    _viewerSource = "player";
                    return;
                }
            }
            catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException)
            {
                // The client entity can disappear between the capability and position reads.
            }
        }
        if (_eye is null || now - _eye.Time >= 1000)
        {
            _eye = null;
            _viewerSource = "owner";
        }
    }

    private void ClearArcaneVisuals()
    {
        if (_groundTargets.Count != 0)
            Volatile.Write(ref _groundTargets, new Dictionary<EntityId, GroundTarget>());
        Volatile.Write(ref _motionUntil, 0);
        Volatile.Write(ref _probeUntil, 0);
        _eye = null;
        _nextViewerSample = 0;
        _arcane.Clear();
        _seenDisplay = null;
        _arcaneTime = 0;
        _arcaneFault = false;
    }

    private void UnloadArcaneVisuals()
    {
        if (EffectsOptions is not null && Client.InGame && Client.ClientWorldSession == _clientSession)
            foreach (var view in _arcane.Values)
                view.Fx.StopAll();
        ClearArcaneVisuals();
        ReleaseGroundBindings();
    }

    private void UpdateArcaneVisuals(DisplayEntry[] entries)
    {
        if (EffectsOptions is null || _arcaneFault)
            return;
        try
        {
            if (!ReferenceEquals(entries, _seenDisplay))
            {
                _seenDisplay = entries;
                foreach (var pair in _arcane)
                {
                    if (Array.Exists(entries, e => e.Player == pair.Key && e.Item == pair.Value.Tier.Item &&
                        e.Ground == pair.Value.Ground))
                        continue;
                    if (_arcane.TryRemove(pair.Key, out var old))
                        old.Fx.StopAll();
                }
                Dictionary<EntityId, GroundTarget>? targets = null;
                foreach (var entry in entries)
                {
                    if (entry.Player.IsNone || TierOf(entry.Item) is not { Rank: 4 } tier)
                        continue;
                    var view = _arcane.GetOrAdd(entry.Player, static (_, key) => new ArcaneView(key.tier, key.Ground),
                        (tier, entry.Ground));
                    if (entry.Item != ArcanistItem || !entry.Ground.HasValue || entry.Model.IsNone)
                        continue;
                    targets ??= new();
                    targets[entry.Model] = new GroundTarget(view, false);
                    if (!entry.Crystal.IsNone)
                        targets[entry.Crystal] = new GroundTarget(view, true);
                }
                if (targets is not null || _groundTargets.Count != 0)
                    Volatile.Write(ref _groundTargets, targets ?? new());
                if (targets is null)
                    Volatile.Write(ref _motionUntil, 0);
            }
            if (_arcane.IsEmpty)
                return;

            var cfg = EffectsOptions;
            long now = Environment.TickCount64;
            SampleViewer(now);
            var dt = _arcaneTime == 0 ? 0 : (now - _arcaneTime) / 1000f;
            _arcaneTime = now;
            foreach (var entry in entries)
            {
                if (!_arcane.TryGetValue(entry.Player, out var view) || view.Tier.Item != entry.Item)
                    continue;
                var wearer = Volatile.Read(ref view.Wearer);
                var position = view.Ground ?? (now - wearer?.Time < 500 ? wearer?.Position : null);
                var inRange = ArcaneMotion.VisibleToViewer(_eye?.Position, position, cfg.DistanceMetres,
                    view.Visible, entry.Player == Client.LocalPlayer);
                var ground = view.Ground.HasValue;
                // Only the Arcanist transmits a model ID for a placed lantern.
                // Static specialties use the existing ground and chamber coordinates.
                view.Visible = inRange && cfg.Quality != ArcaneQuality.Off &&
                    (!entry.Model.IsNone || (ground && entry.Item != ArcanistItem));
                if (entry.Item != ArcanistItem)
                {
                    if (view.EffectsFailed)
                        continue;
                    if (!view.Visible || !entry.Lit || cfg.IntensityPercent <= 0 || !Vfx.Available)
                        view.Fx.StopAll();
                    else if (_clientStep % (cfg.Quality == ArcaneQuality.High ? 2UL : 4UL) == 0)
                    {
                        try
                        {
                            view.Fx.UpdateSpecialty(entry, view.Tier, cfg, now);
                        }
                        catch (Exception e) when (e is KilnUnavailableException or ArgumentException or InvalidOperationException)
                        {
                            view.EffectsFailed = true;
                            view.Fx.StopAll();
                            Log.Warn($"{view.Tier.Name} effects unavailable for this placement: {e.Message}");
                        }
                    }
                    continue;
                }
                if (ground && view.Visible && cfg.Animate && (entry.Lit || view.Motion.Height > 0))
                {
                    Volatile.Write(ref _motionUntil, now + 250);
                }
                // Avoid lifting the light alone when a client cannot pose both parts.
                bool ready = now - Volatile.Read(ref view.BodyStep) < 500 &&
                    (entry.Crystal.IsNone || now - Volatile.Read(ref view.CoreStep) < 500);
                lock (view.Motion)
                    view.Motion.Advance(dt, entry.Lit && view.Visible, ground, view.Visible && cfg.Animate,
                        ready && cfg.Levitate);

                if (view.Ground is { } anchor && entry.Lit && Vfx.MoveAvailable &&
                    Math.Abs(view.Motion.Height - view.LastLightHeight) > .0005f &&
                    _lights.TryGetValue(entry.Player, out var light) && SameLight(light.Entry, entry) &&
                    !light.Handle.IsRemote && !light.Handle.IsNone)
                {
                    var at = GroundGlowPosition(anchor, ArcaneTier);
                    if (Vfx.Move(light.Handle, at with { Y = at.Y + view.Motion.Height }) == VfxMoveResult.Moved)
                        view.LastLightHeight = view.Motion.Height;
                }
                if (!entry.Lit)
                    view.LastLightHeight = 0;
                if (!view.Visible || cfg.IntensityPercent <= 0 || !Vfx.Available || (!entry.Lit && view.Motion.Fade <= 0))
                    view.Fx.StopAll();
                else if (_clientStep % (cfg.Quality == ArcaneQuality.High ? 2UL : 4UL) == 0)
                    view.Fx.Update(entry, view.Motion, cfg, now);
                if (ground && entry.Lit)
                    CheckGroundPose(view, entry, now);
            }
        }
        catch (Exception e) when (e is KilnUnavailableException or ArgumentException or InvalidOperationException)
        {
            foreach (var view in _arcane.Values)
                view.Fx.StopAll();
            ClearArcaneVisuals();
            _arcaneFault = true;
            Log.Warn($"Arcanist cosmetics disabled for this session: {e.Message}");
        }
    }

    private void CheckGroundPose(ArcaneView view, DisplayEntry entry, long now)
    {
        if (view.LastModel != entry.Model)
        {
            view.LastModel = entry.Model;
            view.ModelBody = view.ModelCore = float.NaN;
            Volatile.Write(ref view.ModelSamples, 0);
            Volatile.Write(ref _probeUntil, now + 2500);
            Volatile.Write(ref view.PoseRejected, 0);
            view.CheckAt = now + 2500;
        }
        if (view.CheckAt == 0 || now < view.CheckAt)
            return;
        view.CheckAt = 0;
        var body = now - Volatile.Read(ref view.BodyStep) < 500;
        var core = now - Volatile.Read(ref view.CoreStep) < 500;
        Log.Info($"Arcanist placement {entry.Model.Value}/{entry.Crystal.Value}, viewer={_viewerSource}, " +
            $"visible={view.Visible}, bodyWrite={body}, crystalWrite={core}, " +
            $"reject={Volatile.Read(ref view.PoseRejected)}, lift={view.Motion.Height:F3}m, " +
            $"modelBody={Volatile.Read(ref view.ModelBody):F3}m, modelCore={Volatile.Read(ref view.ModelCore):F3}m, " +
            $"samples={Volatile.Read(ref view.ModelSamples)}, " +
            $"moveFx={Vfx.MoveAvailable}, handles={view.Fx.PlayingCount}");
    }

    private void RotateWornCrystal(DisplayEntry entry, ref Ecs.Offset attachment)
    {
        if (entry.Item != ArcanistItem || !_arcane.TryGetValue(entry.Player, out var view) || !view.Visible || view.Ground.HasValue)
            return;
        var q = attachment.orientationOffset;
        var pose = new Quaternion(q.x, q.y, q.z, q.w);
        var crystal = pose * Quaternion.CreateFromAxisAngle(Vector3.UnitY, view.Motion.Spin);
        attachment.orientationOffset = new() { x = crystal.X, y = crystal.Y, z = crystal.Z, w = crystal.W };
        var delta = Vector3.Transform(Vector3.UnitY * view.Motion.Bob, pose);
        attachment.localOffset.x += delta.X;
        attachment.localOffset.y += delta.Y;
        attachment.localOffset.z += delta.Z;
    }

    // Read, but never modify, the pose handed to the game's model mover.
    private void ObserveModelPose(ref EntityView entity)
    {
        if (!Volatile.Read(ref _groundTargets).TryGetValue(entity.Entity, out var target) ||
            target.View.Ground is not { } ground || !entity.Has(Ecs.RenderTransform.Name))
            return;
        ref readonly var render = ref entity.Read<Ecs.RenderTransform>(Ecs.RenderTransform.Name);
        var height = (float)(render.transform.position.y / RenderUnits - ground.Y - GroundModelHeight);
        if (target.Core) Volatile.Write(ref target.View.ModelCore, height);
        else Volatile.Write(ref target.View.ModelBody, height);
        Interlocked.Increment(ref target.View.ModelSamples);
    }

    // Run inside the client transform producer, after the native update but
    // before dependent programs consume it. Do not replace or skip game work.
    private void ApplyGroundPose(ref EntityView entity)
    {
        if (!Volatile.Read(ref _groundTargets).TryGetValue(entity.Entity, out var target))
            return;
        var view = target.View;
        if (view.Ground is not { } ground || !entity.Has(Ecs.RenderTransform.Name))
        {
            Volatile.Write(ref view.PoseRejected, 1);
            return;
        }
        ref var render = ref entity.WriteUnmarked<Ecs.RenderTransform>(Ecs.RenderTransform.Name);
        lock (view.Motion)
        {
            if (!PoseAtAnchor(ref render, ground, view.Motion, target.Core))
            {
                Volatile.Write(ref view.PoseRejected, 2);
                return;
            }
        }
        if (target.Core) Volatile.Write(ref view.CoreStep, Environment.TickCount64);
        else Volatile.Write(ref view.BodyStep, Environment.TickCount64);
    }

    private static bool PoseAtAnchor(ref Ecs.RenderTransform render, WorldPosition ground,
        ArcaneMotion motion, bool core)
    {
        // Allow for network position rounding, but never redirect a distant
        // entity with a reused id. Write the visual transform in 32.32 metres.
        var p = render.transform.position;
        double hook = ground.Y + GroundModelHeight;
        if (Math.Abs(p.x / RenderUnits - ground.X) > .10 || Math.Abs(p.z / RenderUnits - ground.Z) > .10 ||
            Math.Abs(p.y / RenderUnits - hook) > .35)
            return false;
        float yaw = motion.Yaw + (core ? motion.Spin : 0);
        render.transform.position.y = (long)Math.Round((hook + motion.Height + (core ? motion.Bob : 0)) * RenderUnits);
        render.transform.orientation = new() { y = MathF.Sin(yaw / 2), w = MathF.Cos(yaw / 2) };
        // The source and target belong to the network interpolation timeline.
        // Editing either mixes the last hover height into the next ground update.
        return true;
    }
}
