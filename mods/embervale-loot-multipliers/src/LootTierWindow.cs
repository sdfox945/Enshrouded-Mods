using Kiln;
using Kiln.Registry;

namespace Embervale.LootMultipliers;

public sealed partial class EmbervaleLootMultipliersMod
{
    private static readonly string[] RarityInputs = ["common", "uncommon", "rare", "epic", "legendary"];
    private static readonly string[] RarityNames = ["Common", "Uncommon", "Rare", "Epic", "Legendary"];

    internal static int[]? AutoBalance(int[] weights) => weights is { Length: 5 } && weights.All(v => v is >= 0 and <= 100)
        ? Percentages(weights.Select(value => (double)value).ToArray()) : null;

    private static int[]? Percentages(double[] weights)
    {
        var total = weights.Sum();
        if (total <= 0 || !double.IsFinite(total) || weights.Any(value => value < 0 || !double.IsFinite(value))) return null;
        var fractions = weights.Select(value => value / total * 100).ToArray();
        var rounded = fractions.Select(value => (int)Math.Floor(value)).ToArray();
        foreach (var i in Enumerable.Range(0, 5).OrderByDescending(i => fractions[i] - rounded[i]).Take(100 - rounded.Sum()))
            rounded[i]++;
        return rounded;
    }

    #pragma warning disable KILNX031 // Read the resolved layer through Kiln's registry views.
    private static int[]? ReadInheritedStartingOdds(LootTier tier)
    {
        if (!Capabilities.Is("kiln.registry.view")) return null;
        try
        {
            var world = RegistryViews.EntryOf("lootRules", RegistryId.Game("loot"));
            double[]? expected = null;
            foreach (var label in tier.Labels)
            {
                var table = RegistryViews.EntryOf("randomLoot", RegistryId.Game("labels_" + label));
                if (table is null) return null;
                var weights = new double[5];
                for (var i = 0; i < weights.Length; i++)
                {
                    var rarity = RarityInputs[i];
                    var basis = world?.Get<double?>($"rarityWeights.{rarity}");
                    var value = table.Get<double?>($"rarity.{rarity}.weight");
                    var mode = table.Get<string>($"rarity.{rarity}.mode");
                    double? weight = mode switch
                    {
                        "set" => value,
                        "add" => basis + value,
                        "multiply" => basis * value,
                        "none" => basis,
                        _ => null,
                    };
                    if (weight is not { } resolved || resolved < 0 || !double.IsFinite(resolved)) return null;
                    weights[i] = resolved;
                }
                var total = weights.Sum();
                if (total <= 0 || !double.IsFinite(total)) return null;
                var normalized = weights.Select(weight => weight / total).ToArray();
                if (expected is not null && normalized.Where((n, i) => Math.Abs(expected[i] - n) > 1e-8).Any()) return null;
                expected = normalized;
            }
            return expected is null ? null : Percentages(expected);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or KilnUnavailableException)
        { return null; }
    }
    #pragma warning restore KILNX031
}
