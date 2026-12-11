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
        ("Eligible Targets", "targets.requireClearVoxelLineOfSight", "Require clear voxel line of sight"),
        ("Eligible Targets", "targets.includeHostileWildlife", "Include hostile wildlife"),
        ("Eligible Targets", "targets.allowPassiveWildlifeInspection", "Allow passive wildlife inspection"),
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
            rows.Add(config.Get(key) is bool enabled
                ? new ServerToggleRow { Id = id, Label = label, Value = enabled }
                : new ServerFieldRow
                {
                    Id = id, Label = label, Kind = ServerFieldKind.Number, MaxBytes = 8,
                    Value = Convert.ToString(config.Get(key), CultureInfo.InvariantCulture),
                });
            if (comments[key] is { Length: > 0 } help)
                rows.Add(new ServerTextRow { Id = $"help-{id}", Text = help, Style = ServerTextStyle.Muted });
            rows.Add(new ServerButtonRow { Id = $"save-{id}", Label = "Apply", Sends = [id] });
        }
        return new(rows);
    }

    private ServerUiReply Save(ServerUiSubmit submit)
    {
        if (!MayEdit(submit.Viewer.Player))
            return ServerUiReply.Refuse("Only server admins can change these settings.");

        foreach (var (_, key, label) in Fields)
        {
            string id = key.ToLowerInvariant().Replace('.', '-');
            if (submit.Button != $"save-{id}")
                continue;
            object? value = config.Get(key) is bool ? submit.Toggle(id) : submit.Text(id);
            if (value is null)
                return ServerUiReply.Refuse("Enter a value to save.");
            return config.TrySet(key, value, out var reason)
                ? ServerUiReply.Done($"{label} saved.")
                : ServerUiReply.Refuse(reason);
        }

        return ServerUiReply.Refuse("Unknown setting.");
    }
}
