namespace EmbervaleCultivation;

internal enum HotbarDecision { Keep, Acquire, Release, Suspend, Interrupt }

internal sealed class PlantingHotbarGuard
{
    private const int InputTimeoutMs = 600;
    private const int PauseReleaseMs = 1200;
    private bool _attempted;
    private long _lastOpenInput;

    internal void ObserveOpenInput(long now) => Volatile.Write(ref _lastOpenInput, now);

    internal HotbarDecision Check(bool requested, bool submitting, bool? heldAndActive, long? pausedAt, long now)
    {
        if (!requested)
            return heldAndActive.HasValue ? HotbarDecision.Release : HotbarDecision.Keep;

        if (heldAndActive is bool active)
        {
            if (!active || now - Volatile.Read(ref _lastOpenInput) >= InputTimeoutMs)
                return HotbarDecision.Interrupt;
            if (pausedAt is long start && now - start >= PauseReleaseMs)
            {
                _attempted = false;
                return HotbarDecision.Suspend;
            }
            return HotbarDecision.Keep;
        }

        if (_attempted || pausedAt.HasValue || !submitting)
            return HotbarDecision.Keep;
        _attempted = true;
        ObserveOpenInput(now);
        return HotbarDecision.Acquire;
    }
}
