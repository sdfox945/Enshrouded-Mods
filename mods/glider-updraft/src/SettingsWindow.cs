using System.Globalization;
using Kiln;

namespace GliderUpdraft;

public sealed partial class GliderUpdraftMod
{
    private static readonly ServerChoice[] SettingsGroups =
    [
        new("glider", "All gliders"),
        new("updraft", "Updraft"),
        new("assists", "Flight assists"),
        new("tier1", "Tier 1 glider"),
        new("tier2", "Tier 2 glider"),
        new("tier3", "Tier 3 glider"),
        new("tier4", "Tier 4 glider")
    ];

    private static readonly Dictionary<string, string> SettingNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["acceleration"] = "Acceleration",
        ["forwardDrag"] = "Forward drag",
        ["sidewaysDrag"] = "Sideways drag",
        ["verticalDrag"] = "Vertical drag",
        ["turnSpeed"] = "Turn speed",
        ["pitchSpeed"] = "Pitch speed",
        ["bankSpeed"] = "Bank speed",
        ["lift"] = "Lift multiplier",
        ["duration"] = "Duration multiplier",
        ["manaCost"] = "Mana cost multiplier",
        ["unlimitedGliding"] = "Unlimited glide stamina",
        ["sink"] = "Sink multiplier",
        ["upwardSteering"] = "Upward steering",
        ["climbAngle"] = "Climb angle (degrees)",
        ["sprintBoost"] = "Sprint boost",
        ["boostDelaySeconds"] = "Boost delay (seconds)",
        ["boostThrust"] = "Boost thrust (m/s²)",
        ["boostSpeed"] = "Boost speed (m/s)",
        ["boostClimb"] = "Boost climb rate (m/s)",
        ["boostCoast"] = "Boost coast (m/s²)",
        ["boostLift"] = "Boost lift (m/s²)"
    };

    private IDisposable? _settingsWindow;

    private void RegisterSettingsWindow()
    {
        if (!ServerUi.Available)
            return;

        try
        {
            _settingsWindow = ServerUi.Register(new ServerWindow
            {
                Id = "settings",
                Title = "Glider & Updraft Tweaks",
                Visible = CanEditSettings,
                Page = _ => SettingsHome(),
                Submit = submit => ValueTask.FromResult(SubmitSettings(submit))
            });
            Log.Info("Settings window available in Kiln > Server for players with /glide permission.");
        }
        catch (KilnUnavailableException error)
        {
            Log.Warn($"Server settings window unavailable: {error.Message}");
        }
    }

    private bool CanEditSettings(ServerUiViewer viewer) =>
        !viewer.Player.IsNone && Commands.Allowed(CommandSource.ForPlayer(viewer.Player, viewer.Name), _glideCommand);

    private static ServerPage SettingsHome() => new(
        SettingsGroups.Select(group => (ServerRow)GroupButton(group, group.Label)).ToArray());

    private ServerPage SettingsSection(ServerChoice group)
    {
        var entries = _config.Entries.Where(entry => InGroup(entry, group)).ToArray();
        return new ServerPage([
            new ServerTextRow { Id = "section", Text = group.Label, Style = ServerTextStyle.Heading },
            new ServerTableRow
            {
                Id = "values",
                Columns = ["Setting", "Current value"],
                Rows = entries.Select(entry => (IReadOnlyList<string>)[SettingName(entry), Format(entry.Value)]).ToArray()
            },
            new ServerChoiceRow
            {
                Id = "setting",
                Label = "Setting to edit",
                Options = entries.Select(entry => new ServerChoice(entry.Path, SettingName(entry))).ToArray()
            },
            new ServerButtonRow { Id = $"edit-{group.Value}", Label = "Edit setting", Sends = ["setting"] },
            new ServerButtonRow { Id = "home", Label = "All sections" }
        ]);
    }

    private static ServerPage SettingsEditor(ConfigEntry entry, ServerChoice group, string? draft = null)
    {
        var name = SettingName(entry);
        var label = $"Value · default {Format(entry.Default)}";
        if (entry.Min is { } min && entry.Max is { } max)
            label += $" · {Format(min)} to {Format(max)}";

        var field = entry.Value is bool enabled
            ? (ServerRow)new ServerToggleRow { Id = "value", Label = name, Value = enabled }
            : new ServerFieldRow
            {
                Id = "value",
                Label = label,
                Kind = ServerFieldKind.Text,
                Value = draft ?? Format(entry.Value),
                MaxBytes = 32
            };

        var setting = $"{SettingId(entry)}-{VersionOf(entry)}";
        return new ServerPage([
            new ServerTextRow { Id = "setting-label", Text = name, Style = ServerTextStyle.Heading },
            new ServerTextRow { Id = "setting-help", Text = entry.Comment ?? label, Style = ServerTextStyle.Muted },
            field,
            new ServerButtonRow { Id = $"save-{setting}", Label = "Save setting", Sends = ["value"] },
            new ServerButtonRow { Id = $"reset-{setting}", Label = "Restore default" },
            GroupButton(group, $"Back to {group.Label}")
        ]);
    }

    private ServerUiReply SubmitSettings(ServerUiSubmit submit)
    {
        if (!CanEditSettings(submit.Viewer))
            return ServerUiReply.Refuse("You need /glide permission to edit these settings.");

        var button = submit.Button;
        if (button == "home")
            return ServerUiReply.Done() with { Page = SettingsHome() };

        if (button.StartsWith("group-", StringComparison.Ordinal) && FindGroup(button[6..]) is { } category)
            return ServerUiReply.Done() with { Page = SettingsSection(category) };

        if (button.StartsWith("edit-", StringComparison.Ordinal) && FindGroup(button[5..]) is { } group &&
            submit.Text("setting") is { } path && Find(path) is { } field && InGroup(field, group))
            return ServerUiReply.Done() with { Page = SettingsEditor(field, group) };

        var reset = button.StartsWith("reset-", StringComparison.Ordinal);
        if (reset || button.StartsWith("save-", StringComparison.Ordinal))
            return SaveWindowSetting(submit, reset);

        return ServerUiReply.Refuse("Choose a setting from the menu.");
    }

    private ServerUiReply SaveWindowSetting(ServerUiSubmit submit, bool reset)
    {
        var target = submit.Button[(reset ? 6 : 5)..];
        var separator = target.LastIndexOf('-');
        if (separator < 0)
            return ServerUiReply.Refuse("Choose a setting from the menu.");

        var id = target[..separator];
        var entry = _config.Entries.FirstOrDefault(candidate => SettingId(candidate) == id);
        if (entry is null || FindGroup(entry.Path.Split('.')[0]) is not { } group)
            return ServerUiReply.Refuse("Choose a setting from the menu.");
        if (VersionOf(entry) != target[(separator + 1)..])
            return ServerUiReply.Refuse("This setting changed while you were editing it. Review the current value and try again.")
                with { Page = SettingsEditor(entry, group) };

        var text = submit.Text("value");
        object? value = reset ? entry.Default : entry.Value is bool ? submit.Toggle("value") : text;
        if (value is null)
            return ServerUiReply.Refuse("Enter a value.") with { Page = SettingsEditor(entry, group) };

        try
        {
            var message = Set(entry.Path, value);
            return ServerUiReply.Done(message) with { Page = SettingsEditor(Find(entry.Path)!, group) };
        }
        catch (CommandException error)
        {
            return ServerUiReply.Refuse(error.Message) with { Page = SettingsEditor(entry, group, text) };
        }
    }

    private static ServerButtonRow GroupButton(ServerChoice group, string label) =>
        new() { Id = $"group-{group.Value}", Label = label };

    private static ServerChoice? FindGroup(string id) => SettingsGroups.FirstOrDefault(group => group.Value == id);

    private static bool InGroup(ConfigEntry entry, ServerChoice group) =>
        entry.Path.StartsWith(group.Value + ".", StringComparison.OrdinalIgnoreCase);

    private static string SettingName(ConfigEntry entry)
    {
        var key = entry.Path[(entry.Path.LastIndexOf('.') + 1)..];
        return SettingNames.GetValueOrDefault(key, key);
    }

    private static string SettingId(ConfigEntry entry) => entry.Path.Replace('.', '-').ToLowerInvariant();

    // The current value in the buttons lets the server refuse a stale edit without keeping a per-player draft.
    private static string VersionOf(ConfigEntry entry) => entry.Value is bool enabled
        ? enabled ? "1" : "0"
        : BitConverter.DoubleToInt64Bits(Convert.ToDouble(entry.Value, CultureInfo.InvariantCulture))
            .ToString("x16", CultureInfo.InvariantCulture);
}
