using System.Globalization;
using Kiln;
using Kiln.Registry;

namespace Embervale.LootMultipliers;

public sealed class MiningSettings
{
    [Range(1, 10, 1)] public int Terrain { get; set; } = 1;
    [Range(1, 10, 1)] public int Stone { get; set; } = 1;
    [Range(1, 10, 1)] public int Metals { get; set; } = 1;
    [Range(1, 10, 1)] public int Minerals { get; set; } = 1;
    [Range(1, 10, 1)] public int Gems { get; set; } = 1;
    [Range(1, 10, 1)] public int Crafting { get; set; } = 1;
    [Range(1, 10, 1)] public int Essence { get; set; } = 1;

    internal int For(MiningGroup group) => group switch
    {
        MiningGroup.Terrain => Terrain, MiningGroup.Stone => Stone, MiningGroup.Metals => Metals,
        MiningGroup.Minerals => Minerals, MiningGroup.Gems => Gems, MiningGroup.Crafting => Crafting, _ => Essence,
    };

    internal static string Key(MiningGroup group) => "mining." + group.ToString().ToLowerInvariant();
    internal static string Label(MiningGroup group) => group switch
    {
        MiningGroup.Terrain => "Terrain Materials", MiningGroup.Stone => "Stone and Quarry", MiningGroup.Metals => "Metal Ores",
        MiningGroup.Minerals => "Common Minerals", MiningGroup.Gems => "Gemstones", MiningGroup.Crafting => "Crafting Deposits",
        _ => "Archaic Essence",
    };

    internal static int AdjustRate(int original, int multiplier)
    {
        if (original is < 1 or > 100_000 || multiplier is < 2 or > 10) return original;
        return 1 + (original - 1) / multiplier;
    }
}

#pragma warning disable KILNX031 // Kiln's typed terrain registry.
public sealed partial class EmbervaleLootMultipliersMod
{
    private volatile IReadOnlyDictionary<int, int> _activeMiningRates = new Dictionary<int, int>();
    private static bool IsMiningSetting(string path) => path.StartsWith("mining.", StringComparison.OrdinalIgnoreCase);

    private static void AuthorMining(RegistryContext context, MiningSettings settings)
    {
        if (!Capabilities.Is("kiln.registry") || Enum.GetValues<MiningGroup>().All(group => settings.For(group) == 1)) return;
        Registries.For(context).Alter(stage => ApplyMiningRates(stage, settings));
    }

    private static void ApplyMiningRates(RegistryStage stage, MiningSettings settings)
    {
        foreach (var entry in stage.TerrainMaterials.Select("game:terrain_*"))
        {
            if (!MiningCatalog.ByRegistryId.TryGetValue(entry.Id.Value, out var material) || entry.Loot?.Value != material.Loot) continue;
            int original = entry.BlocksPerLoot;
            int adjusted = MiningSettings.AdjustRate(original, settings.For(material.Group));
            if (adjusted != original) entry.BlocksPerLoot = adjusted;
        }
    }

    private void RefreshActiveMiningRates()
    {
        var catalog = Content.TryGetVoxelMaterials();
        var observed = new Dictionary<int, int>();
        if (catalog is { Available: true } && Items.Available)
            foreach (var material in MiningCatalog.Materials)
            {
                var row = catalog.Get((byte)material.Cell);
                if (row is not { Kind: VoxelMaterialKind.Terrain, ExchangeRate: >= 1 and <= 100_000 } || row.PlacingItems.Count > 0) continue;
                if (Items.Get(row.LootItem)?.Name is { } name && material.Loot.Equals("game:" + name, StringComparison.OrdinalIgnoreCase))
                    observed.Add(material.Cell, row.ExchangeRate.Value);
            }
        _activeMiningRates = observed;
    }

    private string MiningRateState(MiningGroup group, int saved)
    {
        var active = _activeMiningRates;
        var materials = MiningCatalog.Materials.Where(material => material.Group == group).ToArray();
        bool differs = materials.Any(material => active.TryGetValue(material.Cell, out var rate)
            && rate != MiningSettings.AdjustRate(material.BaseRate, saved));
        if (differs)
            return $"Saved request {saved}×. Some active rates differ from the saved stock projection. A restart applies saved settings. Other mods can also change rates.";
        if (materials.Any(material => !active.ContainsKey(material.Cell)))
            return $"Saved request {saved}×. Some active rates are unavailable.";
        return $"Saved request {saved}×. Active rates match its stock projection.";
    }

    private static string EffectiveRate(int original, int adjusted) => ((double)original / adjusted).ToString("0.##", CultureInfo.InvariantCulture) + "×";

    private ServerTableRow MiningYieldTable(MiningGroup group, int requested)
    {
        var active = _activeMiningRates;
        return new ServerTableRow
        {
            Id = "mining-yields", Columns = ["Material", $"Projected at {requested}×", "Active rate"],
            Rows = MiningCatalog.Materials.Where(material => material.Group == group).Select(material =>
            {
                var adjusted = MiningSettings.AdjustRate(material.BaseRate, requested);
                var current = active.TryGetValue(material.Cell, out var rate) ? $"{rate} cells/item · {EffectiveRate(material.BaseRate, rate)}" : "Unavailable";
                var label = $"{material.Name} #{material.Cell}";
                var projection = $"{EffectiveRate(material.BaseRate, adjusted)} ({adjusted} cells)" +
                    (adjusted == MiningSettings.AdjustRate(material.BaseRate, 10) ? " · Max" : "");
                return (IReadOnlyList<string>)[label, projection, current];
            }).ToArray(),
        };
    }
}
#pragma warning restore KILNX031
