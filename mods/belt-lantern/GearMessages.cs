using Kiln;

namespace BeltLantern;

internal enum GearAction : byte
{
    Equip = 1,
    Remove,
    Light,
    Extinguish,
    Toggle,
}

internal readonly record struct GearRequest(GearAction Action) : INetMessage<GearRequest>
{
    public void Encode(NetWriter writer) => writer.Byte((byte)Action);

    public static GearRequest Decode(ref NetReader reader)
    {
        var action = (GearAction)reader.Byte();
        if (!Enum.IsDefined(action))
            throw new NetFormatException("Unknown lantern action.");
        return new GearRequest(action);
    }
}

internal readonly record struct GearReply(string Text) : INetMessage<GearReply>
{
    public void Encode(NetWriter writer) => writer.String(Text);
    public static GearReply Decode(ref NetReader reader) => new(reader.String(256));
}

internal readonly record struct DisplayEntry(EntityId Player, EntityId Model, EntityId Clip, ItemId Item, bool Lit);

internal sealed record GearDisplay(DisplayEntry[] Entries) : INetMessage<GearDisplay>
{
    public void Encode(NetWriter writer)
    {
        writer.UInt16(checked((ushort)Entries.Length));
        foreach (var entry in Entries)
            writer.Entity(entry.Player).Entity(entry.Model).Entity(entry.Clip).UInt32(entry.Item.Value).Bool(entry.Lit);
    }

    public static GearDisplay Decode(ref NetReader reader)
    {
        var count = reader.UInt16();
        if (count > 256)
            throw new NetFormatException("Too many belt lanterns in one update.");
        var entries = new DisplayEntry[count];
        for (var i = 0; i < count; i++)
            entries[i] = new DisplayEntry(reader.Entity(), reader.Entity(), reader.Entity(), new ItemId(reader.UInt32()), reader.Bool());
        return new GearDisplay(entries);
    }
}
