using System.Runtime.InteropServices;

namespace EmbervaleProvisions;

internal enum Outcome { Rejected, Started, Debit, Effect, Succeeded, Canceled, Interrupted, Partial, Unresolved }
// Retired opcodes remain unused. Only Replace can dismiss an effect.
internal enum Operation
{
    Read = 0, Deposit = 1, Withdraw = 2, Use = 4, Favorite = 5, Apply = 8, Repeat = 9,
    SaveLoadout = 10, DeleteLoadout = 11, RenameLoadout = 12, RunLoadout = 13,
    ImportLegacy = 14, Replace = 19, Overwrite = 20, RenameOverwrite = 21
}

internal readonly record struct ConsumptionEvidence(
    bool Started, bool SameOwner, bool Conflicting, int Debits, bool ExactCount, bool Effect,
    bool Canceled, bool Interrupted, bool TimedOut)
{
    public Outcome Classify()
    {
        if (!SameOwner || Conflicting || Debits > 1)
            return Outcome.Unresolved;
        if (!Started)
            return Debits == 0 && !Effect && !ExactCount ? Outcome.Rejected : Outcome.Unresolved;
        if (Debits == 1 && ExactCount && Effect && !Interrupted && !Canceled)
            return Outcome.Succeeded;
        if (Debits == 1 && ExactCount)
            return Interrupted || Canceled || TimedOut ? Outcome.Partial : Outcome.Debit;
        if (Effect)
            return TimedOut || Canceled || Interrupted ? Outcome.Partial : Outcome.Effect;
        if (Debits != 0 || ExactCount)
            return Outcome.Unresolved;
        if (Canceled)
            return Outcome.Canceled;
        if (Interrupted)
            return Outcome.Interrupted;
        return TimedOut ? Outcome.Unresolved : Outcome.Started;
    }
}

internal readonly record struct EffectTime(int Seconds)
{
    public const int Absent = -1;
    public const int Unknown = -2;

    public static EffectTime Single(TimeSpan? value) => value is { Ticks: > 0 } remaining
        ? new((int)Math.Min(int.MaxValue, Math.Ceiling(remaining.TotalSeconds))) : new(Unknown);

    public static EffectTime Observe(IEnumerable<TimeSpan?> matches)
    {
        using var active = matches.GetEnumerator();
        if (!active.MoveNext())
            return new(Absent);
        var first = active.Current;
        return active.MoveNext() ? new(Unknown) : Single(first);
    }
}

internal static class Policy
{
    public const int MaxFavorites = 8;
    public const int MealPage = 6;
    public const int MaxLoadouts = 48;

    public static string AfterDismissal(string prior, Outcome outcome, string detail, bool unchanged)
    {
        var prefix = $"Dismissed {prior}. ";
        if (outcome == Outcome.Succeeded) return prefix + detail;
        if (unchanged && outcome is Outcome.Canceled or Outcome.Rejected)
            return prefix + "Not consumed. Still in your backpack. Check effects before retrying.";
        return prefix + detail + (unchanged ? " Still in your backpack. Check effects." : " Check backpack and effects before retrying.");
    }

    public static bool CanReturn(Outcome result, bool isolated, bool sameOwner, bool exactStack, bool oldCellEmpty) =>
        result == Outcome.Rejected && isolated && sameOwner && exactStack && oldCellEmpty;

    public static bool ValidName(string name)
    {
        // At most 32 valid UTF-16 code units fit in 96 UTF-8 bytes, below the 128-byte wire limit.
        if (name is not { Length: > 0 and <= 32 } || string.IsNullOrWhiteSpace(name)) return false;
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (c == '#' || char.IsControl(c)) return false;
            if (!char.IsSurrogate(c)) continue;
            if (!char.IsSurrogatePair(name, i)) return false;
            i++;
        }
        return true;
    }

    public static bool CanTransfer(bool ready, bool paired, bool equipped, bool deposit) =>
        ready && paired && (!deposit || equipped);

    public static bool CanTarget(bool generic, bool equipped, uint page, BarPages? bars) =>
        generic && !equipped && page != 0 && (bars is null || bars.Value.Allows(page));

    public static bool Fits(int existing, int incoming, int maximum) =>
        incoming > 0 && existing >= 0 && incoming <= maximum && existing <= maximum - incoming;

    public static bool Conserved(int beforeSource, int beforeDestination, int afterSource, int afterDestination, int moved) =>
        moved > 0 && beforeSource - afterSource == moved && afterDestination - beforeDestination == moved;

    public static bool MatchesObservedDebits(int beforeSlot, int afterSlot, int beforeTotal, int afterTotal, int reportedLeft) =>
        beforeSlot - afterSlot == 1 && beforeTotal - afterTotal == 1 && afterSlot == reportedLeft;
}

public sealed record RecordedFood(uint Item, uint Buff, long ObservedRemainingMs, long ObservedAtMs);
public sealed class MealBook
{
    public bool Imported { get; set; }
    public int Schema { get; set; } = 1;
    public List<uint> Favorites { get; set; } = [];
    public Dictionary<string, uint[]> Loadouts { get; set; } = new(StringComparer.Ordinal);
    public List<RecordedFood> History { get; set; } = [];
    public List<uint> LastComplete { get; set; } = [];

    // At most eight ordered IDs. A scan avoids building a hash set for every
    // saved meal on every inventory read. Missing stock does not invalidate IDs.
    private static bool Unique(ReadOnlySpan<uint> ids)
    {
        for (int i = 1; i < ids.Length; i++)
            if (ids[..i].Contains(ids[i])) return false;
        return true;
    }

    internal bool Valid()
    {
        if (Schema != 1 || Favorites is not { Count: <= Policy.MaxFavorites } ||
            LastComplete is not { Count: <= Policy.MaxFavorites } ||
            Loadouts is not { Count: <= Policy.MaxLoadouts } || History is not { Count: <= 32 } ||
            !Unique(CollectionsMarshal.AsSpan(Favorites)) || !Unique(CollectionsMarshal.AsSpan(LastComplete))) return false;
        foreach (var entry in History)
            if (entry is null) return false;
        foreach (var (name, ingredients) in Loadouts)
            if (!Policy.ValidName(name) || ingredients is not { Length: > 0 and <= Policy.MaxFavorites } ||
                !Unique(ingredients)) return false;
        return true;
    }

    // Book() validates once, immediately before matching the view and passing
    // edits here. Always replace ingredient arrays instead of editing them in place.
    internal bool Edit(Operation action, string name, string newName, out string message)
    {
        message = "Check the name and choose an existing meal or an unused name.";
        if (!Policy.ValidName(name)) return false;
        bool exists = Loadouts.TryGetValue(name, out var items);
        switch (action)
        {
            case Operation.DeleteLoadout when exists:
                Loadouts.Remove(name);
                message = "Meal deleted";
                return true;
            case Operation.RenameLoadout:
            case Operation.RenameOverwrite:
                if (!exists || newName == name || !Policy.ValidName(newName) ||
                    Loadouts.ContainsKey(newName) != (action == Operation.RenameOverwrite)) return false;
                Loadouts[newName] = items!;
                Loadouts.Remove(name);
                message = "Meal renamed";
                return true;
            case Operation.SaveLoadout:
            case Operation.Overwrite:
                if (exists != (action == Operation.Overwrite) || Favorites.Count == 0 ||
                    !exists && Loadouts.Count >= Policy.MaxLoadouts) return false;
                Loadouts[name] = Favorites.ToArray();
                message = "Meal saved";
                return true;
            default: return false;
        }
    }

    internal void Record(RecordedFood food)
    {
        History.Add(food);
        if (History.Count > 32)
            History.RemoveAt(0);
    }

    internal void Complete(uint[] foods, bool allSatisfied)
    {
        if (allSatisfied)
            LastComplete = [.. foods];
    }
}

internal sealed class GuidedMeal(uint[] orderedItems)
{
    private int _index;
    public int Confirmed { get; private set; }
    private bool _stopped;

    public uint? Current => !_stopped && _index < orderedItems.Length ? orderedItems[_index] : null;
    public bool FullyConfirmed => !_stopped && Confirmed > 0 && Confirmed == orderedItems.Length;

    public bool FinishItem(uint item, Outcome? outcome)
    {
        if (Current != item)
            return false;
        if (outcome == Outcome.Succeeded)
            Confirmed++;
        else if (outcome is not null)
        {
            _stopped = true;
            return true;
        }
        _index++;
        return true;
    }

    public bool Remember(MealBook book)
    {
        if (!FullyConfirmed)
            return false;
        book.Complete(orderedItems, true);
        return true;
    }

    public bool Confirm(uint item, Outcome outcome, RecordedFood? food, MealBook book)
    {
        if (outcome != Outcome.Succeeded || food is null || food.Item != item)
        {
            FinishItem(item, outcome == Outcome.Succeeded ? Outcome.Unresolved : outcome);
            return false;
        }
        if (!FinishItem(item, Outcome.Succeeded)) return false;
        book.Record(food);
        Remember(book);
        return true;
    }
}

internal sealed class VisitGuard
{
    private long _view;
    private long _sequence;
    // A view authorizes one operation during this character visit. Browsing has no clock.
    public void Issue(long view) => _view = view;

    public bool IsNew(long sequence) => sequence > _sequence;

    public bool AcceptRead(long sequence)
    {
        if (sequence <= _sequence) return false;
        _sequence = sequence;
        return true;
    }

    public bool Take(long view, long sequence)
    {
        if (view <= 0 || view != _view || !AcceptRead(sequence))
            return false;
        _view = 0;
        return true;
    }
}

// Only a session reset may discard a queued mutation. Closing a window
// can free its disposable Read without racing the tick's next command.
internal sealed class HostMailbox<T> where T : class
{
    private sealed record Entry(T Value, Operation Action);
    private Entry? _pending;
    public bool Submit(T item, Operation action) =>
        Interlocked.CompareExchange(ref _pending, new Entry(item, action), null) == null;
    public T? Take() => Volatile.Read(ref _pending) is null ? null : Interlocked.Exchange(ref _pending, null)?.Value;
    public void CancelRead()
    {
        var entry = Volatile.Read(ref _pending);
        if (entry?.Action == Operation.Read) Interlocked.CompareExchange(ref _pending, null, entry);
    }
    public static bool Current(int epoch, int activeEpoch, uint session, uint activeSession, bool sameActor) =>
        epoch == activeEpoch && session != 0 && session == activeSession && sameActor;
}

internal sealed class ScreenRequests
{
    private long _sequence;
    private long _pending;
    private long _deadline;

    public Operation Action { get; private set; }
    public bool Committed => Waiting && Action != Operation.Read;
    public bool Expects(long sequence) => sequence > 0 && sequence == Volatile.Read(ref _pending);
    public void Hide() { if (!Committed) Reset(); }
    public bool Waiting => _pending != 0;
    public bool NeedsRefresh { get; private set; } = true;

    public bool TryBegin(Operation operation, long now, out long sequence)
    {
        sequence = 0;
        if (Waiting || (NeedsRefresh && operation != Operation.Read))
            return false;
        Action = operation;
        sequence = ++_sequence;
        Volatile.Write(ref _pending, sequence);
        _deadline = now + (operation is Operation.Apply or Operation.Repeat or Operation.RunLoadout ? 60_000 : 10_000);
        return true;
    }

    public bool Complete(long sequence, long ticket, long now)
    {
        if (!Waiting || sequence != _pending || now >= _deadline)
            return false;
        _pending = 0;
        NeedsRefresh = ticket == 0;
        return true;
    }

    public bool Expire(long now)
    {
        if (!Waiting || now < _deadline)
            return false;
        Reset();
        return true;
    }

    public void Reset()
    {
        _pending = 0;
        NeedsRefresh = true;
    }
}

internal readonly record struct BarPages(uint First, uint Second)
{
    public bool Known => First != 0 && Second != 0 && First != Second;
    public bool Allows(uint page) => Known && page != 0 && page != First && page != Second;
}
