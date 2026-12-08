using System.Globalization;
using Kiln;

namespace LootOverhaul;

public sealed partial class LootOverhaulMod
{
    private static readonly string[] RarityInputs = ["common", "uncommon", "rare", "epic", "legendary"];
    private static readonly string[] RarityNames = ["Common", "Uncommon", "Rare", "Epic", "Legendary"];

    private static ServerButtonRow LootSettingsBack => new() { Id = "back", Label = "Back to loot settings" };

    private ServerPage LootTierList(LootTierCategory category) => new([
        ..category.Tiers.Select(tier => new ServerButtonRow
        {
            Id = $"tier-open-{category.Id}-{tier.Id}",
            Label = $"{tier.Name} · {(LootOdds.Parse(SavedOdds(tier)) is null ? "Current balance" : "Custom")}",
        }),
        LootSettingsBack,
    ]);

    private ServerPage EditTierOdds(LootTierCategory category, LootTier tier, int[] saved, string?[]? draft = null)
    {
        var current = LootOdds.Parse(saved);
        var version = OddsVersion(saved);
        var rows = new List<ServerRow>
        {
            new ServerTextRow { Id = "heading", Text = tier.Name, Style = ServerTextStyle.Heading },
            new ServerTextRow
            {
                Id = "status", Text = current is null ? "Using current balance" : "Using custom odds",
                Style = ServerTextStyle.Muted,
            },
        };
        if (tier.Note is { } note)
            rows.Add(new ServerTextRow { Id = "scope", Text = note, Style = ServerTextStyle.Muted });

        var starting = draft ?? current?.Values.Select(FormatPercent).ToArray();
        for (var index = 0; index < RarityInputs.Length; index++)
            rows.Add(new ServerFieldRow
            {
                Id = RarityInputs[index], Label = $"{RarityNames[index]} (%)", Kind = ServerFieldKind.Number,
                Value = starting?[index], MaxBytes = 4,
            });

        rows.Add(new ServerButtonRow { Id = $"tier-review-{category.Id}-{tier.Id}-{version}", Label = "Review total", Sends = RarityInputs });
        if (saved.Length > 0)
            rows.Add(new ServerButtonRow { Id = $"tier-inherit-{category.Id}-{tier.Id}-{version}", Label = "Use current balance" });
        rows.Add(new ServerButtonRow { Id = category.Button, Label = $"Back to {category.Name.ToLowerInvariant()}" });
        return new ServerPage(rows);
    }

    private static ServerPage ReviewTierOdds(LootTierCategory category, LootTier tier, string version, LootOdds odds) => new([
        new ServerTextRow { Id = "heading", Text = $"{tier.Name} · 100% total", Style = ServerTextStyle.Heading },
        new ServerTableRow
        {
            Id = "odds", Columns = ["Rarity", "Chance"],
            Rows = odds.Values.Select((value, index) => (IReadOnlyList<string>)[RarityNames[index], $"{value}%"]).ToArray(),
        },
        new ServerButtonRow { Id = $"tier-save-{category.Id}-{tier.Id}-{version}-{odds.Token}", Label = "Apply" },
        new ServerButtonRow { Id = $"tier-edit-{category.Id}-{tier.Id}-{version}-{odds.Token}", Label = "Back to percentages" },
    ]);

    private ServerUiReply SubmitTierOdds(ServerUiSubmit submit)
    {
        var parts = submit.Button.Split('-');
        if (parts.Length < 4)
            return ServerUiReply.Refuse("Choose a loot tier from the menu.");
        var category = parts[2] == ChestCategory.Id ? ChestCategory : parts[2] == EnemyCategory.Id ? EnemyCategory : null;
        if (category?.Tiers.FirstOrDefault(candidate => candidate.Id == parts[3]) is not { } tier)
            return ServerUiReply.Refuse("Choose a loot tier from the menu.");

        var saved = SavedOdds(tier);
        var action = parts[1];
        if (action == "open" && parts.Length == 4)
            return ServerUiReply.Done() with { Page = EditTierOdds(category, tier, saved) };

        var version = OddsVersion(saved);
        if (parts.Length < 5 || parts[4] != version)
            return ServerUiReply.Refuse("These odds changed. Review the saved values and try again.")
                with { Page = EditTierOdds(category, tier, saved) };

        if (action == "review" && parts.Length == 5)
        {
            var draft = RarityInputs.Select(submit.Text).ToArray();
            if (!LootOdds.ReadFields(draft, out var values))
                return ServerUiReply.Refuse("Enter a whole percentage from 0 to 100 for all five rarities.")
                    with { Page = EditTierOdds(category, tier, saved, draft) };
            if (LootOdds.Parse(values) is not { } odds)
                return ServerUiReply.Refuse($"Your total is {values.Sum()}%. Enter percentages that total 100%.")
                    with { Page = EditTierOdds(category, tier, saved, draft) };
            return ServerUiReply.Done() with { Page = ReviewTierOdds(category, tier, version, odds) };
        }

        if (action == "inherit" && parts.Length == 5)
            return SaveTierOdds(category, tier, saved, [], "Using current balance.");
        if (parts.Length == 6 && LootOdds.ReadFields(parts[5].Split('_'), out var update) && LootOdds.Parse(update) is { } oddsToSave)
        {
            if (action == "edit")
                return ServerUiReply.Done() with { Page = EditTierOdds(category, tier, saved, oddsToSave.Values.Select(FormatPercent).ToArray()) };
            if (action == "save")
                return SaveTierOdds(category, tier, saved, update, "Saved. Changes apply to future loot rolls.");
        }

        return ServerUiReply.Refuse("Review the percentages before applying them.");
    }

    private ServerUiReply SaveTierOdds(LootTierCategory category, LootTier tier, int[] saved, int[] odds, string notice)
    {
        if (SaveLootValue(tier.Path, odds) is { } error)
            return ServerUiReply.Refuse(error) with { Page = EditTierOdds(category, tier, saved, odds.Length == 0 ? null : odds.Select(FormatPercent).ToArray()) };
        return ServerUiReply.Done(notice) with { Page = EditTierOdds(category, tier, SavedOdds(tier)) };
    }

    private static string FormatPercent(int value) => value.ToString(CultureInfo.InvariantCulture);
}
