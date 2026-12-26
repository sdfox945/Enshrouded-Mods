using Kiln;

namespace EmbervaleHud;

internal sealed class TargetLock(KilnTasks tasks)
{
    private const int SampleInterval = 75;
    private const int SampleLifetime = 250;
    private KilnTask? _read;
    private LockSample? _sample;
    private EntityId _player;
    private uint _generation;
    private long _nextSample;

    internal EntityId Read(EntityId player, long now)
    {
        if (!PlayerStates.Available || PlayerStates.Check(player, PlayerStateId.InTargetLockCombatMode) != true)
        {
            Reset();
            return EntityId.None;
        }

        if (_player != player)
        {
            Reset();
            _player = player;
        }

        if (now >= _nextSample && _read?.State is not (KilnTaskState.Queued or KilnTaskState.Running) &&
            Capabilities.Is("tasks.pool"))
        {
            _nextSample = now + SampleInterval;
            uint generation = _generation;
            // Hosted Client.Tick can run outside the tick scope required by WorldConcurrent.
            _read = tasks.Run("Read HUD lock target", context =>
            {
                if (!context.Cancellation.IsCancellationRequested && ReadTarget(player) is { } target &&
                    !context.Cancellation.IsCancellationRequested && generation == Volatile.Read(ref _generation))
                    Volatile.Write(ref _sample, new LockSample(generation, target, Environment.TickCount64));
            });
        }

        return Volatile.Read(ref _sample) is { } sample && sample.Generation == _generation &&
            now - sample.Timestamp <= SampleLifetime ? sample.Target : EntityId.None;
    }

    internal void Reset()
    {
        if (_player.IsNone)
            return;

        _player = EntityId.None;
        _generation++;
        _nextSample = 0;
        _read?.Cancel();
        Volatile.Write(ref _sample, null);
    }

    private static EntityId? ReadTarget(EntityId player)
    {
        if (!WorldConcurrent.IsAvailable ||
            WorldConcurrent.Open(player, WorldKind.Client) is not { IsOk: true } entity ||
            WorldConcurrent.Read<Ecs.NetworkSelectedTargets>(entity.Value, Ecs.NetworkSelectedTargets.Name) is not { IsOk: true } targets)
            return null;

        return CombatTarget(targets.Value);
    }

    internal static EntityId CombatTarget(in Ecs.NetworkSelectedTargets targets)
    {
        var target = targets.targetIds[(int)Ecs.TargetType.Combat];
        return targets.combatTargetSupportsHardLock && target.type == Ecs.GameObjectType.Entity && target.value is > 0 and <= uint.MaxValue
            ? new EntityId((uint)target.value) : EntityId.None;
    }

    private sealed record LockSample(uint Generation, EntityId Target, long Timestamp);
}
