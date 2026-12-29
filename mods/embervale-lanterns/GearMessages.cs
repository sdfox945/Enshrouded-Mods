using Kiln;

namespace EmbervaleLanterns;

internal enum GearAction : byte
{
    Equip = 1,
    Remove,
    Light,
    Extinguish,
    Toggle,
    PlaceOrReclaim,
}

internal readonly record struct GearRequest(GearAction Action, GearPreferences Preferences, SlotId Source, ItemId Item) : INetMessage<GearRequest>
{
    public void Encode(NetWriter writer)
    {
        writer.Byte((byte)Action).UInt64(Source.Value).UInt32(Item.Value);
        Preferences.Encode(writer);
    }

    public static GearRequest Decode(ref NetReader reader)
    {
        var action = (GearAction)reader.Byte();
        if (!Enum.IsDefined(action))
            throw new NetFormatException("Unknown lantern action.");
        var source = new SlotId(reader.UInt64());
        var item = new ItemId(reader.UInt32());
        return new GearRequest(action, GearPreferences.Decode(ref reader), source, item);
    }
}

internal readonly record struct GearReply(string Text) : INetMessage<GearReply>
{
    public void Encode(NetWriter writer) => writer.String(Text);
    public static GearReply Decode(ref NetReader reader) => new(reader.String(256));
}

internal readonly record struct GearPreferences(short TrimCm, short HeightCm, LanternStartup Startup, bool AutoAtNight, bool LeaveDeployed = false, bool Manual=false, bool HiddenTorso=false, bool HiddenLegs=false, short Forward=0, short Roll=0,byte VisibleMask=0)
    : INetMessage<GearPreferences>
{
    internal static GearPreferences Normalize(int trim, int height, LanternStartup startup, bool autoAtNight, bool leaveDeployed = false) =>
        new(LanternMount.ClampTrim(trim), (short)Math.Clamp(height, -10, 10),
            Enum.IsDefined(startup) ? startup : LanternStartup.Lit, autoAtNight, leaveDeployed);

    public void Encode(NetWriter writer) => writer.Int16(TrimCm).Int16(HeightCm).Byte((byte)Startup).Bool(AutoAtNight).Bool(LeaveDeployed)
        .Bool(Manual).Bool(HiddenTorso).Bool(HiddenLegs).Int16(Forward).Int16(Roll).Byte(VisibleMask);

    public static GearPreferences Decode(ref NetReader reader) =>
        Normalize(reader.Int16(), reader.Int16(), (LanternStartup)reader.Byte(), reader.Bool(), reader.Bool()) with
        {
            Manual=reader.Bool(), HiddenTorso=reader.Bool(), HiddenLegs=reader.Bool(),
            Forward=(short)Math.Clamp((int)reader.Int16(),-8,8), Roll=(short)Math.Clamp((int)reader.Int16(),-15,15), VisibleMask=(byte)(reader.Byte()&3)
        };
    internal Adjustment DefaultAdjustment => new(TrimCm,HeightCm,Forward,Roll);
}

internal readonly record struct DisplayEntry(
    EntityId Player, EntityId Model, EntityId Clip, ItemId Item, bool Lit, HipPose Fit,
    LightTuning Light, WorldPosition? Ground = null, EntityId Crystal = default, float Yaw = 0, float Reach = 0, AuraTerrain? Terrain = null, BeamProfile Beam = default, EntityId Hanger=default);

internal sealed record GearDisplay(DisplayEntry[] Entries) : INetMessage<GearDisplay>
{
    public void Encode(NetWriter writer)
    {
        writer.UInt16(checked((ushort)Entries.Length));
        foreach (var entry in Entries)
        {
            writer.Entity(entry.Player).Entity(entry.Model).Entity(entry.Clip).Entity(entry.Hanger).UInt32(entry.Item.Value)
                .Bool(entry.Lit);
            entry.Fit.Write(writer);
            writer.Byte((byte)entry.Light.Range).Single(entry.Light.Brightness);
            writer.Bool(entry.Ground.HasValue);
            if (entry.Ground is { } ground)
            {
                writer.Position(ground).Single(entry.Yaw).Single(entry.Reach);
                if(entry.Item==EmbervaleLanternsMod.WayfarerItem)
                    writer.Single(entry.Beam.Middle).Single(entry.Beam.MiddleY).Single(entry.Beam.EndY).Byte((byte)entry.Beam.Stop);
                writer.Bool(entry.Terrain!=null);
                entry.Terrain?.Encode(writer);
            }
            if (entry.Item == EmbervaleLanternsMod.ArcanistItem)
                writer.Entity(entry.Crystal);
        }
    }

    public static GearDisplay Decode(ref NetReader reader)
    {
        var count = reader.UInt16();
        if (count > 256)
            throw new NetFormatException("Too many belt lanterns in one update.");
        var entries = new DisplayEntry[count];
        for (var i = 0; i < count; i++)
        {
            var player = reader.Entity();
            var body = reader.Entity();
            var clip = reader.Entity();
            var hanger=reader.Entity();
            var item = new ItemId(reader.UInt32());
            var lit = reader.Bool();
            var offset = HipPose.Read(ref reader);
            var light = LightTuning.Normalize((LanternRange)reader.Byte(), reader.Single());
            WorldPosition? ground = reader.Bool() ? reader.Position3() : null;
            float yaw=ground.HasValue ? reader.Single() : 0;
            float reach=ground.HasValue ? reader.Single() : 0;
            if (!float.IsFinite(yaw) || yaw is < 0 or > 360 || !float.IsFinite(reach) || reach is < 0 or > EmbervaleLanternsMod.WayfarerReach)
                throw new NetFormatException("Invalid lantern heading or light reach.");
            BeamProfile beam=default;
            if(ground.HasValue && item==EmbervaleLanternsMod.WayfarerItem)
            {
                beam=new(reader.Single(),reader.Single(),reader.Single(),(BeamStop)reader.Byte());
                if(!beam.Valid(reach)) throw new NetFormatException("Invalid Wayfarer profile.");
            }
            var terrain = ground.HasValue && reader.Bool() ? AuraTerrain.Decode(ref reader) : null;
            var crystal = item == EmbervaleLanternsMod.ArcanistItem ? reader.Entity() : default;
            entries[i] = new DisplayEntry(player, body, clip, item, lit, offset, light, ground, crystal, yaw, reach, terrain, beam, hanger);
        }
        return new GearDisplay(entries);
    }
}
