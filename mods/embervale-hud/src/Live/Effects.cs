using Kiln;
using System.Globalization;

namespace EmbervaleHud;

internal enum EffectSort { Expiry,Name,Level }
internal enum TimeStyle { Clock,Seconds,Brief }
internal sealed record EffectOptions(EffectSort Sort=EffectSort.Expiry,TimeStyle Timer=TimeStyle.Clock,
    bool TimedOnly=false,bool Levels=true,int Seconds=30,int Rows=4,string Match="",int Columns=5,bool Down=false,bool Labels=false,int Joined=0)
{
    internal bool Includes(int category)=>category is >=1 and <=3 && (Joined&(1<<(category-1)))!=0;
    internal static readonly EffectOptions Default=new();
    internal bool Valid()=>Enum.IsDefined(Sort)&&Enum.IsDefined(Timer)&&Seconds is >=0 and <=600&&Rows is >=1 and <=5&&
        Joined is >=0 and <=7 && Columns is >=1 and <=5 && Match is {Length:<=32} && !Match.Any(char.IsControl);
    internal string Format(long seconds)=>Timer switch
    {
        TimeStyle.Seconds=>seconds.ToString(CultureInfo.InvariantCulture)+" s",
        TimeStyle.Brief when seconds>=3600=>$"{seconds/3600}h {seconds/60%60}m",
        TimeStyle.Brief when seconds>=60=>$"{seconds/60}m {seconds%60}s",
        TimeStyle.Brief=>$"{seconds}s",
        _=>seconds>=3600?$"{seconds/3600}:{seconds/60%60:00}:{seconds%60:00}":$"{seconds/60}:{seconds%60:00}"
    };
}

// Wire data contains no labels or source entities. -1 means the game gave no remaining time.
internal readonly record struct EffectSample(Slot Slot,uint Id,int Seconds,int Level)
{
    internal static Slot? Category(string type)=>type switch
    {
        "Food"=>EmbervaleHud.Slot.Food,"Rested"=>EmbervaleHud.Slot.Rested,
        "Buff"=>EmbervaleHud.Slot.Benefits,"Debuff" or "TerrainDebuff"=>EmbervaleHud.Slot.Penalties,
        _=>null
    };
    internal static EffectSample[] Read(EntityId player,ulong mask)
    {
        if((mask&Demand.Effects)==0||!PlayerStates.Available)return [];
        var buffs=PlayerStates.BuffsOf(player);
        var rows=new List<EffectSample>(Math.Min(buffs.Count,40));
        foreach(var buff in buffs)
        {
            if(buff.Id==0||Category(buff.Slot) is not {} slot||!mask.Has(slot))continue;
            int seconds=buff.Remaining is {} time && time.TotalSeconds<int.MaxValue?
                (int)Math.Ceiling(Math.Max(0,time.TotalSeconds)):-1;
            if(seconds!=0)rows.Add(new(slot,buff.Id,seconds,Math.Max(0,buff.Level)));
            if(rows.Count==40)break;
        }
        return rows.ToArray();
    }
    internal static EffectSample Decode(ref NetReader r,ulong allowed)
    {
        var row=new EffectSample((Slot)r.Byte(),r.UInt32(),r.Int32(),r.Int32());
        if(row.Slot is <Slot.Food or >Slot.Penalties||!allowed.Has(row.Slot)||row.Id==0||row.Seconds< -1||row.Level<0)
            throw new InvalidDataException("Invalid effect");
        return row;
    }
    internal void Encode(NetWriter writer)=>writer.Byte((byte)Slot).UInt32(Id).Int32(Seconds).Int32(Level);
}
internal static class Effects
{
    internal static Readout[] Rows(EffectSample[] snapshot,Slot field,EffectOptions options,long now,
        Func<uint,string> nameOf)
    {
        var values=new List<(EffectSample Sample,string Name)>();
        int occupied=0;
        foreach(var row in snapshot)
        {
            if(row.Slot!=field||row.Seconds==0)continue;
            occupied++;
            if(options.TimedOnly && row.Seconds<0)continue;
            string name=nameOf(row.Id);
            if(options.Match.Length==0||name.Contains(options.Match,StringComparison.OrdinalIgnoreCase))values.Add((row,name));
        }
        values.Sort((a,b)=>
        {
            int c=options.Sort switch
            {
                EffectSort.Level=>b.Sample.Level.CompareTo(a.Sample.Level),
                EffectSort.Name=>0,
                _=>(a.Sample.Seconds<0?int.MaxValue:a.Sample.Seconds).CompareTo(b.Sample.Seconds<0?int.MaxValue:b.Sample.Seconds)
            };
            if(c==0)c=string.Compare(a.Name,b.Name,StringComparison.OrdinalIgnoreCase);
            return c!=0?c:a.Sample.Id.CompareTo(b.Sample.Id);
        });
        int shown=Math.Min(options.Rows,values.Count);
        var result=new Readout[shown];
        for(int i=0;i<shown;i++)
        {
            var (sample,name)=values[i];
            var level=options.Levels && sample.Level>0?"Lv "+sample.Level+"   ":"";
            string timer=sample.Seconds<0?"—":options.Format(sample.Seconds);
            var extra=i==shown-1&&values.Count>shown?"  +"+(values.Count-shown):"";
            string display=name+extra;
            if(field==Slot.Food&&i==0)name=occupied+" active • "+name;
            result[i]=new(name+extra,level+timer,Until:sample.Seconds<0?long.MaxValue:now+1000L*sample.Seconds,
                Alert:sample.Seconds>0&&sample.Seconds<=options.Seconds){Compact=display,Timer=timer,Rank=level.Length==0?null:level.TrimEnd()};
        }
        return result;
    }
}

internal sealed partial class PlayerFeed
{
    private readonly Readout[][] _effects=[[],[],[],[]];
    private volatile bool _covered;
    internal bool EffectsComplete(long now,int max)
    {
        if(!_covered||_rowExpiry<=now||!_shown||_session!=Client.ClientWorldSession)return false;
        for(int i=0;i<4;i++)
        {
            var rows=Volatile.Read(ref _effects[i]);
            if(rows.Length>max)return false;
            foreach(var row in rows)if(row.Until<=now)return false;
        }
        return true;
    }
    partial void ClearExtended()
    {
        _covered=false;
        for(int i=0;i<_effects.Length;i++)Volatile.Write(ref _effects[i],[]);
    }
    private void UpdateEffects(OwnReply reply,long now)
    {
        _covered=false;int visible=0;
        for(int n=0;n<_effects.Length;n++)
        {
            var id=(Slot)((int)Slot.Food+n);
            Readout[] display=[];
            if(reply.Allowed.Has(id)&&reply.Effects is {Length:>0} data&&_view!=null)
                display=Effects.Rows(data,id,_view[(int)id].Timers??EffectOptions.Default,now,
                    static id=>new BuffId(id).DisplayName);
            visible+=display.Length;
            Volatile.Write(ref _effects[n],display);
        }
        _covered=(reply.Allowed&Demand.Effects)==Demand.Effects&&reply.Effects is {Length:>0 and <40} all&&visible==all.Length;
    }
    internal Readout[] Listing(Slot slot,long now)
    {
        if(!_shown||now-Volatile.Read(ref _lastStep)>1100||now>=Volatile.Read(ref _rowExpiry)||_session!=Client.ClientWorldSession)return [];
        return Volatile.Read(ref _effects[(int)slot-(int)Slot.Food]);
    }
    partial void Extend(ulong mask,EntityId self,PlayerSnapshot? snapshot,long now,bool slow)
    {
        var s=snapshot;
        if((mask&Demand.Survival)==0)return;
        bool Is(PlayerStateId state)=>s?.Check(state)==true;
        if(mask.Has(Slot.Gliding))
            Put(Slot.Gliding,Is(PlayerStateId.HangGliding)?Readout.Meter("Gliding stamina",s?.Stamina,s?.StaminaMax):null);
        if(!slow)return;
        if(mask.Has(Slot.Shroud))
        {
            var o=_view![(int)Slot.Shroud].Timers??EffectOptions.Default;
            Put(Slot.Shroud,Is(PlayerStateId.InFog)&&s?.ShroudTimeLeft is {} left?
                ShroudClock((int)left.TotalSeconds,s.ShroudResistanceMax,o):null);
        }
        if(mask.Has(Slot.Breath))
        {
            bool underwater=Is(PlayerStateId.UnderWater)||Is(PlayerStateId.LocomotionDiving);
            Put(Slot.Breath,underwater||s?.Oxygen<s?.OxygenMax?Readout.Meter("Oxygen (s)",s?.Oxygen,s?.OxygenMax):null);
        }
        if(mask.Has(Slot.Climate))
        {
            string thermal=Is(PlayerStateId.Freezing)?"Freezing":Is(PlayerStateId.Cold)?"Cold":Is(PlayerStateId.Warm)?"Warm":"";
            string wet=Is(PlayerStateId.Soaked)?"Soaked":Is(PlayerStateId.Wet)?"Wet":"";
            string label=thermal.Length==0?wet:wet.Length==0?thermal:thermal+" • "+wet;
            Put(Slot.Climate,label.Length==0?null:Readout.Meter(label+" • Heat",s?.BodyHeat,s?.BodyHeatMax)??new("Conditions",label));
        }
        if(mask.Has(Slot.Shelter))
        {
            bool roof=Is(PlayerStateId.Sheltered);
            bool atBase=Is(PlayerStateId.InBase);
            string place=roof&&atBase?"Sheltered at base":atBase?"At base":"Sheltered";
            Put(Slot.Shelter,roof||atBase?new(place,s?.Comfort is {} c?"Comfort "+c:"—"):null);
        }
        if(mask.Has(Slot.Environment))
            Put(Slot.Environment,s?.WaterDepth is >0 and var depth?new("Water depth",$"{depth:0.0} m"):null);
    }
    internal static Readout ShroudClock(int seconds,int? capacity,EffectOptions o)=>new("In Shroud",o.Format(seconds),
        capacity>0?Math.Clamp((float)seconds/capacity.Value,0,1):-1,Alert:o.Seconds>0&&seconds<=o.Seconds);
}
