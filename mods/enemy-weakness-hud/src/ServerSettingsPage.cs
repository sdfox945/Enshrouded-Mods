using System.Globalization;
using Kiln;

namespace EnemyWeaknessHud;

internal sealed class ServerSettingsPage(ModConfig<ServerSettings> config)
{
    private static readonly (string Group, string Key, string Label)[] Fields =
    [
        ("Access", "access.enableHudReadings", "Enable HUD readings"),
        ("Access", "access.allowCrosshairPanel", "Allow crosshair panel"),
        ("Access", "access.allowOverheadHud", "Allow overhead HUD"),
        ("Access", "access.allowEnemyMarks", "Allow enemy marks"),
        ("Eligible Targets", "targets.requireClearVoxelLineOfSight", "Require clear voxel line of sight"),
        ("Eligible Targets", "targets.includeHostileWildlife", "Include hostile wildlife"),
        ("Eligible Targets", "targets.allowPassiveWildlifeInspection", "Allow passive wildlife inspection"),
        ("Eligible Targets", "targets.showPVPOpponents", "Show PvP opponents"),
        ("Eligible Targets", "targets.showPlayerHealthOverhead", "Show player health overhead"),
        ("Eligible Targets", "targets.includeDestructibleSpawners", "Include destructible spawners"),
        ("Limits", "limits.maximumHudDistance", $"Maximum HUD distance (5–{ServerSettings.MaximumDistance} m)"),
        ("Limits", "limits.maxOverheadTargets", "Max overhead targets (1–8)"),
        ("Limits", "limits.rememberCombatTargets", "Remember combat targets (2–20 s)"),
    ];

    internal ServerWindow Window => new()
    {
        Id = "settings",
        Title = "Enemy Weakness HUD",
        Visible = viewer => MayEdit(viewer.Player),
        Page = _ => BuildPage(),
        Submit = submit => ValueTask.FromResult(Save(submit)),
    };

    private static bool MayEdit(EntityId player) =>
        !player.IsNone && Capabilities.Is("kiln.chat") && Commands.IsAdmin(CommandSource.ForPlayer(player));

    private ServerPage BuildPage()
    {
        List<ServerRow> rows = [];
        var comments = config.Entries.ToDictionary(entry => entry.Path, entry => entry.Comment);
        string? previousGroup = null;
        foreach (var (group, key, label) in Fields)
        {
            if (group != previousGroup)
            {
                rows.Add(new ServerTextRow { Id = $"group-{rows.Count}", Text = group, Style = ServerTextStyle.Heading });
                previousGroup = group;
            }
            string id = key.ToLowerInvariant().Replace('.', '-');
            var value = config.Get(key);
            rows.Add(value is bool enabled
                ? new ServerButtonRow
                {
                    Id = enabled ? $"disable-{id}" : $"enable-{id}",
                    Label = enabled ? $"{label} · On (turn off)" : $"{label} · Off (turn on)",
                }
                : new ServerFieldRow
                {
                    Id = id, Label = label, Kind = ServerFieldKind.Number, MaxBytes = 8,
                    Value = Convert.ToString(value, CultureInfo.InvariantCulture),
                });
            if (comments[key] is { Length: > 0 } help)
                rows.Add(new ServerTextRow { Id = $"help-{id}", Text = help, Style = ServerTextStyle.Muted });
            if (value is not bool)
                rows.Add(new ServerButtonRow { Id = $"save-{id}", Label = "Apply", Sends = [id] });
        }
        return new(rows);
    }

    private ServerUiReply Save(ServerUiSubmit submit)
    {
        if (!MayEdit(submit.Viewer.Player))
            return ServerUiReply.Refuse("Only server admins can change these settings.");

        return ApplySetting(submit.Button, submit.Text);
    }

    private ServerUiReply ApplySetting(string button, Func<string, string?> readText)
    {
        foreach (var (_, key, label) in Fields)
        {
            string id = key.ToLowerInvariant().Replace('.', '-');
            if (config.Get(key) is bool current)
            {
                bool? enabled = button == $"enable-{id}" ? true : button == $"disable-{id}" ? false : null;
                if (enabled is not bool desired)
                    continue;
                // Send the desired state so a repeated or stale click cannot invert a newer value.
                return current == desired || config.TrySet(key, desired, out var toggleError)
                    ? ServerUiReply.Done($"{label} is {(desired ? "on" : "off")}.")
                    : ServerUiReply.Refuse(toggleError);
            }

            if (button != $"save-{id}")
                continue;
            string? value = readText(id);
            if (value is null)
                return ServerUiReply.Refuse("Enter a value to save.");
            return config.TrySet(key, value, out var reason)
                ? ServerUiReply.Done($"{label} saved.")
                : ServerUiReply.Refuse(reason);
        }

        return ServerUiReply.Refuse("Unknown setting.");
    }
}
