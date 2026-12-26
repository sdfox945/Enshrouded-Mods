using Kiln;

namespace EmbervaleProvisions;

internal static class ReserveAccess
{
    // Equivalent to PlayerStorage.Slot on this read. Calling Slot itself inside a
    // 24-cell loop asks Kiln to read the entire holder another 24 times.
    public static SlotId At(InventoryContents contents, int index)
    {
        if ((uint)index >= View.ReserveRows || index / 8 >= contents.Inventories.Count) return default;
        return SlotId.Of(contents.Inventories[index / 8].Inventory, index % 8);
    }

    // Waiting does not identify a first-ever save. A restored but unmatched copy
    // is a completed join decision and cannot be repaired by refreshing the view.
    public static ReserveState Classify(PlayerStorageStatus status, bool identified, bool ready)
    {
        if (status.Parked != 0 || status.Quarantined != 0 ||
            status.State is PlayerStorageState.Locked or PlayerStorageState.Parked)
            return ReserveState.Recovery;
        if (!identified || status.State == PlayerStorageState.None) return ReserveState.Initializing;
        if (status.State == PlayerStorageState.Waiting) return ReserveState.Waiting;
        if (status.State != PlayerStorageState.Ready || !status.Restored) return ReserveState.Failed;
        if (!status.Paired)
            return status.Source is PlayerStorageSource.Server or PlayerStorageSource.Client
                ? ReserveState.Unverified : ReserveState.Waiting;
        return ready ? ReserveState.Ready : ReserveState.Unavailable;
    }

    public static string Title(ReserveState state) => state switch
    {
        ReserveState.Initializing => "Initializing",
        ReserveState.Waiting => "Waiting for pairing",
        ReserveState.Unverified => "Unverified storage",
        ReserveState.Recovery => "Read-only recovery",
        ReserveState.Unavailable => "Not ready",
        ReserveState.Ready => "Ready",
        _ => "Storage error"
    };

    public static bool CanMove(View view, ItemRow item) => view.Storage == ReserveState.Ready &&
        view.Armed && (item.Reserve || view.CanDeposit && !item.Hotbar);
}

internal sealed class ReserveRefresh
{
    private long _signal, _due, _observedAt;
    private int _attempts;
    public void Reset()
    {
        Interlocked.Exchange(ref _signal, 0);
        _due = _observedAt = _attempts = 0;
    }

    public void Signal(long ticket)
    {
        if (ticket > 0) Interlocked.Exchange(ref _signal, ticket);
    }

    public void Observe(ReserveState state, long now)
    {
        _due = 0;
        _observedAt = now;
        if (state is not (ReserveState.Waiting or ReserveState.Initializing or ReserveState.Unavailable))
        {
            _attempts = 0;
            return;
        }
        if (++_attempts <= 18) _due = now + Math.Min(10000, 400 << Math.Min(5, _attempts - 1));
    }

    // Called only when no transaction, editor, confirmation, drag or active aim owns the snapshot.
    public bool Due(View? current, long now, bool browsing)
    {
        var signal = Interlocked.Exchange(ref _signal, 0);
        if (signal > 0 && current?.Ticket == signal)
        {
            // Coalesce the two holder notifications and respect the server's read rate limit.
            _due = Math.Max(now, _observedAt + 100);
        }
        if ((_due == 0 || now < _due) && !(browsing && current?.Storage == ReserveState.Ready && now - _observedAt >= 4000))
            return false;
        _due = 0;
        _observedAt = now;
        return true;
    }
}
