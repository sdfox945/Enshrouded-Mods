using System.Globalization;
using Kiln;

namespace EnemyWeaknessHud;

internal sealed class ServerSettingsPage(ModConfig<ServerSettings> config)
{
    private static readonly (string Key, string Label)[] Fields =
    [
        ("enabled", "Enable Enemy Weakness HUD"),
        ("allowCrosshairPanel", "Allow crosshair panel"),
        ("allowOverheadStrip", "Allow overhead strip"),
        ("requireVoxelVisibility", "Require clear voxel line of sight"),
        ("includeWildlife", "Include wildlife with enemy AI"),
        ("includeDestructibleSpawners", "Include destructible enemy spawners"),
        ("maxDistanceMeters", $"Maximum distance (5–{ServerSettings.MaximumDistance} m)"),
        ("maxOverheadEnemies", "Maximum overhead enemies (1–8)"),
        ("recentCombatSeconds", "Remember combat targets (2–20 s)"),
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
        foreach (var (key, label) in Fields)
        {
            string id = key.ToLowerInvariant();
            rows.Add(config.Get(key) is bool enabled
                ? new ServerToggleRow { Id = id, Label = label, Value = enabled }
                : new ServerFieldRow
                {
                    Id = id, Label = label, Kind = ServerFieldKind.Number, MaxBytes = 8,
                    Value = Convert.ToString(config.Get(key), CultureInfo.InvariantCulture),
                });
            rows.Add(new ServerButtonRow { Id = $"save-{id}", Label = "Apply", Sends = [id] });
        }
        return new(rows);
    }

    private ServerUiReply Save(ServerUiSubmit submit)
    {
        if (!MayEdit(submit.Viewer.Player))
            return ServerUiReply.Refuse("Only server admins can change these settings.");

        foreach (var (key, label) in Fields)
        {
            string id = key.ToLowerInvariant();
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
