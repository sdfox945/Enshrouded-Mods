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
    internal double Width => (Columns - 1) * PlantSpacing * SpacingUnit;
    internal double Depth => (Rows - 1) * RowSpacing * SpacingUnit;
    internal string FootprintText()
    {
        string spacing = PlantSpacing == RowSpacing ? $"{PlantSpacing * SpacingUnit:0.00}" :
            $"{PlantSpacing * SpacingUnit:0.00} × {RowSpacing * SpacingUnit:0.00}";
        return $"{Width:0.00} m × {Depth:0.00} m  ·  {spacing} m spacing";
    }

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
    NearCrop,
    Unverified
}

internal readonly record struct SurfaceSlope(sbyte East, sbyte North)
{
    internal const double SampleDistance = 0.22;
    private const double RiseUnit = 0.002;

    internal static SurfaceSlope FromRise(double east, double north) =>
        new((sbyte)Math.Clamp(Math.Round(east / RiseUnit), -80, 80),
            (sbyte)Math.Clamp(Math.Round(north / RiseUnit), -80, 80));

    internal System.Numerics.Vector3 Normal => System.Numerics.Vector3.Normalize(new(
        (float)(-East * RiseUnit), (float)SampleDistance, (float)(-North * RiseUnit)));
}

internal readonly record struct SurveyCell(double Height, CellState State, SurfaceSlope? Slope = null);

internal readonly record struct PlacementTarget(int Index, WorldPosition Position, SurfaceSlope? Slope = null);

internal sealed class GridContinuation(GridLayout layout)
{
    private readonly SurveyCell?[] _confirmed = new SurveyCell?[layout.Settings.Count];
    internal GridLayout Layout { get; } = layout;

    internal void Remember(ReadOnlySpan<SurveyCell> cells, ReadOnlySpan<PlacementTarget> targets)
    {
        foreach (var target in targets)
        {
            if (cells[target.Index].State == CellState.Occupied)
                _confirmed[target.Index] = cells[target.Index];
        }
    }

    internal void Hold(PlacementTarget target)
    {
        _confirmed[target.Index] ??= new SurveyCell(target.Position.Y, CellState.Unverified);
    }

    internal void Confirm(PlacementTarget target) =>
        _confirmed[target.Index] = new SurveyCell(target.Position.Y, CellState.Occupied);

    internal void ReleaseVerifiedHold(PlacementTarget target, SurveyCell fresh)
    {
        if (_confirmed[target.Index] is { State: CellState.Unverified } && GridPlacement.FreshOpenSurface(target, fresh))
            _confirmed[target.Index] = null;
    }

    internal bool HasUnverified => Array.Exists(_confirmed, cell => cell is { State: CellState.Unverified });

    internal SurveyCell[] KeepConfirmed(SurveyCell[] cells)
    {
        SurveyCell[]? updated = null;
        for (int index = 0; index < cells.Length; index++)
        {
            if (_confirmed[index] is not { } confirmed || cells[index].State == CellState.Occupied)
                continue;
            updated ??= (SurveyCell[])cells.Clone();
            updated[index] = confirmed;
        }
        return updated ?? cells;
    }

    internal static bool HasOpenSpots(SurveyCell[] cells) =>
        cells.Any(cell => cell.State is CellState.MatchingGround or CellState.OutsideSurvey or CellState.Unverified);
}

internal readonly record struct PlacementOrigin(WorldPosition Position, bool UsesSpark = false)
{
    internal const double GridSurveyRadius = 32;
    private const double SparkAllowance = 5;
    // Measured only for the stock saffron placement profile in the elevated Spark trace.
    private const uint SaffronSeedling = 0x549801d8;
    internal const double MeasuredSaffronSparkRadius = 18.5;

    internal bool OutsideSurvey(WorldPosition point, double range) => UsesSpark
        ? GridPlacement.OutsideReach(Position, point, range) || Math.Abs(Position.Y - point.Y) > range + SparkAllowance
        : Position.DistanceTo(point) > range;

    internal bool WithinGridSurvey(WorldPosition anchor) => !OutsideSurvey(anchor, GridSurveyRadius);

    internal bool OutsidePlantingReach(WorldPosition point, double range) =>
        UsesSpark ? Position.DistanceTo(point) > range : GridPlacement.OutsideReach(Position, point, range);

    internal double PreviewReach(double range, uint item = 0) => !UsesSpark ? range :
        item == SaffronSeedling && Math.Abs(range - 15.8125) < 0.025 ? MeasuredSaffronSparkRadius : range + SparkAllowance;

    // Give a caution near the seedling's ordinary limit, including the Spark's extra preview area.
    // This changes only the hint. Kiln does not expose the game's full per-placement reach verdict here.
    internal bool NearEstimatedReach(WorldPosition point, double previewReach)
    {
        double warning = Math.Max(0, previewReach - 2 * GridSettings.SpacingUnit);
        return OutsidePlantingReach(point, warning);
    }
}

internal static class GridPlacement
{
    internal static int RetryInterval(int requestedInterval) => Math.Max(PlantingPace.MinimumRetryIntervalMs, requestedInterval);

    internal static bool MatchesPlacement(WorldPosition expected, WorldPosition actual) =>
        Math.Abs(expected.Y - actual.Y) <= 0.75 && !OutsideReach(expected, actual, 0.22);

    internal static PlacementTarget[] Targets(WorldPosition[] positions, SurveyCell[] cells, WorldPosition anchor, int? seedlings) =>
        positions.Select((point, index) => new PlacementTarget(index, point with { Y = cells[index].Height }, cells[index].Slope))
            .Where(target => cells[target.Index].State == CellState.MatchingGround)
            .OrderBy(target => target.Position.DistanceTo(anchor))
            .Take(seedlings ?? positions.Length)
            .ToArray();

    internal static PlacementTarget[] ConfirmedTargets(WorldPosition[] positions, SurveyCell[] shown, SurveyCell[] confirmed,
        WorldPosition anchor) =>
        Targets(positions, confirmed, anchor, seedlings: null)
            .Where(target => shown[target.Index].State == CellState.MatchingGround &&
                Math.Abs(shown[target.Index].Height - target.Position.Y) <= 0.125)
            .ToArray();

    internal static IEnumerable<PlacementTarget> SurveyedBeyondReach(WorldPosition[] positions, SurveyCell[] cells)
    {
        for (int index = 0; index < cells.Length; index++)
        {
            // A slope is present only when the server could check ground beyond the item reach
            // within the world survey. A broad survey limit has no such ground evidence.
            if (cells[index] is { State: CellState.OutsideSurvey, Slope: { } slope } cell)
                yield return new PlacementTarget(index, positions[index] with { Y = cell.Height }, slope);
        }
    }

    internal static bool FreshOpenSurface(PlacementTarget target, SurveyCell cell) =>
        cell is { State: CellState.MatchingGround, Slope: not null } &&
        Math.Abs(cell.Height - target.Position.Y) <= 0.125;

    internal static PlacementTarget[] AdmitReachTargets(IEnumerable<PlacementTarget> deferred, SurveyCell[] cells,
        PlantingPace pace, bool cropsChecked, StockCheck stock, int? count)
    {
        if (!cropsChecked || stock != StockCheck.Reconciled || count is not > 0)
            return [];
        return deferred.Where(target => pace.CanSubmit(target.Index, retry: false) &&
                FreshOpenSurface(target, cells[target.Index]))
            .Take(count.Value)
            .Select(target => OnSurveyedSurface(target, cells[target.Index]))
            .ToArray();
    }

    internal static PlacementTarget[] OccupancyRecoveryTargets(PlacementTarget[] original, SurveyCell[] cells,
        PlantingPace pace, bool cropsChecked, StockCheck stock, int? count)
    {
        if (!cropsChecked || stock != StockCheck.Reconciled || count is not > 0)
            return [];
        var empty = original.Where(target => pace.WasDispatched(target.Index) && !pace.SkipPlacement(target.Index) &&
            FreshOpenSurface(target, cells[target.Index])).ToArray();
        if (empty.Length > 4)
            return [];
        return empty.Where(target => pace.CanTryOccupancyRecovery(target.Index)).Take(count.Value)
            .Select(target => OnSurveyedSurface(target, cells[target.Index])).ToArray();
    }

    private static PlacementTarget OnSurveyedSurface(PlacementTarget target, SurveyCell cell) =>
        target with { Position = target.Position with { Y = cell.Height }, Slope = cell.Slope };

    internal static PlacementTarget[] Serpentine(IEnumerable<PlacementTarget> targets, int columns) =>
        targets.OrderBy(target => target.Index / columns)
            .ThenBy(target => (target.Index / columns & 1) == 0 ? target.Index % columns : -(target.Index % columns))
            .ToArray();

    internal static bool OutsideReach(WorldPosition player, WorldPosition spot, double maximum)
    {
        double x = player.X - spot.X, z = player.Z - spot.Z;
        return x * x + z * z > maximum * maximum;
    }

    internal static SurveyCell[] MarkConfirmed(ReadOnlySpan<SurveyCell> cells, ReadOnlySpan<PlacementTarget> targets,
        PlantingPace feedback)
    {
        var marked = cells.ToArray();
        foreach (var target in targets)
        {
            if (feedback.IsConfirmed(target.Index) && marked[target.Index].State != CellState.Occupied)
                marked[target.Index] = new SurveyCell(target.Position.Y, CellState.Occupied);
        }
        return marked;
    }

    internal static PlacementTarget[] EmptyTargets(ReadOnlySpan<PlacementTarget> attempted, ReadOnlySpan<SurveyCell> cells,
        PlantingPace? pace = null)
    {
        var empty = new List<PlacementTarget>();
        foreach (var target in attempted)
        {
            var cell = cells[target.Index];
            if (cell.State == CellState.MatchingGround && double.IsFinite(cell.Height) &&
                Math.Abs(cell.Height - target.Position.Y) <= 0.125 &&
                (pace is null || (pace.WasDispatched(target.Index) && pace.CanSubmit(target.Index, retry: true))))
                empty.Add(target with { Position = target.Position with { Y = cell.Height }, Slope = cell.Slope });
        }
        return empty.ToArray();
    }
}
