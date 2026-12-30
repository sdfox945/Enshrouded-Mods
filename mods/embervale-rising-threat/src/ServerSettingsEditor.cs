using System.Globalization;
using Kiln;

namespace Embervale.RisingThreat;

internal readonly record struct ServerSettingsStatus(int? Flame, bool Ready, bool CompetingMod, int? Players,
    int Nearby, int Tracked, int Qualified, int Adjusted, int Deferred, long Raised, long Lowered,
    long Protected, long Failed, long Conflicts, int? StrongerThisInterval,
    long GuardWrites = 0, long SummonWrites = 0, int? UnsupportedThisInterval = null);

internal sealed class ServerSettingsEditor(ThreatSettingsFile file, Func<ServerUiViewer, bool> canEdit,
    Func<ServerSettingsStatus> status, Action<bool> refreshStatus, Func<long>? clock = null)
{
    private const int DraftLifetimeMs = 300_000;
    private const int DraftLimit = 32;
    private enum ActionKind { Navigate, Save, Refresh, Reset, Cancel }
    private sealed record ActionRow(ActionKind Kind, SettingsSection Destination = SettingsSection.Overview)
    {
        public bool ReadsFields => Kind is not (ActionKind.Reset or ActionKind.Cancel);
    }
    private sealed record Input(string Id, Func<ServerUiSubmit, ThreatSettings, ThreatSettings?> Read);
    private sealed class Session(ThreatSettings value, ulong revision)
    {
        public SettingsDraft Draft { get; } = new(value, revision);
        public List<Input> Fields { get; } = [];
        public Dictionary<string, ActionRow> Actions { get; } = new(StringComparer.Ordinal);
    }

    private readonly Dictionary<(EntityId Player, ulong Account), Session> _sessions = [];

    public ServerPage Open(ServerUiViewer viewer)
    {
        if (!canEdit(viewer)) return new ServerPage([Text("permission", "Server administrator access required.")]);
        long now = Now;
        Prune(now);
        var key = (viewer.Player, viewer.AccountId);
        if (!_sessions.TryGetValue(key, out var session))
        {
            if (_sessions.Count >= DraftLimit)
                return new ServerPage([Text("busy", "Too many settings drafts are open.")]);
            refreshStatus(false);
            _sessions.Add(key, session = new Session(file.Value, file.Revision));
        }
        session.Draft.LastSeen = now;
        return Render(session);
    }

    public ServerUiReply Submit(ServerUiSubmit request)
    {
        if (!canEdit(request.Viewer)) return ServerUiReply.Refuse("Server administrator access required.");
        long now = Now;
        Prune(now);
        if (!_sessions.TryGetValue((request.Viewer.Player, request.Viewer.AccountId), out var session))
            return ServerUiReply.Refuse("This draft expired.") with { Page = Open(request.Viewer) };
        session.Draft.LastSeen = now;
        if (!session.Actions.TryGetValue(request.Button, out var action))
            return ServerUiReply.Refuse("This page is out of date. Review the restored draft.") with { Page = Render(session) };

        var draft = session.Draft;
        if (action.ReadsFields)
        {
            var next = draft.Value;
            foreach (var field in session.Fields)
            {
                if (field.Read(request, next) is not { } value)
                    return ServerUiReply.Refuse("Choose valid values and try again.") with { Page = Render(session) };
                next = value;
            }
            if (draft.Put(next) is { } invalid)
                return ServerUiReply.Refuse(invalid) with { Page = Render(session) };
        }

        string? message = null;
        bool failed = false;
        switch (action.Kind)
        {
            case ActionKind.Save:
                var error = draft.Save(file);
                refreshStatus(false);
                if (error is null)
                {
                    // Kiln can show a reply both as feedback and as a page notice.
                    return ServerUiReply.Done() with { Page = Render(session, savedNow: true) };
                }
                failed = true;
                message = error switch
                {
                    { Length: > 320 } => "Could not save settings. Check the server configuration file.",
                    _ => error,
                };
                break;
            case ActionKind.Cancel:
                file.Refresh(force: true);
                refreshStatus(false);
                draft.Cancel(file.Value, file.Revision);
                message = "Draft discarded.";
                break;
            case ActionKind.Reset:
                draft.ResetDefaults();
                message = "Defaults loaded into the draft. Save applies them.";
                break;
            case ActionKind.Refresh:
                refreshStatus(true);
                break;
            case ActionKind.Navigate:
                draft.Navigate(action.Destination);
                break;
        }
        return (failed ? ServerUiReply.Refuse(message!) : ServerUiReply.Done(message)) with { Page = Render(session) };
    }

    public void Forget(EntityId player)
    {
        foreach (var key in _sessions.Keys.Where(key => key.Player == player).ToArray()) _sessions.Remove(key);
    }

    private long Now => clock?.Invoke() ?? Environment.TickCount64;

    private void Prune(long now)
    {
        foreach (var (key, session) in _sessions)
            if (now - session.Draft.LastSeen >= DraftLifetimeMs) _sessions.Remove(key);
    }

    private ServerPage Render(Session session, bool savedNow = false)
    {
        session.Fields.Clear();
        session.Actions.Clear();
        var rows = new List<ServerRow>();
        var draft = session.Draft;
        var value = draft.Value;
        var saved = file.Value;
        var live = status();
        string token = Guid.NewGuid().ToString("N");

        void Note(string id, string text) => rows.Add(Text(id, text, ServerTextStyle.Muted));
        void Switch(string id, string label, bool current, Func<ThreatSettings, bool, ThreatSettings> assign)
        {
            rows.Add(new ServerToggleRow { Id = id, Label = label, Value = current });
            session.Fields.Add(new(id, (request, settings) =>
                request.Toggle(id) is { } state ? assign(settings, state) : null));
        }
        void Integer(string id, string label, int current, int min, int max, Func<ThreatSettings, int, ThreatSettings> assign)
        {
            if (max - min < 64)
            {
                rows.Add(new ServerChoiceRow
                {
                    Id = id, Label = label, Value = Number(current),
                    Options = Enumerable.Range(min, max - min + 1).Select(n => new ServerChoice(Number(n), Number(n))).ToArray(),
                });
            }
            else
            {
                rows.Add(new ServerFieldRow { Id = id, Label = label, Kind = ServerFieldKind.Number,
                    Value = Number(current), MaxBytes = 4, Hint = $"{min}–{max}" });
            }
            session.Fields.Add(new(id, (request, settings) =>
                request.Text(id) is { Length: > 0 and <= 4 } input &&
                int.TryParse(input, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) &&
                n >= min && n <= max && (max - min >= 64 || input == Number(n)) ? assign(settings, n) : null));
        }
        void Button(ActionKind kind, string label, SettingsSection destination = SettingsSection.Overview, string? confirm = null)
        {
            var action = new ActionRow(kind, destination);
            string id = $"button-{token}-{Number(session.Actions.Count)}";
            session.Actions.Add(id, action);
            rows.Add(new ServerButtonRow { Id = id, Label = label, Confirm = confirm,
                Sends = action.ReadsFields ? session.Fields.Select(field => field.Id).ToArray() : [] });
        }

        if (file.Error is not null)
            rows.Add(Text("config", file.Usable ? "Invalid file edit. Last valid settings are active." : "Invalid settings file. Scaling is suspended.", ServerTextStyle.Warning));
        else if (file.Revision != draft.Revision)
            rows.Add(Text("stale", "Saved settings changed. Cancel to reload.", ServerTextStyle.Warning));
        else if (value != saved)
            Note("draft", "Unsaved changes");
        if (savedNow)
            rows.Add(Text("saved", "Settings saved.", ServerTextStyle.Success));

        var draftTarget = value.Target(live.Flame);
        var activeTarget = saved.Target(live.Flame);
        switch (draft.Section)
        {
            case SettingsSection.Overview:
                rows.Add(Text("state", live.CompetingMod ? "Suspended while Enemy Leveler is loaded." :
                    !file.Usable ? "Suspended by invalid settings." :
                    !live.Ready ? "Waiting for world services." :
                    activeTarget is null ? "Waiting for Flame Strength." :
                    saved.AdjustsEnemies ? "Scaling active." : "Scaling disabled."));
                AddTable(rows, "world", ["Flame", "Target", "Range", "Elite", "Boss", "Radius"],
                    [Show(live.Flame), Show(activeTarget), Target(saved, activeTarget, EnemyRank.Ordinary),
                     Target(saved, activeTarget, EnemyRank.Elite), Target(saved, activeTarget, EnemyRank.Boss), $"{saved.DetectionRadius} m"]);
                Switch("enabled", "Enable Rising Threat", value.Enabled, (s, n) => s with { Enabled = n });
                Switch("weaker", "Raise weaker enemies", value.ScaleWeakerEnemies, (s, n) => s with { ScaleWeakerEnemies = n });
                Switch("higher", "Lower stronger enemies", value.ScaleHigherEnemies, (s, n) => s with { ScaleHigherEnemies = n });
                Integer("per-flame", "Levels per Flame", value.LevelsPerFlame, ThreatSettings.MinLevelsPerFlame, ThreatSettings.MaxLevelsPerFlame, (s, n) => s with { LevelsPerFlame = n });
                Integer("offset", "Target offset", value.TargetLevelOffset, ThreatSettings.MinOffset, ThreatSettings.MaxOffset, (s, n) => s with { TargetLevelOffset = n });
                Integer("maximum", "Maximum assigned level", value.MaximumScalingTarget, ThreatSettings.MinTarget, ThreatSettings.MaxTarget, (s, n) => s with { MaximumScalingTarget = n });
                Integer("radius", "Detection radius (m)", value.DetectionRadius, ThreatSettings.MinDetectionRadius, ThreatSettings.MaxDetectionRadius, (s, n) => s with { DetectionRadius = n });
                Note("scaling-note", "Flame Strength sets the target. A negative offset leaves room for gear upgrades. Assessed enemies keep their levels.");
                int first = Math.Clamp((live.Flame ?? 6) - 2, 1, 7);
                rows.Add(Text("progression-title", "Progression Preview", ServerTextStyle.Heading));
                AddTable(rows, "progression", ["Flame", "Ordinary", "Elite", "Boss"],
                    Enumerable.Range(first, 5).Select(flame =>
                    {
                        int target = value.Target(flame)!.Value;
                        return new[] { flame == live.Flame ? $"{flame} (current)" : Number(flame),
                            Target(value, target, EnemyRank.Ordinary), Target(value, target, EnemyRank.Elite), Target(value, target, EnemyRank.Boss) };
                    }).ToArray());
                Button(ActionKind.Navigate, "Enemies", SettingsSection.Enemies);
                Button(ActionKind.Navigate, "Variation", SettingsSection.Variation);
                Button(ActionKind.Navigate, "Diagnostics", SettingsSection.Diagnostics);
                Button(ActionKind.Reset, "Reset Defaults", confirm: "Load defaults into this draft? Save applies them to the server.");
                break;
            case SettingsSection.Enemies:
                rows.Add(Text("section", "Enemies", ServerTextStyle.Heading));
                Switch("fell", "Fell", value.ScaleFell, (s, n) => s with { ScaleFell = n });
                Switch("scavengers", "Scavengers", value.ScaleScavengers, (s, n) => s with { ScaleScavengers = n });
                Switch("vukah", "Vukah", value.ScaleVukah, (s, n) => s with { ScaleVukah = n });
                Switch("wildlife", "Hostile wildlife", value.ScaleHostileWildlife, (s, n) => s with { ScaleHostileWildlife = n });
                Switch("other", "Other hostiles", value.ScaleOtherHostiles, (s, n) => s with { ScaleOtherHostiles = n });
                Switch("dungeon", "Dungeon enemies, including supported Hollow Halls", value.ScaleDungeonEnemies, (s, n) => s with { ScaleDungeonEnemies = n });
                Switch("summons", "Scale hostile summons", value.ScaleHostileSummons, (s, n) => s with { ScaleHostileSummons = n });
                Switch("elite", "Elites and minibosses", value.ScaleEliteEnemies, (s, n) => s with { ScaleEliteEnemies = n });
                Switch("boss", "Bosses", value.ScaleBosses, (s, n) => s with { ScaleBosses = n });
                Integer("elite-offset", "Elite level offset", value.EliteLevelOffset, -ThreatSettings.MaxCategoryOffset, ThreatSettings.MaxCategoryOffset, (s, n) => s with { EliteLevelOffset = n });
                Integer("boss-offset", "Boss level offset", value.BossLevelOffset, -ThreatSettings.MaxCategoryOffset, ThreatSettings.MaxCategoryOffset, (s, n) => s with { BossLevelOffset = n });
                Switch("lower-boss", "Allow lowering stronger bosses", value.LowerBosses, (s, n) => s with { LowerBosses = n });
                Note("enemy-note", "Elite and boss offsets come before variation. Family, dungeon and rank switches all apply. Lowering bosses also needs its own switch.");
                RankPreview(rows, value, draftTarget);
                break;
            case SettingsSection.Variation:
                rows.Add(Text("section", "Variation", ServerTextStyle.Heading));
                Switch("variation", "Vary enemy levels", value.EnableLevelVariation, (s, n) => s with { EnableLevelVariation = n });
                Integer("chance", "Variation chance (%)", value.VariationChance, 0, 100, (s, n) => s with { VariationChance = n });
                Integer("below", "Maximum levels below", value.MaximumLevelsBelow, 0, ThreatSettings.MaxVariation, (s, n) => s with { MaximumLevelsBelow = n });
                Integer("above", "Maximum levels above", value.MaximumLevelsAbove, 0, ThreatSettings.MaxVariation, (s, n) => s with { MaximumLevelsAbove = n });
                Switch("vary-elite", "Vary elites and minibosses", value.VaryEliteLevels, (s, n) => s with { VaryEliteLevels = n });
                Switch("vary-boss", "Vary bosses", value.VaryBossLevels, (s, n) => s with { VaryBossLevels = n });
                Note("variation-note", "Chance decides whether to roll. Below and above set the range around each target. Elite and boss rolls are optional. Each enemy keeps its roll for life.");
                RankPreview(rows, value, draftTarget);
                break;
            case SettingsSection.Diagnostics:
                rows.Add(Text("section", "Diagnostics", ServerTextStyle.Heading));
                Switch("diagnostics", "Enable diagnostic logs", value.EnableDiagnostics, (s, n) => s with { EnableDiagnostics = n });
                Note("services", live.Ready ? "Creature and progression services ready." : "Waiting for required world services.");
                AddTable(rows, "current", ["Current snapshot", "Value", "World session", "Count"],
                    ["Active players", Show(live.Players), "Upward writes", Number(live.Raised)],
                    ["Nearby in last search", Number(live.Nearby), "Downward writes", Number(live.Lowered)],
                    ["Tracked", Number(live.Tracked), "Protected exclusions", Number(live.Protected)],
                    ["Eligible", Number(live.Qualified), "Failed writes", Number(live.Failed)],
                    ["Adjusted", Number(live.Adjusted), "External conflicts", Number(live.Conflicts)],
                    ["Temporarily deferred", Number(live.Deferred), "Hostile guard writes", Number(live.GuardWrites)],
                    ["", "", "Hostile summon writes", Number(live.SummonWrites)]);
                if (live.StrongerThisInterval is { } stronger)
                    Note("interval", $"Current interval: {stronger} stronger preserved, {live.UnsupportedThisInterval ?? 0} unsupported hostiles.");
                break;
        }

        if (draft.Section != SettingsSection.Overview) Button(ActionKind.Navigate, "Back");
        Button(ActionKind.Save, "Save");
        Button(ActionKind.Refresh, "Refresh");
        Button(ActionKind.Cancel, "Cancel");
        return new ServerPage(rows);
    }

    private static string Show(int? value) => value is { } n ? Number(n) : "—";
    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static ServerTextRow Text(string id, string text, ServerTextStyle style = ServerTextStyle.Normal) =>
        new() { Id = id, Text = text, Style = style };

    private static void AddTable(List<ServerRow> rows, string id, string[] columns, params string[][] data) =>
        rows.Add(new ServerTableRow { Id = id, Columns = columns, Rows = data });

    private static string Target(ThreatSettings settings, int? worldTarget, EnemyRank rank)
    {
        if (rank == EnemyRank.Elite && !settings.ScaleEliteEnemies || rank == EnemyRank.Boss && !settings.ScaleBosses)
            return "Off";
        if (worldTarget is not { } target) return "—";
        var range = ThreatPolicy.Preview(settings, target, rank);
        return range.Min == range.Max ? Number(range.Min) : $"{range.Min}–{range.Max}";
    }

    private static void RankPreview(List<ServerRow> rows, ThreatSettings settings, int? worldTarget)
    {
        rows.Add(Text("preview-title", "Level Preview", ServerTextStyle.Heading));
        AddTable(rows, "rank-preview", ["Ordinary", "Elite", "Boss"],
            [Target(settings, worldTarget, EnemyRank.Ordinary), Target(settings, worldTarget, EnemyRank.Elite),
             Target(settings, worldTarget, EnemyRank.Boss)]);
    }
}
