namespace EmbervaleCultivation;

internal sealed class ReachInitialization
{
    internal const int ScanIntervalMs = 1000;
    internal const int ScanWindowMs = 30_000;
    private const int SettleMs = 3000;
    private long? _firstScan;
    private long? _firstUsable;
    internal long NextAt { get; private set; }

    internal void Reset()
    {
        _firstScan = null;
        _firstUsable = null;
        NextAt = 0;
    }

    internal void Throttle(long now) => NextAt = now + ScanIntervalMs;

    internal bool Retry(long now, bool complete)
    {
        _firstScan ??= now;
        _firstUsable = complete ? _firstUsable ?? now : null;
        Throttle(now);
        return now - _firstScan.Value < ScanWindowMs &&
            (_firstUsable is null || now - _firstUsable.Value < SettleMs);
    }
}
