using Kiln;

namespace Embervale.RisingThreat;

public sealed partial class RisingThreatMod
{
    private const string EditPermission = Id + ".settings.edit";
    private SettingsWindowRegistration _settingsWindow = null!;
    private ServerSettingsEditor? _settingsEditor;

    private SettingsWindowRegistration CreateSettingsWindowRegistration() =>
        new(() => ServerUi.Available,
            () => Permissions.Register(EditPermission, PermissionLevel.Admin, "Edit Embervale Rising Threat settings."),
            RegisterSettingsWindow, message => Log.Info(message), message => Log.Warn(message));

    private IDisposable RegisterSettingsWindow()
    {
        var editor = new ServerSettingsEditor(_settings, CanEdit, ReadSettingsStatus, RefreshSettingsStatus);
        var handle = ServerUi.Register(new ServerWindow
        {
            Id = "settings",
            Title = "Embervale Rising Threat",
            Visible = CanEdit,
            Page = editor.Open,
            Submit = request => ValueTask.FromResult(editor.Submit(request)),
        });
        _settingsEditor = editor;
        return handle;
    }

    private static bool CanEdit(ServerUiViewer viewer) =>
        SettingsDraft.CanEdit(!viewer.Player.IsNone, viewer.Hosted,
            !viewer.Player.IsNone && !viewer.Hosted && Permissions.Has(viewer.Player, EditPermission));

    [Subscribe]
    private void CloseSettingsForPlayer(PlayerLeftEvent change) => _settingsEditor?.Forget(change.Player.Entity);

    private void RefreshSettingsStatus(bool force)
    {
        RefreshSettings(force);
        ReadFlame();
    }

    private ServerSettingsStatus ReadSettingsStatus() => new(_flame, _ready, _competition,
        Capabilities.Is("kiln.players") ? Players.All.Count : null,
        _nearbyDetected, _tracker.Count, _tracker.Eligible, _tracker.Scaled, _tracker.Deferred,
        _totalRaised, _totalLowered, _totalProtected, _totalFailed, _totalConflicts,
        _policy.EnableDiagnostics ? _stronger : null, _guardWrites, _summonWrites,
        _policy.EnableDiagnostics ? _coverage.Entries.Count(e => e.Outcome == CoverageOutcome.Unsupported) : null);
}
