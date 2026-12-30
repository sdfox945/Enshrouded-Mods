using Kiln;

namespace Embervale.RisingThreat;

public sealed partial class RisingThreatMod
{
    private const string EditPermission = Id + ".settings.edit";
    private ServerSettingsEditor? _settingsEditor;

    private void RegisterSettingsWindow()
    {
        if (!ServerUi.Available) return;
        try
        {
            Permissions.Register(EditPermission, PermissionLevel.Admin, "Edit Embervale Rising Threat settings.");
            var editor = new ServerSettingsEditor(_settings, CanEdit, ReadSettingsStatus, RefreshSettingsStatus);
            _window = ServerUi.Register(new ServerWindow
            {
                Id = "settings",
                Title = "Embervale Rising Threat",
                Visible = CanEdit,
                Page = editor.Open,
                Submit = request => ValueTask.FromResult(editor.Submit(request)),
            });
            _settingsEditor = editor;
        }
        catch (Exception error) when (ApiRefused(error)) { }
    }

    private static bool CanEdit(ServerUiViewer viewer) =>
        SettingsDraft.CanEdit(!viewer.Player.IsNone, viewer.Hosted,
            !viewer.Player.IsNone && !viewer.Hosted && Permissions.Has(viewer.Player, EditPermission));

    [Subscribe]
    private void CloseSettingsForPlayer(PlayerLeftEvent change) => _settingsEditor?.Forget(change.Player.Entity);

    private void RefreshSettingsStatus()
    {
        RefreshSettings();
        ReadFlame();
    }

    private ServerSettingsStatus ReadSettingsStatus() => new(_flame, _ready, _competition,
        Capabilities.Is("kiln.players") ? Players.All.Count : null,
        _nearbyDetected, _tracker.Count, _tracker.Eligible, _tracker.Scaled, _tracker.Deferred,
        _totalRaised, _totalLowered, _totalProtected, _totalFailed, _totalConflicts,
        _policy.EnableDiagnostics ? _stronger : null, _guardWrites, _summonWrites,
        _policy.EnableDiagnostics ? _coverage.Entries.Count(e => e.Outcome == CoverageOutcome.Unsupported) : null);
}
