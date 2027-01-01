using System.Text.Json;
using EmbervaleReforged;
using Kiln;

internal static class NativeEnhancementChecks
{
    private sealed record Definition(uint Id,NativeEquipmentDefinition Item,int Expected,bool Vanilla);
    private sealed record Fixture(NativeWorkshopFilter[] Workshops,Definition[] Definitions);

    private static void Check(bool ok,string description)
    {
        if (!ok) throw new Exception(description);
    }

    internal static void Run(ForgeView view,ForgeGear vanilla,WorkshopQuote shop)
    {
        if (Environment.GetEnvironmentVariable("REFORGED_EQUIPMENT_FIXTURE") is { Length:>0 } path)
        {
            var fixture=JsonSerializer.Deserialize<Fixture>(File.ReadAllText(path))!;
            var vanillaRows=fixture.Definitions.Where(row=>row.Vanilla).Select(row=>row.Id).ToHashSet();
            Check(vanillaRows.SetEquals(WorkshopCatalog.Craftsmen.Keys),"All 1,252 vanilla entries are present.");
            foreach (var row in fixture.Definitions)
            {
                Check(row.Item.Craftsmen(fixture.Workshops)==row.Expected,$"Native workshop parity for {row.Id:X8}");
                Check(WorkshopCatalog.Craftsmen.GetValueOrDefault(row.Id)==(row.Vanilla ? row.Expected : 0),
                    $"Published baseline control {row.Id:X8}");
            }
            Console.WriteLine($"PASS native rule parity for {vanillaRows.Count} vanilla and {fixture.Definitions.Length-vanillaRows.Count} current mod definitions");
        }

        var warrior=new NativeWorkshopFilter(1,1<<1 | 1<<2,1<<2,1<<1);
        var ranger=new NativeWorkshopFilter(2,1<<1 | 1<<2,1<<4,1<<3);
        var researcher=new NativeWorkshopFilter(4,1<<1 | 1<<2,1<<5,1<<2);
        NativeWorkshopFilter[] workshops=[warrior,ranger,researcher];
        var accessory=new NativeEquipmentDefinition(1,false,null,1,false,15);
        Check(accessory.Craftsmen(workshops)==1 && (accessory with {Alignment=3}).Craftsmen(workshops)==2 &&
            (accessory with {Alignment=2}).Craftsmen(workshops)==4 && (accessory with {Unaligned=true}).Craftsmen(workshops)==7,
            "Generic equipment, all three alignments and multiple legitimate artisans");
        Check((accessory with {Weapon=true,Category=2,WeaponType=2}).Craftsmen(workshops)==1 &&
            (accessory with {Weapon=true,Category=2,WeaponType=4}).Craftsmen(workshops)==0 &&
            (accessory with {Weapon=true,Category=2}).Craftsmen(workshops)==0 &&
            (accessory with {Category=9}).Craftsmen(workshops)==0 &&
            (accessory with {Alignment=33}).Craftsmen(workshops)==0 &&
            (accessory with {PerkMask=0}).Craftsmen(workshops)==0,"Invalid category, alignment, track and missing or wrong weapon subtype");
        Check(accessory.Inspect(true,true,true,20,4,0,15,1)==EnhancementInspection.UnqualifiedPayment &&
            accessory.Inspect(true,true,true,23,4,3,15,1)==EnhancementInspection.UnqualifiedPayment,
            "Fresh and repaired instances have readable ranks, but still require payment qualification");
        Check(accessory.Inspect(true,false,true,20,4,0,15,1)==EnhancementInspection.MissingLevel &&
            accessory.Inspect(true,true,false,20,4,0,15,1)==EnhancementInspection.MissingTrack &&
            accessory.Inspect(true,true,true,20,4,0,7,1)==EnhancementInspection.MissingTrack &&
            accessory.Inspect(true,true,true,20,4,0,15,null)==EnhancementInspection.Refreshing &&
            accessory.Inspect(false,true,true,20,4,0,15,1)==EnhancementInspection.WrongLocation,
            "Legacy missing Level, missing/incomplete perk component, refreshing content, and storage refusal");

        var custom=vanilla with {Key=new(999,14,0xc0ffee),Group=GearGroup.Other,Equipped=false,
            Inspectable=false,HasSocket=false,Inspection=EnhancementInspection.UnqualifiedPayment,Workshops=1,Slots=4,Unlocked=0};
        var twin=custom with {Key=custom.Key with { Serial=15 }};
        var bench=view with {Gear=[custom,twin],Workshop=shop};
        Check(bench.Eligible(custom,ForgeAction.Enhance,false) && !bench.Eligible(custom,ForgeAction.Enhance,true) &&
            !bench.Eligible(custom,ForgeAction.Rarity,false,true) && !bench.Eligible(custom,ForgeAction.Reforge,false,true) &&
            !bench.Eligible(custom,ForgeAction.Socket,false,true),"Custom row appears for Enhance in All/Other only and cannot be affordable");
        Check(shop.Reason(custom with {Unlocked=4},ForgeAction.Enhance).Contains("unlocked") &&
            (shop with {Rescued=2}).Reason(custom,ForgeAction.Enhance).Contains("Blacksmith") &&
            bench.Eligible(custom with {Inspection=EnhancementInspection.MissingLevel},ForgeAction.Enhance,false,true) &&
            !bench.Eligible(custom with {Inspection=EnhancementInspection.MissingLevel},ForgeAction.Enhance,false),
            "Maximum rank, missing rescue and Show ineligible reasons");

        var request=new ForgeRequest(bench.Token,0,ForgeAction.Enhance,1,bench.Visit);
        var transitions=new[]{custom with {Key=twin.Key},custom with {Equipped=true},custom with {Unlocked=1},
            custom with {Inspection=EnhancementInspection.WrongLocation},custom with {Inspection=EnhancementInspection.Refreshing}};
        foreach (var next in transitions)
            Check(!bench.Remap(bench with {Gear=[next],Token=Guid.NewGuid()},request,out _),"Inspection cannot remap into a purchase after an inventory change");
        var state=new BenchState();
        state.Accept(bench);
        state.Activate(new(BenchCommand.Enhance),1,0);
        for (int n=0;n<8;n++)
            Check(state.Activate(new(BenchCommand.Review),1,n)==null && state.Activate(new(BenchCommand.Confirm),1,n)==null,
                "Repeated inspection never emits an enhancement order");
        foreach (float factor in new[]{.6f,1f,1.4f})
        foreach (var group in new[]{GearGroup.Weapons,GearGroup.Armor,GearGroup.Rings})
        foreach (int baseLevel in new[]{8,20,40})
        foreach (int rank in new[]{0,2,4})
        foreach (var rarity in new[]{ItemRarity.Common,ItemRarity.Epic,ItemRarity.Legendary})
        {
            int slots=(int)rarity+1;
            if (rank>=slots) continue;
            var priced=shop with {Rates=shop.Rates! with {Factor=factor}};
            var stock=vanilla with {Group=group,Level=baseLevel+rank,Unlocked=rank,Slots=slots,Rarity=rarity};
            Check(priced.Enhance(stock,rank+1).All(c=>c.Needed>0) && priced.Enhance(stock,rank+1).Length>0 &&
                priced.Enhance(stock with {Inspection=EnhancementInspection.UnqualifiedPayment},rank+1).Length==0,
                "Existing price path preserved; no group fallback price for inspected equipment");
        }
        var reduced=shop.Rates! with {Factor=.6f};
        Check(reduced.Price(GearGroup.Weapons,20,3,true)==(152,19) &&
            reduced.Price(GearGroup.Armor,20,3,true)==(112,14) && reduced.Price(GearGroup.Rings,20,3,true)==(80,10) &&
            reduced.Price(GearGroup.Armor,8,0,false)==(50,0) && reduced.Price(GearGroup.Rings,40,2,false)==(187,0),
            "Existing native rounding controls at perkCostFactor 0.6, including Legendary Rune conversion");
        Check(shop.Enhance(custom,1).Length==0 && !shop.Payable(custom,ForgeAction.Enhance,1) &&
            !(shop with {Rates=null}).Payable(vanilla,ForgeAction.Enhance,vanilla.Unlocked+1),
            "Price unavailable always prevents submission");
        Console.WriteLine("PASS native equipment inspection, legacy/wrong-holder states, operation isolation and unpaid review controls");
    }
}
