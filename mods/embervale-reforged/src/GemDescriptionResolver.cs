using System.Globalization;
using System.Text.RegularExpressions;
using Kiln;

namespace EmbervaleReforged;

internal enum GemIdentity { Unknown, NoDefinition, NoProgram, Corroborated, ExactProgram, Conflict, Custom }
internal enum GemTextSource { None, Native, Stock }
internal readonly record struct GemEvidence(bool HasDefinition,Guid Program,bool FromMod,
    Guid ItemGuid=default,bool? IsWeaponGem=null,Guid DataProgram=default);
internal sealed record GemResolution(GemReadout Readout,GemIdentity Identity,GemTextSource Source,bool RejectedText)
{
    public int RetryMs => (Source==GemTextSource.None && Identity!=GemIdentity.Conflict && Identity!=GemIdentity.Custom ||
        Readout.Rows.Length==0 || Identity is GemIdentity.NoDefinition or GemIdentity.NoProgram ||
        Identity==GemIdentity.Corroborated) ? 1600 : 15_000;
}

internal static class GemDescriptionResolver
{
    public static GemResolution Resolve(uint item,GemEvidence evidence,string? native,GemStatRow[] rows,
        ItemRarity? rarity,CultureInfo culture)
    {
        var stock=GemStatistics.Stock.GetValueOrDefault(item);
        var identity=Identify(stock,evidence,rows);
        string? description=GemStatistics.Clean(native);
        var source=description==null ? GemTextSource.None : GemTextSource.Native;
        if (description==null && stock!=null && identity is GemIdentity.ExactProgram or GemIdentity.Corroborated)
        {
            description=GemEffects.Stock(item,stock.Program);
            if (description!=null) source=GemTextSource.Stock;
        }
        return new(new(description,rarity,rows,culture,source==GemTextSource.Stock ? item : 0),identity,source,
            description!=native && !string.IsNullOrWhiteSpace(native) && source!=GemTextSource.Native);
    }

    private static GemIdentity Identify(StockGemStats? stock,GemEvidence e,GemStatRow[] rows)
    {
        if (e.FromMod) return GemIdentity.Custom;
        if (stock==null) return GemIdentity.Unknown;
        if (e.IsWeaponGem==false || e.ItemGuid!=Guid.Empty && e.ItemGuid!=stock.ItemGuid ||
            e.Program!=Guid.Empty && e.Program!=stock.Program ||
            e.DataProgram!=Guid.Empty && e.DataProgram!=stock.Program) return GemIdentity.Conflict;
        if (e.Program==stock.Program || e.DataProgram==stock.Program) return GemIdentity.ExactProgram;

        // Compare structural identifiers only. Legitimate tuning can change numbers.
        bool Compatible(GemStatRow row) => stock.Rows.Any(s=>s.Id==row.Id && s.Format==row.Format);
        if (rows.Any(row=>!Compatible(row))) return GemIdentity.Conflict;
        bool signatures=rows.Length==stock.Rows.Length &&
            rows.Select(r=>r.Id).Distinct().Count()==stock.Rows.Length && rows.All(Compatible);
        bool registryIdentity=e.IsWeaponGem==true && e.ItemGuid!=Guid.Empty && e.ItemGuid==stock.ItemGuid;
        if (signatures || registryIdentity) return GemIdentity.Corroborated;
        return e.HasDefinition ? GemIdentity.NoProgram : GemIdentity.NoDefinition;
    }
}

internal static partial class GemEffects
{
    [GeneratedRegex(@"\{([0-9]+)(:t)?\}")]
    private static partial Regex StatTokens();

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<uint,(string Text,uint Id,bool Time)[]> Parsed=new();

    public static string? Dynamic(uint item,GemStat[] stats)
    {
        if (stats.Length==0) return null;
        var parts=Parsed.GetOrAdd(item,static id=>Parse(Template(id)));
        if (parts.Length==0) return null;
        var result=new System.Text.StringBuilder();
        foreach (var part in parts)
        {
            if (part.Id==0) { result.Append(part.Text); continue; }
            var stat=stats.FirstOrDefault(s=>s.Id==part.Id);
            if (stat==null) return null;
            result.Append(part.Time ? Duration(stat.Text) : stat.Text.TrimStart('+'));
        }
        return result.ToString();
    }

    private static (string,uint,bool)[] Parse(string? template)
    {
        if (template==null) return [];
        var parts=new List<(string,uint,bool)>();
        int previous=0;
        foreach (Match match in StatTokens().Matches(template))
        {
            parts.Add((template[previous..match.Index],0,false));
            parts.Add(("",uint.Parse(match.Groups[1].Value,CultureInfo.InvariantCulture),match.Groups[2].Success));
            previous=match.Index+match.Length;
        }
        parts.Add((template[previous..],0,false));
        return parts.ToArray();
    }

    private static string Duration(string display)
    {
        if (display.EndsWith(" min",StringComparison.Ordinal) && display[..^4].Split(':') is [var minutes,var seconds] &&
            int.TryParse(minutes,out int m) && int.TryParse(seconds,out int s))
            return s==0 ? $"{m} {(m==1 ? "minute" : "minutes")}" :
                $"{m} {(m==1 ? "minute" : "minutes")} and {s} {(s==1 ? "second" : "seconds")}";
        if (!display.EndsWith('s')) return display;
        var number=display[..^1];
        return number+(number=="1" ? " second" : " seconds");
    }
}
