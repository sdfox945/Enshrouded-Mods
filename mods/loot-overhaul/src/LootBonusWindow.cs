using Kiln;

namespace LootOverhaul;

public sealed partial class LootOverhaulMod
{
    private const string BonusEnabledPath = "bonusRewards.enabled";
    private const int MaxBonusPieces = 10;
    private static readonly string[] BonusInputs = ["chance", "pieces"];

    private readonly record struct BonusRule(int Chance, int Pieces)
    {
        public bool Active => Chance > 0 && Pieces > 0;
        public string Token => $"{Chance}_{Pieces}";

        public static bool Valid(int[] values) => values.Length == 2 && values[0] is >= 0 and <= 100 && values[1] is >= 0 and <= MaxBonusPieces;
    }

    private static string BonusPath(LootTier tier) => $"bonusRewards.{tier.Key}";

    private BonusRule SavedBonusRule(LootTier tier) => _lootConfig.Get(BonusPath(tier)) is int[] values && BonusRule.Valid(values)
        ? new(values[0], values[1]) : new(0, 1);

    private ServerPage BonusHome()
    {
        var enabled = _lootConfig.Get(BonusEnabledPath) is true;
        return new ServerPage([
            new ServerTextRow { Id = "heading", Text = "Personal bonus gear", Style = ServerTextStyle.Heading },
            new ServerToggleRow { Id = "enabled", Label = "Enable personal bonuses", Value = enabled },
            new ServerButtonRow { Id = $"bonus-enable-{(enabled ? "on" : "off")}", Label = "Apply", Sends = ["enabled"] },
            new ServerButtonRow { Id = "bonus-chest", Label = "Chest bonus settings" },
            new ServerButtonRow { Id = "bonus-enemy", Label = "Enemy and boss bonus settings" },
            LootSettingsBack,
        ]);
    }

    private ServerPage BonusList(LootTierCategory category) => new([
        ..category.Tiers.Where(tier => tier != SharedTier).Select(tier =>
        {
            var rule = SavedBonusRule(tier);
            return new ServerButtonRow
            {
                Id = $"bonus-edit-{tier.Id}",
                Label = $"{tier.Name} · {(rule.Active ? $"{rule.Chance}% for {rule.Pieces}" : "Off")}",
            };
        }),
        new ServerButtonRow { Id = "bonus-rewards", Label = "Back to personal bonus gear" },
    ]);

    private ServerPage BonusEditor(LootTier tier, string? chance = null, string? pieces = null)
    {
        var rule = SavedBonusRule(tier);
        var category = ChestCategory.Tiers.Contains(tier) ? ChestCategory : EnemyCategory;
        return new ServerPage([
            new ServerTextRow { Id = "heading", Text = $"{tier.Name} · personal bonus", Style = ServerTextStyle.Heading },
            new ServerFieldRow { Id = "chance", Label = "Bonus chance (0–100%)", Kind = ServerFieldKind.Number,
                Value = chance ?? FormatPercent(rule.Chance), MaxBytes = 4 },
            new ServerFieldRow { Id = "pieces", Label = $"Pieces per success (0–{MaxBonusPieces})", Kind = ServerFieldKind.Number,
                Value = pieces ?? FormatPercent(rule.Pieces), MaxBytes = 4 },
            new ServerButtonRow { Id = $"bonus-save-{tier.Id}-{rule.Token}", Label = "Apply", Sends = BonusInputs },
            new ServerButtonRow { Id = $"bonus-{category.Id}", Label = $"Back to {category.Name.ToLowerInvariant()}" },
        ]);
    }

    private ServerUiReply SubmitBonusSettings(ServerUiSubmit submit)
    {
        var parts = submit.Button.Split('-');
        switch (submit.Button)
        {
            case "bonus-rewards": return ServerUiReply.Done() with { Page = BonusHome() };
            case "bonus-chest": return ServerUiReply.Done() with { Page = BonusList(ChestCategory) };
            case "bonus-enemy": return ServerUiReply.Done() with { Page = BonusList(EnemyCategory) };
        }
        if (parts.Length == 3 && parts[1] == "enable" && submit.Toggle("enabled") is { } enabled)
        {
            var current = _lootConfig.Get(BonusEnabledPath) is true;
            if (parts[2] != (current ? "on" : "off"))
                return ServerUiReply.Refuse("This setting changed. Review it and apply again.") with { Page = BonusHome() };
            var error = SaveLootValue(BonusEnabledPath, enabled);
            return (error is null ? ServerUiReply.Done("Saved bonus settings.") : ServerUiReply.Refuse(error)) with { Page = BonusHome() };
        }
        if (parts.Length < 3 || AllTiers.FirstOrDefault(tier => tier != SharedTier && tier.Id == parts[2]) is not { } target)
            return ServerUiReply.Refuse("Choose a bonus tier from the menu.");
        if (parts.Length == 3 && parts[1] == "edit")
            return ServerUiReply.Done() with { Page = BonusEditor(target) };
        if (parts.Length != 4 || parts[1] != "save")
            return ServerUiReply.Refuse("Choose a bonus tier from the menu.");
        if (parts[3] != SavedBonusRule(target).Token)
            return ServerUiReply.Refuse("These settings changed. Review the saved values and apply again.") with { Page = BonusEditor(target) };

        var draft = BonusInputs.Select(submit.Text).ToArray();
        if (!LootOdds.ReadFields(draft, out var values) || !BonusRule.Valid(values))
            return ServerUiReply.Refuse($"Enter a chance from 0 to 100 and a piece count from 0 to {MaxBonusPieces}.")
                with { Page = BonusEditor(target, draft[0], draft[1]) };
        if (SaveLootValue(BonusPath(target), values) is { } failure)
            return ServerUiReply.Refuse(failure) with { Page = BonusEditor(target, draft[0], draft[1]) };
        return ServerUiReply.Done("Saved. Changes apply to future bonus rolls.") with { Page = BonusEditor(target) };
    }
}
