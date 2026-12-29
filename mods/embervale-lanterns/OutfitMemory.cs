using System.Text.Json;
using Kiln;

namespace EmbervaleLanterns;

// Private, owner-only channel. Do not put these keys into GearDisplay.
internal sealed record FitCard(EntityId Owner,ulong Character,ulong Look,uint Lamp,HipPose Basis,bool Known,Outfit Gear=default,BodyFit Profile=default,byte Sources=0)
    : INetMessage<FitCard>
{
    public void Encode(NetWriter w)
    {
        w.Entity(Owner).UInt64(Character).UInt64(Look).UInt32(Lamp);
        Basis.Write(w);
        w.Bool(Known).UInt32(Gear.Chest).UInt32(Gear.Legs).Byte((byte)Profile).Byte(Sources);
    }
    public static FitCard Decode(ref NetReader r) =>
        new(r.Entity(),r.UInt64(),r.UInt64(),r.UInt32(),HipPose.Read(ref r),r.Bool(),
            new Outfit(r.UInt32(),r.UInt32()),(BodyFit)r.Byte(),r.Byte());
    public string Prefix => $"{Character:x16}/";
    public string Shared => $"{Prefix}{Look:x16}";
    public string Specific => $"{Shared}/{Lamp:x8}";
}

internal readonly record struct Adjustment(int Out,int Up,int Forward,int Roll)
{
    internal Adjustment Safe => new(Math.Clamp(Out,-10,8),Math.Clamp(Up,-10,10),
        Math.Clamp(Forward,-8,8),Math.Clamp(Roll,-15,15));
    internal HipPose On(HipPose basis)
    {
        var t=Safe;
        return HipPose.Limit(basis.X+t.Out*10,basis.Y+t.Up*10,basis.Z+t.Forward*10,t.Roll);
    }
}

internal readonly record struct FitPatch(ulong Character,ulong Look,uint Lamp,bool UseSaved,Adjustment Tune)
    : INetMessage<FitPatch>
{
    internal bool Matches(FitCard c) => Character==c.Character && Look==c.Look && Lamp==c.Lamp;
    public void Encode(NetWriter w)
    {
        var v=Tune.Safe;
        w.UInt64(Character).UInt64(Look).UInt32(Lamp).Bool(UseSaved).Int16((short)v.Out).Int16((short)v.Up)
            .Int16((short)v.Forward).Int16((short)v.Roll);
    }
    public static FitPatch Decode(ref NetReader r) => new(r.UInt64(),r.UInt64(),r.UInt32(),r.Bool(),
        new Adjustment(r.Int16(),r.Int16(),r.Int16(),r.Int16()).Safe);
}

internal sealed class OutfitBook
{
    public int Version { get; set; }=1;
    public Dictionary<string,Adjustment> Entries { get; set; }=new();
    internal Adjustment? Read(FitCard c) => Entries.TryGetValue(c.Specific,out var lamp)?lamp.Safe:
        Entries.TryGetValue(c.Shared,out var shared)?shared.Safe:null;

    internal void Store(FitCard c,Adjustment tune,bool shared)
    {
        if(shared)
        {
            Entries[c.Shared]=tune.Safe;
            Entries.Remove(c.Specific);
        }
        else Entries[c.Specific]=tune.Safe;
    }

    internal void Forget(FitCard c,bool all)
    {
        string prefix=all?c.Prefix:c.Shared+"/";
        foreach(string key in Entries.Keys.Where(k=>k.StartsWith(prefix,StringComparison.Ordinal)).ToArray())
            Entries.Remove(key);
        if(!all) Entries.Remove(c.Shared);
    }

    internal static OutfitBook Load(string file)
    {
        if(!File.Exists(file)) return new();
        var book=JsonSerializer.Deserialize<OutfitBook>(File.ReadAllText(file));
        if(book?.Version!=1 || book.Entries==null) throw new InvalidDataException("Unrecognized outfit file");
        return book;
    }

    internal void Save(string file)
    {
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(tmp,JsonSerializer.Serialize(this));
        if(File.Exists(file)) File.Replace(tmp,file,file+".previous");
        else File.Move(tmp,file);
    }
}
