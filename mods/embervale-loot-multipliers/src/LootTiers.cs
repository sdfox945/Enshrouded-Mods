using System.Globalization;

namespace Embervale.LootMultipliers;

public sealed partial class EmbervaleLootMultipliersMod
{
    private const string ChestCategoryId = "chest";
    private const string EnemyCategoryId = "enemy";
    private static readonly string[] WoodenLabels = ["80943338"];
    private static readonly string[] LegacySilverLabels = ["15394ac0", "77493238", "25929a47", "2ab28e77"];
    private static readonly string[] SilverLabels = ["0c6707f2", "42a67e52", "c1cc11b6", "d403e2cf"];
    private static readonly string[] LegacyGoldLabels = ["31d57750", "38290767"];
    private static readonly string[] GoldLabels = ["32f320af", "616a82a0", "9119b328", "b4676f06"];
    private static readonly string[] WeakLabels = ["05bc56d6", "156240d8", "288a584f", "33c98a14", "586e1e26", "d49d7ae3"];
    private static readonly string[] RegularLabels =
    [
        "02a73aef", "035e5d6d", "04cd4f32", "0ad15ebb", "17a48ba8", "1b73f945", "46055c7b", "46d5c985",
        "48f9db35", "525457bc", "56e99233", "57ccd34d", "5c43a4ac", "5e84e0d0", "625b0fac", "725028a1",
        "8b2eba8f", "949fad5a", "a109332e", "a703c90c", "a99392c9", "b10c1602", "b5f383e5", "b7935c7b",
        "bc1a9aed", "bd851660", "c6efa6b8", "d5bdb373", "d76791b1", "dcbada93", "e9b51972", "ed405472",
        "f5179376", "f88da105",
    ];
    private static readonly string[] ToughLabels = ["423da9a9", "5884d9e6", "f49f6a68"];
    private static readonly string[] LegacyEliteLabels = ["e6106ca3", "fe946e62", "c8c25a6e"];
    private static readonly string[] EliteLabels = ["1d49ca70", "24228d33", "5f05ac78", "933b4080", "ce86df6d", "ed90693c"];
    private static readonly string[] LegacyBossLabels = ["cb2b797a"];
    private static readonly string[] LegendaryBossLabels = ["e98818d7", "ed19af44", "f1bfaa05"];
    private static readonly string[] SharedGoldBossLabels = ["96477229", "a94e6c62"];

    private sealed record LootTier(string Id, string Key, string Name, string[] Labels, string? Note = null)
    {
        public string Path => $"tierOdds.{Key}";
    }

    private sealed record LootTierCategory(string Id, string Name, LootTier[] Tiers)
    {
        public string Button => $"{Id}-tiers";
    }

    private static readonly LootTier WoodenTier = new("wood", "woodenChests", "Wooden chests", WoodenLabels,
        "Pearl clams use the same game table.");
    private static readonly LootTier SilverTier = new("silver", "silverChests", "Silver chests", [..LegacySilverLabels, ..SilverLabels]);
    private static readonly LootTier GoldTier = new("gold", "goldChests", "Gold chests", [..LegacyGoldLabels, ..GoldLabels],
        "For the two tables used by gold chests and bosses, open Shared Gold & Boss.");
    private static readonly LootTier WeakTier = new("weak", "weakEnemies", "Weak enemies", WeakLabels);
    private static readonly LootTier RegularTier = new("regular", "regularEnemies", "Regular enemies", RegularLabels);
    private static readonly LootTier ToughTier = new("tough", "toughEnemies", "Tough enemies", ToughLabels);
    private static readonly LootTier EliteTier = new("elite", "eliteEnemies", "Elite enemies", [..LegacyEliteLabels, ..EliteLabels]);
    private static readonly LootTier BossTier = new("boss", "bosses", "Bosses", [..LegacyBossLabels, ..LegendaryBossLabels],
        "For the two tables used by gold chests and bosses, open Shared Gold & Boss.");
    private static readonly LootTier SharedTier = new("shared", "sharedGoldAndBoss", "Shared Gold & Boss", SharedGoldBossLabels,
        "These tables serve both gold chests and bosses, plus some enemies. One set of odds applies to all of them.");
    private static readonly LootTierCategory ChestCategory = new(ChestCategoryId, "Chest tiers", [WoodenTier, SilverTier, GoldTier, SharedTier]);
    private static readonly LootTierCategory EnemyCategory = new(EnemyCategoryId, "Enemy tiers", [WeakTier, RegularTier, ToughTier, EliteTier, BossTier, SharedTier]);
    private static readonly LootTier[] AllTiers = [WoodenTier, SilverTier, GoldTier, WeakTier, RegularTier, ToughTier, EliteTier, BossTier, SharedTier];

    private sealed record LootOdds(int Common, int Uncommon, int Rare, int Epic, int Legendary)
    {
        public int[] Values => [Common, Uncommon, Rare, Epic, Legendary];
        public string Token => string.Join('_', Values);

        public static LootOdds? Parse(int[] values) => values.Length == 5 &&
            values.All(value => value is >= 0 and <= 100) && values.Sum() == 100
                ? new(values[0], values[1], values[2], values[3], values[4])
                : null;

        public static bool ReadFields(string?[] fields, out int[] values)
        {
            values = new int[fields.Length];
            for (var index = 0; index < fields.Length; index++)
                if (!int.TryParse(fields[index], NumberStyles.None, CultureInfo.InvariantCulture, out values[index]) ||
                    values[index] is < 0 or > 100)
                    return false;
            return true;
        }
    }

    private int[] SavedOdds(LootTier tier) => _lootConfig.Get(tier.Path) as int[] ?? [];

    private static string OddsVersion(int[] saved) => saved.Length == 0 ? "base" : LootOdds.Parse(saved)?.Token ?? "invalid";
}
