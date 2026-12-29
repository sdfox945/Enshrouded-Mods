using System.Globalization;
using System.Text.Json;
using Kiln;

namespace Embervale.LootMultipliers;

public sealed partial class EmbervaleLootMultipliersMod
{
    private enum EditorArea { Overview, Quality, Rewards, Drops, Mining, Production, Presets, Advanced }
    private enum EditorExit { None, Cancel, Close, Refresh }

    private static readonly string[] EditorAreaNames =
        ["Overview", "Loot quality", "Personal rewards", "Drop multipliers", "Mining", "Production", "Presets", "Advanced"];
    private static readonly string[] EditorAreaArt =
        ["overview", "quality", "rewards", "drops", "mining", "production", "presets", "advanced"];
    private static readonly EditorArea[] EditorAreas = Enum.GetValues<EditorArea>();

    private sealed class EditorDraft(EditorSnapshot snapshot)
    {
        private readonly Lazy<string> _savedPreset = new(() => MatchEditorPreset(key => LootSettingsFile.From(snapshot.Saved, key)!));
        private string? _draftPreset;
        public EditorSnapshot Snapshot { get; } = snapshot;
        public Dictionary<string, object> Changes { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Invalid { get; } = new(StringComparer.OrdinalIgnoreCase);
        public ProductionPreview[] Producers { get; } = snapshot.Producers.Select(row => new ProductionPreview(row.Kind, row.Label,
            new ProduceTemplate(row.Id, TimeSpan.FromTicks(row.CycleTicks),
                row.Items.Select(item => new ProduceItem(new ItemId(item.Id), item.Amount, item.Capacity)).ToArray()))).ToArray();
        public Dictionary<uint, string> ItemNames { get; } = snapshot.Producers.SelectMany(producer => producer.Items)
            .GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.First().Name);

        public T Saved<T>(string key) => (T)LootSettingsFile.From(Snapshot.Saved, key)!;
        public T Value<T>(string key) => Changes.TryGetValue(key, out var value) ? (T)value : Saved<T>(key);
        public bool Dirty => Changes.Count != 0 || Invalid.Count != 0;
        public void Stage(string key, object value)
        {
            if (LootSettingsFile.Same(value, Value<object>(key))) return;
            if (LootSettingsFile.Same(value, Saved<object>(key))) Changes.Remove(key);
            else Changes[key] = value;
            _draftPreset = null;
        }

        public EditorChange[] Submission() => Changes.Select(pair => new EditorChange(pair.Key,
            JsonSerializer.SerializeToElement(pair.Value))).ToArray();

        public string PresetName(bool saved) => saved ? _savedPreset.Value : _draftPreset ??= MatchEditorPreset(Value<object>);

        public ProductionFactors Factors(string area)
        {
            var keys = ProductionTemplates.Keys(area == "animals" ? ProductionTemplates.Animal : ProductionTemplates.Fruit);
            return new(Value<int>(keys[0]), Value<int>(keys[1]), Value<int>(keys[2]));
        }

        public string? BlockingValidation()
        {
            if (Invalid.Count != 0) return "Correct the highlighted value before applying.";
            foreach (var (key, value) in Changes)
                if (key.StartsWith("tierOdds.", StringComparison.OrdinalIgnoreCase) && value is int[] { Length: > 0 } weights &&
                    LootOdds.Parse(weights) is null)
                    return $"{FriendlySettingName(key)} must total 100%.";
            foreach (var (area, kind) in new[] { ("animals", ProductionKind.FarmAnimal), ("fruit", ProductionKind.FruitTree) })
            {
                string prefix = kind == ProductionKind.FarmAnimal ? ProductionTemplates.Animal : ProductionTemplates.Fruit;
                if (!Changes.Keys.Any(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) continue;
                var factors = Factors(area);
                if (factors.IsIdentity) continue;
                var data = Producers.Where(producer => producer.Kind == kind).ToArray();
                if (data.Length == 0) return "Verified production templates are unavailable. Use 1× or refresh when the world is ready.";
                if (RequiredProductionStorage(data, factors) > 0) return "Correct the production capacity warning before applying.";
            }
            return null;
        }
    }

    private static string MatchEditorPreset(Func<string, object> value) => GameplayPresets.FirstOrDefault(preset => PresetValues(preset)
        .All(pair => LootSettingsFile.Same(value(pair.Key), pair.Value)))?.Label ?? "Custom profile";

    private static EditorArea SettingArea(string key)
    {
        if (IsMiningSetting(key)) return EditorArea.Mining;
        if (IsProductionSetting(key)) return EditorArea.Production;
        if (IsDropLogSetting(key)) return EditorArea.Advanced;
        if (key.StartsWith("bonusRewards.", StringComparison.OrdinalIgnoreCase)) return EditorArea.Rewards;
        return key.EndsWith("Multiplier", StringComparison.OrdinalIgnoreCase) && !key.Contains('.') ?
            EditorArea.Drops : EditorArea.Quality;
    }

    private static string FriendlySettingName(string key)
    {
        foreach (var tier in AllTiers)
        {
            if (key.Equals(tier.Path, StringComparison.OrdinalIgnoreCase)) return tier.Name + " odds";
            if (key.Equals(BonusPath(tier), StringComparison.OrdinalIgnoreCase)) return tier.Name + " bonus";
        }
        var area = SettingArea(key);
        foreach (var current in SettingsAreas())
            foreach (var control in current.Controls.Concat(AdvancedControls(current.Id)))
                if (control.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                    return area == EditorArea.Production ? (current.Id == "animals" ? "Animals · " : "Fruit trees · ") + control.Label : control.Label;
        return "Setting";
    }

    private static string PresetValueLabel(string key, object value)
    {
        if (value is bool enabled) return enabled ? "On" : "Off";
        if (value is int[] slots && key.StartsWith("bonusRewards.", StringComparison.OrdinalIgnoreCase))
            return BonusRule.Valid(slots) && slots[0] > 0 && slots[1] > 0 ? $"{slots[0]}% · {slots[1]} {(slots[1] == 1 ? "piece" : "pieces")}" : "Off";
        if (value is int[] odds) return odds.Length == 0 ? "Inherited" : string.Join(" / ", odds);
        var control = SettingsAreas().SelectMany(area => area.Controls.Concat(AdvancedControls(area.Id)))
            .FirstOrDefault(item => item.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        return Convert.ToString(value, CultureInfo.InvariantCulture) + control?.Unit;
    }

    private static bool TryEditorNumber(string text, int min, int max, bool whole, out object value)
    {
        if (whole && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int count) && count >= min && count <= max)
        {
            value = count;
            return true;
        }
        if (!whole && double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double number)
            && double.IsFinite(number) && number >= min && number <= max)
        {
            value = number;
            return true;
        }
        value = 0;
        return false;
    }

    private static string MiningSnapshotStatus(EditorDraft draft)
    {
        if (draft.Snapshot.MiningRestart) return "Saved mining changes need a host restart.";
        var observed = draft.Snapshot.ActiveMining;
        if (observed.Count == 0) return "Active rates unavailable";
        if (MiningCatalog.Materials.Any(material => observed.TryGetValue(material.Cell, out int active) &&
            active != MiningSettings.AdjustRate(material.BaseRate, draft.Saved<int>(MiningSettings.Key(material.Group)))))
            return "Active rates differ from saved projections.";
        return observed.Count == MiningCatalog.Materials.Length ? "Observed rates match saved projections" : "Some active rates are unavailable";
    }

    private static bool EditorSidebarFits(float availableWidth, float railWidth, float nominalPane, float fontSize) =>
        availableWidth >= railWidth + Math.Max(nominalPane, fontSize * 22);

    private static float EditorBodyHeight(float availableAfterHeader, float footerHeight, float gap, float inset) =>
        Math.Max(1, availableAfterHeader - footerHeight - gap - inset);
}
