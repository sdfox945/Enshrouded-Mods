using Kiln;

namespace Embervale.LootMultipliers;

public sealed record LootServerSettings
{
    [Comment("Enable Embervale Loot Multipliers's rarity changes. Turn this off to restore the unmodified loot tables.")]
    public bool Enabled { get; set; } = true;

    [Comment("Quality boost across wooden, silver, and gold chests. 0 turns off chest tuning. 100 uses the expanded defaults."), Range(0, 200, 1)]
    public int ChestQuality { get; set; } = 100;

    [Comment("Quality boost for boss gear rolls. 0 turns off boss tuning. 100 uses the expanded defaults."), Range(0, 200, 1)]
    public int BossQuality { get; set; } = 100;

    [Comment("Quality boost for enemy gear rolls, weighted toward tougher enemies. 0 turns off enemy tuning. 100 uses the expanded defaults."), Range(0, 200, 1)]
    public int EnemyQuality { get; set; } = 100;

    [Comment("Multiply stackable fixed drops from enemy kills. 1 keeps the game's current quantities."), Range(1, 10, 1)]
    public int EnemyDropMultiplier { get; set; } = 1;

    [Comment("Multiply stackable fixed drops from wildlife, such as meat, hides, and feathers. 1 keeps the game's current quantities."), Range(1, 10, 1)]
    public int WildlifeDropMultiplier { get; set; } = 1;

    [Comment("Multiply honey and wax pickups from wild beehives. 1 keeps the game's current quantities."), Range(1, 10, 1)]
    public int BeehiveDropMultiplier { get; set; } = 1;

    [Comment("Multiply fish kept after catching them with a rod. 1 keeps the game's current quantities."), Range(1, 10, 1)]
    public int FishingCatchMultiplier { get; set; } = 1;

    public MiningSettings Mining { get; set; } = new();

    [Range(1, 10, 1)] public int AnimalProduceMultiplier { get; set; } = 1;
    [Range(1, 10, 1)] public int AnimalStorageMultiplier { get; set; } = 1;
    [Range(1, 10, 1)] public int AnimalProductionSpeedMultiplier { get; set; } = 1;
    [Range(1, 10, 1)] public int FruitTreeProduceMultiplier { get; set; } = 1;
    [Range(1, 10, 1)] public int FruitTreeStorageMultiplier { get; set; } = 1;
    [Range(1, 10, 1)] public int FruitTreeProductionSpeedMultiplier { get; set; } = 1;

    [Comment("Log actual enemy and wildlife drops, and the number of original and bonus fish received.")]
    public bool LogDropQuantities { get; set; }

    [Comment("The selected Hollow Hall gold weapon and armor sarcophagi.")]
    public GoldChestRaritySettings HollowHallGoldChests { get; set; } = new();

    [Comment("The selected silver chest and sarcophagus tables.")]
    public LootRarityMultipliers SilverChests { get; set; } = new();

    [Comment("The selected elite Vukah, Scavenger, and plant spitter loot tables.")]
    public LootRarityMultipliers EliteEnemies { get; set; } = new() { LegendaryMultiplier = 3 };

    [Comment("The unarmored Fogger boss loot table.")]
    public BossRaritySettings FoggerBoss { get; set; } = new();

    [Comment("Custom percentages in Common, Uncommon, Rare, Epic, Legendary order. Each list must total 100. An empty list uses the current balance.")]
    public LootTierSettings TierOdds { get; set; } = new();

    [Comment("Personal gear bonuses. Each tier lists the chance in percent followed by the number of pieces per successful roll.")]
    public BonusRewardSettings BonusRewards { get; set; } = new();
}

public sealed class BonusRewardSettings
{
    public bool Enabled { get; set; }
    public int[] WoodenChests { get; set; } = [0, 1];
    public int[] SilverChests { get; set; } = [0, 1];
    public int[] GoldChests { get; set; } = [0, 1];
    public int[] WeakEnemies { get; set; } = [0, 1];
    public int[] RegularEnemies { get; set; } = [0, 1];
    public int[] ToughEnemies { get; set; } = [0, 1];
    public int[] EliteEnemies { get; set; } = [0, 1];
    public int[] Bosses { get; set; } = [0, 1];
}

public sealed class LootTierSettings
{
    public int[] WoodenChests { get; set; } = [];
    public int[] SilverChests { get; set; } = [];
    public int[] GoldChests { get; set; } = [];
    public int[] WeakEnemies { get; set; } = [];
    public int[] RegularEnemies { get; set; } = [];
    public int[] ToughEnemies { get; set; } = [];
    public int[] EliteEnemies { get; set; } = [];
    public int[] Bosses { get; set; } = [];
    public int[] SharedGoldAndBoss { get; set; } = [];
}

public sealed record GoldChestRaritySettings
{
    public bool Enabled { get; set; } = true;

    [Comment("Weight for Rare gear. Use a total of 100 across the three weights for familiar odds when all rarities are eligible."), Range(0, 100, 1)]
    public double RareWeight { get; set; } = 5;

    [Comment("Weight for Epic gear."), Range(0, 100, 1)]
    public double EpicWeight { get; set; } = 10;

    [Comment("Weight for Legendary gear."), Range(0, 100, 1)]
    public double LegendaryWeight { get; set; } = 85;
}

public sealed record LootRarityMultipliers
{
    public bool Enabled { get; set; } = true;

    [Comment("Factor applied to the Epic rarity weight. 1 keeps the base weight, 2 doubles it, and 0 removes that rarity's weight."), Range(0, 10, 0.1)]
    public double EpicMultiplier { get; set; } = 1.5;

    [Comment("Factor applied to the Legendary rarity weight."), Range(0, 10, 0.1)]
    public double LegendaryMultiplier { get; set; } = 1.5;
}

public sealed record BossRaritySettings
{
    public bool Enabled { get; set; } = true;

    [Comment("Weight for Epic gear on the selected Fogger boss table."), Range(0, 100, 1)]
    public double EpicWeight { get; set; } = 20;

    [Comment("Weight for Legendary gear on the selected Fogger boss table."), Range(0, 100, 1)]
    public double LegendaryWeight { get; set; } = 80;
}
