using Kiln;

namespace EnemyWeaknessHud;

internal static class RangedAim
{
    internal static bool IsActive(EntityId player) => PlayerStates.Available &&
        (PlayerStates.Check(player, PlayerStateId.InRangeCombatPreparing) == true ||
         PlayerStates.Check(player, PlayerStateId.InRangeCombatShooting) == true ||
         PlayerStates.Check(player, PlayerStateId.InRangeCombatKeepTarget) == true);

    // An approximate body-sized aim cone when the stock trace has no enemy.
    internal static double Score(PlayerAim aim, WorldPosition feet)
    {
        double x = feet.X - aim.Origin.X;
        double y = feet.Y + 1.0 - aim.Origin.Y;
        double z = feet.Z - aim.Origin.Z;
        double depth = x * aim.Direction.X + y * aim.Direction.Y + z * aim.Direction.Z;
        if (depth <= 0)
            return double.PositiveInfinity;

        double sideX = x - depth * aim.Direction.X;
        double sideY = Math.Max(0, Math.Abs(y - depth * aim.Direction.Y) - 0.8);
        double sideZ = z - depth * aim.Direction.Z;
        double miss = sideX * sideX + sideY * sideY + sideZ * sideZ;
        double tolerance = Math.Min(2.4, 0.55 + depth * 0.015);
        return miss <= tolerance * tolerance ? miss / (depth * depth) : double.PositiveInfinity;
    }
}
