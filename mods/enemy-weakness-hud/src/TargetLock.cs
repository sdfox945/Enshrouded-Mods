using Kiln;

namespace EnemyWeaknessHud;

internal static class TargetLock
{
    internal static EntityId Read(EntityId player)
    {
        if (!PlayerStates.Available || PlayerStates.Check(player, PlayerStateId.InTargetLockCombatMode) != true ||
            !WorldConcurrent.IsAvailable ||
            WorldConcurrent.Open(player, WorldKind.Client) is not { IsOk: true } entity ||
            WorldConcurrent.Read<Ecs.NetworkSelectedTargets>(entity.Value, Ecs.NetworkSelectedTargets.Name) is not { IsOk: true } targets)
            return EntityId.None;

        return CombatTarget(targets.Value);
    }

    internal static EntityId CombatTarget(in Ecs.NetworkSelectedTargets targets)
    {
        var target = targets.targetIds[(int)Ecs.TargetType.Combat];
        return targets.combatTargetSupportsHardLock && target.type == Ecs.GameObjectType.Entity && target.value is > 0 and <= uint.MaxValue
            ? new EntityId((uint)target.value) : EntityId.None;
    }
}
