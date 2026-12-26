using Kiln;
using Kiln.Testing;
namespace EmbervaleHud;
public static class FantasyChecks
{
    [KilnTest]
    public static void ObservationIsBounded()
    {
        var obs=new PlayerFeed.Observation(new EntityId(9903),new EntityId(1),3,Slot.Station,
            new Readout("Selected • Bonemeal","In progress"),1000,61000,60);
        if(obs.Recall(999)!=null || obs.Recall(91001)!=null ||
           obs.Recall(31000) is not {Fraction:.5f,Value:"Est. 0:30"} ||
           obs.Recall(61000)?.Value!="Check station" ||
           (obs with {End=0}).Recall(5000)?.Value!="Seen • In progress")
           throw new InvalidOperationException("Production estimate must expire without claiming completion");
    }
    [KilnTest]
    public static void FrameContract()
    {
        var reply=new FrameReply(8,4,"Åsa",22,51,false);
        var writer=new NetWriter();reply.Encode(writer);
        var reader=new NetReader(writer.WrittenSpan);
        if(FrameReply.Decode(ref reader)!=reply || new FrameQuery(0,1,4).Valid ||
           new AdditionalAccess().Frame||!(new FrameStyle()).Valid()||new FrameStyle(Bits:64).Valid()||
           new EffectOptions(Joined:8).Valid()||new FrameStyle(Width:501).Valid())
            throw new InvalidOperationException("Identity and display policy");
    }
    [KilnTest]
    public static void PickupBatches()
    {
        var q=new PendingGains();
        q.Push(new(1,2,0));q.Push(new(2,4,0));q.Push(new(1,7,0));
        var first=q.Take();
        if(first.Length!=2||first[1].Amount!=9||q.Take().Length!=0)throw new Exception("Mixed pickups");
        var w=new NetWriter();new GainBatch(31,5,true,first).Encode(w);var reader=new NetReader(w.WrittenSpan);
        if(!GainBatch.Decode(ref reader).Items.SequenceEqual(first))throw new Exception("Receipt codec");
        var list=new GainList();var opts=new GainStyle(Seconds:3,Limit:2);
        list.Append(first,opts,100,i=>i.ToString());
        var rows=list.Append([new(1,1,2)],opts,200,i=>i.ToString());
        if(rows.Length!=2||rows[0].Amount!=10||rows[0].Until!=3200)throw new Exception("Renewal");
        if(list.Append([new(1,2,0)],opts,3300,i=>i.ToString()) is not [{Amount:2}])throw new Exception("Expiry");
        for(uint i=1;i<=40;i++)q.Push(new(i,1,0));
        if(q.Take().Length!=16||new GainStyle(Limit:6).Valid())throw new Exception("Bounds");
    }
    [KilnTest]
    public static void FantasyPolicies()
    {
        var w=new NetWriter();
        new GainBatch(11,9,true,[new(7,2,1),new(7,5,1)]).Encode(w);
        var r=new NetReader(w.WrittenSpan);
        try{GainBatch.Decode(ref r);throw new Exception("Repeated source");}catch(InvalidDataException){}
        var options=new GainStyle(OnlyWorld:true);
        var list=new GainList();
        var world=(int)ReceivedKind.World;
        var rows=list.Append([new(7,1,world+1),new(7,3,world)],options,55,i=>i.ToString());
        if(rows is not [{Amount:3}]||new PackStyle(4).Valid()||new CombatOptions(Sort:3).Valid())throw new Exception("Filter or limits");
        var settings=Config.All.OfType<ModConfig<AdditionalAccess>>().Single();
        var page=new AccessWindow(settings);
        if(settings.Value.Frame)throw new Exception("Frame default");
        try
        {
            page.Change("on-personalframe");
            if(!settings.Value.Frame||settings.Value.Receipts||settings.Value.Progression)throw new Exception("Authority separation");
        }
        finally{page.Change("off-personalframe");}
        foreach(var p in Presets.All.Skip(7))
        {
            if(p.Design.Hidden(0)||!p.Design.Hidden(1)||!p.Design.Hidden((int)Slot.Statistics)||p.Design.Live||
                p.Design.Resources.Frame is not {NativeVitals:false,NativeBuffs:false})throw new Exception("Unsafe preset");
        }
        if(Readout.Meter("Health",100,null) is not {Fraction:<0}||Readout.Meter("Health",17,0)?.Value!="17")throw new Exception("No invented maximum");
    }
}
