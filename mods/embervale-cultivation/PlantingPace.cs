namespace EmbervaleCultivation;

internal sealed class PlantingPace(int startingInterval)
{
    internal const int WindowSize = 8;
    internal const int FeedbackGraceMs = 750;
    private const int IntervalIncreaseMs = 40;
    private const int MaximumAdaptiveIntervalMs = 300;

    private readonly (int Index, long SentAt)[] _window = new (int, long)[WindowSize];
    private readonly PlacementOutcome[] _outcomes = new PlacementOutcome[GridSettings.MaxCells];
    private int _count;
    internal int Interval { get; private set; } = startingInterval;

    internal void Observe(PlacementFeedback feedback)
    {
        ref var outcome = ref _outcomes[feedback.Index];
        if (feedback.Outcome == PlacementOutcome.Placed || outcome is PlacementOutcome.Unknown or PlacementOutcome.Refused)
            outcome = feedback.Outcome;
    }

    internal bool IsProtected(int index) => _outcomes[index] == PlacementOutcome.Protected;

    internal void RecordDispatch(int index, long now)
    {
        if (_count < WindowSize)
            _window[_count++] = (index, now);
    }

    internal bool Adjust(long now)
    {
        if (_count != WindowSize || now - _window[^1].SentAt < FeedbackGraceMs)
            return false;

        int placed = 0, missed = 0;
        foreach (var (index, _) in _window)
        {
            switch (_outcomes[index])
            {
                case PlacementOutcome.Placed: placed++; break;
                case PlacementOutcome.Unknown:
                case PlacementOutcome.Refused: missed++; break;
            }
        }
        _count = 0;

        // Require actual placement feedback. A silent hook, a blocked plot or a disconnected
        // client should not make every batch drift to the slowest interval.
        if (placed == 0 || missed < 2 || Interval >= MaximumAdaptiveIntervalMs)
            return false;

        Interval = Math.Min(MaximumAdaptiveIntervalMs, Interval + IntervalIncreaseMs);
        return true;
    }
}
