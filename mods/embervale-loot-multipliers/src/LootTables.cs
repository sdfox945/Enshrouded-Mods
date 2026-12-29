using Kiln;
using Kiln.Registry;

namespace Embervale.LootMultipliers;

#pragma warning disable KILNX031 // Kiln's typed registry API is experimental.
[RegistryEntryPoints(RegistryEntryPoint.GameStart | RegistryEntryPoint.WorldLoad)]
public sealed partial class EmbervaleLootMultipliersMod
{
    private LootSettingsFile _lootConfig = null!;
    private sealed record LootPlan(LootServerSettings Settings, IReadOnlyDictionary<string, LootOdds> Custom);
    private volatile LootPlan _lootPlan = new(new(), new Dictionary<string, LootOdds>());
    private long _nextLootConfigRead;
    private bool _miningChangedSinceStart;

    private void RegisterLootSettings()
    {
        _lootConfig = new(Path.Combine(Config.Directory, ModId + "-server.json"));
        RefreshLootSettings(create: true);
        CaptureLootSettings(_lootConfig.Value);
        _lootConfig.Changed += LootSettingsChanged;
        Context.Tick.Pre += PollLootSettings;
        ConfigureBonusRewards();
        ConfigureDropLogging();
        ConfigureBeehiveDrops();
        ConfigureFishingCatches();
    }

    private static LootServerSettings ReadHostFile()
    {
        var file = new LootSettingsFile(Path.Combine(Config.Directory, ModId + "-server.json"));
        file.Load();
        return file.Value;
    }

    private void PollLootSettings(in TickInfo tick)
    {
        var now = Environment.TickCount64;
        if (now < _nextLootConfigRead)
            return;
        _nextLootConfigRead = now + 2000;
        RefreshLootSettings();
        PollBonusCatalog();
        PollProduction(now);
        PruneSettingDrafts(now);
    }

    private void RefreshLootSettings(bool create = false)
    {
        var previousError = _lootConfig.LastError;
        _lootConfig.Load(create);
        if (_lootConfig.LastError is { } error && error != previousError)
            Log.Warn($"Could not read loot settings. {error}");
    }

    private void LootSettingsChanged(IReadOnlyList<string> changed)
    {
        if (changed.Any(IsMiningSetting)) _miningChangedSinceStart = true;
        if (changed.Any(path => path.StartsWith("bonusRewards.", StringComparison.OrdinalIgnoreCase)))
            ConfigureBonusRewards();
        if (changed.Any(IsDropLogSetting))
            ConfigureDropLogging();
        if (changed.Any(IsBeehiveSetting))
            ConfigureBeehiveDrops();
        if (changed.Any(path => IsDropLogSetting(path) || IsFishingSetting(path)))
            ConfigureFishingCatches();
        if (changed.All(path => IsDropLogSetting(path) || IsBeehiveSetting(path) || IsFishingSetting(path)
            || IsMiningSetting(path) || IsProductionSetting(path) || path.StartsWith("bonusRewards.", StringComparison.OrdinalIgnoreCase)))
            return;
        CaptureLootSettings(_lootConfig.Value);
        if ((Client.Available && Client.IsClient && !Client.IsHosting) ||
            !Capabilities.Is("kiln.registry.live"))
            return;

        var result = Registries.Reauthor();
        if (!result.Ok)
            Log.Warn($"Loot settings could not be reapplied: {result.Reason}");
    }

    private static bool IsDropLogSetting(string path) => path.Equals("logDropQuantities", StringComparison.OrdinalIgnoreCase);

    private void CaptureLootSettings(LootServerSettings values)
    {
        // The registry worker reads a detached snapshot and can disable the legacy all-zero rules.
        var snapshot = values with
        {
            HollowHallGoldChests = values.HollowHallGoldChests with { },
            SilverChests = values.SilverChests with { },
            EliteEnemies = values.EliteEnemies with { },
            FoggerBoss = values.FoggerBoss with { },
        };
        var gold = snapshot.HollowHallGoldChests;
        if (snapshot.Enabled && gold.Enabled && gold.RareWeight + gold.EpicWeight + gold.LegendaryWeight == 0)
        {
            Log.Warn("Hollow Hall gold chest rarity weights are all zero. Using the underlying weights for those tables.");
            gold.Enabled = false;
        }
        var boss = snapshot.FoggerBoss;
        if (snapshot.Enabled && boss.Enabled && boss.EpicWeight + boss.LegendaryWeight == 0)
        {
            Log.Warn("Fogger boss rarity weights are all zero. Using the underlying weights for that table.");
            boss.Enabled = false;
        }
        var custom = new Dictionary<string, LootOdds>(StringComparer.Ordinal);
        foreach (var tier in AllTiers)
        {
            var saved = (int[])LootSettingsFile.From(values, tier.Path)!;
            if (LootOdds.Parse(saved) is { } odds)
                foreach (var label in tier.Labels)
                    custom.Add(label, odds);
            else if (saved.Length > 0)
                Log.Warn($"{tier.Name} odds must contain five whole percentages from 0 to 100 that total 100. Using the current balance.");
        }
        _lootPlan = new(snapshot, custom);
    }

    public override void OnRegistry(RegistryContext context)
    {
        if (context.Phase != RegistryPhase.Alter) return;
        if (context.EntryPoint == RegistryEntryPoint.GameStart)
        {
            if (context.World is not { Kind: WorldKind.Client }) AuthorMining(context, ReadHostFile().Mining);
            return;
        }
        if (context.World is not { Kind: WorldKind.Server })
            return;

        if (!Capabilities.Is("kiln.registry"))
        {
            Log.Warn("Loot table edits are unavailable in this server world.");
            return;
        }

        if (_lootConfig is null) CaptureLootSettings(ReadHostFile());
        AuthorLootTables(context);
    }

    private void AuthorLootTables(RegistryContext context)
    {
        var plan = _lootPlan;
        var settings = plan.Settings;
        var scaleDrops = settings.EnemyDropMultiplier > 1 || settings.WildlifeDropMultiplier > 1;
        if (settings.Enabled || scaleDrops)
            Registries.For(context).Alter(stage =>
            {
                if (settings.Enabled)
                    ApplyLootWeights(stage, plan);
                if (scaleDrops)
                    ApplyDropQuantities(stage, settings.EnemyDropMultiplier, settings.WildlifeDropMultiplier);
            });
    }

    private static void ApplyDropQuantities(RegistryStage stage, int enemy, int wildlife)
    {
        foreach (var table in stage.Drops.Select("game:*"))
        {
            var multiplier = DropMultiplierFor(table.Id.Value, enemy, wildlife);
            if (multiplier == 1)
                continue;

            foreach (var entry in table.Entries)
            {
                if (entry.Item.Value is null)
                    continue;
                var maxStack = stage.Items[entry.Item].MaxStack;
                if (maxStack <= 1)
                    continue;

                var count = entry.Count;
                var minimum = count.Min;
                var maximum = count.Max;
                var scaledMin = ScaleDropCount(minimum, multiplier, maxStack);
                var scaledMax = ScaleDropCount(maximum, multiplier, maxStack);
                if (scaledMax != maximum)
                    count.Max = scaledMax;
                if (scaledMin != minimum)
                    count.Min = scaledMin;
            }
        }
    }

    private static int DropMultiplierFor(string id, int enemy, int wildlife) =>
        WildlifeDropTables.Contains(id) ? wildlife : EnemyDropTables.Contains(id) ? enemy : 1;

    private static int ScaleDropCount(int count, int multiplier, int maxStack) =>
        Math.Max(count, (int)Math.Min((long)count * multiplier, maxStack));

    private void ApplyLootWeights(RegistryStage stage, LootPlan plan)
    {
        var settings = plan.Settings;
        var tables = stage.RandomLoot.Select("game:labels_*").ToDictionary(table => table.Id.Value);
        var missing = new List<string>();
        var chest = settings.ChestQuality / 100.0;
        var bossQuality = settings.BossQuality / 100.0;
        var enemy = settings.EnemyQuality / 100.0;

        // At 100%, the original ten tables keep the exact weights configured before the expansion.
        if (chest > 0 && settings.HollowHallGoldChests.Enabled)
            Adjust(LegacyGoldLabels, rarity =>
            {
                rarity.Rare.Weight = TuneLegacy(rarity.Rare.Weight, settings.HollowHallGoldChests.RareWeight, chest, 1);
                rarity.Epic.Weight = TuneLegacy(rarity.Epic.Weight, settings.HollowHallGoldChests.EpicWeight, chest, 1.25);
                rarity.Legendary.Weight = TuneLegacy(rarity.Legendary.Weight, settings.HollowHallGoldChests.LegendaryWeight, chest, 3);
            });

        if (chest > 0 && settings.SilverChests.Enabled)
            Adjust(LegacySilverLabels, rarity =>
            {
                rarity.Epic.Weight *= TuneLegacy(1, settings.SilverChests.EpicMultiplier, chest, 1.75);
                rarity.Legendary.Weight *= TuneLegacy(1, settings.SilverChests.LegendaryMultiplier, chest, 3);
            });

        if (enemy > 0 && settings.EliteEnemies.Enabled)
            Adjust(LegacyEliteLabels, rarity =>
            {
                rarity.Epic.Mode = RandomLootMode.Multiply;
                rarity.Legendary.Mode = RandomLootMode.Multiply;
                rarity.Epic.Weight = TuneLegacy(1, settings.EliteEnemies.EpicMultiplier, enemy, 2);
                rarity.Legendary.Weight = TuneLegacy(1, settings.EliteEnemies.LegendaryMultiplier, enemy, 4);
            });

        if (bossQuality > 0 && settings.FoggerBoss.Enabled)
            Adjust(LegacyBossLabels, rarity =>
            {
                rarity.Epic.Weight = TuneLegacy(rarity.Epic.Weight, settings.FoggerBoss.EpicWeight, bossQuality, 1);
                rarity.Legendary.Weight = TuneLegacy(rarity.Legendary.Weight, settings.FoggerBoss.LegendaryWeight, bossQuality, 4);
            });

        // Label IDs come from the server game's chest and enemy templates (data build 1317040).
        // The template label applies after the scene's table and separates tiers in shared scenes.
        if (chest > 0)
        {
            Adjust(WoodenLabels, rarity =>
            {
                // Wooden chests normally set Rare to zero. Give them a small Rare roll.
                if (rarity.Rare.Mode == RandomLootMode.Set)
                    rarity.Rare.Weight += 6 * chest;
            });
            Boost(SilverLabels, chest, 1, 1.75, 3);
            Boost(GoldLabels, chest, 1, 1.25, 9);
        }

        // Add the two bonuses on these shared labels and apply the result once. The other
        // three boss labels already roll only Legendary.
        if (chest > 0 || bossQuality > 0)
            Adjust(SharedGoldBossLabels, rarity => BoostRarities(rarity, 1,
                Math.Pow(1.25, chest) + Math.Pow(1.15, bossQuality) - 1,
                Math.Pow(9, chest) + Math.Pow(4, bossQuality) - 1));

        if (enemy > 0)
        {
            // Difficulty bands use the highest XP multiplier of enemies sharing a label.
            Boost(WeakLabels, enemy, 1.05, 1.1, 1.2);
            Boost(RegularLabels, enemy, 1.15, 1.3, 1.65);
            Boost(ToughLabels, enemy, 1.3, 1.55, 2.5);
            Boost(EliteLabels, enemy, 1.45, 2, 4);
        }

        foreach (var (label, odds) in plan.Custom)
        {
            var id = "game:labels_" + label;
            if (tables.TryGetValue(id, out var table))
                ApplyCustomOdds(table.Rarity, odds);
            else
                missing.Add(id);
        }

        if (missing.Count > 0)
            Log.Warn($"Loot rarity tables missing in the server world: {string.Join(", ", missing)}.");

        void Boost(string[] labels, double strength, double rare, double epic, double legendary) =>
            Adjust(labels, rarity => BoostRarities(rarity, Math.Pow(rare, strength),
                Math.Pow(epic, strength), Math.Pow(legendary, strength)));

        void Adjust(string[] labels, Action<RandomLootRarity> edit)
        {
            foreach (var label in labels)
            {
                if (plan.Custom.ContainsKey(label))
                    continue;
                var id = "game:labels_" + label;
                if (tables.TryGetValue(id, out var table))
                    edit(table.Rarity);
                else
                    missing.Add(id);
            }
        }
    }

    private static void ApplyCustomOdds(RandomLootRarity rarity, LootOdds odds)
    {
        rarity.Common.Mode = RandomLootMode.Set;
        rarity.Common.Weight = odds.Common;
        rarity.Uncommon.Mode = RandomLootMode.Set;
        rarity.Uncommon.Weight = odds.Uncommon;
        rarity.Rare.Mode = RandomLootMode.Set;
        rarity.Rare.Weight = odds.Rare;
        rarity.Epic.Mode = RandomLootMode.Set;
        rarity.Epic.Weight = odds.Epic;
        rarity.Legendary.Mode = RandomLootMode.Set;
        rarity.Legendary.Weight = odds.Legendary;
    }

    private static void BoostRarities(RandomLootRarity rarity, double rare, double epic, double legendary)
    {
        if (rare > 1)
        {
            var mode = rarity.Rare.Mode;
            rarity.Rare.Weight = BoostedWeight(mode, rarity.Rare.Weight, rare);
            if (mode == RandomLootMode.None)
                rarity.Rare.Mode = RandomLootMode.Multiply;
        }

        var epicMode = rarity.Epic.Mode;
        rarity.Epic.Weight = BoostedWeight(epicMode, rarity.Epic.Weight, epic);
        if (epicMode == RandomLootMode.None)
            rarity.Epic.Mode = RandomLootMode.Multiply;

        var legendaryMode = rarity.Legendary.Mode;
        rarity.Legendary.Weight = BoostedWeight(legendaryMode, rarity.Legendary.Weight, legendary);
        if (legendaryMode == RandomLootMode.None)
            rarity.Legendary.Mode = RandomLootMode.Multiply;
    }

    private static double BoostedWeight(RandomLootMode mode, double weight, double multiplier) =>
        mode == RandomLootMode.None ? multiplier : Math.Min(weight * multiplier, 1_000_000_000_000);

    private static double TuneLegacy(double underlying, double configured, double strength, double extraMultiplier) =>
        strength < 1 ? double.Lerp(underlying, configured, strength) : configured * Math.Pow(extraMultiplier, strength - 1);
}
