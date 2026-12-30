using System.Text.Json.Nodes;
using EmbervaleReforged;
using Kiln;

internal static class Dev3Checks
{
    private static void Check(bool valid,string description)
    {
        if (!valid) throw new Exception(description);
    }

    public static void Run(WorkshopQuote stock,ForgeView view,ForgeGear bare,ForgeGear carrier,GemEntry bag,GemEntry chest)
    {
        var cells=new Dictionary<string,double> {
            ["unlockCost.seed"]=8,["unlockCost.creep"]=.15,["unlockCost.weapons"]=1,
            ["unlockCost.armor"]=.75,["unlockCost.rings"]=.5,["unlockCost.advanced"]=8,
            ["unlockCost.advancedFrom"]=4,["salvage.start"]=5,["salvage.end"]=20
        };
        var settings=new CrucibleSettings();
        var staff=bare with { Name="Hopeful Glimmer",Kind="Ranged weapon",Rarity=ItemRarity.Legendary,
            Level=30,Unlocked=0,Slots=5,Workshops=4,LevelCap=30,NativeMax=55,OpenMask=0 };
        var six=stock with { Known=7,Rescued=4,Rates=Rates.Read(k=>cells[k],.6),
            Rune=stock.Rune with { Held=1400,Stored=1390 },
            Progress=GemProgression.Create(settings,6,6,7,4) };
        var staffView=view with { Gear=[staff],Workshop=six,Character=49,Flame=6 };
        Check(staffView.Eligible(staff,ForgeAction.Enhance,false) && six.Payable(staff,ForgeAction.Enhance,5),"Hopeful Glimmer eligible at base cap");
        var enhancement=six.Enhance(staff,5);
        Check(enhancement.Select(c=>c.Needed).SequenceEqual(new[]{1364,73}) &&
            six.Enhance(staff,1).Single().Needed==247,"world .6 calculation over five native unlocks");
        Check(Rates.Read(k=>cells[k],1).Price(GearGroup.Weapons,30,0,true)==(418,0),"standard world price");
        Check(Rates.Read(k=>cells[k],2).Price(GearGroup.Shields,30,0,true)==(836,0),"configurable cost and shield scale");
        foreach (int artisan in new[]{1,2,4})
            Check((six with { Rescued=artisan }).Reason(staff with { Workshops=artisan },ForgeAction.Enhance)=="","craftsman eligibility");
        foreach (string missing in cells.Keys)
        {
            try { Rates.Read(k=>k==missing ? throw new KeyNotFoundException(k) : cells[k],.6); throw new Exception("Expected missing "+missing); }
            catch (KeyNotFoundException error) { Check(error.Message==missing,"diagnostic source field"); }
        }
        try { WorkshopNumbers.Number("Settings.perkCostFactor",null); throw new Exception("Expected missing setting"); }
        catch (InvalidCastException) {}
        try { WorkshopNumbers.Checked("gemSalvage",double.NaN); throw new Exception("Expected invalid salvage"); }
        catch (ArgumentException) {}
        Check((six with {Salvage=null}).Payable(staff,ForgeAction.Enhance,5),"independent Rune pricing");
        Check(!(six with {Rates=null}).Payable(staff,ForgeAction.Enhance,1) && six.Payable(staff,ForgeAction.Enhance,1),"pricing recovers on next quote");
        Check(!(six with {Rune=six.Rune with {Held=0}}).Payable(staff,ForgeAction.Enhance,1) &&
            !(six with {Legendary=six.Legendary with {Held=0}}).Payable(staff,ForgeAction.Enhance,5),"each Rune grade required");

        var funds=six.Essences.Select(c=>c with {Held=2000,Stored=1950}).ToArray();
        var shop=six with { Essences=funds };
        var socket=carrier with {GemLevel=15};
        int[] stepCosts=[120,128,136,144,152,127,133];
        Check(Enumerable.Range(15,7).Select(l=>shop.UpgradeStep(l).Needed).SequenceEqual(stepCosts),
            "live per-level receipt prices");
        Check(shop.UpgradeCosts(socket,22).Select(c=>c.Needed).SequenceEqual(new[]{680,260}),
            "grade III 680 and grade IV 260");
        Check(shop.Maximum(socket)==30 && shop.Maximum(socket with {GemLimit=19})==19 &&
            shop.Maximum(socket with {GemLevel=30})==30,"effective and individual caps");
        Check(shop.Payable(socket,ForgeAction.Improve,22) && !shop.Payable(socket,ForgeAction.Improve,31),"complete affordability and max target");
        var limited=shop with {Essences=funds.Select(c=>c.Item==GemProgression.EssenceIds[3] ? c with {Held=127} : c).ToArray()};
        Check(limited.AffordableTarget(socket)==21 && !limited.Payable(socket,ForgeAction.Improve,22),"affordable stops at first missing consecutive grade");
        var longPlan=shop with {Progress=GemProgression.Create(settings,10,10,7,7)};
        Check(longPlan.UpgradeCosts(socket with {GemLevel=9},50).Length==7 &&
            longPlan.UpgradeCosts(socket with {GemLevel=34},36).Single().Needed==longPlan.UpgradeStep(34).Needed+longPlan.UpgradeStep(35).Needed &&
            longPlan.Progress.Profile(34,ForgeAction.Improve).Cap==35 &&
            longPlan.Progress.Profile(35,ForgeAction.Improve).Cap==40,"all grade transitions and both grade V profiles");
        GemSequenceChecks.Run(longPlan,shop,socket,bag.Display(),chest.Display());
        for (int failure=0;failure<7;failure++)
        {
            var receipt=new GemUpgradeReceipt(15,22,"Gem");
            for (int step=0;step<failure;step++)
            {
                var c=shop.UpgradeStep(15+step);
                Check(receipt.Record(15+step,16+step,c.Item,c.Needed,c),"count successful native receipt");
            }
            var expected=shop.UpgradeStep(15+failure);
            Check(!receipt.Record(15+failure,16+failure,expected.Item,expected.Needed+1,expected) &&
                  !receipt.Record(14+failure,15+failure,expected.Item,expected.Needed,expected) &&
                  receipt.Level==15+failure,"mismatched or stale native result cannot advance");
            if (failure>0) Check(receipt.Summary("Storage changed.").Contains($"{failure}/7 complete"),"partial acknowledgment");
        }

        foreach (var (name,level,stored,amount,band) in new[]{
            ("Gem of Skulls",10,false,65,0),("Gem of Puncturing",9,true,59,0),
            ("Gem of Retaliation",15,true,73,1)})
        {
            var gem=(bag with {Name=name,Level=level,Stored=stored}).Display();
            var xi=shop with {Progress=GemProgression.Create(settings,11,10,7,7)};
            Check((shop with {Rates=null}).Payable(gem,ForgeAction.Recycle,0) && shop.Yield(level)==amount &&
                xi.Yield(level)==amount && shop.Material(level).Item==GemProgression.EssenceIds[band],
                "verified stock yield model, price domains and XI parity "+name);
            Check(!(shop with {Salvage=null}).Payable(gem,ForgeAction.Recycle,0) &&
                (shop with {Salvage=0}).Reason(gem,ForgeAction.Recycle).Contains("no Essence"),"missing vs zero return");
        }
        Check(!(shop with {Salvage=null}).Payable(socket,ForgeAction.Improve,16) &&
            !(shop with {Salvage=1}).Payable(socket,ForgeAction.Improve,16) &&
            (shop with {Salvage=null}).Payable(socket,ForgeAction.Extract,0),"independent extraction and no unverified salvage profit");

        var saved=JsonNode.Parse("""{"gearBenchScale":125,"other":7}""")!.AsObject();
        var preferences=PurchasePreferences.Read(saved);
        Check(preferences.Confirms(ForgeAction.Recycle,0) && !preferences.Confirms(ForgeAction.Extract,0) &&
            !preferences.InventoryOnly,"defaults preserve legacy config");
        foreach (var option in PurchasePreferences.Options)
        {
            Check(preferences.With(option.Action,false).Confirms(option.Action,0)==false &&
                preferences.With(option.Action,true).Confirms(option.Action,0),"personal toggle");
        }
        var personal=preferences with { Mask=0,InventoryOnly=true };
        personal.Write(saved);
        Check(PurchasePreferences.Read(saved)==personal && PurchasePreferences.Default!=personal &&
            personal.Confirms(ForgeAction.Station,11) && !personal.Confirms(ForgeAction.Station,10) &&
            saved["gearBenchScale"]!.GetValue<int>()==125 && saved["other"]!.GetValue<int>()==7,"persistence, independence and permanent fusion");
        var pack=new BenchState();
        var updated=view with { Workshop=shop with {Gems=[bag,chest]},Gear=[bare,socket,bag.Display(),chest.Display()],
            Token=Guid.NewGuid(),Visit=Guid.NewGuid() };
        pack.Accept(updated);
        pack.Activate(new(BenchCommand.Gems),1,1);
        pack.Activate(new(BenchCommand.NextGem),1,2);
        Check(pack.Target==1,"chest candidate before filter");
        pack.Activate(new(BenchCommand.Review),1,3);
        pack.Preferences(personal);
        Check(!pack.Reviewing && pack.Target==0 && pack.GemCandidate(false)==0,"inventory filter clears hidden chest review");
        pack.Activate(new(BenchCommand.NextGem),1,4);
        Check(pack.Target==0,"no stale hidden candidate after cycling");
        pack.Activate(new(BenchCommand.GemMode,(int)ForgeAction.Improve),1,5);
        Check(pack.Rows.All(i=>updated.Gear[i].Key!=chest.Key) && pack.Rows.Any(i=>updated.Gear[i].Key==socket.Key),
            "chest loose gems hidden, owned carrier retained");
        pack.Activate(new(BenchCommand.Item,1),1,6);
        pack.Activate(new(BenchCommand.More),6,7);
        var request=pack.Activate(new(BenchCommand.Review),1,8);
        Check(request is {Action:ForgeAction.Improve,Target:22} && pack.Waiting &&
            pack.Activate(new(BenchCommand.Review),1,9)==null,"single immediate request with chest-funded Essence");
        pack.UpdateProgress(new(updated.Token,updated.Visit,3,7));
        pack.UpdateProgress(new(updated.Token,Guid.NewGuid(),6,7));
        Check(pack.GemProgress?.Done==3,"stale progress ignored");
        var refresh=updated with {Open=false,Previous=updated.Token,Token=Guid.NewGuid(),Refresh=true};
        Check(pack.Accept(refresh) && pack.Waiting,"routine refresh keeps in-flight request locked");
        var reply=refresh with {Previous=refresh.Token,Token=Guid.NewGuid(),Refresh=false,
            Success=ForgeAction.Improve,Gear=[bare,socket with {GemLevel=22},bag.Display(),chest.Display()]};
        Check(pack.Accept(reply) && !pack.Waiting && pack.Feedback==ForgeAction.Improve &&
            pack.Target==23 && pack.InventoryOnly,"partial or complete receipt refreshes default and retains filter");
        Console.WriteLine("PASS dev.3 Hopeful Glimmer, pricing recovery, gem recycling, seven-step receipts, quote races, personal confirmations and inventory-only selection.");
    }
}
