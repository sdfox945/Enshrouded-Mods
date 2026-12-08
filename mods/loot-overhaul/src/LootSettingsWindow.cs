using System.Globalization;
using Kiln;

namespace LootOverhaul;

public sealed partial class LootOverhaulMod
{
    private const string EditLootPermission = ModId + ".settings.edit";
    private static readonly (string Button, string Path, string Name, string Help)[] LootControls =
    [
        ("master", "enabled", "Loot tuning", "Enable or disable all Loot Overhaul rarity changes."),
        ("chests", "chestQuality", "Chest quality", "One boost for all chest tiers. Higher-tier chests receive a stronger boost."),
        ("bosses", "bossQuality", "Boss quality", "One boost for the random gear rolled by bosses."),
        ("enemies", "enemyQuality", "Enemy quality", "One boost for enemy gear rolls. Tougher enemies receive a stronger boost."),
    ];

    private IDisposable? _lootSettingsWindow;

    private void RegisterLootSettingsWindow()
    {
        if (!ServerUi.Available)
            return;

        try
        {
            Permissions.Register(EditLootPermission, PermissionLevel.Admin, "Edit Loot Overhaul's server settings.");
            _lootSettingsWindow = ServerUi.Register(new ServerWindow
            {
                Id = "settings",
                Title = "Loot Overhaul",
                Visible = CanEditLoot,
                Page = _ => LootSettingsHome(),
                Submit = submit => ValueTask.FromResult(SubmitLootSetting(submit)),
            });
            Log.Info("Loot Overhaul settings are available in Kiln > Server.");
        }
        catch (KilnUnavailableException error)
        {
            Log.Warn($"Loot settings window unavailable. {error.Message}");
        }
    }

    private static bool CanEditLoot(ServerUiViewer viewer) =>
        !viewer.Player.IsNone && (viewer.Hosted || Permissions.Has(viewer.Player, EditLootPermission));

    private ServerPage LootSettingsHome()
    {
        var controls = LootControls.Select(control => new ServerButtonRow
        {
            Id = control.Button,
            Label = $"{control.Name} · {DisplayLootValue(_lootConfig.Get(control.Path))}",
        }).ToArray();
        return new ServerPage([
            controls[0],
            new ServerButtonRow { Id = ChestCategory.Button, Label = ChestCategory.Name },
            new ServerButtonRow { Id = EnemyCategory.Button, Label = EnemyCategory.Name },
            new ServerButtonRow { Id = "bonus-rewards", Label = "Personal bonus gear" },
            new ServerTextRow { Id = "base-balance", Text = "Current balance for tiers without custom odds", Style = ServerTextStyle.Muted },
            ..controls.Skip(1),
        ]);
    }

    private ServerPage LootSettingsEditor(int index, string? draft = null)
    {
        var (button, path, name, help) = LootControls[index];
        var current = _lootConfig.Get(path);
        var value = current is bool enabled
            ? (ServerRow)new ServerToggleRow { Id = "value", Label = name, Value = enabled }
            : new ServerFieldRow
            {
                Id = "value", Label = "Boost (0–200%)", Kind = ServerFieldKind.Number,
                Value = draft ?? LootValueToken(current), MaxBytes = 8,
            };
        return new ServerPage([
            new ServerTextRow { Id = "heading", Text = name, Style = ServerTextStyle.Heading },
            new ServerTextRow { Id = "help", Text = help, Style = ServerTextStyle.Muted },
            value,
            new ServerButtonRow { Id = $"apply-{button}-{LootValueToken(current)}", Label = "Apply", Sends = ["value"] },
            LootSettingsBack,
        ]);
    }

    private ServerUiReply SubmitLootSetting(ServerUiSubmit submit)
    {
        if (!CanEditLoot(submit.Viewer))
            return ServerUiReply.Refuse("You need server permission to change Loot Overhaul settings.");
        if (submit.Button == "back")
            return ServerUiReply.Done() with { Page = LootSettingsHome() };
        if (submit.Button == ChestCategory.Button)
            return ServerUiReply.Done() with { Page = LootTierList(ChestCategory) };
        if (submit.Button == EnemyCategory.Button)
            return ServerUiReply.Done() with { Page = LootTierList(EnemyCategory) };
        if (submit.Button.StartsWith("tier-", StringComparison.Ordinal))
            return SubmitTierOdds(submit);
        if (submit.Button.StartsWith("bonus-", StringComparison.Ordinal))
            return SubmitBonusSettings(submit);

        var index = Array.FindIndex(LootControls, control => control.Button == submit.Button);
        if (index >= 0)
            return ServerUiReply.Done() with { Page = LootSettingsEditor(index) };

        var delimiter = submit.Button.LastIndexOf('-');
        if (delimiter <= 6 || !submit.Button.StartsWith("apply-", StringComparison.Ordinal))
            return ServerUiReply.Refuse("Choose a loot setting from the menu.");
        var button = submit.Button[6..delimiter];
        index = Array.FindIndex(LootControls, control => control.Button == button);
        if (index < 0)
            return ServerUiReply.Refuse("Choose a loot setting from the menu.");

        var path = LootControls[index].Path;
        var current = _lootConfig.Get(path);
        if (submit.Button[(delimiter + 1)..] != LootValueToken(current))
            return ServerUiReply.Refuse("This setting changed. Review the current value and apply again.")
                with { Page = LootSettingsEditor(index) };

        var text = submit.Text("value");
        object? updated = current is bool ? submit.Toggle("value") : text;
        if (updated is null)
            return ServerUiReply.Refuse("Enter a value.") with { Page = LootSettingsEditor(index) };
        if (SaveLootValue(path, updated) is { } error)
            return ServerUiReply.Refuse(error) with { Page = LootSettingsEditor(index, text) };

        return ServerUiReply.Done("Saved. Changes apply to future loot rolls.") with { Page = LootSettingsEditor(index) };
    }

    private string? SaveLootValue(string path, object value)
    {
        if (_lootConfig.LastError is not null)
            return "Fix the server configuration file before applying a change.";
        return _lootConfig.TrySet(path, value, out var reason) ? null
            : _lootConfig.LastWriteError is not null ? "The server could not save the settings file." : reason;
    }

    private static string DisplayLootValue(object? value) => value is bool enabled
        ? enabled ? "On" : "Off"
        : $"{LootValueToken(value)}%";

    private static string LootValueToken(object? value) => value is bool enabled
        ? enabled ? "on" : "off"
        : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
}
