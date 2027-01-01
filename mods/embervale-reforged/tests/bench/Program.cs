using Kiln;
using EmbervaleReforged;
using System.Text.Json;

var iron = new ForgeCost(109, "Bronze Bars", 8, 22, 20);
var crystal = new ForgeCost(123, "Archaic Essence III", 40, 51, 51);
var runes = new ForgeCost(13, "Runes", 4, 42);
var rules=new CrucibleSettings();
rules.Validate();
var names=new Dictionary<string,string>{
    [CrucibleSettings.Scrap]="Metal Scraps",[CrucibleSettings.Obsidian]="Obsidian",[CrucibleSettings.Stone]="Stone",
    ["Material_T1_MushroomDrop_ShroudLiquid"]="Shroud Liquid",["Material_T1_Fog_Essence01_ShroudSpores"]="Shroud Spores",[CrucibleSettings.Steel]="Steel Bars",[CrucibleSettings.Silver]="Silver Bars",
    [CrucibleSettings.Iron]="Iron Bars",[CrucibleSettings.Sheet]="Metal Sheets",[CrucibleSettings.Coal]="Charcoal",
    ["Material_T3_Fognest_Ressource"]="Archaic Essence III",[CrucibleSettings.Core]="Shroud Core",[CrucibleSettings.Copper]="Copper Bars",[CrucibleSettings.Bronze]="Bronze Bars",
    ["Material_T4_Lapislazuli"]="Lapislazuli",["Material_T1_MushroomDrop_ShroudLiquid"]="Shroud Liquid",
    [CrucibleSettings.Rune]="Runes",["Material_T1_Fognest_Ressource"]="Archaic Essence I",
    ["Material_T2_Fognest_Ressource"]="Archaic Essence II", ["Material_T4_Fognest_Ressource"]="Archaic Essence IV"
};
var ids=rules.Materials().Select((name,i)=>(name,id:(uint)i+100)).ToDictionary(t=>t.name,t=>t.id);
ForgeCost Mat(string name,int n)=>new(ids[name],names.GetValueOrDefault(name,name.Replace("Material_","").Replace('_',' ')),n,99,80);
var offers=rules.Tiers.Select((t,i)=>new TierOffer(t.Name,t.Flame,t.Cap,Crucibles.Icon(i+1),
    t.Materials.Select(p=>Mat(p.Key,p.Value)).ToArray(),false)).ToArray();
var progression=new ForgeProgress(5,true,true,offers,rules.Bands.Select(b=>new Rate(b.From,b.To,Mat(b.Metal,b.Bars),b.Runes)).ToArray(),Mat(CrucibleSettings.Rune,1),"");
if (args.Length>0)
{
    Directory.CreateDirectory(args[0]);
    CelestiumMotionChecks.Export(args[0]);
    File.WriteAllText(Path.Combine(args[0],"rules.json"),JsonSerializer.Serialize(new {crucible=rules,ids,icons=offers.Select(t=>t.Icon).Append(Crucibles.Icon(11))},
        new JsonSerializerOptions {PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=true}));
}
var sword = new ForgeGear(new(100, 230, 1), "Emberblade", "Melee weapon", GearGroup.Weapons, true,
    ItemRarity.Epic, 20, 4, 3, 7, 84, 100, true, 0, null, 0, "", [iron,crystal], 25, "", "Flame Strength × 5", FullLevel:21,NativeMax:55,AffordableCap:25,SafeCap:25);
var helm = sword with { Key = new(101,231,9), Name = "Guardian Helmet", Kind = "Head armor", Group = GearGroup.Armor,
    Rarity = ItemRarity.Legendary, Slots = 5, HasSocket = false, Gem = 0, GemName = null, LevelCap = 20,
    ReforgeReason = "Armor cannot be reforged. Check Upgrade Rarity for available upgrades.",
    UpgradeReason = "Already at Legendary rarity.", Costs = [] };
var shield = sword with { Key = new(102,232,3), Name = "Iron Shield", Kind = "Shield", Group = GearGroup.Shields, Equipped = false };
var bow = sword with { Key = new(103,233,4), Name = "Hunter’s Bow", Kind = "Ranged weapon", Group = GearGroup.Weapons, Equipped = false };
var ring = sword with { Key = new(104,234,5), Name = "Gold Ring", Kind = "Ring", Group = GearGroup.Rings, Equipped = false };
var duplicate = sword with { Key = new(105,235,1) };
var open = new ForgeView(Guid.NewGuid(),Guid.Empty,true,"",40,5,[sword,helm,shield,bow,ring,duplicate],progression);
var state = new BenchState();
var drawing = new BenchDrawing();
var recorder = new Recorder();
var now = 1000L;
ForgeRequest? Click(BenchCommand command, int row = 0, int step = 1) => state.Activate(new(command,row),step,now);
static void Check(bool condition, string description)
{
    if (!condition) throw new Exception(description);
}

Check(progression.BaseLimit(20,8)==20 && progression.BaseLimit(40,5)==25, "base limits");
Check(ForgeRules.Category("Armour_Ring").Group == GearGroup.Rings &&
      ForgeRules.Category("Armour_Head").Group == GearGroup.Armor, "rings and armor are distinct");
GearState Gear(ItemRarity r, ItemRarity max = ItemRarity.Legendary) =>
    new(new(new(new(100),230),new(1)), new(1), r, r, max, 20, 17, (int)r+1, 3, 21, false, 24, 34, [])
        { HasEnhancementSlots = true };
Check(ForgeRules.UpgradeReason(Gear(ItemRarity.Epic), true) == "" &&
    ForgeRules.UpgradeReason(Gear(ItemRarity.Common), true) == "" &&
    ForgeRules.UpgradeReason(Gear(ItemRarity.Legendary), true) != "" &&
    ForgeRules.UpgradeReason(Gear(ItemRarity.Rare,ItemRarity.Rare),true) != "" &&
    ForgeRules.UpgradeReason(Gear(ItemRarity.Epic) with {HasEnhancementSlots=false},true) != "", "rarity eligibility");
var original = Gear(ItemRarity.Epic);
Check(!ForgeRules.SameGear(original, original with {Unlocked=4}) &&
    !ForgeRules.SameGear(original, original with {Level=21}) &&
    !ForgeRules.SameGear(original, original with {Item=new(new(new(100),231),new(1))}), "stale quotes");
state.Accept(open);
Click(BenchCommand.Reforge);
Click(BenchCommand.First);
Check(state.Target == 21 && state.Costs[1].Needed == 5, "minimum");
Click(BenchCommand.More,step:10);
Check(state.Target == 25 && state.Costs.Sum(c=>c.Needed)==32 && state.Costs[^1].Needed == 27, "cap and dynamic price");
Click(BenchCommand.Review);
Check(state.Reviewing && Click(BenchCommand.Review)==null, "review activation cannot also confirm");
now += 20;
Click(BenchCommand.Less);
Check(state.Target == 25, "review locks target");
var request = Click(BenchCommand.Confirm)!;
Check(request.Target == 25 && Click(BenchCommand.Confirm) == null, "fast intentional confirmation accepted once");
Check(ForgeRules.Quoted(sword,request) && !ForgeRules.Quoted(sword,request with { Target=26 }) &&
    !ForgeRules.Quoted(sword,request with { Target=20 }) && !ForgeRules.Quoted(helm,request) &&
    !ForgeRules.Quoted(helm,request with { Action=ForgeAction.Rarity }) &&
    !ForgeRules.Quoted(sword with {Costs=[iron with {Held=1}]},request with {Action=ForgeAction.Rarity}),
    "only allow operations and targets offered in the server quote");
Check(ForgeRules.ValidRequest(request,open.Token,6,5000,now) &&
    !ForgeRules.ValidRequest(request,Guid.NewGuid(),6,5000,now) &&
    !ForgeRules.ValidRequest(request,open.Token,6,now,now) &&
    !ForgeRules.ValidRequest(request with { Row = 6 },open.Token,6,5000,now), "session, row and expiry");
var update = open with { Open=false, Token=Guid.NewGuid(), Previous=open.Token };
Check(state.Accept(update) && !state.Waiting && state.Action == ForgeAction.Reforge, "keeps valid operation");
Check(!state.Accept(update), "late duplicate reply");
Click(BenchCommand.Item,5);
state.SetPage(4);
Check(state.Scroll==1 && state.Item!.Key==duplicate.Key, "duplicate entry and scrolling");
Click(BenchCommand.Review);
var reordered = update with { Previous=update.Token,Token=Guid.NewGuid(),Gear=[duplicate,sword,helm] };
Check(state.Accept(reordered with {Refresh=true}) && state.Reviewing && state.Row==0 &&
    state.Item!.Key==duplicate.Key,"unchanged refresh preserves review and selected identity");
var changed=reordered with {Refresh=true,Token=Guid.NewGuid(),Previous=reordered.Token,
    Gear=[duplicate with {Level=duplicate.Level+1},sword,helm]};
Check(state.Accept(changed) && !state.Reviewing && state.Item!.Key==duplicate.Key && state.Message.Contains("quote changed"),
    "changed quote closes review with an explanation");
PaymentChecks.Run();
ConfigurationChecks.Run();
CelestiumMotionChecks.Run();
state.Accept(open with {Issue="Loading the item catalog."});
Check(state.Item==null && !state.Affordable && !state.Available,"unready host hides payment controls");
state.Accept(update);
Check(state.Item==sword && state.Affordable,"inventory returns on a ready quote");
var trousers = helm with { Name="Guardian Trousers",Key=new(101,231,2),Level=19, FullLevel=19,Rarity=ItemRarity.Epic,Slots=4,Unlocked=4,OpenMask=15,
    Costs=[iron,crystal],UpgradeReason="",Kind="Leg armor",Durability=null,DurabilityMax=null };
Check(trousers.UpgradedFullLevel==20 && sword.UpgradedFullLevel==22 &&
    (sword with { FullLevel=92 }).UpgradedFullLevel==null,"workbench progression checks existing locks");
var leg = sword with {Rarity=ItemRarity.Legendary,Slots=5,Costs=[],UpgradeReason="Legendary"};
var sack = helm with {Group=GearGroup.Other,Name="Backpack",Kind="Backpack"};
var captured = open with { Gear=[helm,trousers,leg,bow,sack] };
state.Accept(captured);
Check(state.Rows.SequenceEqual(new[]{1,3}),"rarity list excludes Legendary and unsupported gear");
Click(BenchCommand.Category,(int)GearGroup.Armor);
Click(BenchCommand.Reforge);
Check(state.Item==null && state.Group==GearGroup.Armor,"no armor while reforging");
Click(BenchCommand.Category,0);
Check(state.Rows.SequenceEqual(new[]{2,3}),"Legendary equipment may reforge");
Click(BenchCommand.Rarity);
Click(BenchCommand.Category,(int)GearGroup.Armor);
Click(BenchCommand.Filter);
Click(BenchCommand.Review);
now+=500;
Check(Click(BenchCommand.Confirm)!=null,"ready to upgrade");
var reply = captured with { Open=false,Token=Guid.NewGuid(),Previous=open.Token,Gear=[helm,leg,bow],
    Success=ForgeAction.Rarity,Status="Guardian Trousers upgraded to Legendary." };
state.Accept(reply);
Check(state.Action==ForgeAction.Rarity && state.Item==null && state.Group==GearGroup.Armor && state.OnlyAffordable &&
    state.Message.Contains("Trousers") && state.Feedback==ForgeAction.Rarity,"keep category, action and filter on empty receipt");
Check(!state.Accept(reply) && state.Feedback==null,"no duplicate cue");
state.Accept(open);
Check(!state.OnlyAffordable && state.Feedback==null,"fresh visit");
Click(BenchCommand.Filter);
Click(BenchCommand.Item,5);
state.SetPage(3);
Check(state.Scroll==2 && state.Item!.Key==duplicate.Key,"duplicate selected");
var improved = duplicate with {Rarity=ItemRarity.Legendary,Slots=5,Costs=[],UpgradeReason="Legendary"};
var result = update with {Gear=[sword,helm,shield,bow,ring,improved]};
state.Accept(result);
Check(state.Item==ring && state.OnlyAffordable && state.Action==ForgeAction.Rarity,"final row chooses predecessor");
state.Accept(open);
Click(BenchCommand.Item,2);
state.Accept(update with {Gear=[sword,helm,bow,ring,duplicate]});
Check(state.Item==bow && state.Action==ForgeAction.Rarity,"next item retains position");
var poor=open with {Gear=[sword with {AffordableCap=21}]};
state.Accept(poor);
Click(BenchCommand.Reforge);
Click(BenchCommand.Filter);
Check(state.Item!=null && !state.Affordable && state.Target==25,"can afford one level keeps item at expensive target");
Click(BenchCommand.First);
Check(state.Affordable && state.Target==21,"one affordable level");
state.Accept(poor with {Open=false,Token=Guid.NewGuid(),Previous=poor.Token,Gear=[sword with {AffordableCap=20}]});
Check(state.OnlyAffordable && state.Item==null && state.Action==ForgeAction.Reforge,"filter on storage refresh");
state.Accept(open);
state.Move(1,0);
state.Move(0,1);
Check(state.Focus.Command==BenchCommand.Review,"keyboard and controller reach review");
Click(BenchCommand.Review);
Check(state.Reviewing && state.Focus.Command==BenchCommand.Cancel,"safe initial focus");
state.Move(1,0);
Check(state.Focus.Command==BenchCommand.Confirm,"confirm reachable");
state.CancelReview();
Check(state.Focus.Command==BenchCommand.Review && state.Item==sword,"back preserves item");
state.Accept(open with { Gear=[sword with {Costs=[iron with {Held=0},crystal]}] });
Click(BenchCommand.Review);
Check(!state.Reviewing && state.Item!=null,"shortage visible");
state.Accept(open with {Gear=[sword with {PaymentBlocked=true}]});
Check(!state.Affordable && state.PayLimit,"fragmented quote blocked");
var max = open with { Gear = Enumerable.Range(0,160).Select(i => sword with {Key=new((uint)i+1,(ulong)i+5,1)}).ToArray() };
state.Accept(max);
state.SetPage(5);
var scroll=drawing.Scroll;
var box=new BenchBox(32,252,432,504);
void Rail()=>scroll.Set(box,state);
Rail();
Check(!scroll.Handle(state,10,10,-2,false,false),"wheel is local");
foreach (float x in new[]{35,77,320,458})
    Check(scroll.Handle(state,x,300,-2,false,false),"wheel anywhere in list");
Check(state.Scroll==8 && state.Row==0,"scroll never changes selection");
scroll.Handle(state,80,310,1,false,false);
var refresh=max with { Open=false,Previous=max.Token,Token=Guid.NewGuid() };
state.Accept(refresh);
Check(state.Scroll==7 && state.Row==0,"refresh does not snap");
Rail();
scroll.Handle(state,455,720,0,true,true);
Check(state.Scroll==12,"track pages down");
Rail();
scroll.Handle(state,455,253,0,true,true);
Check(state.Scroll==7,"track pages up");
Rail();
scroll.Handle(state,455,scroll.Thumb.Y+3,0,true,true);
scroll.Handle(state,200,990,0,true,false);
Check(state.Scroll==155 && scroll.Dragging && state.Row==0,"drag to end outside rail");
scroll.Handle(state,-1,-1,0,false,false);
Check(!scroll.Dragging,"release outside");
state.Move(0,1);
state.SetPage(5);
Check(state.Scroll<=1 && state.Row==1,"keyboard brings selection back");
var nav=new BenchRepeat();
Check(nav.Vertical(0,.25f,0,true)==0 && nav.Vertical(0,.67f,10,true)==1 &&
    nav.Vertical(0,.4f,350,true)==0 && nav.Vertical(0,.39f,360,true)==1 &&
    nav.Vertical(0,-.8f,361,true)==-1 && nav.Vertical(0,0,385,true)==0,"stick drift, hysteresis, reversal");
Check(nav.Vertical(1,0,420,true)==1 && nav.Vertical(1,0,770,true)==1 &&
    nav.Vertical(1,0,2100,false)==0,"d-pad delay and no repeated confirmation");
nav.Reset();
Check(nav.Vertical(1,0,2500,true)==0 && nav.Vertical(0,0,2501,true)==0 && nav.Vertical(1,0,2502,true)==1,"device switch");
int Hold(int frame)
{
    var input=new BenchRepeat();
    int moved=0;
    for(int ms=0;ms<=3000;ms+=frame) moved+=input.Vertical(1,0,ms,true);
    return moved;
}
Check(Hold(5)>=24 && Math.Abs(Hold(30)-Hold(5))<=1,"acceleration across frame rates");
var lease=new ForgeLease(0);
for(int ms=4000;ms<=720000;ms+=4000)
{
    Check(lease.Renew(ms),"renew open idle visit");
    if (ms>360000) state.Move(0,1);
}
Check(lease.Live(722000,true,true,true) && ForgeRules.ValidRequest(request,open.Token,6,lease.ExpiresAt,722000),
    "purchase still valid after twelve minutes");
Check(!lease.Live(722000,false,true,true) && !lease.Live(722000,true,false,true) &&
      !lease.Live(722000,true,true,false) && !lease.Live(820000,true,true,true) && !lease.Renew(820000),
    "disconnect, death, removed or distant station and abandoned visit");
Check(new ForgeLease(820000).Live(820010,true,true,true),"new visit works");
Console.WriteLine("PASS renewable visits, category, filter, feedback, affordability, rail, wheel and hold navigation");
var wire = JsonSerializer.SerializeToUtf8Bytes(max);
Check(wire.Length < 256*1024 && JsonSerializer.Deserialize<ForgeView>(wire)!.Gear.Length == 160, "large quote network roundtrip");
Console.WriteLine($"PASS pricing, eligibility, caps, stale sessions, review safety, duplicate gear, scroll, max payload {wire.Length} bytes");

ProgressionChecks.Run(progression,rules,ids);
var locked=sword with {Name="Frostbrand",Level=27,Unlocked=0,OpenMask=0,Slots=5,FullLevel=32,LevelCap=25,NativeMax=55,
    Rarity=ItemRarity.Legendary,UpgradeReason="Already at Legendary rarity.",Costs=[],
    ReforgeReason="Upgrade to tier VI (now V). Flame Strength 6 needed (now 5).",
    Limit="Character 40 · Native 55 · Station 25 · Flame 25"};
var cross=sword with {Level=13,Unlocked=0,OpenMask=0,FullLevel=17,LevelCap=23,SafeCap=23,AffordableCap=23,
    Limit="Character 40 · Native 23 · Station 25 · Flame 25",NativeMax=23};
var rarity=trousers with {Costs=[Mat(CrucibleSettings.Copper,8),Mat("Material_T2_Fognest_Ressource",40)]};
var testView=open with {Gear=[locked,helm,sword with {Costs=[iron with {Held=0},crystal]},sack with {Inspectable=false}]};
state.Accept(testView);
Click(BenchCommand.Show);
Click(BenchCommand.Filter);
Check(state.Rows.SequenceEqual(new[]{0,1}) && !state.Available,"both filters retain locked gear only");
Click(BenchCommand.Review);
Check(!state.Reviewing,"locked purchase");
Click(BenchCommand.Reforge);
Click(BenchCommand.Item,0);
Check(!state.Available && state.ShowIneligible && state.OnlyAffordable,"locked on reforge and filters persist");
Click(BenchCommand.Station);
Click(BenchCommand.Tier,7);
Click(BenchCommand.Review);
Check(!state.Reviewing,"cannot skip station tier");
state.Accept(open with {Flame=6});
Click(BenchCommand.Station);
Click(BenchCommand.Review);
Check(state.Reviewing,"station confirmation");
now+=400;
var upgrade=Click(BenchCommand.Confirm)!;
Check(upgrade.Action==ForgeAction.Station && upgrade.Target==6 && Click(BenchCommand.Confirm)==null,"station exactly once");
state.Accept(update with {Progress=progression with {Tier=6},Success=ForgeAction.Station});
Check(state.Station && state.SelectedTier==7 && state.Feedback==ForgeAction.Station,"station receipt and refreshed next tier");
var mace=sword with {Name="Sunset Mace",Key=new(108,250,6),Rarity=ItemRarity.Legendary,Level=32,
    Slots=5,Unlocked=5,OpenMask=31,FullLevel=32,Costs=[],UpgradeReason="Already at Legendary rarity.",
    LevelCap=35,SafeCap=35,AffordableCap=35,HasSocket=false};
var second=mace with {Key=new(109,251,6)};
var steel=offers[6] with {Costs=[Mat(CrucibleSettings.Steel,10) with {Held=0,Stored=0},
    Mat(CrucibleSettings.Obsidian,10) with {Held=28,Stored=25},Mat(CrucibleSettings.Core,6) with {Held=161}]};
var tempered=progression with {Tier=6,Tiers=offers.Select((t,i)=>i==6?steel:t).ToArray()};
var sunset=open with {Gear=[mace,second],Character=43,Flame=6,Progress=tempered};
var multi=open with {Gear=[locked with {LevelCap=18,HasSocket=false,ReforgeReason="Multiple requirements."}],
    Character=18,Flame=4,Progress=progression with {Tier=4,Rune=runes with {Held=0}}};
state.Accept(sunset);
Check(state.EmptyGuide.Title.Contains("maximum") && state.Focus.Command==BenchCommand.Context,"maximum empty action");
state.Activate(state.Focus,1,now);
Click(BenchCommand.Category,(int)GearGroup.Weapons);
Click(BenchCommand.Filter);
Click(BenchCommand.Item,1);
state.Move(1,0);
Check(state.Focus.Command==BenchCommand.Context && state.Alternative=="Reforge Level","focus route");
Check(state.Activate(state.Focus,1,now)==null && state.Item==second && state.Target==35 &&
    state.Action==ForgeAction.Reforge && state.Costs.Select(c=>c.Needed).SequenceEqual(new[]{6,24}) &&
    state.OnlyAffordable && state.ShowIneligible && state.Group==GearGroup.Weapons && !state.Reviewing,"exact direct reforge");
Click(BenchCommand.Review);
Check(state.Reviewing && Click(BenchCommand.Context)==null && state.Reviewing,"cannot navigate through modal");
state.Accept(sunset with {Open=false,Previous=sunset.Token,Token=Guid.NewGuid(),Gear=[second,mace]});
Check(!state.Reviewing && state.Row==0 && state.Item==second && Click(BenchCommand.Confirm)==null,"reordered copies");
state.Accept(sunset with {Gear=[mace with {AffordableCap=32}]});
Click(BenchCommand.Show); Click(BenchCommand.Filter); Click(BenchCommand.Context);
Check(state.Item!=null && state.OnlyAffordable && !state.Affordable && Click(BenchCommand.Review)==null &&
    !state.Reviewing,"inspect exact unaffordable alternative without payment");
state.Accept(multi);
Click(BenchCommand.Reforge); Click(BenchCommand.Show); Click(BenchCommand.Context);
Check(state.Returning && state.Station && state.SelectedTier==6 && !state.Reviewing,"route to exact tier");
state.Accept(sunset with {Open=false,Previous=multi.Token,Token=Guid.NewGuid(),Gear=[mace with {Key=locked.Key}]});
state.ReturnToItem();
Check(!state.Station && !state.Returning && state.Item!.Key==locked.Key && state.Available &&
    state.Target==35 && state.Costs[1].Needed==24,"return with fresh limits and stock");
state.Accept(open with {Gear=[trousers]});
Click(BenchCommand.Reforge); Click(BenchCommand.Show);
Check(state.Alternative=="Upgrade Rarity","armor rarity route");
Click(BenchCommand.Context);
Check(state.Action==ForgeAction.Rarity && state.Item==trousers && !state.Reviewing,"return to eligible rarity");
state.Accept(open with {Gear=[]});
Check(state.EmptyGuide.Command==BenchCommand.Station,"no gear");
state.Accept(open with {Gear=[sword with {Costs=[iron with {Held=0}]}]});
Click(BenchCommand.Filter);
Check(state.EmptyGuide.Command==BenchCommand.Filter,"hidden price");
Click(BenchCommand.Context);
Check(!state.OnlyAffordable && state.Item!=null,"clear price filter");
Click(BenchCommand.Category,(int)GearGroup.Rings);
Check(state.EmptyGuide.Command==BenchCommand.Category,"empty category");
Click(BenchCommand.Context);
Check(state.Group==GearGroup.All && state.Item!=null,"view all");
state.Accept(open with {Gear=[helm with {LevelBlock="Armor cannot be reforged."}]});
Click(BenchCommand.Show);
Check(state.Alternative==null && Click(BenchCommand.Context)==null && !state.Reviewing,"no route for capped armor");
state.Accept(multi);
Click(BenchCommand.Show);
Click(BenchCommand.Reforge);
Click(BenchCommand.Context);
state.Move(1,0);
Check(state.Focus.Command==BenchCommand.Return,"controller return focus");
state.Accept(multi with {Open=false,Token=Guid.NewGuid(),Previous=multi.Token,Gear=[]});
state.ReturnToItem();
Check(state.Item==null && !state.Reviewing && !state.Station,"missing copy cannot silently start another review");
Console.WriteLine("PASS empty states, direct actions, exact copies, re-quote and controller focus");
var gem=new GemEntry(new(390,97,1011),"Gem of Bleeding",12,ItemRarity.Common,false,1);
var stored=gem with {Key=new(391,98,1011),Stored=true,Number=2,Level=8};
var rates=new Rates(8,.15f,1,.75f,.5f,1,5,20,4,8);
var quotes=GemProgression.EssenceIds.Select((id,i)=>new ForgeCost(id,
    "Archaic Essence "+ForgeProgress.Numerals[i<5?i+1:i],1,200,180)).ToArray();
var shop=new WorkshopQuote(7,7,rates,true,runes with {Held=1200,Stored=1000},
    new(14,"Legendary Runes",1,110,90),GemProgression.Create(rules,5,5,7,7),
    quotes,.5f,true,"",[gem,stored]);
var blade=sword with {Workshops=1,Unlocked=2,OpenMask=3,Level=19,Slots=5,Rarity=ItemRarity.Legendary,
    Perks=["Cutting Damage","Fire Damage","Critical Chance","Durability","Mana Leech"]};
var socketed=blade with {Equipped=false,Key=new(154,94,1),Gem=1011,GemName=gem.Name,GemLevel=12,GemLimit=105,Name="Flame Sword"};
var artisan=open with {Workshop=shop,Gear=[blade,socketed,helm with {Workshops=1},gem.Display(),stored.Display()]};
NativeEnhancementChecks.Run(artisan,blade,shop);
ReferralChecks.Run(artisan,blade,args.Length>0 ? args[0] : null);
Dev3Checks.Run(shop,artisan,blade,socketed,gem,stored);
Dev4Checks.Run(shop,artisan,blade,open,args.Length>0 ? args[0] : null);
Check(WorkshopCatalog.Craftsmen.Count==1252 && WorkshopCatalog.Forges.Length==14,"verified game definitions");
Check(shop.Enhance(blade,3).Length==1 && shop.Enhance(blade,4).Length==2,"legendary currency transition");
Check(rates.Price(GearGroup.Weapons,20,3,true)==(256,32) && rates.Price(GearGroup.Armor,20,3,true)==(192,24)
    && rates.Price(GearGroup.Rings,20,3,true)==(128,16),"level 20 prices");
Check(shop.Enhance(blade,5).Sum(c=>c.Needed)==Enumerable.Range(2,3).Sum(i=>{
    var step=rates.Price(blade.Group,blade.Base+i,i,true);return step.Normal+step.Legendary;}),"bulk price");
Check(shop.Price(blade,ForgeAction.Socket,0).Single().Needed==45 &&
    shop.Price(socketed,ForgeAction.Improve,0).Single().Needed==116 && shop.Yield(12)==58,"regional forge prices");
Check(!shop.Payable(blade,ForgeAction.Socket,-1) && !shop.Payable(blade,ForgeAction.Socket,2)
    && !shop.Payable(socketed,ForgeAction.Socket,0) && !shop.Payable(blade,ForgeAction.Extract,0)
    && !shop.Payable(socketed with {GemLimit=12},ForgeAction.Improve,0)
    && !shop.Payable(socketed with {GemLevel=50},ForgeAction.Improve,0)
    && !shop.Payable(helm,ForgeAction.Socket,0) && !shop.Payable(blade,ForgeAction.Enhance,6),"invalid targets");
Check(!(shop with {Space=false}).Payable(socketed,ForgeAction.Extract,0) &&
    !(shop with {Space=false}).Payable(socketed,ForgeAction.Recycle,0) &&
    !(shop with {Issue="Regional forge unavailable."}).Payable(socketed,ForgeAction.Improve,0) &&
    !(shop with {Essences=quotes.Select(c=>c with {Held=0}).ToArray()}).Payable(blade,ForgeAction.Socket,0),"capacity, missing forge and costs");
Check(!(shop with {Known=0,Rescued=0}).Payable(blade,ForgeAction.Enhance,3)
    && !(shop with {Rescued=2}).Payable(blade,ForgeAction.Enhance,3)
    && !shop.Payable(blade with {Unlocked=5},ForgeAction.Enhance,5),"NPC and slot gates");
state.Accept(artisan);
Click(BenchCommand.Gems);
Click(BenchCommand.NextGem);
Click(BenchCommand.Review);
now+=500;
var socketRequest=Click(BenchCommand.Confirm);
Check(socketRequest is {Action:ForgeAction.Socket,Target:1} && Click(BenchCommand.Confirm)==null,"exact chest gem once");
state.Accept(artisan);
Click(BenchCommand.Enhance);
Click(BenchCommand.Last);
Click(BenchCommand.Review);
Check(state.Reviewing && state.Target==5,"enhance to maximum");
state.Accept(artisan with {Open=false,Previous=artisan.Token,Token=Guid.NewGuid(),Workshop=shop with {Rescued=0}});
Check(!state.Reviewing && Click(BenchCommand.Confirm)==null,"stale review canceled");
state.Accept(artisan with {Gear=[sword with {Workshops=1}]});
Click(BenchCommand.Review);
now+=500;
Check(Click(BenchCommand.Confirm)?.Action==ForgeAction.Rarity,"upgrade before shortcut");
state.Accept(artisan with {Open=false,Previous=artisan.Token,Token=Guid.NewGuid(),Success=ForgeAction.Rarity,
    Gear=[blade with {Level=20,Unlocked=3,OpenMask=7,UpgradeReason="Legendary",Costs=[]}]});
Check(state.CanFollowUpgrade && state.Focus.Command==BenchCommand.NewSlot,"new slot focus after last upgrade");
Check(Click(BenchCommand.NewSlot)==null && state.Action==ForgeAction.Enhance && state.Item!.Key==sword.Key &&
    state.Target==4 && !state.Reviewing,"enhance shortcut preserves identity and never buys");
Click(BenchCommand.Last);
Click(BenchCommand.Reforge);
Click(BenchCommand.Enhance);
Check(state.Target==5,"remember quantity");
state.Accept(artisan);
Click(BenchCommand.Gems);
state.Move(1,0);
state.Move(1,0);
Check(state.Action==ForgeAction.Extract,"controller cycles gem operations");
state.Move(0,1);
Check(state.Focus.Command==BenchCommand.Review,"controller review");
Console.WriteLine("PASS workshop prices, rescue, gem costs, inventory capacity, stale and duplicate confirmation");
var master=new FusionOffer(true,true,true,20,15,20,25,true);
var fusionTier=new TierOffer("Ascendant Crucible",10,50,Crucibles.Icon(11),
    [new(CrucibleSettings.ForgeItem,"Placeable Gem Forge",1,1),
     new(2893592883,"Celestium Bars",5,13,8),new(2135602472,"Archaic Essence VII",25,91,45),
     new(1528590138,"Shroud Cores",3,9,6)],false);
var ten=progression with { Tier=10,Tiers=[..offers,fusionTier],Fusion=master };
var eleven=ten with { Tier=11 };
var advanced=shop with { Progress=GemProgression.Create(rules,11,10,7,7) };
var fusionView=artisan with { Progress=ten, Flame=10,Character=43,Workshop=shop with {Progress=GemProgression.Create(rules,10,10,7,7)} };
var fusedView=fusionView with {Progress=eleven,Workshop=advanced};
var entryView=artisan with {Progress=ten with {Tier=2}, Flame=2,
    Workshop=shop with {Progress=GemProgression.Create(rules,2,2,7,7)}};
var needsAlchemist=entryView with {Workshop=shop with {Progress=GemProgression.Create(rules,2,2,7,3),
    Issue="Rescue the Alchemist.",Gems=[]}};
var imported=fusedView with {Flame=6,Workshop=shop with {Progress=GemProgression.Create(rules,11,6,7,7)},
    Gear=[socketed with {GemLevel=30}]};
GemProgressionChecks.Run(shop,blade,socketed,ten,eleven);
state.Accept(fusionView);
Click(BenchCommand.Station);
Check(state.SelectedTier==11 && state.Available && state.Affordable,"fusion navigation");
state.Move(0,-1);
Check(state.SelectedTier==10 && !state.Available,"existing Celestium is earned");
state.Move(0,1);
Click(BenchCommand.Review);
now+=500;
Check(Click(BenchCommand.Confirm) is {Action:ForgeAction.Station,Target:11} &&
    Click(BenchCommand.Confirm)==null,"exactly one XI confirmation");
state.Accept(fusedView with {Open=false,Previous=fusionView.Token,Token=Guid.NewGuid(),Success=ForgeAction.Station});
Check(state.SelectedTier==11 && !state.Available && state.Feedback==ForgeAction.Station,"fusion receipt");
var sampleGem=new GemEntry(new(392,99,3928711197),"Gem of Skulls",15,ItemRarity.Uncommon,false,1);
var otherGem=stored with { Key=stored.Key with {Type=844759039},Name="Gem of Puncturing",Level=9 };
var realGems=new[] {sampleGem,otherGem};
var market=artisan with { Workshop=shop with { Gems=realGems,Essences=quotes.Select(c=>c with {Held=1000,Stored=800}).ToArray() },
    Gear=[blade,sampleGem.Display(),otherGem.Display()] };
var skullTen=sampleGem with { Level=10 };
var recycleExample=market with { Workshop=market.Workshop! with {Gems=[skullTen,otherGem]},
    Gear=[blade,skullTen.Display(),otherGem.Display()] };
string? SampleDescription(uint id) => id switch
{
    3928711197=>GemEffects.Stock(id,new Guid("8611b73a-2b76-4745-bbbf-222f87cf0199")),
    844759039=>"Piercing hits puncture the target. While punctured, it takes extra piercing damage from any source.",
    1011=>"Critical hits that deal cutting damage start a bleed. The target takes damage over time.",
    _=>null,
};
int layouts = 0;
foreach (var (width,height) in new[] { (1920,1080), (2560,1440), (3840,2160), (3440,1440), (1280,720), (1440,900), (1280,1024) })
foreach (int scale in Enumerable.Range(0,16).Select(n=>75+5*n))
foreach (string scene in new[] { "upgrade", "reforge", "shortage", "unavailable", "confirmation", "long-name", "afford", "empty", "receipt", "details", "storage", "locked", "station", "station-confirm", "station-max", "cross", "bands", "common", "eight", "sunset", "direct", "many", "tier-link", "steel", "category", "price-hidden", "no-gear", "inventory", "station-eight", "fixed", "armor", "enhance","enhance-max","no-npc","modded-inspect","modded-legacy","gem-socket","gem-extract","gem-upgrade","gem-recycle","no-forge","rune-shortage","fusion","fusion-review","master","gem-free","gem-discount","gem-early","gem-flame","gem-recovery","fusion-locked","gem-personal","gem-seven","gem-return","gem-price-error","gem-progress","gem-long-effect" })
{
    var view = scene switch
    {
        "enhance" or "enhance-max" or "gem-socket" or "gem-extract" or "gem-upgrade" or "gem-recycle"=>artisan,
        "no-npc"=>artisan with {Workshop=shop with {Rescued=0}},
        "modded-inspect" or "modded-legacy"=>artisan with {Gear=[blade with {Name="Guardian Lantern",Group=GearGroup.Other,
            Equipped=false,Slots=4,Unlocked=0,OpenMask=0,Inspectable=false,Inspection=scene=="modded-inspect" ?
                EnhancementInspection.UnqualifiedPayment : EnhancementInspection.MissingLevel}]},
        "no-forge"=>needsAlchemist,
        "fusion" or "fusion-review"=>fusionView,
        "fusion-locked"=>fusionView with {Flame=8,Progress=ten with {Fusion=master with {Recipe=false,Researcher=false}}},
        "master" or "gem-free" or "gem-discount"=>fusedView,
        "gem-early"=>entryView,
        "gem-flame"=>imported,
        "gem-personal" or "gem-seven" or "gem-progress" or "gem-long-effect"=>market,
        "gem-return"=>recycleExample,
        "gem-price-error"=>recycleExample with { Workshop=recycleExample.Workshop! with {Salvage=null} },
        "gem-recovery"=>imported with {Gear=[socketed with {GemLevel=37}]},
        "rune-shortage"=>artisan with {Workshop=shop with {Rune=runes with {Held=8}}},
        "upgrade" or "confirmation" or "details" or "storage" => open with {Gear=[rarity,sword,shield,bow,ring]},
        "sunset" or "direct" => sunset,
        "many" or "tier-link" => multi,
        "steel" => sunset,
        "inventory" => open with {Gear=[],Progress=null,Issue="Your inventory is unavailable. The Crucible will try again automatically."},
        "no-gear" => open with {Gear=[]},
        "category" => open with {Gear=[sword]},
        "price-hidden" => open with {Gear=[sword with {Costs=[iron with {Held=1},crystal]}]},
        "armor" => open with {Gear=[trousers]},
        "fixed" => open with {Gear=[cross with {NativeMax=13,ReforgeReason="Fixed base level 13.",LevelBlock="Fixed base level 13."}]},
        "station-eight" => open with {Progress=progression with {Tiers=offers.Select((t,i)=>i!=5?t:
            t with {Costs=offers.SelectMany(q=>q.Costs).DistinctBy(q=>q.Item).Take(8).ToArray()}).ToArray()}},
        "locked" => testView,
        "station-max" => open with {Progress=progression with {Tier=10},Flame=10,Character=50},
        "station" or "station-confirm" => open with {Flame=6},
        "eight" => open with {Gear=[cross with {Level=1,LevelCap=50,NativeMax=55,AffordableCap=40,SafeCap=40,
            Limit="Character 50 · Native 55 · Station 50 · Flame 50"}],Character=50,Flame=10,Progress=progression with {Tier=10,Rune=runes with {Held=950}}},
        "cross" or "bands" => open with {Gear=[cross,shield,bow,ring]},
        "common" => open with {Gear=[trousers with {Name="Warden Boots",Key=new(107,700,8),Level=20,FullLevel=21,
            Rarity=ItemRarity.Common,Unlocked=0,Slots=1,OpenMask=0,Kind="Foot armor",
            Costs=[Mat(CrucibleSettings.Bronze,2),Mat("Material_T3_Fognest_Ressource",5)]}]},
        "shortage" => open with {Gear=[trousers with {Costs=[iron with { Held=4,Stored=2 },crystal]},helm,bow]},
        "empty" => open with {Gear=[helm,sack]},
        "unavailable" => open with {Gear=[helm],Bridge=false},
        "long-name" => open with { Gear=[sword with {Name="Runenverzierte Klinge der vergessenen Flammenwächter"},duplicate,helm,bow,shield] },
        _ => open,
    };
    state.Accept(view);
    if (scene is "enhance" or "enhance-max" or "no-npc" or "rune-shortage" or "modded-inspect" or "modded-legacy") Click(BenchCommand.Enhance);
    if (scene is "modded-inspect" or "modded-legacy")
    {
        Click(BenchCommand.Category,(int)GearGroup.Other);
        if (scene=="modded-legacy") Click(BenchCommand.Show);
    }
    if (scene=="enhance-max") {Click(BenchCommand.Last); Click(BenchCommand.Review);}
    if (scene=="no-npc") Click(BenchCommand.Show);
    if (scene.StartsWith("gem-") || scene=="no-forge") Click(BenchCommand.Gems);
    if (scene is "fusion" or "fusion-review" or "master" or "fusion-locked") Click(BenchCommand.Station);
    if (scene=="fusion-review") Click(BenchCommand.Review);
    if (scene=="gem-personal") state.Preferences(PurchasePreferences.Default with {InventoryOnly=true});
    if (scene is "gem-seven" or "gem-progress")
    {
        Click(BenchCommand.GemMode,(int)ForgeAction.Improve);
        Click(BenchCommand.More,step:6);
        Check(state.Target==22 && state.Costs.Select(c=>c.Needed).SequenceEqual(new[]{680,260}),"preview matches live prices");
        if (scene=="gem-progress")
        {
            state.Preferences(PurchasePreferences.Default.With(ForgeAction.Improve,false));
            Check(Click(BenchCommand.Review)!=null,"direct gem upgrade preview");
            state.UpdateProgress(new(state.View.Token,state.View.Visit,3,7));
        }
    }
    if (scene is "gem-return" or "gem-price-error")
    {
        Click(BenchCommand.GemMode,(int)ForgeAction.Recycle);
        if (scene=="gem-price-error") Click(BenchCommand.Show);
        Click(BenchCommand.Item,1);
    }
    if (scene=="gem-flame") {Click(BenchCommand.GemMode,(int)ForgeAction.Improve); Click(BenchCommand.Show);}
    if (scene=="gem-discount") Click(BenchCommand.GemMode,(int)ForgeAction.Improve);
    if (scene=="gem-recovery") Click(BenchCommand.GemMode,(int)ForgeAction.Extract);
    if (scene=="gem-free") Click(BenchCommand.Review);
    if (scene=="gem-socket")
    {
        Click(BenchCommand.NextGem);
        Check(state.Action==ForgeAction.Socket && state.Target==1 && state.Item==blade,"new visit selects Socket");
    }
    if (scene=="gem-extract") Click(BenchCommand.GemMode,(int)ForgeAction.Extract);
    if (scene=="gem-upgrade") Click(BenchCommand.GemMode,(int)ForgeAction.Improve);
    if (scene=="gem-recycle") {Click(BenchCommand.GemMode,(int)ForgeAction.Recycle);Click(BenchCommand.Review);}
    if (scene=="gem-upgrade") Click(BenchCommand.Item,4);
    if (scene is "sunset" or "direct") Click(BenchCommand.Show);
    if (scene=="direct") Click(BenchCommand.Context);
    if (scene=="price-hidden") Click(BenchCommand.Filter);
    if (scene=="category") Click(BenchCommand.Category,(int)GearGroup.Rings);
    if (scene is "many" or "tier-link" or "fixed" or "armor") { Click(BenchCommand.Reforge); Click(BenchCommand.Show); }
    if (scene=="tier-link") Click(BenchCommand.Context);
    if (scene=="steel") Click(BenchCommand.Station);
    if (scene.StartsWith("station")) Click(BenchCommand.Station);
    if (scene=="station-confirm") Click(BenchCommand.Review);
    if (scene is "cross" or "bands" or "locked" or "eight") Click(BenchCommand.Reforge);
    if (scene=="bands") Click(BenchCommand.Breakdown);
    if (scene=="locked") { Click(BenchCommand.Show); Click(BenchCommand.Item,0); }
    if (scene=="afford") Click(BenchCommand.Filter);
    if (scene=="details") state.Inspect(1);
    if (scene=="storage") state.Inspect(-1);
    if (scene=="receipt")
    {
        Click(BenchCommand.Item,2);
        Click(BenchCommand.Review);
        now+=500;
        Click(BenchCommand.Confirm);
        state.Accept(update with {Gear=[sword,helm,bow,ring,duplicate],Success=ForgeAction.Rarity,
            Status="Iron Shield upgraded to Legendary."});
    }
    if (scene is "reforge" or "unavailable") Click(BenchCommand.Reforge);
    if (scene == "confirmation") Click(BenchCommand.Review);
    var port = BenchPort.Fit(width,height,scale);
    Check(Math.Abs(2*port.X + port.Width*port.Unit - width)<.1f &&
        Math.Abs(2*port.Y + port.Height*port.Unit - height)<.1f, "centered");
    recorder.Commands.Clear();
    drawing.Draw(recorder,port,state,-1,-1,scene is "confirmation" or "storage" or "details",scene=="reforge",now,
        scene=="gem-long-effect" ? id=>string.Join(" ",Enumerable.Repeat(SampleDescription(id)??"Effect unavailable.",7)) : SampleDescription);
    if (scene is "gem-seven" or "gem-personal" or "gem-return")
        Check(recorder.Commands.Any(c=>c[0].Equals("text") && ((string)c[2]).Contains("summon a companion skull")),"effect shown for selected gem");
    if (scene=="gem-progress")
        Check(recorder.Commands.Any(c=>c[0].Equals("text") && ((string)c[2]).Contains("3 / 7")) &&
            !drawing.Controls.Any(c=>c.Control.Command==BenchCommand.Review),"progress and payment lock rendered");
    if (scene is "details" or "storage")
    {
        Check(drawing.Tip!=null && drawing.Tip.Contains(scene=="storage"?"Magic Chests":"Unlocked"),"detail focus");
        Check(recorder.Commands.Any(c=>c[0].Equals("text") && (string)c[2]==drawing.Tip!.Split('\n')[0]),"detail card drawn without widget hover");
    }
    if (scene is "unavailable" or "empty") Check(drawing.Controls.Any(t=>t.Control.Command==BenchCommand.Rarity) &&
        drawing.Controls.Any(t=>t.Control.Command==BenchCommand.Reforge),"tabs in empty state");
    foreach (var (control,b) in drawing.Controls)
    {
        var actual = port.Project(b);
        Check(actual.X>=0 && actual.Y>=0 && actual.Right<=width && actual.Bottom<=height && actual.H>=22, $"bounds {control}");
        Check(drawing.Controls.All(other => other.Control==control || other.Box.X>=b.Right-.1f ||
              other.Box.Right<=b.X+.1f || other.Box.Y>=b.Bottom-.1f || other.Box.Bottom<=b.Y+.1f), $"control collision {control}");
    }
    foreach(var command in recorder.Commands.Where(c=>c[0].Equals("text")))
    {
        var bounds=port.Project((BenchBox)command[1]);
        Check(bounds.X>=0 && bounds.Right<=width && bounds.Y>=0 && bounds.Bottom<=height,$"off-screen text {command[2]}");
    }
    if (scene is "sunset" or "many" or "tier-link" or "price-hidden" or "category" or "empty" or "armor")
    {
        var route=drawing.Controls.Single(c=>c.Control.Command==(scene=="tier-link"?BenchCommand.Return:BenchCommand.Context));
        var b=route.Box;
        var hit=new BenchDrawing();
        var pointer=new Recorder();
        hit.Draw(pointer,port,state,b.X+b.W/2,b.Y+b.H/2,false,false,now);
        Check(hit.Hover==route.Control,"context mouse target "+scene);
    }
    if (scene is "fixed" or "armor") Check(state.Costs.Length==0,"permanent restriction never quotes an impossible reforge");
    if (scene=="sunset") Check(recorder.Commands.Any(c=>c[0].Equals("text") && (string)c[2]=="35"),"sunset available level");
    if (scene=="many") Check(recorder.Commands.Count(c=>c[0].Equals("text") && (string)c[2]=="Missing")==3,"independent progression failures");
    if (scene=="steel") Check(recorder.Commands.Count(c=>c[0].Equals("text") && (string)c[2]=="Missing")==2,"steel and flame");
    var buttons = drawing.Controls.Select(c => c.Control.Command).ToArray();
    Check(buttons.Contains(BenchCommand.Close), "close reachable");
    if (scene is "locked" or "station-max" or "master" or "fusion-locked") Check(!buttons.Contains(BenchCommand.Review),"blocked review");
    if (scene is "confirmation" or "station-confirm" or "enhance-max" or "gem-recycle" or "fusion-review" or "gem-free") Check(buttons.Length==3 && buttons.Contains(BenchCommand.Cancel) && buttons.Contains(BenchCommand.Confirm),"modal isolates controls");
    if (scene=="reforge") Check(buttons.Contains(BenchCommand.First) && buttons.Contains(BenchCommand.Last) && buttons.Contains(BenchCommand.Review), "reforge controls");
    if (scene is "shortage" or "unavailable" or "no-forge" or "no-npc" or "rune-shortage") Check(!buttons.Contains(BenchCommand.Review),"disabled action");
    if (scene is "modded-inspect" or "modded-legacy")
    {
        string expected=scene=="modded-inspect" ? "Available at the Blacksmith" : "missing its equipment level data";
        Check(recorder.Commands.Any(c=>c[0].Equals("text") && ((string)c[2]).Contains(expected)) &&
            recorder.Commands.Any(c=>c[0].Equals("text") && ((string)c[2]).Contains("Blacksmith · 0 / 4 unlocked")) &&
            !buttons.Contains(BenchCommand.Review),"Modded equipment reason, craftsman and ranks fit without a purchase control");
    }
    if (scene=="gem-personal") state.Preferences(PurchasePreferences.Default);
    if (scene=="gem-progress") state.Preferences(PurchasePreferences.Default);
    if (args.Length>0 && width==1920 && scale==100)
    {
        Directory.CreateDirectory(args[0]);
        File.WriteAllText(Path.Combine(args[0], $"{scene}-{width}x{height}-{scale}.json"),
            JsonSerializer.Serialize(new { width, height, scale, port, calls=recorder.Commands }));
    }
    layouts++;
}
Console.WriteLine($"PASS {layouts} Gear Bench layout scenarios");

internal sealed class Recorder : IBenchCanvas
{
    public List<object[]> Commands { get; } = [];
    public void Panel(BenchBox box, uint color, float radius = 0, float border = 0) =>
        Commands.Add(["box",box,color,radius,border]);
    public void Text(BenchBox box,string text,float size,uint color,bool bold,int align) =>
        Commands.Add(["text",box,text,size,color,bold,align]);
    public void Icon(BenchBox box,uint id) => Commands.Add(["icon",box,id]);
}

