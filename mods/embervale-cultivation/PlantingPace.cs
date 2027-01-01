namespace EmbervaleCultivation;

internal enum StockCheck { Unavailable, Reconciled, SlotChanged, CountMismatch, MissingRead }

internal readonly record struct PlantingScope(uint BatchId, uint Session, uint Item)
{
    internal bool IsCurrent(uint session, uint item) => Session == session && Item == item;
    internal bool Accepts(PlacementFeedback feedback, uint session) => Session == session && BatchId == feedback.BatchId;
}

internal readonly record struct SelectedStack(ulong Slot, int Count)
{
    internal static StockCheck Reconcile(SelectedStack? start, SelectedStack? current, int confirmed)
    {
        if (start is not { } before)
            return current.HasValue ? StockCheck.MissingRead : StockCheck.Unavailable;
        if (current is not { } after)
            return StockCheck.MissingRead;
        if (before.Slot != after.Slot)
            return StockCheck.SlotChanged;
        return before.Count - after.Count == confirmed ? StockCheck.Reconciled : StockCheck.CountMismatch;
    }
}

internal sealed class PlantingPace
{
    // Diagnostic threshold. Missing feedback never controls submission of a different location.
    internal const int ReceiptWindowMs = 250;
    internal const int MinimumRetryIntervalMs = 300;
    internal const int UnresolvedSettleMs = 650;

    private struct Spot
    {
        internal int Submissions;
        internal bool Dispatched;
        internal bool ObservedCrop;
        internal bool PreviouslyComplete;
        internal bool OccupiedDuringRetry;
        internal PlacementOutcome Outcome;
        internal long Deadline;
        internal bool WindowExpired;
    }

    private readonly Spot[] _spots = new Spot[GridSettings.MaxCells];
    internal long NextSubmitAt { get; private set; }
    internal int ExpiredReceipts { get; private set; }
    internal int LateReceipts { get; private set; }
    internal int ConfirmedCount { get; private set; }

    internal int Submissions(int index) => _spots[index].Submissions;
    internal bool WasDispatched(int index) => _spots[index].Dispatched;
    internal PlacementOutcome Outcome(int index) => _spots[index].Outcome;
    internal bool IsConfirmed(int index) => _spots[index].ObservedCrop || Outcome(index) == PlacementOutcome.Placed;
    internal bool SkipPlacement(int index) => _spots[index].PreviouslyComplete || IsConfirmed(index) ||
        Outcome(index) is PlacementOutcome.Protected or PlacementOutcome.Refused;

    internal void SuppressPreviouslyPlaced(int index) => _spots[index].PreviouslyComplete = true;

    internal bool CanSubmit(int index, bool retry) => !SkipPlacement(index) && Submissions(index) == (retry ? 1 : 0);

    internal bool CanTryOccupancyRecovery(int index) =>
        !SkipPlacement(index) && Submissions(index) == 2 && _spots[index].OccupiedDuringRetry &&
        Outcome(index) == PlacementOutcome.Unknown;

    internal void RecordRetryOccupancy(int index) => _spots[index].OccupiedDuringRetry = true;

    internal void RecordSubmission(int index)
    {
        ref var spot = ref _spots[index];
        spot.Submissions++;
        spot.Deadline = 0;
        spot.WindowExpired = false;
    }

    internal void RecordDispatch(int index, long now, int interval, bool tracksPlacements)
    {
        ref var spot = ref _spots[index];
        spot.Dispatched = true;
        Defer(now, interval);
        if (tracksPlacements && spot.Outcome == PlacementOutcome.Unknown)
            spot.Deadline = now + ReceiptWindowMs;
    }

    internal void Defer(long now, int interval) => NextSubmitAt = now + interval;

    internal bool Observe(PlacementFeedback feedback, long now)
    {
        ref var spot = ref _spots[feedback.Index];
        if (spot.Submissions == 0 || spot.Outcome == feedback.Outcome || spot.Outcome == PlacementOutcome.Placed ||
            (spot.Outcome == PlacementOutcome.Protected && feedback.Outcome != PlacementOutcome.Placed))
            return false;

        if (spot.Outcome == PlacementOutcome.Unknown && spot.Deadline != 0 && now >= spot.Deadline)
        {
            ExpireWindow(ref spot);
            LateReceipts++;
        }
        if (feedback.Outcome == PlacementOutcome.Placed && !spot.ObservedCrop)
            ConfirmedCount++;
        spot.Outcome = feedback.Outcome;
        return true;
    }

    // Review all unresolved positions at the pass boundary. An event that arrives later still completes its spot.
    internal void CloseReceiptWindows(long now)
    {
        foreach (ref var spot in _spots.AsSpan())
        {
            if (spot.Outcome == PlacementOutcome.Unknown && spot.Deadline != 0 && now >= spot.Deadline)
                ExpireWindow(ref spot);
        }
    }

    private void ExpireWindow(ref Spot spot)
    {
        if (spot.WindowExpired)
            return;
        spot.WindowExpired = true;
        ExpiredReceipts++;
    }

    internal void ObserveCrops(ReadOnlySpan<PlacementTarget> targets, ReadOnlySpan<SurveyCell> cells)
    {
        foreach (var target in targets)
        {
            if (WasDispatched(target.Index) && !IsConfirmed(target.Index) && cells[target.Index].State == CellState.Occupied)
            {
                _spots[target.Index].ObservedCrop = true;
                ConfirmedCount++;
            }
        }
    }

    internal static bool CanRecover(StockCheck stock, bool receivedFeedback) =>
        stock == StockCheck.Reconciled || (stock == StockCheck.Unavailable && receivedFeedback);
}

internal sealed class VerificationRetry
{
    internal const int DelayMs = 250;
    private bool _used;
    internal long NotBefore { get; private set; }

    internal bool TryDefer(SurveyStatus status, long now)
    {
        if (_used || status != SurveyStatus.Busy)
            return false;
        _used = true;
        NotBefore = now + DelayMs;
        return true;
    }

    internal void Reset()
    {
        _used = false;
        NotBefore = 0;
    }
}
