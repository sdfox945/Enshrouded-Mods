using Kiln;
using EmbervaleReforged;
using System.Text.Json;

internal static class ProgressionChecks
{
    private static void Check(bool ok,string why)
    {
        if (!ok) throw new Exception(why);
    }

    public static void Run(ForgeProgress p,CrucibleSettings rules,Dictionary<string,uint> ids)
    {
        Check(Crucibles.Icon(5)==0xe47f8eb6 && Crucibles.Tier("loot-overhaul.ember-crucible.prop")==5,"legacy");
        Check(Crucibles.Tier(Crucibles.Template(1))==1 && rules.Tiers[0].Materials.Values.SequenceEqual(new[]{20,10,5,5}),"Primitive");
        for (int tier=1;tier<=10;tier++)
        {
            var station=p with {Tier=tier};
            Check(station.BaseLimit(50,10)==tier*5 && station.BaseLimit(50,1)==5,"earned tier and Flame constraint");
            Check(Crucibles.Tier(Crucibles.Template(tier))==tier && Crucibles.Icon(tier)!=0,"tier identity");
            for(int next=1;next<=10;next++)
                Check((station.StationReason(next,10)=="")==(next==tier+1),"strict order and terminal tier");
            if(tier<10) Check(station.StationReason(tier+1,tier)!="","flame gate");
        }
        Check((p with {Enabled=false}).BaseLimit(50,10)==50 && p.BaseLimit(50,10)==25,"disable and re-enable");
        Check((p with {RequireFlame=false}).BaseLimit(50,1)==25,"Flame bypass");
        int[] bars=[1,1,1,1,1,2,1,1,1,1], runes=[2,3,4,5,6,8,10,12,15,20], grades=[1,1,2,3,4,4,5,5,6,7];
        for (int n=1;n<=50;n++)
        {
            int i=(n-1)/5;
            Check(p.Required(n)==i+1 && p.Bands[i].Metal.Needed==bars[i] && p.Bands[i].Runes==runes[i],"band");
            for(int r=0;r<4;r++)
            {
                var cost=rules.Price(n,(ItemRarity)r);
                Check(cost.Metal==rules.Bands[i].Metal && cost.Essence==$"Material_T{grades[i]}_Fognest_Ressource" &&
                    cost.Count==new[]{2,3,5,8}[r] && cost.Units==new[]{5,10,20,40}[r],"rarity");
            }
        }
        var price=p.Reforge(13,23);
        Check(price.Select(c=>c.Needed).SequenceEqual(new[]{2,5,3,51}) &&
            price.Select(c=>c.Item).SequenceEqual(new[]{ids[CrucibleSettings.Copper],ids[CrucibleSettings.Bronze],ids[CrucibleSettings.Iron],ids[CrucibleSettings.Rune]}),"13–23");
        Check(p.Reforge(27,30).Select(c=>c.Needed).SequenceEqual(new[]{6,24}),"27–30");
        foreach(var multiplier in new[]{.1m,.5m,1m,1.35m,10m})
        {
            var plan=p with {Bands=p.Bands.Select(b=>b with {Metal=b.Metal with {Needed=CrucibleSettings.Scale(b.Metal.Needed,multiplier)},
                Runes=CrucibleSettings.Scale(b.Runes,multiplier)}).ToArray()};
            for(int a=1;a<50;a++)
            {
                var sum=new Dictionary<uint,int>();
                for(int b=a+1;b<=50;b++)
                {
                    foreach(var c in plan.Reforge(b-1,b)) sum[c.Item]=sum.GetValueOrDefault(c.Item)+c.Needed;
                    Check(plan.Reforge(a,b).All(c=>c.Needed>0 && sum[c.Item]==c.Needed),"bulk equals sequential");
                }
            }
        }
        var bag=new ForgeStock([new ForgeSource(1,1,ids.Values.ToDictionary(i=>i,_=>5000))],"",Guid.Empty);
        var rich=p with {Bands=p.Bands.Select(b=>b with {Metal=b.Metal with {Held=5000}}).ToArray(),Rune=p.Rune with {Held=5000}};
        var span=rich.Targets(1,50,bag);
        Check(span==(40,40) && rich.Reforge(1,41).Length==9 && rich.Reforge(40,50).Length==3,"intermediate target");
        var gear=new GearState(new(new(new(1),1),new(1)),new(1),ItemRarity.Legendary,ItemRarity.Rare,
            ItemRarity.Legendary,32,27,5,5,32,true,47,60,[]) {HasEnhancementSlots=true,TypeLevelMin=1,TypeLevelMax=55};
        var limits=ForgeRules.Evaluate(gear,GearGroup.Weapons,true,p with {Tier=6},40,6,true,true);
        Check(limits.Cap==30 && limits.Reforge=="" && limits.Upgrade.Contains("Legendary"),"level 32 at tier VI");
        var custom=p with {Tier=6,Tiers=p.Tiers.Select((t,i)=>i==5 ?
            t with {Name="Tempered Iron Crucible",Cap=28,Flame=7} : t).ToArray()};
        Check(custom.Current.Title=="Tempered Iron Ember Crucible" && custom.Required(29)==7 &&
            custom.FlameNeeded(28)==7 && custom.BaseLimit(43,6)==25 && custom.BaseLimit(43,7)==28 &&
            (custom with {Enabled=false}).BaseLimit(43,6)==30 &&
            (custom with {RequireFlame=false}).BaseLimit(43,1)==28,"custom station and independent Flame limits");
        Check(ForgeRules.Evaluate(gear,GearGroup.Weapons,true,custom,43,7,true,true).Cap+gear.Unlocked==33,
            "customized maximum uses live station and earned levels");
        var refused=ForgeRules.Evaluate(gear,GearGroup.Weapons,true,custom,43,7,false,false);
        Check(refused.Reforge.Length>0 && refused.LevelBlock=="" && refused.RarityBlock.Contains("Legendary"),
            "temporary refusal does not report a fixed weapon");
        string blocked=ForgeRules.Evaluate(gear,GearGroup.Weapons,true,p,14,2,true,true).Reforge;
        Check(blocked.Contains("tier VI") && blocked.Contains("Character level 28") && blocked.Contains("Flame Strength 6"),"all limits");
        Check(ForgeRules.Evaluate(gear with {TypeLevelMin=27,TypeLevelMax=27},GearGroup.Armor,false,p,40,6,true,true).Reforge.Contains("Fixed"),"fixed");
        foreach(Action<CrucibleSettings> breakIt in new Action<CrucibleSettings>[]{
            c=>c.Tiers=c.Tiers[..9],c=>c.Tiers[4]=c.Tiers[2],c=>c.Bands[2]=c.Bands[1],
            c=>c.Tiers[2].Materials.Add("unknown",1),c=>c.ReforgeMetal=0,c=>c.Rarity[0]=new(0,5)})
        {
            var config=new CrucibleSettings();
            breakIt(config);
            try { config.Validate(ids.ContainsKey); throw new Exception("accepted invalid configuration"); }
            catch (JsonException) { }
        }
        var locks=new StationLocks();
        var first=new EntityId(81);
        var second=new EntityId(82);
        Check(locks.TryEnter(first) && !locks.TryEnter(first) && locks.TryEnter(second),"competing upgrades on one and independent stations");
        var order=new StationOrder {From=5,Ticket=44};
        Check(!order.Settle(9,0,false) && !order.Ready(5,6),"refused payment");
        var unknown=JsonSerializer.Deserialize<StationOrder>(JsonSerializer.Serialize(order))!;
        Check(!unknown.Paid && !unknown.Ready(5,6),"uncertain order never confers progression");
        Check(order.Settle(0,35,true) && !order.Settle(0,35,true),"one paid marker");
        var restored=JsonSerializer.Deserialize<StationOrder>(JsonSerializer.Serialize(order))!;
        Check(restored.Id==order.Id && restored.Ready(5,6) && !restored.Ready(5,7) && !restored.Ready(6,7),
            "paid install after disconnect or failed placement, no skip or repeated transition");
        locks.Exit(first);
        Check(locks.TryEnter(first) && !new StationLocks().Contains(first),"world independence");
        Console.WriteLine("PASS ten station tiers, 200 rarity prices, 6125 sequential/bulk comparisons, typed limits, invalid schedules");
    }
}

