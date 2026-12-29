using Kiln;

namespace EmbervaleReforged;

internal sealed record GemProgression(int Tier, int StationCap, int FlameCap, int Effective,
    int EnhancementDiscount, int UpgradeDiscount, bool FreeInsertion, string Lock)
{
    internal static readonly int[] Caps=[10,15,20,30,35,40,45,50];
    internal static readonly uint[] EssenceIds=[1782638906,1323406480,3928746815,3561488499,
        3844432901,3844432901,417655603,2135602472];

    internal static GemProgression Create(CrucibleSettings rules,int tier,int flame,int known,int rescued)
    {
        int station=tier<2 ? 0 : rules.GemProgression ? Math.Min(50,5*tier) : 50;
        int world=rules.RequireFlame ? Math.Clamp(flame,0,10)*5 : 50;
        var reasons=new List<string>();
        if (!rules.GemForging) reasons.Add("The host has disabled gem forging.");
        if (tier<rules.GemMinimumTier)
            reasons.Add(rules.GemMinimumTier==2 ? "Requires Reinforced Ember Crucible II." :
                $"Requires Crucible tier {ForgeProgress.Numerals[rules.GemMinimumTier]}.");
        if (rules.RequireAlchemist && (rescued&4)==0)
            reasons.Add((known&4)==0 ? "Waiting for Alchemist progress." : "Rescue the Alchemist.");
        if (world<10) reasons.Add(flame>0 ? "Increase Flame Strength to 2." : "Waiting for Mother Flame progress.");
        return new(tier,station,world,Math.Min(station,world),tier==11 ? rules.EnhanceDiscount : 0,
            tier==11 ? rules.GemDiscount : 0,tier==11 && rules.FreeInsertion,string.Join(" ",reasons));
    }

    public string OverLimit(int level)
    {
        if (level<=Effective) return "";
        if (level>50) return "Above the maximum gem level of 50.";
        int need=(level+4)/5;
        return level>FlameCap ? $"Increase Flame Strength to {need}." :
            $"Requires Crucible tier {ForgeProgress.Numerals[need]}.";
    }

    public static int Region(int level) => level switch {
        <=10=>0, <=15=>1, <=20=>2, <=30=>3, <=35=>4, <=40=>5, <=45=>6, _=>7
    };

    // Use the destination for upgrade, the gem's actual level for insert/recycle.
    // Extraction costs nothing and can recover a gem from a higher-progression world.
    public ForgeType Profile(int level,ForgeAction action)
    {
        int region=Region(action==ForgeAction.Improve ? level+1 : level);
        int discount=action==ForgeAction.Improve ? UpgradeDiscount : 0;
        return Profiles[(region,discount)];
    }

    private static readonly Dictionary<(int,int),ForgeType> Profiles = BuildProfiles();
    private static Dictionary<(int,int),ForgeType> BuildProfiles()
    {
        var map=new Dictionary<(int,int),ForgeType>();
        for (int i=0;i<Caps.Length;i++)
        foreach(int discount in new[]{0,10,20,25,30,40})
        {
            var name=$"Reforged_Gem_{Caps[i]}_{discount}";
            map.Add((i,discount),new(BlockIds.Derive("embervale-reforged","template",name),
                Caps[i],EssenceIds[i],(100-discount)/100f));
        }
        return map;
    }
}
