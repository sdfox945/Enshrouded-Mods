using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using Kiln;
using Ecs = Kiln.Ecs;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    internal const string ModelName = "EmbervaleLanterns_HipModel";
    internal const string ClipName = "EmbervaleLanterns_BeltClip";
    internal static readonly Guid LanternMesh = Guid.Parse("185b31b0-33c0-5c50-9991-2a06e4ef39b6");
    internal static readonly Guid ClipMesh = Guid.Parse("ff620188-7f37-5dab-92fd-93215cd6fda4");
    private static readonly Guid ClipTemplate = Guid.Parse("78b3a5d7-c172-5431-a8b9-260a28c5a15c");

    // The exported player's pelvis joint is rolled +90° about Z in game space at rest.
    // Invert that basis to keep the clip upright on the right side of the belt.
    private static readonly Quaternion PelvisCorrection = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2);
    private static readonly Quaternion WornTilt = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 20 * MathF.PI / 180);
    private static readonly Vector3 BeltAnchor = new(0.237f, 0.09f, -0.05f);
    private static Vector3 Anchor(short offsetCm, short heightCm) =>
        BeltAnchor + new Vector3(offsetCm * 0.01f, heightCm * 0.01f, 0);

    private static Vector3 GlowOffset(LanternTier tier, short offsetCm, short heightCm = 0)
    {
        var center = Vector3.Transform(new Vector3(0, -tier.ChamberBelowHook, tier.ChamberForward), WornTilt);
        return Vector3.Transform(Anchor(offsetCm, heightCm) + center, PelvisCorrection);
    }

    private static Ecs.Offset ModelOffset(short offsetCm, short heightCm = 0, Quaternion? rotation = null)
    {
        var hip = Vector3.Transform(Anchor(offsetCm, heightCm), PelvisCorrection);
        var orientation = rotation ?? PelvisCorrection;
        return new Ecs.Offset
        {
            localOffset = new() { x = hip.X, y = hip.Y, z = hip.Z },
            orientationOffset = new() { x = orientation.X, y = orientation.Y, z = orientation.Z, w = orientation.W },
        };
    }

    private static Vector3 GlowOffset(LanternTier tier,HipPose pose)
    {
        var center=Vector3.Transform(new Vector3(0,-tier.ChamberBelowHook,tier.ChamberForward),pose.Tilt*WornTilt);
        return Vector3.Transform(BeltAnchor+pose.Translation+center,PelvisCorrection);
    }

    private static Ecs.Offset FitOffset(HipPose pose,Quaternion rotation,bool elbow=false)
    {
        var offset=ModelOffset(0,rotation:rotation);
        var hip=Vector3.Transform(BeltAnchor+(elbow?pose.Elbow:pose.Translation),PelvisCorrection);
        offset.localOffset=new(){x=hip.X,y=hip.Y,z=hip.Z};
        return offset;
    }

    private readonly record struct LanternParts(EntityRef Body, EntityRef Clip, Guid BodyTemplate = default,
        EntityRef Crystal = default, EntityRef Hanger = default);
    private readonly ConcurrentDictionary<EntityId, LanternSway> _swings = new();

    private static bool ModelWorldReady => Spawn.Available && Spawn.WorldRunning;

    private LanternParts EnsureModels(EntityId player, Guid template)
    {
        if (!ModelWorldReady)
            return default;

        var current = _models.GetValueOrDefault(player);
        var body = current.Body.IsAlive ? current.Body : EntityRef.None;
        var crystal = current.Crystal.IsAlive ? current.Crystal : EntityRef.None;
        var clip = current.Clip.IsAlive ? current.Clip : EntityRef.None;
        var hanger = current.Hanger.IsAlive ? current.Hanger : EntityRef.None;
        var brokenPair = !current.Crystal.IsNone && (crystal.IsNone || body.IsNone);
        if (!brokenPair && !body.IsNone && !clip.IsNone && !hanger.IsNone && current.BodyTemplate == template)
            return current;

        if (!Spawn.Available || !Spawn.SupportsComponents ||
            !Capabilities.Is("kiln.world") ||
            Environment.TickCount64 < _nextModelAttemptAt || World.Position(player) is not { } position)
            return new LanternParts(body, clip, current.BodyTemplate, crystal, hanger);

        // A lit chamber is a different model. Keep the clip and replace only the body.
        if (brokenPair || current.BodyTemplate != template)
        {
            if (!RemoveModel(crystal) || !RemoveModel(body))
                return current;
            body = crystal = EntityRef.None;
        }

        if (body.IsNone && template == ArcaneTier.LitTemplate)
        {
            crystal = EnsurePart(player, position, BeltCore);
            if (!crystal.IsNone)
                body = EnsurePart(player, position, BeltCage);
            if (body.IsNone && !crystal.IsNone)
            {
                if (!RemoveModel(crystal))
                    return _models[player] = new LanternParts(body, clip, template, crystal, hanger);
                crystal = EntityRef.None;
            }
        }
        if (body.IsNone)
            body = EnsurePart(player, position, template);
        if (clip.IsNone && !body.IsNone)
            clip = EnsurePart(player, position, ClipTemplate);
        if (hanger.IsNone && !body.IsNone && !clip.IsNone)
            hanger=EnsurePart(player,position,ClipTemplate);
        var parts = new LanternParts(body, clip, template, crystal, hanger);
        _models[player] = parts;
        return parts;
    }

    private EntityRef EnsurePart(EntityId player, WorldPosition position, Guid template)
    {
        try
        {
            var spawn = SpawnLanternPart(player, position, template);
            if (!spawn.Ok)
                return ModelRefused(spawn.Reason);
            _modelRefusalLogged = false;
            return spawn.Entity;
        }
        catch (Exception error) when (error is ArgumentException or KilnUnavailableException)
        {
            return ModelRefused(error.Message);
        }
    }

    private static SpawnResult SpawnLanternPart(EntityId player, WorldPosition position, Guid template)
    {
        if (!Capabilities.Is("spawn.world"))
            return new SpawnResult(false, EntityRef.None, "The server spawn world is unavailable.", 0);
        var owner = (Ecs.EntityId)player.Value;
        var link = new Ecs.DespawnLink { parentEntityId = owner, despawnOnDeath = true };
        var attachment = new Ecs.ServerSlotAttachment
        {
            attachmentSlot = Ecs.AttachmentSlot.Pelvis,
            attachmentTarget = Ecs.AttachmentTarget.Parent,
            attachedToEntityId = owner,
            offset = template == ClipTemplate ? ModelOffset(0) : ModelOffset(0, rotation: PelvisCorrection * WornTilt),
        };
        return Spawn.TryEntity(template, position, options: new SpawnOptions
        {
            Tag = ModId,
            Flags = SpawnFlags.Transient,
            Components = [
                SpawnComponent.Of(Ecs.DespawnLink.Name, link),
                SpawnComponent.Of(Ecs.ServerSlotAttachment.Name, attachment),
            ],
        });
    }

    private EntityRef ModelRefused(string? reason)
    {
        _nextModelAttemptAt = Environment.TickCount64 + 10_000;
        if (!_modelRefusalLogged)
        {
            _modelRefusalLogged = true;
            Log.Warn($"Embervale Lanterns model unavailable in this world: {reason}");
        }
        return EntityRef.None;
    }

    private static bool RemoveModel(EntityRef model) => model.IsNone ||
        (ModelWorldReady && (!model.IsAlive ||
            (Capabilities.Is("spawn.destroy") && Spawn.DestroyIfAlive(model))));

    private static bool RemoveModels(LanternParts parts)
    {
        var bodyRemoved = RemoveModel(parts.Body);
        var crystalRemoved = RemoveModel(parts.Crystal);
        var clipRemoved = RemoveModel(parts.Clip);
        var hangerRemoved=RemoveModel(parts.Hanger);
        return bodyRemoved && clipRemoved && crystalRemoved && hangerRemoved;
    }

    private Ecs.Offset BodyOffset(EcsProgramContext context, DisplayEntry entry)
    {
        var wearer = entry.Player;
        var swing = _swings.GetOrAdd(wearer, static _ => new LanternSway());
        WorldPosition? position = null;
        if (context.TryReadOther(wearer, Ecs.RenderTransform.Name, out Ecs.RenderTransform parent))
        {
            const double unitsPerMetre = 4294967296.0; // Enshrouded's 32.32 fixed-point positions.
            var at = parent.transform.position;
            position = new WorldPosition(at.x / unitsPerMetre, at.y / unitsPerMetre, at.z / unitsPerMetre);
            if (_arcane.TryGetValue(wearer, out var view))
            {
                long now = Environment.TickCount64;
                if (Volatile.Read(ref view.Wearer) is not { } old || now - old.Time >= 80)
                    Volatile.Write(ref view.Wearer, new Eye(position.Value, now));
            }
        }

        // The cage and crystal can be evaluated on separate ECS workers.
        lock (swing)
        {
            var motion = swing.Advance(position, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
            var damped=motion.Constrain(entry.Fit.Swing);
            return FitOffset(entry.Fit, PelvisCorrection * damped.Rotation * entry.Fit.Tilt * WornTilt);
        }
    }

    private void ApplyClientPose(EcsProgramContext context)
    {
        var entries = Volatile.Read(ref _clientEntries);
        foreach (var entry in entries)
        {
            if (entry.Ground.HasValue)
                continue;
            var body = entry.Model == context.Entity;
            var crystal = !entry.Crystal.IsNone && entry.Crystal == context.Entity;
            bool hanger=entry.Hanger==context.Entity;
            if (!body && !crystal && !hanger && entry.Clip != context.Entity)
                continue;
            if (!context.TryGetWritable(out Ecs.SlotAttachment attachment))
                return;

            attachment.attachmentSlot = Ecs.AttachmentSlot.Pelvis;
            attachment.attachmentTarget = Ecs.AttachmentTarget.Parent;
            attachment.attachedToEntityId = (Ecs.EntityId)entry.Player.Value;
            var shown=entry;
            if(Volatile.Read(ref _preview) is { } preview && preview.Player==entry.Player && preview.Lamp==entry.Item)
                shown=entry with {Fit=preview.Pose};
            // The eye of the lower link stays at the bail. Its pin is exactly
            // the upper link's eye. Neither participates in the body's sway.
            attachment.offset = body || crystal ? BodyOffset(context, shown)
                : hanger || entry.Hanger.IsNone ? FitOffset(shown.Fit,PelvisCorrection*shown.Fit.LinkRotation)
                : FitOffset(shown.Fit,PelvisCorrection*shown.Fit.UpperRotation,elbow:true);
            if (crystal)
                RotateWornCrystal(entry, ref attachment.offset);
            context.TrySet(attachment);
            return;
        }
    }
}
