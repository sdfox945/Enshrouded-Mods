using System.Text.Json.Nodes;
using EmbervaleReforged;

internal static class ConfigurationChecks
{
    public static void Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "reforged-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var path = Path.Combine(root, "embervale-reforged-server.json");
            // Represents a coordinated copy of the Crucible section from a customized combined config.
            File.WriteAllText(path, """
            {
              "crucible": {
                // Keep the operator's note with the field.
                "allowMagicChests": false,
                "rarityEssence": 1.75,
                "requireFlame": false,
                "reforgeRunes": 0.75,
              },
            }
            """);
            var file = new CrucibleSettingsFile(path);
            file.Load();
            Require(file.LastError is null);
            var initial = file.Value.Crucible;
            Require(!initial.AllowMagicChests && !initial.RequireFlame && initial.ReforgeRunes == .75m &&
                initial.RarityEssence == 1.75m && initial.Bands.Length == 10);
            Require(file.TrySet("crucible.rarityEssence", 2.50m) is null);
            Require(File.ReadAllText(path).Contains("// Keep the operator's note") &&
                !file.Value.Crucible.AllowMagicChests && file.Value.Crucible.RarityEssence == 2.50m);
            string good = File.ReadAllText(path);
            Require(file.TrySet("crucible.rarityEssence", 10.01m) is not null &&
                File.ReadAllText(path) == good);
            File.WriteAllText(path, """{"crucible":{"reforgeRunes":0.09}}""");
            file.Load();
            Require(file.LastError is not null && file.Value.Crucible.ReforgeRunes == .75m);
            File.WriteAllText(path, """{"enemyDropMultiplier":3,"crucible":{}}""");
            file.Load();
            Require(file.LastError is not null && file.Value.Crucible.RarityEssence == 2.50m);
            File.WriteAllText(path, good);
            file.Load();
            Require(file.LastError is null && file.Value.Crucible.RarityEssence == 2.50m);
            Console.WriteLine("PASS Crucible configuration mapping, JSONC comments, invalid edits and last-good values");
        }
        finally
        {
            File.Delete(Path.Combine(root, "embervale-reforged-server.json"));
            Directory.Delete(root);
        }
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Configuration regression.");
    }
}
