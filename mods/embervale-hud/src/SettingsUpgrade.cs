using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Kiln;

namespace EmbervaleHud;

internal static class SettingsUpgrade
{
    internal static void Upgrade<T>(string path)
    {
        string original;
        try
        {
            original = File.ReadAllText(path);
        }
        catch (FileNotFoundException)
        {
            return;
        }
        catch (DirectoryNotFoundException)
        {
            return;
        }

        string? updated = GroupLegacySettings<T>(original);
        if (updated is null)
            return;

        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string backup = temporary[..^4] + ".before-hud-groups.bak";
        try
        {
            File.WriteAllText(temporary, updated);
            if (File.ReadAllText(path) != original)
                throw new IOException("HUD settings changed during migration. Reload the mod to try again.");
            File.Replace(temporary, path, backup);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    internal static string? GroupLegacySettings<T>(string original)
    {
        if (JsonNode.Parse(original, new JsonNodeOptions { PropertyNameCaseInsensitive = true },
            new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }) is not JsonObject root)
            throw new JsonException("Expected HUD settings object.");
        if (root.TryGetPropertyValue("schemaVersion", out var schema) &&
            (schema is not JsonValue valueNode || !valueNode.TryGetValue<int>(out int version) || version is < 0 or > 1))
            throw new JsonException("Unsupported HUD settings schema.");

        bool changed = false;
        bool hadLegacyScale = typeof(T) == typeof(ClientSettings) && root.ContainsKey("overheadSizePercent");
        foreach (var section in typeof(T).GetProperties())
        {
            string groupName = Key(section);
            foreach (var property in section.PropertyType.GetProperties())
            {
                string previousName = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
                if (!root.TryGetPropertyValue(previousName, out var value))
                    continue;

                if (!root.ContainsKey(groupName))
                    root[groupName] = new JsonObject(new JsonNodeOptions { PropertyNameCaseInsensitive = true });
                if (root[groupName] is not JsonObject group)
                    throw new JsonException($"Cannot move HUD settings into '{groupName}' because it is not an object.");

                string name = Key(property);
                if (!group.ContainsKey(name))
                    group[name] = value?.DeepClone();
                root.Remove(previousName);
                changed = true;
            }
        }
        if (hadLegacyScale && root["scaleAndAppearance"] is JsonObject appearance &&
            !appearance.ContainsKey("overheadDamageIconScale"))
            appearance["overheadDamageIconScale"] = appearance["overheadBarGroupScale"]?.DeepClone();

        return changed ? root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine : null;
    }

    private static string Key(PropertyInfo property) =>
        property.GetCustomAttribute<ConfigKeyAttribute>()?.Key ?? JsonNamingPolicy.CamelCase.ConvertName(property.Name);
}
