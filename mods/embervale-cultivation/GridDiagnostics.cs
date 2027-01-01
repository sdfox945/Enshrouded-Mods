using Kiln;

namespace EmbervaleCultivation;

internal sealed class PlantingDiagnostics(uint batch, int plantsPerRow, long startedAt)
{
    internal const int EntryLimit = GridSettings.MaxCells * 12 + 48;
    private readonly List<string> _entries = [];
    private readonly List<string> _important = [];
    private readonly Dictionary<int, (PlantingAim Aim, bool Retry)> _lastAttempt = [];
    private readonly List<long> _firstPassGaps = [];
    private readonly List<long> _recoveryGaps = [];
    private (bool Retry, long At)? _priorDispatch;
    private int _attempts;
    private int _retries;
    private int _occupiedAttempts;
    private int _omitted;

    internal string Spot(int index) => $"row {index / plantsPerRow + 1}, plant {index % plantsPerRow + 1}";

    internal void Record(string message)
    {
        if (_entries.Count < EntryLimit)
            _entries.Add($"Grid diagnostics [{batch}] +{Environment.TickCount64 - startedAt} ms: {message}");
        else
            _omitted++;
    }

    internal void RecordImportant(string message) =>
        _important.Add($"Grid diagnostics [{batch}] +{Environment.TickCount64 - startedAt} ms: {message}");

    internal void RecordAttempt(int index, PlantingAim aim, bool retry, long now)
    {
        _attempts++;
        if (retry)
            _retries++;
        if (aim == PlantingAim.Occupied)
            _occupiedAttempts++;
        _lastAttempt[index] = (aim, retry);
        if (_priorDispatch is { } prior && prior.Retry == retry)
            (retry ? _recoveryGaps : _firstPassGaps).Add(now - prior.At);
        _priorDispatch = (retry, now);
    }

    internal void SummarizeAttempts(PlantingPace pace)
    {
        int occupiedConfirmed = _lastAttempt.Count(pair => pair.Value.Aim == PlantingAim.Occupied && pace.IsConfirmed(pair.Key));
        int otherConfirmed = _lastAttempt.Count(pair => pair.Value.Aim != PlantingAim.Occupied && pace.IsConfirmed(pair.Key));
        int confirmedOnRetry = _lastAttempt.Count(pair => pair.Value.Retry && pace.IsConfirmed(pair.Key));
        RecordImportant($"Dispatch context: {_occupiedAttempts} Occupied, {_attempts - _occupiedAttempts} other. " +
            $"Unique confirmations grouped by last dispatch: {occupiedConfirmed} Occupied, {otherConfirmed} other.");
        RecordImportant($"First inputs: {_attempts - _retries} sent, {occupiedConfirmed + otherConfirmed - confirmedOnRetry} confirmed. " +
            $"Recovery: {_retries} sent, {confirmedOnRetry} confirmed by spot's last dispatch.");
        DescribeSpacing("First inputs", _firstPassGaps);
        DescribeSpacing("Recovery", _recoveryGaps);
    }

    private void DescribeSpacing(string phase, List<long> gaps)
    {
        if (gaps.Count == 0)
            return;
        gaps.Sort();
        var median = ((double)gaps[(gaps.Count - 1) / 2] + gaps[gaps.Count / 2]) / 2;
        int p95 = (gaps.Count * 95 + 99) / 100 - 1;
        RecordImportant(FormattableString.Invariant(
            $"{phase} observed dispatch gaps (ms), {gaps.Count} samples: min={gaps[0]}, median={median:0.#}, p95={gaps[p95]}, max={gaps[^1]}."));
    }

    internal void Flush(Action<string> write)
    {
        foreach (var entry in _entries)
            write(entry);
        if (_omitted > 0)
            write($"Grid diagnostics [{batch}]: {_omitted} additional entries omitted.");
        foreach (var entry in _important)
            write(entry);
        _entries.Clear();
        _important.Clear();
        _omitted = 0;
    }
}

public sealed partial class EmbervaleCultivationMod
{
    private bool DiagnosticsEnabled => _preferences?.Value.PlantingDiagnostics == true;

    private void TraceGridClick(string reason)
    {
        if (DiagnosticsEnabled)
            Log.Info($"Grid diagnostics [click]: {reason}");
    }

    private void FlushDiagnostics(PlantingDiagnostics? diagnostics, string? reason = null)
    {
        if (diagnostics is null)
            return;
        if (reason is not null)
            diagnostics.RecordImportant(reason);
        diagnostics.Flush(line => Log.Info(line));
    }

    private static void TraceConfirmationChanges(PlantingDiagnostics trace, SurveyCell[] before, SurveyCell[] after)
    {
        for (int index = 0; index < after.Length; index++)
        {
            if (before[index] == after[index])
                continue;
            trace.Record(FormattableString.Invariant(
                $"Confirm {trace.Spot(index)}: {before[index].State} at y={before[index].Height:0.###} -> {after[index].State} at y={after[index].Height:0.###}."));
        }
    }

    private static void TraceVerifiedSpots(PlantingDiagnostics trace, PlacementBatch batch, SurveyReply result)
    {
        foreach (var target in batch.OriginalTargets)
        {
            var cell = result.Cells[target.Index];
            var outcome = batch.Pace.Outcome(target.Index);
            trace.Record(FormattableString.Invariant(
                $"Check {trace.Spot(target.Index)}: {cell.State} at y={cell.Height:0.###}; server feedback={outcome}."));
            if (cell.State != CellState.Occupied && outcome != PlacementOutcome.Placed && result.Reach is { } reach)
                TraceSpotDistance(trace, target.Index, target.Position with { Y = cell.Height }, reach.Origin.Position);
        }
    }

    private static void TraceSurveyReach(PlantingDiagnostics trace, SurveyReach? reading, string label = "Survey completed from")
    {
        if (reading is not { } reach)
        {
            trace.Record("Server reach diagnostics unavailable.");
            return;
        }
        var position = reach.Origin.Position;
        var type = reach.Origin.UsesSpark ? "Spark" : "character";
        var limit = reach.EstimatedReach is double metres ? FormattableString.Invariant($"{metres:0.###} m") : "unknown or waived";
        trace.Record(FormattableString.Invariant(
            $"{label} {type} ({position.X:0.###}, {position.Y:0.###}, {position.Z:0.###}); estimated preview reach={limit}."));
    }

    private static void TraceOutOfReach(PlantingDiagnostics trace, WorldPosition[] positions, SurveyReply reply)
    {
        if (reply.Reach is not { } reach)
            return;
        for (int index = 0; index < reply.Cells.Length; index++)
        {
            var cell = reply.Cells[index];
            if (cell.State == CellState.OutsideSurvey)
            {
                trace.Record($"Outside survey reach at {trace.Spot(index)}.");
                TraceSpotDistance(trace, index, positions[index] with { Y = cell.Height }, reach.Origin.Position);
            }
        }
    }

    private static void TraceSpotDistance(PlantingDiagnostics trace, int index, WorldPosition spot, WorldPosition origin)
    {
        double dx = spot.X - origin.X, dz = spot.Z - origin.Z;
        double horizontal = Math.Sqrt(dx * dx + dz * dz);
        trace.Record(FormattableString.Invariant(
            $"Survey distance to {trace.Spot(index)}: {horizontal:0.###} m horizontal, {Math.Abs(spot.Y - origin.Y):0.###} m vertical, {spot.DistanceTo(origin):0.###} m in 3D."));
    }

    private static void TraceTargetContext(PlantingDiagnostics trace, PlacementBatch batch, PlacementTarget target,
        GamePlantingCursor.Transform? cursor, PlantingAim aim, SurveyReach? reach, long sampledAt)
    {
        if (reach is { } sample)
            TraceSpotDistance(trace, target.Index, target.Position, sample.Origin.Position);
        string native = cursor is { } at
            ? FormattableString.Invariant($"material={at.Material}, cursor delta={at.Position.DistanceTo(target.Position):0.###} m")
            : "cursor material and transform unavailable";
        string hop = batch.LastTarget is { } previous
            ? FormattableString.Invariant($"{previous.DistanceTo(target.Position):0.###} m") : "first";
        var relation = RelateCursor(cursor, target.Position, batch.PreviousCursorTarget);
        string sampleAge = sampledAt == 0 ? "unavailable" : $"{Environment.TickCount64 - sampledAt} ms old";
        trace.Record($"Target context {trace.Spot(target.Index)}: {aim}; {native}; previous-target jump={hop}; " +
            $"cursor relation={relation}; sample={sampleAge}; applied={batch.CursorAppliedAt.HasValue}; " +
            $"slope={target.Slope.HasValue}; refreshed={batch.TargetRefresh.Reapplied}; previous outcome={batch.Pace.Outcome(target.Index)}; " +
            $"cursor mode={(batch.CursorFallback || target.Slope is null ? "live" : "stock target")}; origin={(reach is null ? "unavailable" : "sampled")}.");
    }
}
