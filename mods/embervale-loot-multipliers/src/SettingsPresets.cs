using Kiln;

namespace Embervale.LootMultipliers;

public sealed partial class EmbervaleLootMultipliersMod
{
    private enum PresetScope { All, Drops, Production, Mining }
    private static string ScopeLabel(PresetScope scope) => scope switch
    {
        PresetScope.Drops => "Drop quantities only",
        PresetScope.Production => "Production only",
        PresetScope.Mining => "Mining only",
        _ => "Entire gameplay preset",
    };

    private sealed record GameplayPreset(string Id, string Label, string Summary, params (string Key, object Value)[] Overrides);

    private static (string Key, object Value)[] PresetQuantities(int rate) =>
        [ ("enemyDropMultiplier", rate), ("wildlifeDropMultiplier", rate), (BeehiveMultiplierPath, rate), (FishingMultiplierPath, rate),
          ("animalProduceMultiplier", rate), ("animalStorageMultiplier", rate), ("fruitTreeProduceMultiplier", rate), ("fruitTreeStorageMultiplier", rate) ];

    private static readonly GameplayPreset[] GameplayPresets =
    [
        new("defaults", "ELM Defaults", "Enhanced rarity balance and 1× quantities and production."),
        new("vanilla", "Vanilla", "Rarity tuning and bonus gear off. All quantities and production at 1×.", ("enabled", false)),
        new("vanilla-plus", "Vanilla Plus", "Enemy and wildlife drops at 2×. Other settings use ELM Defaults.",
            ("enemyDropMultiplier", 2), ("wildlifeDropMultiplier", 2)),
        new("balanced", "Balanced", "Drops, produce yields and capacity at 2×. Production speed at 1×.", PresetQuantities(2)),
        new("farmer", "Farmer", "Animal and fruit yields and capacity at 3×. Other settings use ELM Defaults.",
            ("animalProduceMultiplier", 3), ("animalStorageMultiplier", 3), ("fruitTreeProduceMultiplier", 3), ("fruitTreeStorageMultiplier", 3)),
        new("adventurer", "Adventurer", "Chest, enemy and boss quality at 150%; enemy drops at 2×.",
            ("chestQuality", 150), ("enemyQuality", 150), ("bossQuality", 150), ("enemyDropMultiplier", 2)),
        new("builder", "Builder", "Faster terrain and quarry conversion, with moderate ore, mineral and crafting boosts."),
        new("abundance", "Abundance", "Drops, produce yields and capacity at 5×. Production speed at 1×.", PresetQuantities(5)),
    ];

    private static Dictionary<string, object> PresetValues(GameplayPreset preset, PresetScope scope = PresetScope.All)
    {
        IEnumerable<string> keys = scope switch
        {
            PresetScope.Drops => ["enemyDropMultiplier", "wildlifeDropMultiplier", BeehiveMultiplierPath, FishingMultiplierPath],
            PresetScope.Production => ProductionTemplates.Keys(ProductionTemplates.Animal).Concat(ProductionTemplates.Keys(ProductionTemplates.Fruit)),
            PresetScope.Mining => Enum.GetValues<MiningGroup>().Select(MiningSettings.Key),
            _ => LootSettingsFile.Keys.Where(key => !IsDropLogSetting(key)),
        };
        var values = keys.ToDictionary(key => key, LootSettingsFile.Default, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in preset.Overrides)
            if (values.ContainsKey(key)) values[key] = value;
        int[]? mining = preset.Id switch
        {
            "vanilla-plus" => [1, 1, 2, 2, 1, 1, 1],
            "balanced" => [1, 2, 2, 2, 2, 2, 1],
            "builder" => [3, 5, 3, 3, 1, 3, 1],
            "abundance" => [3, 5, 5, 5, 5, 5, 3],
            _ => null,
        };
        if (mining is not null)
            foreach (var group in Enum.GetValues<MiningGroup>())
                if (values.ContainsKey(MiningSettings.Key(group))) values[MiningSettings.Key(group)] = mining[(int)group];
        return values;
    }

    private string CurrentPreset(SettingsDraft draft) => GameplayPresets.FirstOrDefault(preset => PresetValues(preset)
        .All(pair => LootSettingsFile.Same(DraftValue(draft, pair.Key), pair.Value)))?.Label ?? "Custom";

    private IEnumerable<ServerRow> ProductionPreviewRows(string area, int[] values, Guid? producer)
        => BuildProductionRows(AreaProductionKind(area), ProductionData(area).ToArray(), values, producer);

    private static IEnumerable<ServerRow> BuildProductionRows(ProductionKind kind, ProductionPreview[] data, int[] values, Guid? producer,
        Func<ProduceItem, string>? nameOf = null)
    {
        var checkedCount = ProductionTemplates.Known.Count(template => template.Kind == kind);
        var factors = new ProductionFactors(values[0], values[1], values[2]);
        var rows = new List<IReadOnlyList<string>>();
        var selected = data.FirstOrDefault(p => p.Base.Template == producer) ?? data.FirstOrDefault();
        if (selected is { } preview)
        {
            var original = preview.Base;
            var interval = factors.Interval(original.Cycle);
            var newFits = original.Items.Select(item => item.Max > 0 && item.PerCycle > 0
                ? factors.Count(item.Max, factors.Capacity) / factors.Count(item.PerCycle, factors.Yield) : int.MaxValue).Min();
            foreach (var item in original.Items)
            {
                var yield = factors.Count(item.PerCycle, factors.Yield);
                var capacity = factors.Count(item.Max, factors.Capacity);
                static string Limit(int n) => n == 0 ? "Unlimited" : n.ToString();
                static long Hour(int y, int cap, TimeSpan cycle, int fits) =>
                    Math.Min(ProductionFactors.Hourly(y, cap, cycle), (long)fits * y);
                var collected = ProductionFactors.Hourly(yield, 0, interval);
                var uncollected = Hour(yield, capacity, interval, newFits);
                var label = original.Items.Count == 1 ? "" : $"{(nameOf ?? ProduceName)(item)} · ";
                rows.Add([label + "Per refill", item.PerCycle.ToString(), yield.ToString()]);
                rows.Add([label + "Capacity", Limit(item.Max), Limit(capacity)]);
                rows.Add([label + "Collected per hour", ProductionFactors.Hourly(item.PerCycle, 0, original.Cycle).ToString(), collected.ToString()]);
                var baseFits = original.Items.Select(line => line.Max > 0 && line.PerCycle > 0 ? line.Max / line.PerCycle : int.MaxValue).Min();
                rows.Add([label + "Left after 1 hour", Hour(item.PerCycle, item.Max, original.Cycle, baseFits).ToString(), uncollected.ToString()]);
            }
            rows.Insert(0, ["Interval", Duration(original.Cycle), Duration(interval)]);
        }
        if (rows.Count == 0)
        {
            yield return new ServerTextRow { Id = "production-preview-empty", Text = "Verified templates for this category are unavailable." };
            yield break;
        }
        yield return new ServerTableRow { Id = "production-preview", Columns = ["Property", "Standard", "Configured"], Rows = rows.ToArray() };
        yield return new ServerTextRow { Id = "production-preview-note", Style = ServerTextStyle.Muted,
            Text = "From empty, without pauses. Collected assumes space is cleared each refill. Left stops when a full batch no longer fits." };
        if (data.Length < checkedCount)
            yield return new ServerTextRow { Id = "production-preview-coverage", Text = $"Verified templates: {data.Length}/{checkedCount}. Missing templates are checked when available." };
    }
}
