using System.Numerics;
using Kiln;

namespace EnemyWeaknessHud;

internal static class RangedAim
{
    internal static bool IsActive(EntityId player) => PlayerStates.Available &&
        (PlayerStates.Check(player, PlayerStateId.InRangeCombatPreparing) == true ||
         PlayerStates.Check(player, PlayerStateId.InRangeCombatShooting) == true ||
         PlayerStates.Check(player, PlayerStateId.InRangeCombatKeepTarget) == true);

    internal static bool WithinView(PlayerAim aim, WorldPosition feet, double aspect)
    {
        if (!(aim.FieldOfView is > 0 and < MathF.PI && aspect is >= 0.5 and <= 8))
            return false;

        var offset = new Vector3((float)(feet.X - aim.Origin.X), (float)(feet.Y + 1 - aim.Origin.Y),
            (float)(feet.Z - aim.Origin.Z));
        var camera = Vector3.Transform(offset, Quaternion.Conjugate(aim.Rotation));
        if (!(camera.Z > 0))
            return false;

        double vertical = camera.Z * Math.Tan(aim.FieldOfView / 2);
        // Creature anchors vary in height. The client's projection does the final clipping.
        return Math.Abs(camera.X) <= vertical * aspect && Math.Abs(camera.Y) <= vertical + 1;
    }

    // An approximate body-sized aim cone when the stock trace has no enemy.
    internal static double Score(PlayerAim aim, WorldPosition feet) =>
        ScorePoint(aim, feet with { Y = feet.Y + 1.0 }, verticalSlack: 0.8);

    internal static double ScoreTameableBody(PlayerAim aim, WorldPosition feet, out double height)
    {
        const double minHeight = 0.15, maxHeight = 0.7;
        double dx = aim.Direction.X, dy = aim.Direction.Y, dz = aim.Direction.Z;
        double horizontal = dx * dx + dz * dz;
        double alongGround = (feet.X - aim.Origin.X) * dx + (feet.Z - aim.Origin.Z) * dz;

        // Closest point on the lower body to the view ray. The horizontal case also
        // works for animals on a different elevation from the player.
        height = horizontal > 1e-8
            ? Math.Clamp(aim.Origin.Y - feet.Y + dy * alongGround / horizontal, minHeight, maxHeight)
            : dy < 0 ? maxHeight : minHeight;
        return ScorePoint(aim, feet with { Y = feet.Y + height }, verticalSlack: 0);
    }

    private static double ScorePoint(PlayerAim aim, WorldPosition point, double verticalSlack)
    {
        double x = point.X - aim.Origin.X;
        double y = point.Y - aim.Origin.Y;
        double z = point.Z - aim.Origin.Z;
        double depth = x * aim.Direction.X + y * aim.Direction.Y + z * aim.Direction.Z;
        if (depth <= 0)
            return double.PositiveInfinity;

        double sideX = x - depth * aim.Direction.X;
        double sideY = Math.Max(0, Math.Abs(y - depth * aim.Direction.Y) - verticalSlack);
        double sideZ = z - depth * aim.Direction.Z;
        double miss = sideX * sideX + sideY * sideY + sideZ * sideZ;
        double tolerance = Math.Min(2.4, 0.55 + depth * 0.015);
        return miss <= tolerance * tolerance ? miss / (depth * depth) : double.PositiveInfinity;
    }
}
