using Kiln;

namespace Embervale.LootMultipliers;

public sealed partial class EmbervaleLootMultipliersMod
{
    private const string EditLootPermission = ModId + ".settings.edit";
    private const long DraftLifetime = 300_000;
    private const int DraftLimit = 32;
    private readonly Dictionary<EntityId, SettingsDraft> _settingDrafts = [];
    private IDisposable? _lootSettingsWindow;

    private void RegisterLootSettingsWindow()
    {
        try
        {
            Permissions.Register(EditLootPermission, PermissionLevel.Admin, "Edit Embervale Loot Multipliers server settings.");
            if (!ServerUi.Available || _lootSettingsWindow is not null) return;
            _lootSettingsWindow = ServerUi.Register(new ServerWindow
            {
                Id = "settings",
                Title = "Embervale Loot Multipliers",
                Visible = CanEditLoot,
                Page = OpenServerSettings,
                Submit = submit => ValueTask.FromResult(SubmitLootSetting(submit)),
            });
            Log.Info("Embervale Loot Multipliers settings are available in Kiln > Server.");
        }
        catch (KilnUnavailableException error)
        {
            Log.Warn($"Loot settings window unavailable. {error.Message}");
        }
    }

    private static bool CanEditLoot(ServerUiViewer viewer) =>
        !viewer.Player.IsNone && (viewer.Hosted || Permissions.Has(viewer.Player, EditLootPermission));

    private ServerPage OpenServerSettings(ServerUiViewer viewer)
    {
        if (!CanEditLoot(viewer))
            return new ServerPage([new ServerTextRow { Id = "permission", Text = "You need permission to edit server settings." }]);
        long now = Environment.TickCount64;
        PruneSettingDrafts(now);
        if (!_settingDrafts.TryGetValue(viewer.Player, out var draft))
        {
            if (_settingDrafts.Count >= DraftLimit)
                return new ServerPage([new ServerTextRow { Id = "draft-limit", Text = "Too many settings drafts are open. Try again shortly." }]);
            _settingDrafts.Add(viewer.Player, draft = new SettingsDraft());
        }
        draft.LastUsed = now;
        RefreshLootSettings();
        return (draft.Page = RenderSettings(draft)).Page;
    }

    private ServerUiReply SubmitLootSetting(ServerUiSubmit submit)
    {
        if (!CanEditLoot(submit.Viewer)) return ServerUiReply.Refuse("You need permission to edit server settings.");
        long now = Environment.TickCount64;
        PruneSettingDrafts(now);
        if (!_settingDrafts.TryGetValue(submit.Viewer.Player, out var draft) || draft.Page is not { } page)
            return ServerUiReply.Refuse("This draft expired. Review the refreshed page.") with { Page = OpenServerSettings(submit.Viewer) };
        if (!page.Actions.TryGetValue(submit.Button, out var action))
            return ServerUiReply.Refuse("This page is out of date. Use the refreshed page.") with { Page = page.Page };

        draft.LastUsed = now;
        RefreshLootSettings();
        if (action.Collect && CollectEdits(draft, page, action.Name, submit.Text, submit.Toggle) is { } validation)
            return ServerUiReply.Refuse(validation);

        string? notice = RunSettingsAction(draft, action, out bool refused);
        var next = draft.Page = RenderSettings(draft);
        return (refused ? ServerUiReply.Refuse(notice!) : ServerUiReply.Done(notice)) with { Page = next.Page };
    }

    private void PruneSettingDrafts(long now)
    {
        foreach (var key in _settingDrafts.Where(pair => now - pair.Value.LastUsed >= DraftLifetime).Select(pair => pair.Key).ToArray())
            _settingDrafts.Remove(key);
    }

    [Subscribe]
    private void ForgetSettingsDraft(PlayerLeftEvent change)
    {
        _settingDrafts.Remove(change.Player.Entity);
        _remoteRequests.Remove(change.Player.Entity);
        _editorAuthorities.Remove(change.Player.Entity);
    }

    [Subscribe]
    private void ClearSettingsDrafts(ServerStoppingEvent _)
    {
        _settingDrafts.Clear();
        _editorAuthorities.Clear();
    }
}
