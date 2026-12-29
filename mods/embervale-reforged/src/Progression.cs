using System.Text.Json;
using Kiln;

namespace EmbervaleReforged;

// Names in the schedule are exact game identifiers. A display name never authorizes a payment.
public sealed record TierRule(string Name, int Flame, int Cap, Dictionary<string,int> Materials);
public sealed record Region(int From, int To, string Metal, string Essence, int Bars, int Runes);
public sealed record RarityCost(int Metal, int Essence);

public sealed class CrucibleSettings
{
    public bool Enabled { get; set; } = true;
    public bool RequireFlame { get; set; } = true;
    public bool AllowMagicChests { get; set; } = true;
    public bool GemForging { get; set; } = true;
    public int GemMinimumTier { get; set; } = 2;
    public bool RequireAlchemist { get; set; } = true;
    public bool GemProgression { get; set; } = true;
    public bool AllowFusion { get; set; } = true;
    public int FusionBars { get; set; } = 5;
    public int FusionEssence { get; set; } = 25;
    public int FusionCores { get; set; } = 3;
    public int EnhanceDiscount { get; set; } = 20;
    public int RarityDiscount { get; set; } = 15;
    public int ReforgeDiscount { get; set; } = 20;
    public int GemDiscount { get; set; } = 25;
    public bool FreeInsertion { get; set; } = true;

    internal const uint ForgeItem=3250908839;
    internal const string ForgeName="_Prop_T7_Player_GemForge";
    internal const string FinalEssence="Material_T7_Fognest_Ressource";
    internal static int Reduced(int original,int percent) =>
        Math.Max(1,checked((int)((original*(100L-percent)+50)/100)));

    public decimal StationCost { get; set; } = 1;
    public decimal RarityMetal { get; set; } = 1;
    public decimal RarityEssence { get; set; } = 1;
    public decimal ReforgeMetal { get; set; } = 1;
    public decimal ReforgeRunes { get; set; } = 1;
    public RarityCost[] Rarity { get; set; } = [new(2,5),new(3,10),new(5,20),new(8,40)];

    internal const string Stone="Build_TerrainMaterial_T1_Stone", Scrap="Material_T1_Metal_Scraps",
        Sheet="Material_T1_Metal_Sheets", Coal="Material_T1_Charcoal", Core="Material_T1_Fog_Core01_ShroudCore",
        Copper="Material_T2_Copper_Bar", Bronze="Material_T3_Bronze_Bar", Iron="Material_T4_Iron_Bar",
        Steel="Material_T5_Steel_Bar", Silver="Material_T5_Silver_Bar", Gold="Material_T6_Gold_Bar",
        Celestium="Material_T7_Celesthium_Bar", Obsidian="Material_T5_Obsidian",
        Rune="Material_T1_Token_WeaponUpgrade_Rune01";
    private static string Essence(int tier) => $"Material_T{tier}_Fognest_Ressource";
    public TierRule[] Tiers { get; set; } =
    [
        new("Primitive Ember Crucible",1,5,new() {[Stone]=20,[Scrap]=10,[Coal]=5,["Material_T1_Fog_Essence01_ShroudSpores"]=5}),
        new("Reinforced Ember Crucible",2,10,new() {[Sheet]=8,[Coal]=10,["Material_T1_MushroomDrop_ShroudLiquid"]=5,[Core]=1}),
        new("Copper Ember Crucible",3,15,new() {[Copper]=10,["Material_T2_Amber"]=5,[Core]=2}),
        new("Bronze Ember Crucible",4,20,new() {[Bronze]=10,["Material_T3_Fossilized_Bone"]=10,[Core]=3}),
        new("Iron Ember Crucible",5,25,new() {[Iron]=10,["Material_T4_Sulfur"]=10,[Core]=4}),
        new("Tempered Iron Ember Crucible",6,30,new() {[Iron]=20,["Material_T4_Lapislazuli"]=10,[Core]=5}),
        new("Steel Ember Crucible",7,35,new() {[Steel]=10,[Obsidian]=10,[Core]=6}),
        new("Silver Ember Crucible",8,40,new() {[Silver]=10,[Obsidian]=10,[Core]=7}),
        new("Gilded Ember Crucible",9,45,new() {[Gold]=10,["Material_T6_Aquamarine"]=10,[Core]=8}),
        new("Celestium Ember Crucible",10,50,new() {[Celestium]=10,["Material_T7_Moonstone"]=10,[Core]=10})
    ];
    public Region[] Bands { get; set; } =
    [
        new(1,5,Scrap,Essence(1),1,2), new(6,10,Sheet,Essence(1),1,3),
        new(11,15,Copper,Essence(2),1,4), new(16,20,Bronze,Essence(3),1,5),
        new(21,25,Iron,Essence(4),1,6), new(26,30,Iron,Essence(4),2,8),
        new(31,35,Steel,Essence(5),1,10), new(36,40,Silver,Essence(5),1,12),
        new(41,45,Gold,Essence(6),1,15), new(46,50,Celestium,Essence(7),1,20)
    ];

    internal IEnumerable<string> Materials() => Tiers.SelectMany(t=>t.Materials.Keys)
        .Concat(Bands.SelectMany(t=>new[]{t.Metal,t.Essence})).Append(Rune).Distinct();
    internal static int Scale(int count, decimal multiplier) => checked((int)decimal.Ceiling(count*multiplier));

    internal void Validate(Func<string,bool>? known = null)
    {
        static void Require(bool ok,string message) { if (!ok) throw new JsonException("Crucible settings. "+message); }
        static bool Amount(int n) => n is >=1 and <=10000;
        Require(GemMinimumTier is >=2 and <=10,"Minimum Gem Forge tier must be 2–10.");
        Require(FusionBars is >=1 and <=250 && FusionEssence is >=1 and <=500 && FusionCores is >=1 and <=250,
            "Each fusion ingredient must fit its native stack.");
        Require(EnhanceDiscount is >=0 and <=90 && RarityDiscount is >=0 and <=90 && ReforgeDiscount is >=0 and <=90,
            "Equipment discounts must be 0–90%.");
        Require(GemDiscount is 0 or 10 or 20 or 25 or 30 or 40, "Use a supported gem discount.");
        foreach (decimal n in new[]{StationCost,RarityMetal,RarityEssence,ReforgeMetal,ReforgeRunes})
            Require(n is >=0.1m and <=10m && decimal.Round(n,2)==n,"Use multipliers from 0.10 to 10.00 in whole percent steps.");
        Require(Tiers is {Length:10} && Bands is {Length:>0 and <=10} && Rarity is {Length:4},"Expected ten tiers, pricing bands and four rarity costs.");
        int cap=0,flame=0;
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in Tiers)
        {
            if (t==null) throw new JsonException("Missing tier.");
            Require(!string.IsNullOrWhiteSpace(t.Name) && t.Name.Length<=48 && !t.Name.Any(char.IsControl) && names.Add(t.Name)
                && t.Cap>cap && t.Cap<=50 && t.Flame>=flame && t.Flame is >=1 and <=10,
                "Use unique tier names, rising caps and non-decreasing Flame Strength from 1 to 10.");
            Require(t.Materials is {Count:>=1 and <=8} && t.Materials.Values.All(Amount),"Each tier needs 1–8 positive costs of at most 10,000.");
            cap=t.Cap;
            flame=t.Flame;
        }
        var initial=new CrucibleSettings().Tiers[0].Materials;
        Require(Tiers[0].Flame==1 && Tiers[0].Materials.Count==initial.Count && initial.All(p=>Tiers[0].Materials.GetValueOrDefault(p.Key)==p.Value),
            "The first tier uses Oswald’s fixed crafting recipe.");
        Require(cap==50,"The final cap must be 50.");
        int end=0;
        foreach (var band in Bands)
        {
            if (band==null) throw new JsonException("Missing band.");
            Require(band.From==end+1 && band.To>=band.From && band.To<=50 && band.Metal!=band.Essence &&
                band.Metal!=Rune && Amount(band.Bars) && Amount(band.Runes),"Use consecutive bands from level 1 through 50 with valid material prices.");
            end=band.To;
        }
        Require(end==50 && Rarity.All(c=>c!=null && Amount(c.Metal) && Amount(c.Essence)),"Check region coverage and rarity costs.");
        foreach (var name in Materials())
            Require(!string.IsNullOrWhiteSpace(name) && name.Length<=100 && name.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_') &&
                (known==null || known(name)), $"Invalid material {name}.");
        Require(Bands.Select(b=>b.Metal).Distinct().All(m=>Bands.Where(b=>b.Metal==m).Sum(b=>(b.To-b.From+1)*Scale(b.Bars,ReforgeMetal))<=100000)
            && Bands.Sum(b=>(b.To-b.From+1)*Scale(b.Runes,ReforgeRunes))<=100000,"Maximum combined costs exceed the game limit.");
    }

    internal (string Metal,int Count,string Essence,int Units) Price(int level,ItemRarity current)
    {
        var region=Bands.First(b=>level>=b.From && level<=b.To);
        var step=Rarity[(int)current];
        return (region.Metal,Scale(step.Metal,RarityMetal),region.Essence,Scale(step.Essence,RarityEssence));
    }
}

internal sealed record TierOffer(string Name,int Flame,int Cap,uint Icon,ForgeCost[] Costs,bool Fragmented)
{
    // Existing settings can still carry the original abbreviated default.
    [System.Text.Json.Serialization.JsonIgnore]
    public string Title => Name=="Tempered Iron Crucible" ? "Tempered Iron Ember Crucible" : Name;
}
internal sealed record FusionOffer(bool Enabled,bool? Researcher,bool? Recipe,
    int Enhance,int Rarity,int Reforge,int Gem,bool Free)
{
    public string Issue(int flame)
    {
        if (!Enabled) return "The host disabled Ascendant fusion.";
        if (flame<10) return "Increase Flame Strength to 10.";
        if (Researcher==null || Recipe==null) return "Waiting for Ancient Researcher progression.";
        if (Researcher!=true) return "Rescue Loraine Crim, the Ancient Researcher.";
        return Recipe==true ? "" : "Unlock the Placeable Gem Forge recipe with Loraine.";
    }
}
internal sealed record Rate(int From,int To,ForgeCost Metal,int Runes);
internal sealed record ForgeProgress(int Tier,bool Enabled,bool RequireFlame,TierOffer[] Tiers,Rate[] Bands,
    ForgeCost Rune,string StationIssue,bool Paid=false,FusionOffer? Fusion=null)
{
    public static readonly string[] Numerals=["","I","II","III","IV","V","VI","VII","VIII","IX","X","XI"];
    public TierOffer Current => Tiers[Tier-1];
    public int Required(int level) => Array.FindIndex(Tiers,t=>t.Cap>=level)+1;
    public int FlameNeeded(int level) => Math.Max((level+4)/5,
        Enabled && Required(level)>0 ? Tiers[Required(level)-1].Flame : 0);
    public int BaseLimit(int character,int flame)
    {
        int cap=Enabled ? Current.Cap : Tiers[^1].Cap;
        if (RequireFlame)
        {
            cap=Math.Min(cap,5*flame);
            if (Enabled) cap=Math.Min(cap,Tiers.LastOrDefault(t=>t.Flame<=flame)?.Cap ?? 0);
        }
        return Math.Min(character,cap);
    }
    public string[] Restrictions(int level,int character,int flame)
    {
        int needed=Required(level);
        if (level<1 || needed==0) return ["Outside the level 1–50 schedule."];
        var limits=new List<string>();
        if (character<level) limits.Add($"Character level {level} needed (now {character}).");
        if (Enabled && Tier<needed) limits.Add($"Upgrade to tier {Numerals[needed]} (now {Numerals[Tier]}).");
        int needFlame=FlameNeeded(level);
        if (RequireFlame && flame<needFlame) limits.Add($"Flame Strength {needFlame} needed (now {flame}).");
        return limits.ToArray();
    }

    public string StationReason(int target,int flame)
    {
        if (Tier==Tiers.Length) return "Maximum tier reached.";
        if (target<1 || target>Tiers.Length) return "Invalid tier.";
        if (target<=Tier) return "Already unlocked.";
        var reasons=new List<string>();
        if (target!=Tier+1) reasons.Add($"Upgrade to tier {Numerals[target-1]} first.");
        if (target==11 && !Paid)
        {
            var issue=Fusion?.Issue(flame) ?? "Waiting for fusion requirements.";
            if (issue.Length>0) reasons.Add(issue);
        }
        if (target!=11 && RequireFlame && flame<Tiers[target-1].Flame)
            reasons.Add($"Flame Strength {Tiers[target-1].Flame} needed (now {flame}).");
        if (StationIssue.Length>0) reasons.Add(StationIssue);
        return string.Join(" ",reasons);
    }

    public ForgeCost[] Reforge(int start,int end)
    {
        if (start<1 || start>=end || end>50) return [];
        var totals=new Dictionary<uint,ForgeCost>();
        int runes=0;
        foreach (var band in Bands)
        {
            int n=Math.Min(end,band.To)-Math.Max(start,band.From-1);
            if (n<=0) continue;
            var metal=band.Metal;
            int prior=totals.GetValueOrDefault(metal.Item)?.Needed ?? 0;
            totals[metal.Item]=metal with {Needed=prior+n*metal.Needed};
            runes+=n*band.Runes;
        }
        ForgeCost[] costs=[..totals.Values,Rune with {Needed=runes}];
        return Tier==11 && Fusion!=null ? costs.Select(c=>c.Discount(Fusion.Reforge)).ToArray() : costs;
    }

    public (int Safe,int Affordable) Targets(int start,int end,ForgeStock stock)
    {
        if (start<1 || end<=start) return (start,start);
        int safe=end;
        while (safe>start && Reforge(start,safe).Length>ForgeStock.CostLimit) safe--;
        int low=start, high=safe;
        while (low<high)
        {
            int mid=(low+high+1)/2;
            if (stock.Plan(Reforge(start,mid)).Length>0) low=mid;
            else high=mid-1;
        }
        return (safe,low);
    }
}
