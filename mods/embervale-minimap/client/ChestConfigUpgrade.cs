// SPDX-License-Identifier: MIT
using System.Text.Json;
using System.Text.Json.Nodes;

namespace EmbervaleMinimap;

internal static class ChestConfigUpgrade
{
    internal static void Apply(string path)
    {
        if (!File.Exists(path)) return;

        // Run before Config.Register adds defaults for any missing fields.
        string original = File.ReadAllText(path);
        const string legacyKey = "showWorldLootChests";
        if (!original.Contains(legacyKey, StringComparison.OrdinalIgnoreCase)) return;
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        if (JsonNode.Parse(original, documentOptions: options) is not JsonObject settings) return;
        var oldKeys = settings.Select(entry => entry.Key)
            .Where(key => string.Equals(key, legacyKey, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (oldKeys.Length == 0) return;

        if (settings[oldKeys[^1]] is JsonValue oldValue &&
            oldValue.GetValueKind() is JsonValueKind.True or JsonValueKind.False or JsonValueKind.String)
        {
            foreach (string key in new[] { "showGoldChests", "showSilverChests", "showWoodenChests" })
                if (!settings.Any(entry => string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)))
                    settings[key] = oldValue.DeepClone();
        }
        foreach (string key in oldKeys) settings.Remove(key);

        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var json = settings.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(temporary, json + Environment.NewLine);
            if (File.ReadAllText(path) != original) throw new IOException("The settings file changed during the upgrade.");
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
