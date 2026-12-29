using Kiln;
using System.Text.Json;
using EmbervaleReforged;

internal static class GemProgressionChecks
{
    private static void Check(bool ok,string message)
    {
        if (!ok) throw new Exception(message);
    }

    public static void Run(WorkshopQuote shop,ForgeGear bare,ForgeGear occupied,ForgeProgress ten,ForgeProgress eleven)
    {
        var rules=new CrucibleSettings();
        for (int tier=1;tier<=11;tier++)
        for (int flame=1;flame<=10;flame++)
        {
            var limit=GemProgression.Create(rules,tier,flame,7,7);
            Check((limit.Lock.Length==0)==(tier>=2 && flame>=2),"unlock gate");
            Check(limit.Effective==(tier==1 ? 0 : Math.Min(tier,flame)*5),"capacity");
            var current=shop with {Progress=limit,Essences=shop.Essences.Select(c=>c with {Held=500}).ToArray()};
            var high=occupied with {GemLevel=55};
            Check(current.Payable(high,ForgeAction.Extract,0)==(limit.Lock.Length==0),"high-level recovery");
            Check(!current.Payable(high,ForgeAction.Recycle,0),"over-limit return");
            for (int level=1;level<=50;level++)
            {
                var gear=occupied with {GemLevel=level};
                bool allowed=limit.Lock.Length==0 && level<limit.Effective;
                Check(current.Payable(gear,ForgeAction.Improve,0)==allowed,$"next-level check {tier}/{flame} from {level}");
                Check(current.Payable(gear,ForgeAction.Recycle,0)==(limit.Lock.Length==0 && level<=limit.Effective),"salvage gate");
                if(!allowed) continue;
                var cost=current.Price(gear,ForgeAction.Improve,0).Single();
                var grade=(level+1) switch { <=10=>1,<=15=>2,<=20=>3,<=30=>4,<=40=>5,<=45=>6,_=>7 };
                uint[] ids=[1782638906,1323406480,3928746815,3561488499,3844432901,417655603,2135602472];
                Check(cost.Item==ids[grade-1] && cost.Needed>0,"Essence boundary");
                int previous=current.Material(level).Item==cost.Item ? current.Yield(level) : 0;
                Check(current.Yield(level+1)<=cost.Needed+previous,"upgrade cannot increase net salvage");
            }
        }
        foreach (int reduction in new[]{0,10,20,25,30,40})
        {
            var custom=new CrucibleSettings {GemDiscount=reduction};
            custom.Validate();
            var bench=shop with {Progress=GemProgression.Create(custom,11,10,7,7),
                Essences=shop.Essences.Select(c=>c with {Held=500}).ToArray()};
            for (int level=1;level<50;level++)
            {
                var gear=occupied with {GemLevel=level};
                Check(bench.Payable(gear,ForgeAction.Improve,0),"all supported native discounts");
                var price=bench.Price(gear,ForgeAction.Improve,0).Single();
                int credit=bench.Material(level).Item==price.Item ? bench.Yield(level) : 0;
                Check(bench.Yield(level+1)-credit<=price.Needed,"no profit with configured discount");
            }
        }
        var early=shop with {Progress=GemProgression.Create(rules,2,2,4,4)};
        Check(!early.Payable(bare,ForgeAction.Socket,0) && early.Payable(bare,ForgeAction.Socket,1),"insertion uses selected gem");
        Check(early.Selection(true)==1,"choose the affordable in-range gem");
        Check(GemProgression.Create(rules,11,6,7,7).Effective==30 && GemProgression.Create(rules,10,6,7,7).Effective==30,"imported station");
        Check(GemProgression.Create(rules,6,6,0,0).Lock.Contains("Waiting") &&
              GemProgression.Create(rules,6,6,7,3).Lock.Contains("Alchemist"),"unknown vs missing rescue");
        Check(GemProgression.Create(new(){RequireFlame=false,GemProgression=false},1,10,7,7).Lock.Length>0,"Primitive always locked");
        Check(GemProgression.Create(new(){GemForging=false},11,10,7,7).Lock.Length>0,"host disabled");
        var max=shop with {Progress=GemProgression.Create(rules,11,10,7,7)};
        Check(max.Payable(bare,ForgeAction.Socket,0) && max.Price(bare,ForgeAction.Socket,0).Length==0,"free insert");
        Check(max.Payable(occupied,ForgeAction.Extract,0) && max.Price(occupied,ForgeAction.Extract,0).Length==0,"free extract");
        Check(max.Yield(12)==shop.Yield(12) && max.Price(occupied,ForgeAction.Improve,0).Single().Needed==87,"gem discount");
        Check(max.Enhance(bare,5).All(c=>c.Standard>0 && c.Needed==CrucibleSettings.Reduced(c.Standard,20)),"both rune types");
        Check(ten.StationReason(11,10)=="" && ten.StationReason(11,9)!="" && eleven.StationReason(11,10)!="","fusion prerequisites");
        Check((ten with {Tier=9}).StationReason(11,10)!="" && ten.Fusion!=null,"no skipped tier");
        foreach(var bad in new[]{ten.Fusion! with {Researcher=false},ten.Fusion! with {Recipe=false},
            ten.Fusion! with {Enabled=false},ten.Fusion! with {Recipe=null}})
            Check((ten with {Fusion=bad}).StationReason(11,10)!="","fusion gate");
        Check(eleven.BaseLimit(60,10)==50 && eleven.BaseLimit(43,6)==30 && eleven.Required(50)==10,"mastery has no new band");
        Check(CrucibleSettings.Reduced(1,90)==1 && CrucibleSettings.Reduced(10,15)==9,"positive costs and half up");
        Check(eleven.Reforge(20,50).All(c=>c.Needed==CrucibleSettings.Reduced(c.Standard,20)),"aggregate discount");
        var intent=new StationOrder {From=10,Ticket=45};
        Check(!intent.Ready(10,11) && !intent.Settle(0,1,false) && intent.Settle(0,34,true),"ambiguous and exact");
        var restored=JsonSerializer.Deserialize<StationOrder>(JsonSerializer.Serialize(intent))!;
        Check(restored.Ready(10,11) && !restored.Ready(11,12) && !restored.Settle(0,34,true),"one paid fusion survives reload");
        var costs=ten.Tiers[10].Costs;
        var stock=new ForgeStock([new(2,4,new(){{CrucibleSettings.ForgeItem,1}}),
            new(3,5,costs.ToDictionary(c=>c.Item,c=>c.Needed)),new(4,6,costs.Skip(1).ToDictionary(c=>c.Item,c=>c.Needed))],"",Guid.NewGuid());
        Check(stock.ForFusion().Plan(costs).SequenceEqual(new uint[]{2,4}),"only carried forge with split stock");
        stock.Sources[0].Quantities.Clear();
        Check(stock.ForFusion().Plan(costs).Length==0,"shared forge never substitutes");
        var customBands=new CrucibleSettings {StationCost=1.5m,ReforgeMetal=.8m};
        var oldShape=new {customBands.Tiers,customBands.Bands,customBands.StationCost,customBands.ReforgeMetal};
        var legacy=JsonSerializer.Deserialize<CrucibleSettings>(JsonSerializer.Serialize(oldShape))!;
        Check(legacy.StationCost==1.5m && legacy.ReforgeMetal==.8m &&
            legacy.FusionBars==5 && legacy.FusionCores==3 && legacy.FusionEssence==25,"legacy prices and independent fusion");
        var oldIntent=JsonSerializer.Deserialize<StationOrder>("{\"From\":10,\"Ticket\":112,\"Paid\":false}")!;
        Check(!oldIntent.Ready(10,11),"ambiguous payment cannot complete");
        Check(ten.Tiers[10].Costs[0].Item==CrucibleSettings.ForgeItem && ten.Tiers[10].Costs[0].Needed==1,"one genuine forge");
        Check(Crucibles.Icon(11)==4084988159u && Crucibles.Tier("embervale-reforged.ember-crucible-11.prop")==11,
            "pickup reuses XI");
        legacy.Validate();
        Check(legacy.Tiers.Length==10 && legacy.GemMinimumTier==2 && legacy.FreeInsertion,"additive defaults");
        Console.WriteLine("PASS 110 station/world pairs, 5,500 gem levels, regional prices, over-limit recovery, free insertion, discounts, fusion eligibility, paid recovery and split sources");
    }
}
