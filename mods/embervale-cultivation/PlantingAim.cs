namespace EmbervaleCultivation;

internal enum PlantingAim { Unknown, Surface, NoUsableGround, UnsuitableMaterial, Occupied }

internal enum CursorRelation { Unavailable, Requested, Previous, Other }
internal enum TargetReadiness { Ready, Reapply, Wait, Defer }

internal sealed class PlantingTargetRefresh
{
    internal const int RefreshLimitMs = 85;
    internal bool SawOccupied { get; private set; }
    internal bool Reapplied { get; private set; }
    private long _deadline;

    internal void Reset()
    {
        SawOccupied = false;
        Reapplied = false;
        _deadline = 0;
    }

    internal TargetReadiness Check(PlantingAim aim, CursorRelation relation, long sampledAt, long appliedAt,
        long now, bool extraRecovery, bool onFoot = false)
    {
        bool occupied = aim == PlantingAim.Occupied;
        SawOccupied |= occupied;
        bool previous = relation == CursorRelation.Previous;
        if (!Reapplied && (occupied || previous))
        {
            Reapplied = true;
            _deadline = now + RefreshLimitMs;
            return TargetReadiness.Reapply;
        }

        bool stale = occupied && sampledAt > 0 && sampledAt < appliedAt;
        if (previous || stale || (occupied && (extraRecovery || (onFoot && relation == CursorRelation.Other))))
            return now < _deadline ? TargetReadiness.Wait : TargetReadiness.Defer;

        // An up-to-date occupied preview can still produce a valid first or ordinary retry.
        // The native placement path decides whether the target is obstructed.
        return TargetReadiness.Ready;
    }
}

internal sealed class PlantingAimGate
{
    private const int BlockDelayMs = 320;
    private const int RecoverDelayMs = 120;
    private const int UnknownRecoveryMs = 500;
    private const int StalledProgressMs = 20000;
    private long? _badSince;
    private long? _betterSince;
    private PlantingAim _better;
    internal PlantingAim BlockedBy { get; private set; }

    internal static bool Stalled(long now, long startedAt, long lastDispatch) =>
        now - Math.Max(startedAt, lastDispatch) >= StalledProgressMs;

    internal void Observe(PlantingAim reading, long now)
    {
        if (reading is PlantingAim.NoUsableGround or PlantingAim.UnsuitableMaterial)
        {
            _betterSince = null;
            _badSince ??= now;
            if (BlockedBy == PlantingAim.Unknown && now - _badSince.Value >= BlockDelayMs)
                BlockedBy = reading;
            return;
        }

        _badSince = null;
        if (BlockedBy == PlantingAim.Unknown)
            return;
        // The stock cursor may flash occupied while the automated destination is empty.
        var better = reading == PlantingAim.Unknown ? PlantingAim.Unknown : PlantingAim.Surface;
        if (_better != better || _betterSince is null)
        {
            _better = better;
            _betterSince = now;
        }
        if (now - _betterSince.Value >= (better == PlantingAim.Unknown ? UnknownRecoveryMs : RecoverDelayMs))
            BlockedBy = PlantingAim.Unknown;
    }
}
