using System.Text.RegularExpressions;
using Kiln;

namespace EmbervaleReforged;

internal sealed record EnhancementPerkText(string Summary, string? Detail);

// Keep wording and format arguments together for the later localization pass.
internal static class EnhancementText
{
    // Kiln's generic number row for a PerkBlock, distinct from a named damage or stat row.
    private const uint NativePerkValueLabel = 0xc828d898;
    private static readonly string[] ArtisanNames = ["Blacksmith", "Hunter", "Alchemist"];
    private static readonly char[] IdentifierSeparators = ['_', ':', '-', '.'];

    internal const string Heading = "Enhancement";
    internal const string Track = "Enhancements";
    internal const string Complete = "Fully enhanced";
    internal const string AllUnlocked = "All enhancement bonuses are unlocked.";
    internal const string Next = "Next enhancement";
    internal const string Earned = "Unlocked";
    internal const string Later = "Upcoming";
    internal const string NoRanks = "No enhancement ranks to show.";
    internal const string SeeBonus = "Bonus details are available in Item Upgrades.";
    internal const string SeePrice = "Check the Rune cost in Item Upgrades.";
    internal const string VisitArtisan = "Visit craftsman";
    internal const string SlotLocation = "Move this equipment into your backpack to inspect it here.";
    internal const string MissingLevel = "This copy is missing its equipment level data.";
    internal const string MissingTrack = "This copy is missing its enhancement track.";
    internal const string NoCraftsman = "No craftsman offers an enhancement for this equipment.";
    internal const string UnclearDefinition = "This equipment's enhancement information is unavailable.";
    internal const string Refreshing = "Waiting for enhancement information.";

    internal static string Craftsmen(int mask) => mask switch
    {
        1 => ArtisanNames[0], 2 => ArtisanNames[1], 4 => ArtisanNames[2],
        3 => "Blacksmith or Hunter", 5 => "Blacksmith or Alchemist", 6 => "Hunter or Alchemist",
        7 => "Blacksmith, Hunter or Alchemist", _ => "",
    };

    internal static string Ranks(int unlocked,int total) => $"{unlocked} / {total} unlocked";
    internal static string RanksWithCraftsmen(int mask,int unlocked,int total) => mask==0 ? Ranks(unlocked,total) :
        $"{Craftsmen(mask)} · {unlocked} / {total} unlocked";
    internal static string Level(int level) => $"Level {level}";
    internal static string BaseAndRanks(int level,int ranks) => $"Base level {level}  +  {ranks} enhancement levels";
    internal static string Obtain(int mask) => Single(mask)
        ? $"Visit the {Craftsmen(mask)} and select Item Upgrades to enhance this equipment."
        : $"Visit any listed craftsman and select Item Upgrades to enhance this equipment.";
    internal static string AvailableAt(int mask) => Single(mask) ? $"Available at the {Craftsmen(mask)}" : "Available at a listed craftsman";
    internal static string Rescue(int mask) => Single(mask) ? $"Rescue the {Craftsmen(mask)} to unlock this enhancement." :
        $"Rescue a compatible craftsman to unlock this enhancement: {Craftsmen(mask)}.";
    internal static string RankDetail(int level,string state,string detail) => $"Level {level} · {state}\n{detail}";
    internal static bool Single(int mask) => mask is 1 or 2 or 4;

    internal static IEnumerable<string> Wrap(string text,int length)
    {
        while (text.Length>length)
        {
            int space=text.LastIndexOf(' ',length);
            int end=space>0 ? space : length;
            yield return text[..end];
            text=text[end..].TrimStart();
        }
        if (text.Length>0) yield return text;
    }

    internal static string? Clean(string? input,int maximum=112)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        string text=Regex.Replace(input.Length<=600 ? input : input[..600],"<[^>]*>","");
        text=Regex.Replace(text,@"\s+"," ").Trim();
        if (!text.Any(char.IsLetter) || text.Contains('{') || text.Contains('}') || text.Contains('<') || text.Contains('>') ||
            Guid.TryParse(text,out _) || (!text.Contains(' ') && (text.IndexOfAny(IdentifierSeparators)>=0 ||
                text.StartsWith("0x",StringComparison.OrdinalIgnoreCase)))) return null;
        return text.Length<=maximum ? text : text[..maximum].TrimEnd()+"…";
    }

    // Only per-perk UI rows, never the item total. Scaled values require the native tooltip's context.
    internal static EnhancementPerkText? Perk(string? title,string? description,IReadOnlyList<TooltipValue> values)
    {
        string? name=Clean(title);
        string? prose=Clean(description,330);
        var rows=new List<string>();
        foreach (var value in values.Take(6))
        {
            string? label=values.Count==1 && value.LocaId==NativePerkValueLabel && name!=null ? name :
                Clean(value.Label) ?? (values.Count==1 ? name : null);
            if (label==null) continue;
            rows.Add(value.IsScaled || value.Format is TooltipValueFormat.Unknown or TooltipValueFormat.Numberless ||
                string.IsNullOrWhiteSpace(value.Display) ? label : $"{value.Display} {label}");
        }
        string? summary=rows.Count==1 ? rows[0] : name ?? prose ?? rows.FirstOrDefault();
        if (summary==null) return null;
        var details=rows.Where(row=>row!=summary).Distinct().ToList();
        if (prose!=null && prose!=summary && !details.Contains(prose)) details.Add(prose);
        string? detail=details.Count==0 ? null : string.Join("\n",details);
        return new(summary.Length<=112 ? summary : summary[..112].TrimEnd()+"…",
            detail is { Length:>420 } ? detail[..420].TrimEnd()+"…" : detail);
    }
}
