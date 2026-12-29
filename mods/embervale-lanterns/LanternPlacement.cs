using Kiln;
using System.Numerics;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    private readonly HashSet<EntityRef> _retiring = [];
    // Match the ground-only export in tools/build_model.py.
    private const double GroundModelScale = 1.5;
    private const double GroundModelHeight = 0.185 * GroundModelScale;
    private const double SoleClearance = 0.005;
    private const double MaxGroundVariation = 0.045;
    private const double ProbeStart = 0.35;
    private const double ProbeDepth = 0.95;
    // A grounded actor can be standing on detail above the voxel surface.
    // A larger discrepancy could be another level or an unsupported prop.
    private const double MaxFootingGap = 0.25;
    private static readonly (int X, int Z)[] GroundSamples =
        [(0, 0), (-1, -1), (-1, 1), (1, -1), (1, 1)];
    private static readonly (int X, int Z)[] EdgeSamples = [(-1, 0), (1, 0), (0, -1), (0, 1)];
    private readonly Dictionary<EntityId, PlacedLantern> _placed = [];

    // The original five probes determine pickup. All visible parts share one
    // corrected base, including on relight or when another client joins.
    private readonly record struct PlacementSurface(WorldPosition Anchor, double Lift)
    {
        public WorldPosition Base => Anchor with { Y = Anchor.Y + Lift };
    }
    private sealed record PlacedLantern(PlacementSurface Surface, EntityRef Body, Guid Template, EntityRef Crystal = default, float Yaw = 0, float Reach = 0, BeamProfile Beam = default);

    private string PlaceOrReclaim(EntityId owner, LanternTier tier, bool lit, WorldPosition feet)
    {
        if (_placed.ContainsKey(owner))
            return Recall(owner);

        if (!Capabilities.Is("queries.ground"))
            return "Ground placement is unavailable in this world.";
        bool grounded = PlayerStates.Available && PlayerStates.Read(owner)?.Check(PlayerStateId.Grounded) == true;
        if (SupportedGround(feet, tier, grounded, ProbeGround) is not { } surface ||
            !TryPlace(owner, tier, lit, surface))
            return "Couldn't place the lantern here. Try a level patch of solid ground.";
        if (surface.Lift > .001)
            Log.Info($"{tier.Name} placement raised the base {surface.Lift * 100:F1} cm above the pickup anchor.");
        return "Lantern placed.";
    }

    private static double? ProbeGround(WorldPosition from)
    {
        var ray = Queries.GroundBelow(from, maxDown: ProbeDepth);
        // A zero-distance hit can be the start of the ray inside a solid voxel.
        return ray is { Ok: true, Hit: { Distance: > .001 } hit } ? hit.Position.Y : null;
    }

    private static PlacementSurface? SupportedGround(WorldPosition feet, LanternTier tier, bool grounded,
        Func<WorldPosition, double?> probe)
    {
        if (!double.IsFinite(feet.X) || !double.IsFinite(feet.Y) || !double.IsFinite(feet.Z))
            return null;
        var lowest = double.PositiveInfinity;
        var highest = double.NegativeInfinity;
        bool Sample((int X, int Z)[] points, double reach)
        {
            foreach (var (x, z) in points)
            {
                var from = new WorldPosition(feet.X + x * reach, feet.Y + ProbeStart, feet.Z + z * reach);
                if (probe(from) is not { } y || !double.IsFinite(y) || y >= from.Y || y < from.Y - ProbeDepth)
                    return false;
                lowest = Math.Min(lowest, y);
                highest = Math.Max(highest, y);
                if (highest - lowest > MaxGroundVariation)
                    return false;
            }
            return true;
        }
        if (!Sample(GroundSamples, tier.SupportOffset * GroundModelScale))
            return null;
        var anchor = feet with { Y = highest + SoleClearance };
        // GroundEdgeMm is measured on the already scaled deployed GLB.
        if (!Sample(EdgeSamples, tier.GroundEdgeMm / 1000.0))
            return null;
        if (grounded)
        {
            if (Math.Abs(feet.Y - highest) > MaxFootingGap)
                return null;
            highest = Math.Max(highest, feet.Y);
        }
        return new PlacementSurface(anchor, highest + SoleClearance - anchor.Y);
    }

    private bool TryPlace(EntityId owner, LanternTier tier, bool lit, PlacementSurface surface)
    {
        if (_placed.ContainsKey(owner))
            return false;
        var template = tier.GroundTemplate(lit);
        var aim = tier.GlowName=="wayfarer-glow" ? AimAtPlacement(owner,surface.Base,tier) : default;
        var visual = SpawnPlacedParts(surface, template, aim.Yaw, aim.Reach, aim.Beam);
        if (visual.Body.IsNone && visual.Crystal.IsNone)
            return false;

        // The actual item stays in its existing saved slot. Only its world presentation moves.
        _placed.Add(owner, visual);
        return true;
    }

    private bool ForgetPlacement(EntityId owner, bool distanceRecall = false)
    {
        if (!_placed.Remove(owner, out var placed))
            return true;
        _terrainProfiles.Remove(owner);
        EndDeployment(owner, distanceRecall, Environment.TickCount64);
        Retire(placed.Crystal);
        Retire(placed.Body);
        return true;
    }

    // Transient visual cleanup cannot hold the reserved item hostage. Retain
    // serial-checked refs only in the current world for deferred destruction.
    private void Retire(EntityRef entity)
    {
        if (entity.IsNone) return;
        try { if (RemoveModel(entity)) return; }
        catch (Exception e) when (e is KilnUnavailableException or InvalidOperationException or ArgumentException) { }
        _retiring.Add(entity);
    }

    private string Recall(EntityId owner, bool distanceRecall = false)
    {
        var at = _placed[owner].Surface.Base;
        ForgetPlacement(owner, distanceRecall);
        Pulse(at, FieldCue.Recall, owner);
        return "Lantern recalled to your belt.";
    }

    private void RefreshPlacedModel(EntityId owner, LanternTier tier, bool lit, PlacedLantern placed)
    {
        if (!ModelWorldReady)
            return;
        var template = tier.GroundTemplate(lit);
        if (placed.Template == template && placed.Body.IsAlive && (placed.Crystal.IsNone || placed.Crystal.IsAlive))
            return;
        if (Environment.TickCount64 < _nextModelAttemptAt || !RemovePlacedModels(placed))
            return;
        _placed[owner] = SpawnPlacedParts(placed.Surface, template, placed.Yaw, placed.Reach, placed.Beam);
    }

    private static bool RemovePlacedModels(PlacedLantern placed) =>
        RemoveModel(placed.Crystal) && RemoveModel(placed.Body);

    private PlacedLantern SpawnPlacedParts(PlacementSurface surface, Guid template, float yaw = 0, float reach = 0, BeamProfile beam = default)
    {
        var ground = surface.Base;
        if (template == ArcaneTier.GroundLitTemplate)
        {
            var crystal = SpawnPlacedModel(ground, GroundCore);
            if (!crystal.IsNone)
            {
                var cage = SpawnPlacedModel(ground, GroundCage);
                if (!cage.IsNone)
                    return new PlacedLantern(surface, cage, template, crystal);
                // Keep ownership on a refused removal so reclaim or the next
                // refresh can finish cleanup. Never lose the entity reference.
                if (!RemoveModel(crystal))
                    return new PlacedLantern(surface, EntityRef.None, template, crystal);
            }
        }
        return new PlacedLantern(surface, SpawnPlacedModel(ground, template,
            fallback: template == ArcaneTier.GroundLitTemplate, yaw: yaw), template, Yaw: yaw, Reach: reach, Beam: beam);
    }

    private EntityRef SpawnPlacedModel(WorldPosition ground, Guid template, bool fallback = false, float yaw = 0)
    {
        if (!ModelWorldReady || !Capabilities.Is("spawn.world") || !Capabilities.Is("spawn.destroy") ||
            (!fallback && Environment.TickCount64 < _nextModelAttemptAt))
            return EntityRef.None;
        var at = ground with { Y = ground.Y + GroundModelHeight };
        var spawn = Spawn.TryEntity(template, at, yawDegrees: yaw, options: new SpawnOptions { Tag = ModId, Flags = SpawnFlags.Transient });
        if (!spawn.Ok)
            return ModelRefused(spawn.Reason);
        _modelRefusalLogged = false;
        return spawn.Entity;
    }

    private static double DistanceSquared(WorldPosition feet, WorldPosition ground)
    {
        var x = feet.X - ground.X;
        var y = feet.Y - ground.Y;
        var z = feet.Z - ground.Z;
        return x * x + y * y + z * z;
    }

    // The export's lens looks along local +Z. Capture heading once, before spawning.
    private static Quaternion Heading(float yaw) => Quaternion.CreateFromAxisAngle(Vector3.UnitY,yaw*MathF.PI/180);
    private static WorldPosition GroundGlowPosition(WorldPosition ground, LanternTier tier, float yaw=0, float reach=0)
    {
        var forward=Vector3.Transform(Vector3.UnitZ,Heading(yaw));
        var depth=tier.ChamberForward*GroundModelScale+reach;
        return ground with {
            X=ground.X+forward.X*depth,
            Y=ground.Y+GroundModelHeight-tier.ChamberBelowHook*GroundModelScale,
            Z=ground.Z+forward.Z*depth
        };
    }

}
