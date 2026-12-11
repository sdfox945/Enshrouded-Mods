using System.Globalization;
using Kiln;

namespace VeinMining;

public sealed class VeinMiningConfig
{
    internal const int MaxTunnelLengthMeters = 32;
    internal const int MaxStairSteps = 32;
    internal const double DefaultWidthMeters = 1.5;
    internal const double DefaultHeadroomMeters = 2.5;
    internal const double MinWidthMeters = 1;
    internal const double MinHeadroomMeters = 1.5;
    internal const double MaxClearanceMeters = 4;
    internal const double ClearanceStepMeters = 0.5;

    [Comment("Follow a connected deposit beyond the radius, up to the whole-vein cell cap.")]
    public bool WholeVeinEnabled { get; set; } = true;

    [Comment("Maximum extra cells removed by one swing in Whole Vein mode.")]
    [Range(1, 16384)]
    public int WholeVeinMaxExtraCells { get; set; } = 4096;

    [Comment("Chain radius in meters measured from the struck cell when non-quarry Whole Vein mode is off.")]
    [Range(0.5, 8)]
    public double RadiusMeters { get; set; } = 2.5;

    [Comment("Maximum extra cells in a non-quarry radius-mode chain.")]
    [Range(1, 512)]
    public int MaxExtraCells { get; set; } = 128;

    [Comment("Farthest strike the mod will chain, measured from the player. The pickaxe still uses the game's reach.")]
    [Range(1, 12)]
    public double MaxStrikeDistanceMeters { get; set; } = 5;

    [Comment("Award mining XP for the extra items the player receives from a chain.")]
    public bool AwardBonusXp { get; set; }

    [Comment("Base XP per extra material item. The world's mining XP multiplier is applied to the total.")]
    [Range(1, 100)]
    public int BonusXpPerOre { get; set; } = 1;

    [Comment("Include Luminous Growth, Lump of Clay, Amber, Active Mycelium, and Archaic Essence I–VII.")]
    public bool IncludeCraftingDeposits { get; set; } = true;

    [Comment("Include Salt, Flintstone, Coal, and Sulfur.")]
    public bool IncludeCommonDeposits { get; set; } = true;

    [Comment("Include Lapislazuli, Amethyst, Obsidian, and pickaxe-mined Aquamarine.")]
    public bool IncludeGemDeposits { get; set; } = true;

    [Comment("Include Underwater Luminous Growth and allow the Mining Sieve to chain Aquamarine and metal ore.")]
    public bool IncludeUnderwaterMaterials { get; set; } = true;

    [Comment("Include Red Marble, Granite, Limestone, and Sandstone. These use the separate quarry limits.")]
    public bool IncludeQuarryMaterials { get; set; } = true;

    [Comment("Use Kiln → Server → Vein Mining Settings → Individual materials → Vein for the searchable picker. This field stores the loot item rules.")]
    public string[] MaterialOverrides { get; set; } = [];

    [Comment("Use Kiln → Server → Vein Mining Settings → Individual materials → Excavation for the searchable picker shared by Tunnel and both Stair modes.")]
    public string[] ExcavationMaterialOverrides { get; set; } = [];

    [Comment("Let quarry deposits use Whole Vein mode. Quarry chains keep their own cell cap.")]
    public bool QuarryWholeVeinEnabled { get; set; }

    [Comment("Quarry chain radius in meters when quarry Whole Vein mode is off.")]
    [Range(0.5, 8)]
    public double QuarryRadiusMeters { get; set; } = 2.5;

    [Comment("Maximum extra quarry cells per swing in either quarry mode.")]
    [Range(1, 4096)]
    public int QuarryMaxExtraCells { get; set; } = 64;

    [Comment("Allow players to select the Tunnel excavation mode.")]
    public bool EnableTunnel { get; set; } = true;

    [Comment("Allow players to select Stair Up and Stair Down.")]
    public bool EnableStairs { get; set; } = true;

    [Comment("Length of a tunnel cut in meters.")]
    [Range(1, MaxTunnelLengthMeters)]
    public double TunnelLengthMeters { get; set; } = 4;

    [Comment("Number of steps cut in Stair Up or Stair Down.")]
    [Range(1, MaxStairSteps)]
    public int StairSteps { get; set; } = 4;

    private double _excavationWidthMeters = DefaultWidthMeters;
    private double _excavationHeadroomMeters = DefaultHeadroomMeters;

    [Comment("Clear passage width in meters for Tunnel, Stair Up, and Stair Down.")]
    [Range(MinWidthMeters, MaxClearanceMeters, ClearanceStepMeters)]
    public double ExcavationWidthMeters
    {
        get => _excavationWidthMeters;
        set => _excavationWidthMeters = SnapClearance(value, MinWidthMeters, DefaultWidthMeters);
    }

    [Comment("Clear height in meters above the floor for Tunnel, Stair Up, and Stair Down.")]
    [Range(MinHeadroomMeters, MaxClearanceMeters, ClearanceStepMeters)]
    public double ExcavationHeadroomMeters
    {
        get => _excavationHeadroomMeters;
        set => _excavationHeadroomMeters = SnapClearance(value, MinHeadroomMeters, DefaultHeadroomMeters);
    }

    internal static bool TrySaveSetting(ModConfig<VeinMiningConfig> config, string key, object? value, out string error)
    {
        if (key is "excavationWidthMeters" or "excavationHeadroomMeters" &&
            (!double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float,
                CultureInfo.InvariantCulture, out double meters) || !double.IsFinite(meters) || meters % ClearanceStepMeters != 0))
        {
            error = "Choose a size in 0.5 m increments.";
            return false;
        }
        return config.TrySet(key, value, out error);
    }

    private static double SnapClearance(double value, double minimum, double fallback) => double.IsFinite(value)
        ? Math.Clamp(Math.Round(value / ClearanceStepMeters, MidpointRounding.AwayFromZero) * ClearanceStepMeters,
            minimum, MaxClearanceMeters)
        : fallback;

    [Comment("Scale extra durability wear. Zero keeps ordinary wear on the initial swing only.")]
    [Range(0, 8)]
    public double ExtraWearMultiplier { get; set; }

    [Comment("Estimated full terrain cells mined per durability unit at 1x extra wear.")]
    [Range(1, 64)]
    public int CellsPerDurability { get; set; } = 8;

    internal byte EnabledModes => (byte)(1 | (EnableTunnel ? 2 : 0) | (EnableStairs ? 12 : 0));

    internal int ExtraWear(long fill) =>
        (int)Math.Ceiling(fill * ExtraWearMultiplier / (255.0 * CellsPerDurability));

    internal bool Includes(VeinMaterialGroup group) => group switch
    {
        VeinMaterialGroup.Ore => true,
        VeinMaterialGroup.Crafting => IncludeCraftingDeposits,
        VeinMaterialGroup.Common => IncludeCommonDeposits,
        VeinMaterialGroup.Gems => IncludeGemDeposits,
        VeinMaterialGroup.Quarry => IncludeQuarryMaterials,
        VeinMaterialGroup.Underwater => IncludeUnderwaterMaterials,
        _ => false,
    };

    internal bool Includes(ItemId item, VeinMaterialGroup group) =>
        group != VeinMaterialGroup.Unsupported && (RuleFor(item) switch
        {
            VeinMaterialRule.Enabled => true,
            VeinMaterialRule.Disabled => false,
            _ => Includes(group),
        });

    internal bool AllowsExcavation(VoxelMaterial material) =>
        VeinEligibility.IsBreakableTerrain(material) && (ExcavationRuleFor(material) switch
        {
            VeinMaterialRule.Enabled => true,
            VeinMaterialRule.Disabled => false,
            _ => VeinEligibility.IsExcavatable(material),
        });

    internal VeinMaterialRule ExcavationRuleFor(VoxelMaterial material)
    {
        var shared = RuleFor(ExcavationMaterialOverrides, material.Name + "=");
        if (shared != VeinMaterialRule.Group)
            return shared;

        // Earlier test builds saved rules per mode. A legacy exclusion takes priority over an opt-in.
        var tunnel = RuleFor(ExcavationMaterialOverrides, $"Tunnel:{material.Name}=");
        var up = RuleFor(ExcavationMaterialOverrides, $"StairUp:{material.Name}=");
        var down = RuleFor(ExcavationMaterialOverrides, $"StairDown:{material.Name}=");
        if (tunnel == VeinMaterialRule.Disabled || up == VeinMaterialRule.Disabled || down == VeinMaterialRule.Disabled)
            return VeinMaterialRule.Disabled;
        return tunnel == VeinMaterialRule.Enabled || up == VeinMaterialRule.Enabled || down == VeinMaterialRule.Enabled
            ? VeinMaterialRule.Enabled : VeinMaterialRule.Group;
    }

    internal string[] WithExcavationRule(VoxelMaterial material, VeinMaterialRule rule)
    {
        string prefix = material.Name + "=";
        return WithRule(ExcavationMaterialOverrides, prefix, rule, "Tunnel:" + prefix, "StairUp:" + prefix, "StairDown:" + prefix);
    }

    internal VeinMaterialRule RuleFor(ItemId item) =>
        RuleFor(MaterialOverrides, $"{item.Value:x8}=");

    private static VeinMaterialRule RuleFor(string[] overrides, string prefix)
    {
        for (int i = overrides.Length - 1; i >= 0; i--)
        {
            var entry = overrides[i];
            if (entry?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) != true)
                continue;
            if (entry.AsSpan(prefix.Length).Equals("enabled", StringComparison.OrdinalIgnoreCase))
                return VeinMaterialRule.Enabled;
            if (entry.AsSpan(prefix.Length).Equals("disabled", StringComparison.OrdinalIgnoreCase))
                return VeinMaterialRule.Disabled;
        }

        return VeinMaterialRule.Group;
    }

    internal string[] WithMaterialRule(ItemId item, VeinMaterialRule rule) =>
        WithRule(MaterialOverrides, $"{item.Value:x8}=", rule);

    private static string[] WithRule(string[] overrides, string prefix, VeinMaterialRule rule, params string[] legacyPrefixes)
    {
        var rules = overrides.Where(entry => entry is not null && !entry.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            !legacyPrefixes.Any(legacy => entry.StartsWith(legacy, StringComparison.OrdinalIgnoreCase)));
        return rule switch
        {
            VeinMaterialRule.Enabled => rules.Append(prefix + "enabled").ToArray(),
            VeinMaterialRule.Disabled => rules.Append(prefix + "disabled").ToArray(),
            _ => rules.ToArray(),
        };
    }

    internal VeinLimits LimitsFor(VeinMaterialGroup group) => group == VeinMaterialGroup.Quarry
        ? new(QuarryWholeVeinEnabled, QuarryRadiusMeters, QuarryMaxExtraCells)
        : new(WholeVeinEnabled, RadiusMeters, WholeVeinEnabled ? WholeVeinMaxExtraCells : MaxExtraCells);

    internal uint BonusExperience(int extraOre, double miningFactor)
    {
        if (!AwardBonusXp || extraOre <= 0 || !double.IsFinite(miningFactor) || miningFactor <= 0)
            return 0;
        return (uint)Math.Min(uint.MaxValue, Math.Floor(extraOre * (double)BonusXpPerOre * miningFactor));
    }
}

internal readonly record struct VeinLimits(bool WholeVein, double RadiusMeters, int MaxExtraCells);

internal enum VeinMaterialRule
{
    Group,
    Enabled,
    Disabled,
}
