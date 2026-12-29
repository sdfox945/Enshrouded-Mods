using Kiln;

namespace Embervale.LootMultipliers;

public sealed partial class EmbervaleLootMultipliersMod
{
    private const string BonusEnabledPath = "bonusRewards.enabled";
    private const int MaxBonusPieces = 10;


    private readonly record struct BonusRule(int Chance, int Pieces)
    {
        public bool Active => Chance > 0 && Pieces > 0;
        public string Token => $"{Chance}_{Pieces}";

        public static bool Valid(int[] values) => values.Length == 2 && values[0] is >= 0 and <= 100 && values[1] is >= 0 and <= MaxBonusPieces;
    }

    private static string BonusPath(LootTier tier) => $"bonusRewards.{tier.Key}";

    private BonusRule SavedBonusRule(LootTier tier) => _lootConfig.Get(BonusPath(tier)) is int[] values && BonusRule.Valid(values)
        ? new(values[0], values[1]) : new(0, 1);

}
