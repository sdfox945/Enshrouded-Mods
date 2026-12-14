using Kiln;

namespace EmbervaleCultivation;

internal readonly record struct GridSettings(int Rows, int Columns, int PlantSpacing, int RowSpacing, bool AutoSpacing = true)
{
    internal const int MaxSide = 32;
    internal const int MaxCells = 96;
    internal const int MinSpacing = 2;
    internal const int MaxSpacing = 32;
    internal const double SpacingUnit = 0.25;
    internal static readonly GridSettings Default = new(3, 3, 4, 4);

    internal int Count => Rows * Columns;

    internal bool Valid => Rows is >= 1 and <= MaxSide && Columns is >= 1 and <= MaxSide && Count <= MaxCells &&
        PlantSpacing is >= MinSpacing and <= MaxSpacing && RowSpacing is >= MinSpacing and <= MaxSpacing;

    internal GridSettings Resize(bool changeRows, int delta) => changeRows
        ? this with { Rows = Math.Clamp(Rows + delta, 1, Math.Min(MaxSide, MaxCells / Columns)) }
        : this with { Columns = Math.Clamp(Columns + delta, 1, Math.Min(MaxSide, MaxCells / Rows)) };

    internal GridSettings FitPlant(double width, double depth, double offsetX, double offsetZ)
    {
        if (!AutoSpacing || !double.IsFinite(width) || !double.IsFinite(depth) ||
            !double.IsFinite(offsetX) || !double.IsFinite(offsetZ) || width <= 0 || depth <= 0)
            return this;

        // Enclose the footprint about the plant's origin at any yaw. Round up with a small clearance between boxes.
        double x = width + 2 * Math.Abs(offsetX);
        double z = depth + 2 * Math.Abs(offsetZ);
        return WithMinimumClearance(Math.Sqrt(x * x + z * z) + 0.125);
    }

    internal GridSettings WithMinimumClearance(double metres)
    {
        if (!AutoSpacing || !double.IsFinite(metres) || metres <= 0)
            return this;
        int steps = (int)Math.Clamp(Math.Ceiling(metres / SpacingUnit), MinSpacing, MaxSpacing);
        return this with { PlantSpacing = Math.Max(PlantSpacing, steps), RowSpacing = Math.Max(RowSpacing, steps) };
    }
}

internal readonly record struct GridLayout(WorldPosition Anchor, double Heading, GridSettings Settings)
{
    internal static GridLayout At(WorldPosition anchor, GridSettings settings, int quarterTurns) =>
        new(anchor, (quarterTurns & 3) * 90, settings);

    internal WorldPosition[] Positions()
    {
        var positions = new WorldPosition[Settings.Count];
        var angle = Heading * Math.PI / 180;
        var sin = Math.Sin(angle);
        var cos = Math.Cos(angle);

        for (int row = 0; row < Settings.Rows; row++)
        {
            double forward = (row - (Settings.Rows - 1) * 0.5) * Settings.RowSpacing * GridSettings.SpacingUnit;
            for (int column = 0; column < Settings.Columns; column++)
            {
                double across = (column - (Settings.Columns - 1) * 0.5) * Settings.PlantSpacing * GridSettings.SpacingUnit;
                positions[row * Settings.Columns + column] = new(
                    Anchor.X + across * cos + forward * sin,
                    Anchor.Y,
                    Anchor.Z - across * sin + forward * cos);
            }
        }

        return positions;
    }
}

internal readonly record struct PreviewSpacing(ItemId Item, GridSettings Requested, GridSettings Effective)
{
    internal static GridLayout? ForAim(PreviewSpacing? previous, ItemId item, GridLayout target)
    {
        var settings = target.Settings;
        if (!settings.AutoSpacing)
            return target;
        if (previous is not { } spacing || spacing.Item != item ||
            spacing.Requested.PlantSpacing != settings.PlantSpacing || spacing.Requested.RowSpacing != settings.RowSpacing)
            return null;

        var fitted = settings with
        {
            PlantSpacing = spacing.Effective.PlantSpacing,
            RowSpacing = spacing.Effective.RowSpacing
        };
        return target with { Settings = fitted };
    }
}

internal enum CellState : byte
{
    Unavailable,
    MatchingGround,
    DifferentGround,
    SteepSlope,
    OutsideSurvey,
    Occupied,
    NearCrop
}

internal readonly record struct SurveyCell(double Height, CellState State);

internal readonly record struct PlacementTarget(int Index, WorldPosition Position);

internal readonly record struct PlacementOrigin(WorldPosition Position, bool UsesSpark = false)
{
    private const double SparkAllowance = 5;

    internal bool OutsideSurvey(WorldPosition point, double range) => UsesSpark
        ? GridPlacement.OutsideReach(Position, point, range) || Math.Abs(Position.Y - point.Y) > range + SparkAllowance
        : Position.DistanceTo(point) > range;

    internal bool OutsidePlantingReach(WorldPosition point, double range) =>
        GridPlacement.OutsideReach(Position, point, UsesSpark ? range + SparkAllowance : range);
}

internal static class GridPlacement
{
    internal static int RetryInterval(int requestedInterval) => Math.Max(300, requestedInterval);

    internal static bool MatchesPlacement(WorldPosition expected, WorldPosition actual) =>
        Math.Abs(expected.Y - actual.Y) <= 0.75 && !OutsideReach(expected, actual, 0.22);

    internal static PlacementTarget[] Targets(WorldPosition[] positions, SurveyCell[] cells, WorldPosition anchor, int? seedlings) =>
        positions.Select((point, index) => new PlacementTarget(index, point with { Y = cells[index].Height }))
            .Where(target => cells[target.Index].State == CellState.MatchingGround)
            .OrderBy(target => target.Position.DistanceTo(anchor))
            .Take(seedlings ?? positions.Length)
            .ToArray();

    internal static bool OutsideReach(WorldPosition player, WorldPosition spot, double maximum)
    {
        double x = player.X - spot.X, z = player.Z - spot.Z;
        return x * x + z * z > maximum * maximum;
    }

    internal static PlacementTarget[] EmptyTargets(ReadOnlySpan<PlacementTarget> attempted, ReadOnlySpan<SurveyCell> cells)
    {
        var empty = new List<PlacementTarget>();
        foreach (var target in attempted)
        {
            var cell = cells[target.Index];
            if (cell.State == CellState.MatchingGround && double.IsFinite(cell.Height))
                empty.Add(target with { Position = target.Position with { Y = cell.Height } });
        }
        return empty.ToArray();
    }
}
