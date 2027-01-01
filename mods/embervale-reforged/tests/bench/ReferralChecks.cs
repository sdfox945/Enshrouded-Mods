using System.Text.Json;
using Kiln;
using EmbervaleReforged;

internal static class ReferralChecks
{
    private static void Check(bool ok,string label)
    {
        if (!ok) throw new InvalidOperationException(label);
    }

    internal static void Run(ForgeView view,ForgeGear blade,string? export)
    {
        var shop=view.Workshop!;
        string[] Track(string item,string[] fallback)
        {
            if (Environment.GetEnvironmentVariable("REFORGED_EQUIPMENT_FIXTURE") is not { Length:>0 } file) return fallback;
            using var definitions=JsonDocument.Parse(File.ReadAllText(file));
            var entry=definitions.RootElement.GetProperty("Packages").EnumerateArray().SelectMany(p=>p.GetProperty("fixtures").EnumerateArray())
                .First(row=>row.GetProperty("label").GetString()==item);
            return entry.GetProperty("ranks").EnumerateArray().Select(rank=>
            {
                var name=rank.GetProperty("name").GetString();
                var value=rank.GetProperty("value").GetString();
                return name==null ? fallback[rank.GetProperty("index").GetInt32()] : string.IsNullOrEmpty(value) ? name : $"{value} {name}";
            }).ToArray();
        }
        var quiver=blade with { Key=new(701,1101,1362210235),Name="Ranger's Quiver",Kind="Equipment",Group=GearGroup.Other,
            Equipped=false,Rarity=ItemRarity.Rare,Level=32,Slots=3,Unlocked=2,OpenMask=3,HasSocket=false,
            Inspection=EnhancementInspection.UnqualifiedPayment,Workshops=2,Perks=["+3% Draw Time Reduction","+2% Arrow Conservation","+1% Bow Damage"] };
        var tome=quiver with {Key=new(702,1102,414861694),Name="Elementalist's Tome",Workshops=4,
            Perks=["+1% Staff Damage","+2% Spell Conservation","+1% Staff Damage"]};
        var guardian=quiver with {Key=new(703,1103,0x767beffe),Name="Guardian Lantern",Rarity=ItemRarity.Epic,Level=24,Slots=4,Unlocked=4,OpenMask=15,
            Workshops=1,Perks=Track("Guardian Lantern",["Reinforced Hearth","Heavy Plates","Tempered Glass","Bastion"])};
        var watch=guardian with {Key=new(704,1104,3835578741),Name="Watchveil Lantern",Rarity=ItemRarity.Legendary,Level=29,Slots=5,Unlocked=5,OpenMask=31,
            Perks=Track("Watchveil Lantern",["Reinforced Aegis","Sheltering Light","Vital Flame","Fortified Bastion","Last Stand"])};
        var longTome=tome with {Name="Elementalist's Tome of the Distant Storms and Unbroken Deep",PerkRefs=[null,null,"long.fixture"]};
        const string longText="While holding a staff, the next fully charged hit applies a lingering storm to nearby enemies. Its duration depends on your current equipment and changes while the effect is active.";
        var vanilla=blade with {Key=new(706,1106,1),Name="Emberblade",Perks=["+2 Cutting Damage","+3 Fire Damage","+4% Critical Chance","Durability","Mana Leech"]};
        (string Name,ForgeGear Item,WorkshopQuote Shop,string Expected,bool Show)[] cases = [
            ("ranger-quiver",quiver,shop,"Available at the Hunter",false),
            ("elementalist-tome",tome,shop,"Available at the Alchemist",false),
            ("guardian-complete",guardian,shop,EnhancementText.Complete,true),
            ("watchveil-complete",watch,shop,EnhancementText.Complete,true),
            ("vanilla-weapon",vanilla,shop,EnhancementText.Next,false),
            ("hunter-rescue",quiver,shop with {Rescued=1},"Rescue the Hunter",true),
            ("long-description",longTome,shop,"Available at the Alchemist",false),
            ("five-ranks",watch with {Unlocked=2,OpenMask=3,Level=26},shop,"Available at the Blacksmith",false),
        ];
        var rates=shop.Rates! with {Factor=.6f};
        foreach (var item in new[]{quiver,tome})
        {
            var arithmetic=rates.Price(GearGroup.Weapons,item.Level,item.Unlocked,false);
            Check(arithmetic==(274,0),"The known multiplier reproduces the reference NPC amount at verified factor 0.6");
            Check(shop.Enhance(item,item.Unlocked+1).Length==0,"Reference price never becomes a Crucible charge");
        }
        Check(shop.ReferralCraftsmen(quiver with {Workshops=7})==7 && (shop with {Rescued=4}).ReferralCraftsmen(quiver with {Workshops=7})==4,
            "Only rescued eligible craftsmen appear as available");
        Check(!view.Eligible(guardian,ForgeAction.Enhance,false) && !view.Eligible(watch,ForgeAction.Enhance,false) &&
            view.Eligible(watch,ForgeAction.Enhance,false,true),"Regression against fully enhanced referrals leaking into the default list");

        var negative=new TooltipValue(18,"Stamina use",-3,-3,"−3%",TooltipValueFormat.Percentage,true,false);
        var duration=new TooltipValue(21,"Duration",2500,2.5,"2.5s",TooltipValueFormat.Duration,false,false);
        var scaled=new TooltipValue(25,"Damage",123,123,"123",TooltipValueFormat.Normal,false,true);
        var details=EnhancementText.Perk("Measured effect",longText,[negative,duration,scaled])!;
        Check(details.Detail!.Contains("−3% Stamina use") && details.Detail.Contains("2.5s Duration") &&
            details.Detail.Contains("Damage") && !details.Detail.Contains("123"),"Per-perk signed, duration, multiple and contextual rows");
        var compiledPerkRow=new TooltipValue(0xc828d898,null,3,3,"+3%",TooltipValueFormat.Percentage,true,false);
        Check(EnhancementText.Perk("Draw Time Reduction",null,[compiledPerkRow])?.Summary=="+3% Draw Time Reduction" &&
            EnhancementText.Perk("Draw Time Reduction",null,[compiledPerkRow with {Label="Value"}])?.Summary=="+3% Draw Time Reduction",
            "The actual Kiln PerkBlock value row uses the authored name even without client localization");
        Check(EnhancementText.Perk("embervale-example:perk_unclear","…",[])==null &&
            EnhancementText.Clean("0x1234abcd")==null && EnhancementText.Clean("{Unresolved}")==null,
            "Unresolved identifiers, numbers and placeholders do not reach the panel");

        foreach (var scene in cases)
        foreach (var (width,height,scale) in new[]{(3840,2160,75),(3840,2160,100),(2560,1440,100),(1920,1080,100)})
        {
            var notes=new Dictionary<string,EnhancementPerkText> { ["long.fixture"]=new("A lingering storm",longText) };
            var start=view with {Open=true,Workshop=scene.Shop,Gear=[scene.Item],Perks=notes};
            var state=new BenchState();
            state.Accept(start);
            state.Activate(new(BenchCommand.Enhance),1,100);
            if (scene.Show) state.Activate(new(BenchCommand.Show),1,101);
            Check(state.Item?.Key==scene.Item.Key,"Expected selected item for "+scene.Name);
            var drawing=new BenchDrawing();
            var recorder=new Recorder();
            var port=BenchPort.Fit(width,height,scale);
            drawing.Draw(recorder,port,state,-1,-1,false,false,200);
            Check(recorder.Commands.Any(c=>Equals(c[0],"text") && ((string)c[2]).Contains(scene.Expected)),"Referral presentation "+scene.Name);
            Check(drawing.Controls.Any(c=>c.Control.Command==BenchCommand.Close),"Close remains accessible");
            if (scene.Item.Inspection!=EnhancementInspection.Existing)
            {
                Check(!drawing.Controls.Any(c=>c.Control.Command is BenchCommand.Review or BenchCommand.Confirm),"Referral banner has no hitbox");
                state.Preferences(PurchasePreferences.Default.With(ForgeAction.Enhance,false));
                Check(state.Activate(new(BenchCommand.Review),1,300)==null && state.Activate(new(BenchCommand.Confirm),1,301)==null,
                    "Referral stays unpaid with confirmation disabled");
            }
            foreach (var row in recorder.Commands.Where(c=>Equals(c[0],"text")))
            {
                var box=port.Project((BenchBox)row[1]);
                Check(box.X>=0 && box.Y>=0 && box.Right<=width && box.Bottom<=height,"Referral text bounds at "+scale);
            }
            if (export!=null)
            {
                Directory.CreateDirectory(export);
                File.WriteAllText(Path.Combine(export,$"referral-{scene.Name}-{width}x{height}-{scale}.json"),
                    JsonSerializer.Serialize(new {width,height,scale,port,calls=recorder.Commands}));
            }
            if (scene.Name=="long-description")
            {
                state.Inspect(1); state.Inspect(1); state.Inspect(1);
                recorder.Commands.Clear();
                drawing.Draw(recorder,port,state,-1,-1,true,true,400);
                Check(drawing.Tip?.Contains(longText)==true && recorder.Commands.Any(c=>Equals(c[0],"text") && ((string)c[2]).Contains("equipment")),
                    "Controller Details exposes full contextual text in wrapped lines");
            }
        }
        var moved=view with { Gear=[quiver,tome] };
        var visitor=new BenchState(); visitor.Accept(moved with {Open=true}); visitor.Activate(new(BenchCommand.Enhance),1,101);
        visitor.Activate(new(BenchCommand.Item,0),1,102);
        var updated=Guid.NewGuid();
        visitor.Accept(moved with {Token=updated,Previous=moved.Token,Open=false,Refresh=true,
            Gear=[quiver with {Inspection=EnhancementInspection.WrongLocation},tome]});
        Check(visitor.Item?.Key==tome.Key,"Moved referral does not remain pinned when hidden");
        visitor.Accept(moved with {Token=Guid.NewGuid(),Previous=updated,Open=false,Refresh=true,Gear=[]});
        Check(visitor.Item==null,"Removed item leaves no purchase selection");
        Console.WriteLine("PASS eight referral and vanilla presentations at four layouts, live NPC price arithmetic controls, effective bonuses and unpaid routes");
    }
}
