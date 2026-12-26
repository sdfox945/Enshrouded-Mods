using Kiln;
using Kiln.Testing;

namespace EmbervaleHud;
public static class StatusChecks
{
    private static void Check(bool ok,string test)
    {
        if(!ok)throw new InvalidOperationException(test);
    }
    [KilnTest]
    public static void StatusTimers()
    {
        var cfg=Config.All.OfType<ModConfig<AdditionalAccess>>().Single();
        Check(!cfg.Value.Effects&&PersonalAuthority.Filter(Demand.Effects,cfg.Value)==0,"private by default");
        var window=new AccessWindow(cfg);
        try
        {
            window.Change("on-personaleffects");
            Check(PersonalAuthority.Filter(ulong.MaxValue,cfg.Value)==Demand.Effects,"only self effects");
        }
        finally{window.Change("off-personaleffects");}
        Check(!cfg.Value.Effects,"permission revoked");
        Check(EffectSample.Category("TerrainDebuff")==Slot.Penalties&&EffectSample.Category("Personal")==null,"known slots only");
        var samples=new EffectSample[]{new(Slot.Food,1,867,1),new(Slot.Food,2,20,4),new(Slot.Food,3,-1,0),new(Slot.Rested,4,78,0)};
        static string Name(uint id)=>id==1?"Apple":id==2?"Soup":"Meal";
        var rows=Effects.Rows(samples,Slot.Food,new(),1000,Name);
        Check(rows.Length==3&&rows[0].Label.Contains("3 active")&&rows[0].Value.Contains("Lv 4")&&rows[0].Alert&&rows[0].Until==21000,"occupancy and expiry");
        Check(rows[1].Value.Contains("14:27")&&rows[2].Value=="—","reported duration and unknown time");
        Check(Effects.Rows(samples,Slot.Food,new(Match:"SOUP",Levels:false,Timer:TimeStyle.Seconds),1000,Name).Single().Value=="20 s","filter, seconds");
        Check(Effects.Rows(samples,Slot.Food,new(Sort:EffectSort.Name,TimedOnly:true),1000,Name).First().Label.Contains("Apple"),"name sort");
        Check(Effects.Rows(samples,Slot.Food,new(Sort:EffectSort.Level,Rows:1),1000,Name).Single().Label.Contains("+2"),"bounded rows");
        Check(PlayerFeed.ShroudClock(31,180,new()).Alert==false&&PlayerFeed.ShroudClock(30,180,new()).Alert,"Shroud threshold");
        Check(new EffectOptions(Timer:TimeStyle.Brief).Format(3780)=="1h 3m","long durations");
        Check(!new EffectOptions(Match:"\n").Valid()&&!new EffectOptions(Rows:6).Valid(),"preferences validation");
        var packet=new OwnReply(42,1,Demand.Effects,[],Enumerable.Repeat(samples[0],40).ToArray());
        var writer=new NetWriter();packet.Encode(writer);
        var reader=new NetReader(writer.WrittenSpan);
        Check(writer.Length<=1024&&OwnReply.Decode(ref reader).Effects!.Length==40,"full status budget");
        foreach(var malformed in new[]{packet with {Allowed=0},packet with {Effects=[new(Slot.Food,1,-2,1)]},
            packet with {Effects=Enumerable.Repeat(samples[0],41).ToArray()}})
        {
            writer=new NetWriter();malformed.Encode(writer);reader=new NetReader(writer.WrittenSpan);
            try{OwnReply.Decode(ref reader);throw new Exception("malformed status accepted");}catch(InvalidDataException){}
        }
    }
}
