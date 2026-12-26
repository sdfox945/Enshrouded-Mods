using System.Text;
using System.Text.Json;
using Kiln;

namespace EmbervaleProvisions;

public sealed class WorldSettings
{
    [Comment("Allow a player to replace a selected active food effect. The old timer is lost even if eating fails.")]
    public bool AllowGuidedReplacement { get; set; } = true;
}


public enum Activation { HoldAndRelease, HoldAndClick, ToggleAndSelect }
public enum Prompts { Automatic, Keyboard, Controller }
public sealed class Preferences
{
    public LayoutOptions Layout { get; set; } = new();
    public ReadabilityOptions Readability { get; set; } = new();
    public AppearanceOptions Appearance { get; set; } = new();
    public InteractionOptions Interaction { get; set; } = new();

    // Kiln keeps unknown fields across rewrites. Migrate before registration,
    // avoiding an intermediate save with the new quick-use defaults.
    internal static ModConfig<Preferences> Register()
    {
        var path = Path.Combine(Config.Directory, "embervale-provisions-client.json");
        Preferences? fallback = null;
        try
        {
            if (File.Exists(path))
            {
                string source = File.ReadAllText(path);
                fallback = Upgrade(source, out var updated);
                if (updated != null) ReplaceLegacy(path, source, updated);
                fallback = null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Kiln diagnoses malformed or unreadable files. Keep reviewed use in
            // memory if a pure M1.5 file was readable but could not be replaced.
        }
        var config = Config.Register<Preferences>(ConfigKind.Client);
        if (fallback != null)
        {
            config.Value.Interaction = fallback.Interaction;
            config.Value.Layout = fallback.Layout;
        }
        return config;
    }

    internal static void ReplaceLegacy(string path, string source, string updated)
    {
        string stem = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(stem + ".tmp", updated);
            if (File.ReadAllText(path) == source)
                File.Replace(stem + ".tmp", path, stem + ".before-m2.bak");
        }
        finally { File.Delete(stem + ".tmp"); }
    }

    internal static Preferences? Upgrade(string source) => Upgrade(source, out _);

    internal static Preferences? Upgrade(string source, out string? updated)
    {
        updated = null;
        var bytes = Encoding.UTF8.GetBytes(source);
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions
            { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Allow });
        while (reader.Read() && reader.TokenType == JsonTokenType.Comment) { }
        if (reader.TokenType != JsonTokenType.StartObject) return null;
        int first = (int)reader.BytesConsumed;
        byte[]? edited = null;
        bool? hold = null;
        double? scale = null;
        bool layout = false, interaction = false;
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1) continue;
            int start = (int)reader.TokenStartIndex;
            string key = reader.GetString()!;
            while (reader.Read() && reader.TokenType == JsonTokenType.Comment) { }
            if (key.Equals("holdToInspect", StringComparison.OrdinalIgnoreCase))
            {
                if (hold.HasValue || reader.TokenType is not (JsonTokenType.False or JsonTokenType.True)) return null;
                hold = reader.GetBoolean();
            }
            else if (key.Equals("wheelScale", StringComparison.OrdinalIgnoreCase))
            {
                if (scale.HasValue || reader.TokenType != JsonTokenType.Number || !reader.TryGetDouble(out var value) ||
                    value is < .8 or > 1.08) return null;
                scale = value;
            }
            else
            {
                if (key.Equals("layout", StringComparison.OrdinalIgnoreCase))
                {
                    if (layout || reader.TokenType != JsonTokenType.StartObject) return null;
                    layout = true;
                }
                if (key.Equals("interaction", StringComparison.OrdinalIgnoreCase))
                {
                    if (interaction || reader.TokenType != JsonTokenType.StartObject) return null;
                    interaction = true;
                }
                reader.Skip();
                continue;
            }
            // Erase only the flat scalar in the working copy. Unrelated JSONC,
            // including unknown keys and player comments, remains intact.
            int end = (int)reader.BytesConsumed;
            (edited ??= bytes.ToArray()).AsSpan(start, end - start).Fill((byte)' ');
            // The next separator may follow a comment that contains commas.
            var next = reader;
            while (next.Read())
            {
                edited.AsSpan(end, (int)next.TokenStartIndex - end).Replace((byte)',', (byte)' ');
                if (next.TokenType != JsonTokenType.Comment) break;
                end = (int)next.BytesConsumed;
            }
        }
        if (edited == null || layout != interaction) return null;

        using var valid = JsonDocument.Parse(edited, new JsonDocumentOptions
            { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        string clean = Encoding.UTF8.GetString(edited);
        if (layout)
        {
            updated = clean;
            return null;
        }

        var prefs = new Preferences();
        prefs.Interaction.Activation = hold == true ? Activation.HoldAndRelease : Activation.ToggleAndSelect;
        prefs.Interaction.ReviewBeforeUse = true;
        prefs.Layout.WheelScale = Math.Round((scale ?? 1) * 100, 6);
        var groups = new { interaction = new { activation = prefs.Interaction.Activation.ToString(), reviewBeforeUse = true },
            layout = new { wheelScale = prefs.Layout.WheelScale } };
        updated = clean.Insert(Encoding.UTF8.GetCharCount(bytes, 0, first), JsonSerializer.Serialize(groups)[1..^1] + ",");
        return prefs;
    }

    internal DisplayOptions Snapshot() => new(Layout.GlobalScale, (float)Layout.WheelScale, Layout.InventoryScale,
        Layout.MealsScale, Layout.DialogScale, Readability.TextScale, Readability.TooltipScale, Readability.NotificationScale,
        Appearance.WheelOpacity, Appearance.InventoryOpacity, Interaction.Activation, Interaction.ReviewBeforeUse,
        Interaction.ConsumptionNotifications, Interaction.Prompts, Interaction.AnalogThreshold / 100f);
}

public sealed class LayoutOptions
{
    [Range(75, 125, 5)] public int GlobalScale { get; set; } = 100;
    [Range(50, 150, 5)] public double WheelScale { get; set; } = 80;
    [Range(50, 150, 5)] public int InventoryScale { get; set; } = 85;
    [Range(50, 150, 5)] public int MealsScale { get; set; } = 85;
    [Range(50, 150, 5)] public int DialogScale { get; set; } = 75;
}
public sealed class ReadabilityOptions
{
    [Range(85, 130, 5)] public int TextScale { get; set; } = 100;
    [Range(75, 125, 5)] public int TooltipScale { get; set; } = 100;
    [Range(75, 125, 5)] public int NotificationScale { get; set; } = 100;
}
public sealed class AppearanceOptions
{
    [Range(35, 100, 5)] public int WheelOpacity { get; set; } = 70;
    [Range(65, 100, 5)] public int InventoryOpacity { get; set; } = 95;
}
public sealed class InteractionOptions
{
    public Activation Activation { get; set; } = Activation.HoldAndRelease;
    public bool ReviewBeforeUse { get; set; }
    public bool ConsumptionNotifications { get; set; } = true;
    public Prompts Prompts { get; set; }
    [Comment("Stick travel needed to select a provision, in percent.")]
    [Range(30, 85, 1)] public int AnalogThreshold { get; set; } = 46;
}
