using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using Kiln;
using Ecs = Kiln.Ecs;

namespace BeltLantern;

public sealed partial class BeltLanternMod
{
    internal const string ModelName = "BeltLantern_HipModel";
    internal const string ClipName = "BeltLantern_BeltClip";
    internal static readonly Guid LanternMesh = Guid.Parse("561e2954-c558-49c7-8be6-af61f2d26000");
    internal static readonly Guid ClipMesh = Guid.Parse("637fad5e-f2bb-456e-a6ca-b39b7d2f1521");
    private static readonly Guid ClipTemplate = Guid.Parse("e9e6d6a5-aa83-4d3a-8151-654d71efd823");

    // The exported player's pelvis joint is rolled +90° about Z in game space at rest.
    // Invert that basis to keep the clip upright on the right side of the belt.
    private static readonly Quaternion PelvisCorrection = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2);
    private static readonly Vector3 BeltAnchor = new(0.237f, 0.09f, -0.05f);
    private static readonly Vector3 HipOffset = Vector3.Transform(BeltAnchor, PelvisCorrection);
    // Amber chamber center after the mesh is tilted 20° outward around the bail.
    private static readonly Vector3 GlobeCenter = new(0.0356f, -0.0977f, 0);
    private static readonly Vector3 GlowOffset = Vector3.Transform(BeltAnchor + GlobeCenter, PelvisCorrection);
    private static readonly Ecs.Offset ModelOffset = new()
    {
        localOffset = new() { x = HipOffset.X, y = HipOffset.Y, z = HipOffset.Z },
        orientationOffset = new() { z = PelvisCorrection.Z, w = PelvisCorrection.W },
    };

    private readonly record struct LanternParts(EntityRef Body, EntityRef Clip, Guid BodyTemplate = default);
    private readonly ConcurrentDictionary<EntityId, LanternSway> _swings = new();

    private LanternParts EnsureModels(EntityId player, Guid template)
    {
        var current = _models.GetValueOrDefault(player);
        var body = current.Body.IsAlive ? current.Body : EntityRef.None;
        var clip = current.Clip.IsAlive ? current.Clip : EntityRef.None;
        if (!body.IsNone && !clip.IsNone && current.BodyTemplate == template)
            return current;

        if (!Spawn.Available || !Spawn.SupportsComponents ||
            !Capabilities.Is("kiln.world") ||
            Environment.TickCount64 < _nextModelAttemptAt || World.Position(player) is not { } position)
            return new LanternParts(body, clip, current.BodyTemplate);

        // A lit chamber is a different model. Keep the clip and replace only the body.
        if (!body.IsNone && current.BodyTemplate != template)
        {
            if (!RemoveModel(body))
                return new LanternParts(body, clip, current.BodyTemplate);
            body = EntityRef.None;
        }

        if (body.IsNone)
            body = EnsurePart(player, position, template);
        if (clip.IsNone && !body.IsNone)
            clip = EnsurePart(player, position, ClipTemplate);
        var parts = new LanternParts(body, clip, template);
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
            offset = ModelOffset,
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
            Log.Warn($"Belt lantern model unavailable in this world: {reason}");
        }
        return EntityRef.None;
    }

    private static bool RemoveModel(EntityRef model) => !model.IsAlive ||
        (Capabilities.Is("spawn.destroy") && Spawn.DestroyIfAlive(model));

    private static bool RemoveModels(LanternParts parts)
    {
        var bodyRemoved = RemoveModel(parts.Body);
        var clipRemoved = RemoveModel(parts.Clip);
        return bodyRemoved && clipRemoved;
    }

    private Ecs.Offset BodyOffset(EcsProgramContext context, EntityId wearer)
    {
        var swing = _swings.GetOrAdd(wearer, static _ => new LanternSway());
        WorldPosition? position = null;
        if (context.TryReadOther(wearer, Ecs.RenderTransform.Name, out Ecs.RenderTransform parent))
        {
            const double unitsPerMetre = 4294967296.0; // Enshrouded's 32.32 fixed-point positions.
            var at = parent.transform.position;
            position = new WorldPosition(at.x / unitsPerMetre, at.y / unitsPerMetre, at.z / unitsPerMetre);
        }

        var motion = swing.Advance(position, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
        var rotation = PelvisCorrection * motion.Rotation;
        var offset = ModelOffset;
        offset.orientationOffset = new() { x = rotation.X, y = rotation.Y, z = rotation.Z, w = rotation.W };
        return offset;
    }

    private void ApplyClientPose(EcsProgramContext context)
    {
        var entries = Volatile.Read(ref _clientEntries);
        foreach (var entry in entries)
        {
            var body = entry.Model == context.Entity;
            if (!body && entry.Clip != context.Entity)
                continue;
            if (!context.TryGetWritable(out Ecs.SlotAttachment attachment))
                return;

            attachment.attachmentSlot = Ecs.AttachmentSlot.Pelvis;
            attachment.attachmentTarget = Ecs.AttachmentTarget.Parent;
            attachment.attachedToEntityId = (Ecs.EntityId)entry.Player.Value;
            attachment.offset = body ? BodyOffset(context, entry.Player) : ModelOffset;
            context.TrySet(attachment);
            return;
        }
    }
}
