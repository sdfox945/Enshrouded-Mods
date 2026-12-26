using System.Text.Json;

namespace EmbervaleProvisions;

internal static class ConfigChecks
{
    internal static void Run(Action<string, bool> check)
    {
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        const string old = """
            // José's interface
            { "holdToInspect": true /* keep, too */, "wheelScale": 0.823,
              /* keep this note */ "future": { "holdToInspect": false, "wheelScale": 444 }, }
            """;
        var prefs = Preferences.Upgrade(old, out var first);
        check("legacy hold keeps confirmation and fractional zoom",
            prefs?.Snapshot() is { Mode: Activation.HoldAndRelease, Review: true } && prefs.Layout.WheelScale == 82.3);
        using (var upgraded = JsonDocument.Parse(first!, options))
        {
            var root = upgraded.RootElement;
            check("remove only old root keys", !root.TryGetProperty("wheelScale", out _) &&
                !root.TryGetProperty("holdToInspect", out _) && root.GetProperty("future").GetProperty("wheelScale").GetInt32() == 444);
            check("legacy comment and future setting retained", first!.Contains("José") && first.Contains("keep this note") && first.Contains("keep, too") &&
                !root.GetProperty("future").GetProperty("holdToInspect").GetBoolean());
            check("commit group values in one pass", root.GetProperty("interaction").GetProperty("reviewBeforeUse").GetBoolean() &&
                root.GetProperty("layout").GetProperty("wheelScale").GetDouble() == 82.3);
        }
        Preferences.Upgrade(first!, out var repeat);
        check("no rewrite after conversion", repeat == null);

        const string mixed = """
            { "layout": {"wheelScale":127, "globalScale":102}, "holdToInspect": true,
              "Interaction": {"activation":"HoldAndClick", "reviewBeforeUse":false},
              "readability": {"textScale":117}, "WheelScale": 0.82 }
            """;
        var stale = Preferences.Upgrade(mixed, out var clean);
        using (var kept = JsonDocument.Parse(clean!, options))
        {
            var root = kept.RootElement;
            check("retire stale flat keys without replay", stale == null && !root.TryGetProperty("WheelScale", out _) &&
                !root.TryGetProperty("holdToInspect", out _));
            check("grouped settings and custom sections win", root.GetProperty("layout").GetProperty("wheelScale").GetInt32() == 127 &&
                !root.GetProperty("Interaction").GetProperty("reviewBeforeUse").GetBoolean() &&
                root.GetProperty("readability").GetProperty("textScale").GetInt32() == 117);
        }
        check("legacy toggle keeps review", Preferences.Upgrade("""{"HOLDToInspect":false}""")?.Snapshot()
            is { Mode: Activation.ToggleAndSelect, Review: true, Wheel: 100 });
        check("scale-only retains M1.5 defaults", Preferences.Upgrade("""{"wheelScale":1.08}""")?.Snapshot()
            is { Mode: Activation.ToggleAndSelect, Review: true, Wheel: 108 });
        try
        {
            Preferences.Upgrade("""{"holdToInspect":true,"layout":""");
            check("invalid JSON refused", false);
        }
        catch (JsonException) { check("invalid JSON refused", true); }
        foreach (var text in new[] { "{}", """{"wheelScale":"0.82"}""", """{"wheelScale":9}""",
                     """{"layout":{},"holdToInspect":true}""", """{"holdToInspect":true,"HoldToInspect":false}""",
                     """{"interaction":null,"layout":{},"wheelScale":1}""" })
        {
            Preferences.Upgrade(text, out var rewritten);
            check("leave unrelated or ambiguous settings to Kiln " + text, rewritten == null);
        }

        string folder = Directory.CreateTempSubdirectory("provisions-config-").FullName;
        string path = Path.Combine(folder, "preferences.json");
        try
        {
            File.WriteAllText(path, old);
            Preferences.ReplaceLegacy(path, old, first!);
            string backup = Directory.GetFiles(folder, "*.before-m2.bak").Single();
            check("one-time rollback copy", File.ReadAllText(backup) == old && File.ReadAllText(path) == first);
            Preferences.ReplaceLegacy(path, old, mixed);
            check("do not replace a concurrent edit", File.ReadAllText(path) == first && Directory.GetFiles(folder).Length == 2);
        }
        finally
        {
            foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
            Directory.Delete(folder);
        }
    }
}
