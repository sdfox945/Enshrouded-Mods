using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Kiln;

namespace EmbervaleReforged;

internal sealed record GemStatRow(uint Id,string Label,int Raw,string Format,float Factor,string Scaling,
    string Source,string Input,bool Signed,bool Scaled,uint Config=0)
{
    public const string GemLevelInput="bbf879a8-9af2-4516-830d-e201d7370f02";
    public bool SupportedScale => Scaling=="WeaponPowerCreep" && Source=="Self" &&
        string.Equals(Input,GemLevelInput,StringComparison.OrdinalIgnoreCase) && float.IsFinite(Factor);
}

internal sealed record StockGemStats(uint Item,Guid Program,string Rarity,GemStatRow[] Rows,Guid ItemGuid=default);

internal sealed record GemStat(string Label,string Text,double Amount,int Benefit,uint Id);
internal sealed record GemReadout(string? Description,ItemRarity? Rarity,GemStatRow[] Rows,CultureInfo Culture,uint StockEffect=0)
{
    private readonly Dictionary<(uint Item,int Level,float? Creep),(GemStat[] Stats,string? Text)> _levels=[];

    public (GemStat[] Stats,string? Text) AtLevel(uint item,int level,float? creep)
    {
        var key=(item,level,creep);
        if (_levels.TryGetValue(key,out var existing)) return existing;
        if (_levels.Count>=24) _levels.Clear();
        var stats=GemStatistics.Resolve(item,Rows,level,creep,Culture);
        var text=StockEffect==item ? GemEffects.Dynamic(item,stats)??Description : Description;
        return _levels[key]=(stats,text);
    }

    public (GemStat[] Current,GemStat[] Target) Values(uint item,int level,int target,float? creep) =>
        (AtLevel(item,level,creep).Stats,target>level ? AtLevel(item,target,creep).Stats : []);
}

internal static partial class GemStatistics
{
    private static readonly Lazy<Dictionary<uint,StockGemStats>> Definitions=new(LoadStock);
    private static Dictionary<uint,StockGemStats> LoadStock()
    {
        using var file=typeof(GemStatistics).Assembly.GetManifestResourceStream("StockGemStats.json");
        return file==null ? [] :
            (JsonSerializer.Deserialize<StockGemStats[]>(file,new JsonSerializerOptions {PropertyNameCaseInsensitive=true})??[])
                .ToDictionary(gem=>gem.Item);
    }
    public static IReadOnlyDictionary<uint,StockGemStats> Stock => Definitions.Value;

    public static GemStatRow[] ReadRows(JsonNode? root,Func<uint,string?> local,StockGemStats? fallback)
    {
        if ((root is JsonObject wrapper ? wrapper["value"] : root) is not JsonArray values) return [];
        var rows=new List<GemStatRow>();
        foreach (var value in values.OfType<JsonObject>())
        {
            var key=value["locaId"] is JsonObject hash ? hash["value"] : value["locaId"];
            if (key is not JsonValue idNode || !idNode.TryGetValue<uint>(out uint id) || id==0 ||
                value["value"] is not JsonValue rawNode || !rawNode.TryGetValue<int>(out int raw)) continue;
            var label=Clean(local(id))??fallback?.Rows.FirstOrDefault(r=>r.Id==id)?.Label;
            if (string.IsNullOrWhiteSpace(label)) continue;
            var scale=value["scaleData"] as JsonObject;
            rows.Add(new(id,label,raw,Text(value["valueFormat"]),Float(scale?["scaleFactor"]),
                Text(scale?["function"]),Text(scale?["sourceEntityType"]),Text(scale?["scalingInputValue"]),
                Flag(value["isSigned"]),Flag(value["isScaled"])));
        }
        return rows.ToArray();
    }

    private static string Text(JsonNode? value) => value is JsonValue node && node.TryGetValue<string>(out var text) ? text : "";
    private static float Float(JsonNode? value) => value is JsonValue node && node.TryGetValue<float>(out float n) ? n : float.NaN;
    private static bool Flag(JsonNode? value) => value is JsonValue node && node.TryGetValue<bool>(out bool b) && b;

    // The materialized UI rows contain milliseconds and percent points. The
    // WeaponPowerCreep scale contributes seconds or a fraction to those formats.
    public static GemStat[] Resolve(uint item,IEnumerable<GemStatRow> rows,int level,float? creep,CultureInfo culture)
    {
        var result=new List<GemStat>();
        foreach (var row in rows)
        {
            double amount=row.Raw;
            if (row.Scaled)
            {
                if (level<1 || !row.SupportedScale || creep is not float factor || !float.IsFinite(factor) || factor<0)
                    continue;
                float increase=level*factor*row.Factor;
                amount+=row.Format switch { "Duration"=>increase*1000f,"Percentage"=>increase*100f,"Float"=>increase*100f,_=>increase };
            }
            if (!double.IsFinite(amount) || Math.Abs(amount)>int.MaxValue) continue;
            string? display=Display(row,amount,culture);
            if (display!=null) result.Add(new(row.Label,display,amount,Benefit(item,row.Label),row.Id));
        }
        return result.ToArray();
    }

    private static string? Display(GemStatRow row,double raw,CultureInfo culture)
    {
        string Sign(double value) => row.Signed && value>0 ? "+" : "";
        if (row.Format=="Duration")
        {
            if (raw<0) return null;
            int seconds=(int)(raw/1000);
            if (seconds>=60) return $"{seconds/60}:{seconds%60:00} min";
            double tenth=Math.Truncate(raw/100)/10.0;
            return Sign(tenth)+tenth.ToString("0.#",culture)+"s";
        }
        double value=row.Format=="Float" ? raw/100 : Math.Round(raw,MidpointRounding.AwayFromZero);
        return row.Format switch {
            "Float"=>Sign(value)+value.ToString("0.##",culture),
            "Normal"=>Sign(value)+value.ToString("0",culture),
            "Percentage"=>Sign(value)+value.ToString("0",culture)+"%",
            "DurationMilliseconds"=>Sign(value)+value.ToString("0",culture)+"ms",
            _=>null
        };
    }

    private static int Benefit(uint item,string label)
    {
        if (item==100480458u && label=="Debuff Duration") return -1; // Battle Mania's regeneration pause.
        if (label.Contains("Damage",StringComparison.OrdinalIgnoreCase) ||
            label.Contains("Regeneration",StringComparison.OrdinalIgnoreCase) ||
            label.Contains("Trigger Chance",StringComparison.OrdinalIgnoreCase) ||
            label.EndsWith("Ally Level",StringComparison.OrdinalIgnoreCase) || label=="Skull Companion Level") return 1;
        return 0;
    }

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex Markup();

    [GeneratedRegex(@"[.]{3,}|…|%(?:[0-9]+\$)?[a-zA-Z]|\{[^\r\n{}]+\}")]
    private static partial Regex Placeholder();

    public static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var plain=Markup().Replace(text,"").Replace("\\n","\n").Replace("%%","%").Trim();
        return plain.Length==0 || Placeholder().IsMatch(plain) ? null : plain;
    }
}
