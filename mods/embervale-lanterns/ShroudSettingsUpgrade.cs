using System.Text.Json;
using System.Text.Json.Nodes;
using Kiln;
using Kiln.Testing;
using Assert=Kiln.Testing.Assert;

namespace EmbervaleLanterns;

internal static class ShroudSettingsUpgrade
{
    // Version 1 removes the old percentage and adjustable interval. No legacy
    // timing or amount can override the approved 20 s / 30 s Shroud Time rules.
    internal const string BackupSuffix=".pre-090-v1.bak";
    internal static string? ConvertLegacy(string json)
    {
        JsonNode? parsed;
        try
        {
            parsed=JsonNode.Parse(json,documentOptions:new JsonDocumentOptions
                {CommentHandling=JsonCommentHandling.Skip,AllowTrailingCommas=true});
        }
        catch(JsonException) {return null;}
        if(parsed is not JsonObject obj) return null;
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? orbKey=null;
        var retired=new List<string>();
        try
        {
            foreach(var (name,node) in obj)
            {
                if(!seen.Add(name)) return null;
                switch(name.ToLowerInvariant())
                {
                    case "shroudpercent":
                    case "shroudinterval":
                        if(node is not JsonValue old || !old.TryGetValue<int>(out _)) return null;
                        retired.Add(name);
                        break;
                    case "shroudorb": orbKey=name; break;
                }
            }
        }
        catch(ArgumentException) {return null;}
        bool changed=retired.Count>0;
        if(orbKey!=null)
        {
            if(obj[orbKey] is not JsonValue value) return null;
            Restoration kind;
            if(value.TryGetValue<int>(out int code) && code>=0 && code<=(int)Restoration.ShroudTime)
                kind=(Restoration)code;
            else if(value.TryGetValue<string>(out var text) &&
                    Enum.TryParse(text,true,out kind) && Enum.IsDefined(kind) && !text.Contains(',')) { }
            else return null;
            string normalized=kind==Restoration.None?"None":"ShroudTime";
            if(!value.TryGetValue<string>(out var prior) || prior!=normalized)
            {
                obj[orbKey]=normalized;
                changed=true;
            }
        }
        if(!changed) return null;
        foreach(string field in retired) obj.Remove(field);
        return obj.ToJsonString(new JsonSerializerOptions {WriteIndented=true})+Environment.NewLine;
    }

    internal static bool Upgrade(string file)
    {
        if(!File.Exists(file) || File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)) return false;
        var original=File.ReadAllText(file);
        var revised=ConvertLegacy(original);
        if(revised is null) return false;
        var token=Guid.NewGuid().ToString("N");
        string backup=file+BackupSuffix;
        if(File.Exists(backup)) backup+="."+token;
        string tmp=file+"."+token+".tmp";
        File.WriteAllText(tmp,revised);
        if(File.ReadAllText(file)!=original) throw new IOException("Config changed during migration");
        File.Replace(tmp,file,backup);
        return true;
    }
}

public sealed partial class EmbervaleLanternsMod
{
    private void UpgradeShroudConfig()
    {
        try
        {
            if(ShroudSettingsUpgrade.Upgrade(Path.Combine(Config.Directory,ModId+"-gameplay-server.json")))
                Log.Info("Migrated legacy Shroud settings v1. Previous configuration retained beside the file.");
        }
        catch(Exception e) { Log.Warn($"Could not migrate Shroud settings: {e.Message}"); }
    }

    [KilnTest]
    public void LegacyShroudSettingsAreIdempotent()
    {
        foreach(var name in new[]{"None","Endurance","Arcane","Vitality","ShroudTime"})
        {
            string input="{ // legacy\n \"shroudOrb\":\""+name+"\", \"shroudPercent\":15, \"shroudInterval\":60, \"bonuses\":false, \"other\":{\"shroudInterval\":4}, }";
            string migrated=ShroudSettingsUpgrade.ConvertLegacy(input)!;
            var obj=JsonNode.Parse(migrated)!.AsObject();
            Assert.Equal(name=="None"?"None":"ShroudTime",obj["shroudOrb"]!.GetValue<string>());
            Assert.False(obj["bonuses"]!.GetValue<bool>());
            Assert.Equal(4,obj["other"]!["shroudInterval"]!.GetValue<int>());
            Assert.False(obj.ContainsKey("shroudPercent") || obj.ContainsKey("shroudInterval"));
            Assert.True(ShroudSettingsUpgrade.ConvertLegacy(migrated)==null);
        }
        foreach(var bad in new[]{"", "{", "null", "{}", "{\"shroudOrb\":\"None\"}",
            "{\"shroudOrb\":\"bad\",\"shroudPercent\":20}", "{\"shroudOrb\":false}", "{\"shroudInterval\":null}"})
            Assert.True(ShroudSettingsUpgrade.ConvertLegacy(bad)==null);
    }
}
