using Kiln;

namespace VeinMining;

internal readonly record struct ExcavationSlice(CellPos Floor, CellBox Box);

internal static class ExcavationShape
{
    internal static CellPos CardinalDirection(double x, double z) => Math.Abs(x) > Math.Abs(z)
        ? new CellPos(x < 0 ? -1 : 1, 0, 0)
        : new CellPos(0, 0, z < 0 ? -1 : 1);

    internal static IEnumerable<ExcavationSlice> Slices(MiningMode mode, CellPos strike, CellPos direction,
        double cellSize, double tunnelLength, int steps,
        double widthMeters = VeinMiningConfig.DefaultWidthMeters, double headroomMeters = VeinMiningConfig.DefaultHeadroomMeters)
    {
        var side = new CellPos(-direction.Z, 0, direction.X);
        int width = (int)Math.Ceiling(widthMeters / cellSize);
        int leftWidth = (width - 1) / 2;
        int rightWidth = width - 1 - leftWidth;
        int headroom = (int)Math.Ceiling(headroomMeters / cellSize);
        // Use the original floor offset at every height so larger cuts only add clearance above it.
        int floorOffset = Math.Max(1, (int)Math.Ceiling(VeinMiningConfig.DefaultHeadroomMeters / cellSize) / 2);
        int tread = (int)Math.Ceiling(1 / cellSize);
        int rise = Math.Max(1, (int)Math.Round(0.5 / cellSize));
        int length = mode == MiningMode.Tunnel ? (int)Math.Ceiling(tunnelLength / cellSize) : steps * tread;
        int grade = mode == MiningMode.StairUp ? rise : mode == MiningMode.StairDown ? -rise : 0;
        for (int distance = 0; distance < length; distance++)
        {
            var floor = new CellPos(strike.X + direction.X * distance, strike.Y - floorOffset + grade * (distance / tread),
                strike.Z + direction.Z * distance);
            var left = new CellPos(floor.X - side.X * leftWidth, floor.Y, floor.Z - side.Z * leftWidth);
            var right = new CellPos(floor.X + side.X * rightWidth, floor.Y + headroom, floor.Z + side.Z * rightWidth);
            yield return new ExcavationSlice(floor, CellBox.FromCorners(left, right));
        }
    }
}
