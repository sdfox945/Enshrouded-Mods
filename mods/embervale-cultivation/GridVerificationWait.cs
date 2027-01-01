using Kiln;

namespace EmbervaleCultivation;

internal sealed class GridVerificationWait(long startedAt)
{
    internal const int TimeoutMs = 30_000;
    private const int ProbeIntervalMs = 1500;
    internal long StartedAt { get; } = startedAt;
    private long _nextProbe = startedAt + ProbeIntervalMs;

    internal bool Expired(long now) => now - StartedAt >= TimeoutMs;

    internal bool ShouldPin(long now, bool sameSelection) => Expired(now) || !sameSelection;

    internal bool TryProbe(long now, PlacementOrigin? origin, WorldPosition anchor)
    {
        if (Expired(now) || now < _nextProbe || origin is { } reading && !reading.WithinGridSurvey(anchor))
            return false;
        _nextProbe = now + ProbeIntervalMs;
        return true;
    }

    internal static bool MayWait(SurveyStatus status, bool outside, bool missingEvidence, StockCheck stock) =>
        stock is not (StockCheck.CountMismatch or StockCheck.SlotChanged) &&
        (status is SurveyStatus.OutsideRange or SurveyStatus.Unavailable or SurveyStatus.Busy ||
         (status == SurveyStatus.Invalid && outside) || (status == SurveyStatus.Ready && missingEvidence));
}
