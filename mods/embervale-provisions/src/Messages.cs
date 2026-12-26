using System.Text;
using Kiln;

namespace EmbervaleProvisions;

internal sealed record Request(long Sequence, long View, Operation Operation, int Row = -1, int Target = -1,
    int Count = 1, string Name = "", string NewName = "") : INetMessage<Request>
{
    public const string ChannelVersion = "7";
    public void Encode(NetWriter w) => w.Int64(Sequence).Int64(View).Int32((int)Operation)
        .Int32(Row).Int32(Target).Int32(Count).String(Name).String(NewName);

    public static Request Decode(ref NetReader r)
    {
        var request = new Request(r.Int64(), r.Int64(), (Operation)r.Int32(),
            r.Int32(), r.Int32(), r.Int32(), r.String(128), r.String(128));
        if (!Enum.IsDefined(request.Operation) || request.Sequence <= 0 || request.View < 0)
            throw new NetFormatException("Invalid provisions request.");
        Wire.End(ref r);
        return request;
    }
}

internal sealed record ItemRow(uint Id, string Name, string Category, int Count, bool Reserve,
    uint ExpectedEffect, EffectTime MatchingEffect, long Identity = 0, int Index = 0, bool Hotbar = false, string Benefits = "");
internal sealed record BuffRow(uint Id, string Name, int Seconds, bool Dismissible);
internal sealed record FavoriteRow(uint Id, string Name, int Count);
internal static class Wire
{
    public static void End(ref NetReader r)
    {
        // Direct Kiln game frames have an eight-byte header and zero padding to a four-byte boundary.
        // Reassembled messages can arrive without that padding.
        if (!r.End)
        {
            int padding = (4 - r.Position % 4) % 4;
            if (r.Remaining != padding)
                throw new NetFormatException("Unexpected trailing provisions message data.");
            foreach (byte value in r.Rest())
                if (value != 0)
                    throw new NetFormatException("Invalid provisions message padding.");
        }
    }
}

// A hint invalidates one observed view. It conveys neither items nor permission.
internal sealed record ReserveChanged(long Ticket) : INetMessage<ReserveChanged>
{
    public void Encode(NetWriter writer) => writer.Int64(Ticket);
    public static ReserveChanged Decode(ref NetReader reader) => new(reader.Int64());
}
internal enum ReserveState { Ready, Waiting, Unavailable, Recovery, Failed, Initializing, Unverified }
internal sealed record View(long Sequence, long Ticket, string Notice, string ReserveStatus, int Used,
    int Capacity, bool CanDeposit, bool Armed, bool NativeArmed, ItemRow[] Items, BuffRow[] Buffs,
    FavoriteRow[] Favorites, string[] Loadouts, uint[] Repeat, bool CanSave,
    uint[][]? Ingredients = null, bool CanImport = false, ReserveState Storage = ReserveState.Ready,
    bool Consumed = false, long BaseTicket = 0) : INetMessage<View>
{
    public const int ReadyRows = 192;
    public const int ReserveRows = 24;
    public const int BuffRowsLimit = 24;
    public const int MessageBudget = 44_000;
    private const int LabelBytes = 72;
    private const int NoticeBytes = 768;
    private const int LoadoutNameBytes = 128;

    public static string DisplayText(string value) => LimitUtf8(value, LabelBytes);

    private static string LimitUtf8(string value, int limit)
    {
        if (Encoding.UTF8.GetByteCount(value) <= limit)
            return value;
        int bytes = 0, chars = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            if (bytes + rune.Utf8SequenceLength > limit - 3)
                break;
            bytes += rune.Utf8SequenceLength;
            chars += rune.Utf16SequenceLength;
        }
        return value[..chars] + "…";
    }

    private static int Count(ref NetReader r, int limit)
    {
        ulong count = r.VarUInt();
        return count <= (ulong)limit ? (int)count : throw new NetFormatException("Too many provisions rows.");
    }

    private static void Count(NetWriter w, int count, int limit)
    {
        if (count > limit)
            throw new NetFormatException("Too many provisions rows.");
        w.VarUInt((ulong)count);
    }

    // Reuse is limited to an idle read of the exact last snapshot. The server
    // still inspects both inventories and rotates the one-use ticket each time.
    public View ForRead(View? previous, long requested)
    {
        if (requested <= 0 || previous?.Ticket != requested || previous.BaseTicket != 0 ||
            Ticket <= 0 || Ticket == requested || Notice.Length != 0 || Consumed || CanImport ||
            Storage != ReserveState.Ready || previous.Storage != Storage || ReserveStatus != previous.ReserveStatus ||
            Used != previous.Used || Capacity != previous.Capacity || CanDeposit != previous.CanDeposit ||
            Armed != previous.Armed || NativeArmed != previous.NativeArmed || CanSave != previous.CanSave ||
            previous.CanImport || !Items.AsSpan().SequenceEqual(previous.Items) ||
            !Buffs.AsSpan().SequenceEqual(previous.Buffs) || !Favorites.AsSpan().SequenceEqual(previous.Favorites) ||
            !Loadouts.AsSpan().SequenceEqual(previous.Loadouts) || !Repeat.AsSpan().SequenceEqual(previous.Repeat))
            return this;
        for (int i = 0; i < Loadouts.Length; i++)
            if (Ingredients is null || previous.Ingredients is null ||
                !Ingredients[i].AsSpan().SequenceEqual(previous.Ingredients[i])) return this;
        return Receipt(Sequence, Ticket, requested);
    }

    private static View Receipt(long sequence, long ticket, long previous) =>
        new(sequence, ticket, "", "", 0, 0, false, false, false, [], [], [], [], [], false, BaseTicket: previous);

    public View? Resolve(View? shown) => BaseTicket == 0 ? this :
        shown?.Ticket == BaseTicket && shown.BaseTicket == 0 && shown.Storage == ReserveState.Ready
            ? shown with { Sequence = Sequence, Ticket = Ticket, Notice = "", Consumed = false } : null;

    public void Encode(NetWriter w)
    {
        int start = w.Length;
        w.Int64(Sequence).Int64(Ticket).Int64(BaseTicket);
        if (BaseTicket != 0) return;
        w.String(LimitUtf8(Notice, NoticeBytes)).String(DisplayText(ReserveStatus))
            .Int32(Used).Int32(Capacity).Bool(CanDeposit).Bool(Armed).Bool(NativeArmed).Bool(CanSave);
        Count(w, Items.Length, ReadyRows + ReserveRows);
        foreach (var row in Items)
            w.UInt32(row.Id).String(DisplayText(row.Name)).Bool(row.Category == "Drink").Int32(row.Count).Bool(row.Reserve)
                .UInt32(row.ExpectedEffect).Int32(row.MatchingEffect.Seconds)
                .Int64(row.Identity).Int32(row.Index).Bool(row.Hotbar);
        Count(w, Buffs.Length, BuffRowsLimit);
        foreach (var row in Buffs)
            w.UInt32(row.Id).String(DisplayText(row.Name)).Int32(row.Seconds).Bool(row.Dismissible);
        Count(w, Favorites.Length, Policy.MaxFavorites);
        foreach (var row in Favorites)
            w.UInt32(row.Id).String(DisplayText(row.Name)).Int32(row.Count);
        Count(w, Loadouts.Length, Policy.MaxLoadouts);
        foreach (string name in Loadouts)
        {
            if (!Policy.ValidName(name))
                throw new NetFormatException("Invalid loadout name.");
            w.String(name);
        }
        Count(w, Repeat.Length, Policy.MaxFavorites);
        foreach (uint id in Repeat)
            w.UInt32(id);
        w.Bool(CanImport).Int32((int)Storage).Bool(Consumed);
        for (int i = 0; i < Loadouts.Length; i++)
        {
            uint[] entries = Ingredients?[i] ?? [];
            Count(w, entries.Length, Policy.MaxFavorites);
            foreach (uint item in entries)
                w.UInt32(item);
        }
        if (w.Length - start > MessageBudget)
            throw new NetFormatException("Provisions snapshot exceeds its channel budget.");
    }

    public static View Decode(ref NetReader r)
    {
        if (r.Remaining > MessageBudget)
            throw new NetFormatException("Provisions snapshot exceeds its channel budget.");
        var sequence = r.Int64();
        var ticket = r.Int64();
        long previous = r.Int64();
        if (previous != 0)
        {
            if (previous < 0 || ticket <= 0 || sequence <= 0 || previous == ticket)
                throw new NetFormatException("Invalid refresh ticket.");
            Wire.End(ref r);
            return Receipt(sequence, ticket, previous);
        }
        var notice = r.String(NoticeBytes);
        var status = r.String(LabelBytes);
        int used = r.Int32(), capacity = r.Int32();
        bool deposit = r.Bool(), armed = r.Bool(), native = r.Bool(), canSave = r.Bool();
        var items = new ItemRow[Count(ref r, ReadyRows + ReserveRows)];
        for (int i = 0; i < items.Length; i++)
            items[i] = new(r.UInt32(), r.String(LabelBytes), r.Bool() ? "Drink" : "Food", r.Int32(), r.Bool(),
                r.UInt32(), new(r.Int32()), r.Int64(), r.Int32(), r.Bool());
        var buffs = new BuffRow[Count(ref r, BuffRowsLimit)];
        for (int i = 0; i < buffs.Length; i++)
            buffs[i] = new(r.UInt32(), r.String(LabelBytes), r.Int32(), r.Bool());
        var favorites = new FavoriteRow[Count(ref r, Policy.MaxFavorites)];
        for (int i = 0; i < favorites.Length; i++)
            favorites[i] = new(r.UInt32(), r.String(LabelBytes), r.Int32());
        var loadouts = new string[Count(ref r, Policy.MaxLoadouts)];
        for (int i = 0; i < loadouts.Length; i++)
            loadouts[i] = r.String(LoadoutNameBytes);
        var repeat = new uint[Count(ref r, Policy.MaxFavorites)];
        for (int i = 0; i < repeat.Length; i++)
            repeat[i] = r.UInt32();
        bool import = r.Bool();
        var storage = (ReserveState)r.Int32();
        if (!Enum.IsDefined(storage)) throw new NetFormatException("Invalid reserve state.");
        bool consumed = r.Bool();
        var entries = new uint[loadouts.Length][];
        for (int i = 0; i < entries.Length; i++)
        {
            entries[i] = new uint[Count(ref r, Policy.MaxFavorites)];
            for (int j = 0; j < entries[i].Length; j++)
                entries[i][j] = r.UInt32();
        }
        Wire.End(ref r);
        return new(sequence, ticket, notice, status, used, capacity, deposit, armed, native, items, buffs,
            favorites, loadouts, repeat, canSave, entries, import, storage, consumed);
    }
}
