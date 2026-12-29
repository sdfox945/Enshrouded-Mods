using Kiln;

namespace Embervale.LootMultipliers;

#pragma warning disable KILNX033 // Native custom settings UI primitives and input.
public sealed partial class EmbervaleLootMultipliersMod
{
    private static readonly Color EditorGold = new(235, 202, 142);
    private static readonly Color EditorCream = new(242, 237, 221);
    private static readonly Color EditorMuted = new(193, 199, 216);
    private static readonly Color EditorSlate = new(44, 50, 71);
    private static readonly Color EditorIndigo = new(29, 35, 53);
    private static readonly Color EditorBorder = new(99, 102, 125);
    private static readonly Color EditorWarning = new(251, 172, 115);
    private static readonly Color EditorReady = new(156, 219, 191);
    private const UiWindowFlags StaticRegion = UiWindowFlags.NoScrollbar | UiWindowFlags.NoScrollWithMouse;

    private IDisposable? _localLootMenu;
    private UiScreen? _graphicalSettings;
    private UiTheme? _editorTheme;
    private readonly Dictionary<string, UiImage?> _editorImages = [];
    private EditorDraft? _editorDraft;
    private EditorArea _editorArea;
    private EditorExit _editorConfirmation;
    private EditorExit _editorAfterResponse;
    private SettingsOperation _editorOperation;
    private string? _editorNotice;
    private bool _editorRefused;
    private bool _editorUnconfirmedSave;
    private bool _editorTriedOpening;
    private bool _editorTextActive;
    private int _seenEditorSession = -1;
    private uint _editorWorld;
    private ClientState _editorClientState;
    private bool EditorBusy => Volatile.Read(ref _editorSentAt) != 0;

    private void RegisterLocalLootMenu()
    {
        if (_localLootMenu is not null || !Client.Available || !Client.IsClient || !Ui.Available) return;
        LoadEditorAppearance();
        _editorTheme = Ui.Themes.Define("elm-editor", new UiThemeSpec
        {
            Base = UiStyle.Game, Background = 1, Rounding = 3,
            Roles = new()
            {
                [UiThemeRole.Text] = EditorCream, [UiThemeRole.TextMuted] = EditorMuted,
                [UiThemeRole.WindowBackground] = EditorIndigo, [UiThemeRole.PanelBackground] = EditorSlate,
                [UiThemeRole.FrameBackground] = new(50, 56, 77), [UiThemeRole.Border] = EditorBorder,
                [UiThemeRole.Accent] = EditorGold, [UiThemeRole.Button] = new(48, 53, 72),
                [UiThemeRole.Header] = new(69, 68, 80), [UiThemeRole.Warning] = EditorWarning,
                [UiThemeRole.Ok] = EditorReady,
            },
            Colors = new()
            {
                [UiColorSlot.ScrollbarBg] = EditorIndigo, [UiColorSlot.ScrollbarGrab] = new(170, 141, 91),
                [UiColorSlot.TextDisabled] = new(158, 169, 193),
            },
        });
        _graphicalSettings = Ui.Screen("Embervale Loot Multipliers", DrawLocalLootSettings, new UiScreenOptions
        {
            Width = 1120, Height = 660, Resizable = true, Theme = _editorTheme, CloseOnEscape = false,
            CloseButton = false, TitleBar = false, RememberPlacement = false, PlacementId = "elm-settings-refined",
        });
        _localLootMenu = Ui.AddConfigPage(ModId, ui =>
        {
            ui.TextWrapped("Configure the world you host or the server you administer.");
            if (ui.Button("Open Loot Multipliers Settings") && !_graphicalSettings.IsOpen)
            {
                InvalidateLocalLootPage();
                _appearanceOpen = false;
                _placeEditor = true;
                _editorWindowCursor = null;
                _graphicalSettings.Open();
            }
            if (ui.Button("Reset ELM appearance")) RestoreEditorAppearance();
        });
    }

    private void KeepClientSettingsAvailable(in TickInfo _)
    {
        RegisterLocalLootMenu();
        RegisterRemoteSettings();
        uint world = Client.ClientWorldSession;
        ClientState side = Client.State;
        if (world == _editorWorld && side == _editorClientState) return;
        _editorWorld = world;
        _editorClientState = side;
        InvalidateLocalLootPage();
    }

    private UiImage? EditorImage(string name)
    {
        if (_editorImages.TryGetValue(name, out var image)) return image;
        using var asset = typeof(EmbervaleLootMultipliersMod).Assembly.GetManifestResourceStream($"ELM.Art.{name}.png");
        if (asset is not null)
        {
            using var bytes = new MemoryStream();
            asset.CopyTo(bytes);
            try { image = Ui.LoadImage(bytes.ToArray()); }
            catch (Exception error) when (error is KilnUnavailableException or ArgumentException or InvalidOperationException)
            { Log.Warn($"The settings artwork could not load ({name})."); }
        }
        return _editorImages[name] = image;
    }

    private bool InEditorWorld => !Client.LocalPlayer.IsNone && (Client.IsHosting || Client.IsRemote && _settingsChannel is { ReachesServer: true });

    private void ProcessEditorReply()
    {
        if (Interlocked.Exchange(ref _editorReply, null) is { } reply &&
            CanAcceptEditorReply(Volatile.Read(ref _editorRequest), reply.Id, EditorBusy))
        {
            Interlocked.Exchange(ref _editorSentAt, 0);
            _editorRefused = reply.Refused;
            _editorNotice = reply.Notice;
            if (reply.Snapshot is { } snapshot)
            {
                _editorDraft = new(snapshot);
                _editorUnconfirmedSave = false;
                if (_editorAfterResponse == EditorExit.Cancel)
                {
                    NavigateEditorParent();
                    _editorNotice = "Draft discarded. Showing saved settings.";
                }
                if (_editorOperation == SettingsOperation.Read) _productionDiagnostics.Clear();
            }
            if (_editorOperation is SettingsOperation.AnimalDiagnostics or SettingsOperation.FruitDiagnostics)
                _productionDiagnostics[_editorOperation] = (reply.Diagnostics, reply.Notice);
            _editorAfterResponse = EditorExit.None;
            return;
        }

        long since = Volatile.Read(ref _editorSentAt);
        if (since == 0 || Environment.TickCount64 - since < 5000) return;
        Interlocked.Increment(ref _editorRequest);
        Interlocked.Exchange(ref _editorSentAt, 0);
        _editorAfterResponse = EditorExit.None;
        _editorRefused = true;
        _editorUnconfirmedSave |= _editorOperation == SettingsOperation.Apply;
        _editorNotice = _editorOperation == SettingsOperation.Apply
            ? "Save was not confirmed. Refresh to check what the host recorded." : "The host did not answer. Try again or use Kiln’s Server menu.";
    }

    private void StartEditorRequest(SettingsOperation operation, EditorExit after = EditorExit.None)
    {
        if (EditorBusy || operation == SettingsOperation.Apply && _editorUnconfirmedSave) return;
        _editorOperation = operation;
        _editorAfterResponse = after;
        if (SendEditorRequest(Client.LocalPlayer, operation, _editorDraft?.Snapshot.Token ?? Guid.Empty,
                operation == SettingsOperation.Apply ? _editorDraft?.Submission() : null))
        {
            _editorNotice = operation == SettingsOperation.Apply ? "Saving settings…" : "Waiting for the host…";
            _editorRefused = false;
        }
        else
        {
            _editorNotice = "A compatible host is unavailable. Use Kiln’s Server menu.";
            _editorRefused = true;
        }
    }

    private void ResetEditorView()
    {
        _editorDraft = null;
        _editorArea = EditorArea.Overview;
        _editorConfirmation = EditorExit.None;
        _editorAfterResponse = EditorExit.None;
        _editorTriedOpening = false;
        _editorNotice = null;
        _editorRefused = false;
        _editorUnconfirmedSave = false;
        _editorTier = null;
        _editorAdvanced = null;
        _editorPreset = 0;
        _editorScope = 0;
        _editorPresetPreview = false;
        _editorMiningGroup = MiningGroup.Metals;
        _editorProducer.Clear();
        _productionDiagnostics.Clear();
    }

    private void OpenEditorArea(EditorArea area)
    {
        if (area == _editorArea && _editorTier is null && _editorAdvanced is null) return;
        _editorArea = area;
        _editorTier = null;
        _editorAdvanced = null;
        _editorPresetPreview = false;
    }

    private bool HasEditorParent => _editorArea != EditorArea.Overview || _editorTier is not null || _editorAdvanced is not null;

    private void NavigateEditorParent()
    {
        if (_editorTier is not null) _editorTier = null;
        else if (_editorAdvanced is not null) _editorAdvanced = null;
        else if (_editorPresetPreview) _editorPresetPreview = false;
        else _editorArea = EditorArea.Overview;
    }

    private void AskEditorExit(EditorExit exit)
    {
        if (EditorBusy) return;
        if (_editorDraft is { Dirty: true }) _editorConfirmation = exit;
        else FinishEditorExit(exit);
    }

    private void FinishEditorExit(EditorExit exit)
    {
        _editorConfirmation = EditorExit.None;
        switch (exit)
        {
            case EditorExit.Close:
                if (!_skipGeometrySample && _editorWindowCursor is { } bounds && _editorViewport.Width > 0 && _editorViewport.Height > 0)
                    SaveRememberedGeometry(bounds, _editorViewport.Width, _editorViewport.Height);
                _graphicalSettings?.Close();
                InvalidateLocalLootPage();
                break;
            case EditorExit.Cancel:
            case EditorExit.Refresh:
                StartEditorRequest(SettingsOperation.Read, exit);
                break;
        }
    }

    private void DrawLocalLootSettings(UiDraw ui)
    {
        int session = Volatile.Read(ref _editorSession);
        if (_seenEditorSession != session)
        {
            ResetEditorView();
            _seenEditorSession = session;
        }
        ProcessEditorReply();
        bool available = InEditorWorld;
        if (!_editorTriedOpening && available)
        {
            _editorTriedOpening = true;
            StartEditorRequest(SettingsOperation.Read);
        }

        var kiln = UiGameLook.Scale;
        _editorScale = EditorScale.Resolve(kiln.PixelsPerUnit, kiln.PlayerScale, kiln.TextScale, _appearance, ui.Scale);
        PlaceEditor(ui, _editorScale);

        const float calibration = 19;
        using (ui.FontSize(calibration)) _editorFontFactor = Math.Max(0.05f, ui.Cursor.FontSize / calibration);
        using var font = ui.FontSize(_editorScale.Text / _editorFontFactor);
        using var framePadding = ui.PushVar(UiStyleVar.FramePadding, EditorPaddingX, EditorPaddingY);
        using var spacing = ui.PushVar(UiStyleVar.ItemSpacing, EditorGap, EditorGap);
        using var rail = ui.PushVar(UiStyleVar.ScrollbarSize, Math.Max(7, U(10)));
        using var align = ui.PushVar(UiStyleVar.SelectableTextAlign, 0, 0.5f);
        _editorTextActive = false;

        var space = ui.Cursor;
        _editorWindowCursor = space;
        CaptureEditorGeometry(space, ui.Width, ui.Height);
        bool frame = ui.BeginChild("elm-frame", space.AvailWidth, Math.Max(1, space.AvailHeight - EditorInset),
            UiChildFlags.NavFlattened, StaticRegion);
        if (frame) DrawEditorFrame(ui, available);
        ui.EndChild();

        bool back = ui.KeyPressed(UiKey.Escape, claim: true) | ui.KeyPressed(UiKey.GamepadB, claim: true);
        if (back && !_editorTextActive)
        {
            if (_editorConfirmation != EditorExit.None) _editorConfirmation = EditorExit.None;
            else if (_appearanceOpen) _appearanceOpen = false;
            else if (HasEditorParent) NavigateEditorParent();
            else AskEditorExit(EditorExit.Close);
        }
    }

    private void DrawEditorFrame(UiDraw ui, bool available)
    {
        var root = ui.Cursor;
        float width = root.AvailWidth;
        var header = EditorActionPositions(ui, width, true, "Appearance", "Close");
        var footer = EditorActionPositions(ui, width, true, "Refresh", "Cancel", "Apply Changes");
        float line = root.LineHeight;
        float stride = ControlHeight(ui) + EditorGap;
        float emblem = Math.Max(U(26), root.FontSize * 1.35f);
        float titleGuess = ui.MeasureText("Embervale Loot Multipliers").Width * 1.21f;
        float headerReserve = header[0].X;
        bool headerInline = header[^1].Row == 0 && titleGuess + emblem + 3 * EditorGap <= headerReserve;
        float headerHeight = MathF.Ceiling(Math.Max(emblem, line * 1.22f) + line + EditorInset +
            (headerInline ? 0 : (header[^1].Row + 1) * stride) + EditorGap + 2);
        float footerHeight = MathF.Ceiling(line + (footer[^1].Row + 1) * stride + EditorInset + EditorGap + 3);

        DrawEditorHeader(ui, headerHeight, emblem, header, headerInline);
        bool navigating = _editorDraft is not null && _editorConfirmation == EditorExit.None && !_appearanceOpen;
        var longest = EditorAreaNames.Max(label => ui.MeasureText(label + " *").Width);
        float sidebarWidth = Math.Max(U(164), longest + U(54));
        bool sidebar = navigating && EditorSidebarFits(width, sidebarWidth, U(395), root.FontSize);
        if (navigating && !sidebar)
        {
            int selected = (int)_editorArea;
            ui.NextItemWidth(Math.Max(1, Math.Min(ui.Cursor.AvailWidth - EditorInset,
                ComboWidth(ui, EditorAreaNames, U(185)))));
            if (ui.Combo("##section", ref selected, EditorAreaNames)) OpenEditorArea((EditorArea)selected);
        }

        float remaining = ui.Cursor.AvailHeight;
        float bodyHeight = EditorBodyHeight(remaining, footerHeight, EditorGap, EditorInset);
        bool body = ui.BeginChild("elm-body", 0, bodyHeight, UiChildFlags.NavFlattened, StaticRegion);
        if (body)
        {
            if (sidebar)
            {
                DrawEditorSidebar(ui, sidebarWidth);
                ui.SameLine(0, EditorGap);
            }
            DrawEditorWorkspace(ui, available);
        }
        ui.EndChild();
        DrawEditorFooter(ui, footerHeight, footer);
    }

    private void DrawEditorHeader(UiDraw ui, float height, float emblem, EditorRowItem[] positions, bool inline)
    {
        bool visible = ui.BeginChild("elm-header", 0, height, UiChildFlags.NavFlattened, StaticRegion);
        if (visible)
        {
            var origin = ui.Cursor;
            var icon = EditorImage("seal");
            float inset = icon is null ? 0 : emblem + EditorGap;
            if (icon is not null) ui.Image(icon, emblem, emblem);
            ui.SetCursor(origin.X + inset, origin.Y);
            using (ui.Font(UiFont.GameBold))
            using (ui.FontSize(_editorScale.Text * 1.20f / _editorFontFactor))
                EditorLine(ui, "Embervale Loot Multipliers", EditorCream,
                    Math.Max(1, (inline ? positions[0].X - EditorGap : origin.AvailWidth - EditorInset) - inset));

            var context = Client.IsHosting ? "Solo / hosted co-op - Host" :
                _editorDraft?.Snapshot is { } snapshot ?
                    (snapshot.Dedicated ? "Dedicated server - Administrator" : "Co-op server - Administrator") :
                    Client.IsRemote ? "Connected server" : "No world loaded";
            ui.SetCursor(origin.X + inset, origin.Y + Math.Max(emblem, origin.LineHeight * 1.22f));
            EditorLine(ui, context, InEditorWorld ? EditorReady : EditorMuted, origin.AvailWidth - inset - EditorInset);

            float belowTitle = Math.Max(emblem, origin.LineHeight * 1.22f) + origin.LineHeight;
            ui.SetCursor(origin.X, origin.Y + (inline ? 0 : belowTitle + EditorInset));
            EditorActions(ui,
                [new("Appearance", () => _appearanceOpen = !_appearanceOpen, _editorConfirmation != EditorExit.None),
                 new("Close", () => AskEditorExit(EditorExit.Close), EditorBusy)], positions);
            ui.SetCursor(origin.X, origin.Y + (inline ? Math.Max(belowTitle, ControlHeight(ui)) : ui.Cursor.Y - origin.Y) + 2);
            ui.Separator();
        }
        ui.EndChild();
    }

    private void DrawEditorSidebar(UiDraw ui, float width)
    {
        using var bg = ui.PushColor(UiColorSlot.ChildBg, new Color(33, 39, 58));
        using var padding = ui.PushVar(UiStyleVar.WindowPadding, U(10), U(9));
        bool visible = ui.BeginChild("elm-categories", width, 0, UiChildFlags.Border);
        if (visible)
        {
            ui.Text(EditorGold, "Configuration");
            ui.Separator();
            foreach (var area in EditorAreas)
            {
                var label = EditorAreaNames[(int)area];
                bool dirty = _editorDraft!.Changes.Keys.Concat(_editorDraft.Invalid.Keys).Any(key => SettingArea(key) == area);
                using var id = ui.Id(label);
                var cursor = ui.Cursor;
                float row = Math.Max(ControlHeight(ui), U(27));
                float iconSize = Math.Min(row, Math.Max(U(18), cursor.FontSize));
                if (EditorImage(EditorAreaArt[(int)area]) is { } icon)
                {
                    ui.SetCursor(cursor.X, cursor.Y + (row - iconSize) / 2);
                    ui.Image(icon, iconSize, iconSize);
                    ui.SetCursor(cursor.X + iconSize + EditorGap, cursor.Y);
                }
                if (ui.Selectable(label + (dirty ? "  *" : "") + "##section", area == _editorArea,
                        Math.Max(1, ui.Cursor.AvailWidth - EditorInset / 2), row, UiSelectableFlags.None))
                    OpenEditorArea(area);
                if (area == _editorArea)
                    ui.DrawRect(UiLayer.Window, cursor.ScreenX - EditorInset / 2, cursor.ScreenY, cursor.ScreenX - 1,
                        cursor.ScreenY + row, EditorGold, 0, 0);
            }
            ui.Separator();
            EditorHelp(ui, EditorVersion);
        }
        ui.EndChild();
    }

    private void DrawEditorWorkspace(UiDraw ui, bool available)
    {
        bool fixedPane = ui.BeginChild("elm-workspace", 0, 0, UiChildFlags.NavFlattened, StaticRegion);
        if (fixedPane)
        {
            bool confirmation = _editorConfirmation != EditorExit.None;
            string title = _appearanceOpen ? "Appearance" : _editorTier?.Name ?? _editorAdvanced?.Label ?? EditorAreaNames[(int)_editorArea];
            if (!confirmation && (_appearanceOpen || _editorDraft is not null && HasEditorParent))
            {
                if (EditorAction(ui, "Back"))
                {
                    if (_appearanceOpen) _appearanceOpen = false;
                    else NavigateEditorParent();
                }
                ui.SameLine(0, EditorGap);
            }
            if (!confirmation)
            {
                using (ui.Font(UiFont.GameBold))
                using (ui.FontSize(_editorScale.Text * 1.22f / _editorFontFactor))
                    EditorLine(ui, title, EditorCream, ui.Cursor.AvailWidth - EditorInset);
                ui.Separator();
            }
            string areaId = confirmation ? "confirm" : _appearanceOpen ? "appearance" : _editorTier?.Id ?? _editorAdvanced?.Id ?? _editorArea.ToString();
            bool content = ui.BeginChild("elm-page-" + areaId, 0, 0, UiChildFlags.None);
            if (content)
            {
                var start = ui.Cursor;
                float desired = Math.Max(U(1030), start.FontSize * 53);
                float bounded = Math.Max(1, Math.Min(start.AvailWidth - 2 * EditorInset, desired));
                ui.SetCursor(start.X + Math.Max(EditorInset, (start.AvailWidth - bounded) / 2), start.Y + EditorInset);
                bool inside = ui.BeginChild("bounded", bounded, 0, UiChildFlags.AutoHeight | UiChildFlags.NavFlattened, StaticRegion);
                if (inside)
                {
                    if (confirmation) DrawEditorConfirmation(ui);
                    else if (_appearanceOpen) EditorSection(ui, "local-appearance", () => DrawEditorAppearance(ui));
                    else if (_editorDraft is { } draft) DrawEditorCategory(ui, draft);
                    else
                    {
                        ui.TextWrapped(available
                            ? "Load the host's settings to open the editor."
                            : "Open a solo or hosted world, or join a compatible server. Dedicated administrators can also use Kiln's Server menu.");
                        if (available && !EditorBusy && EditorAction(ui, "Load settings")) StartEditorRequest(SettingsOperation.Read);
                    }
                }
                ui.EndChild();
            }
            ui.EndChild();
        }
        ui.EndChild();
    }

    private void DrawEditorConfirmation(UiDraw ui)
    {
        EditorHeading(ui, _editorConfirmation switch
        {
            EditorExit.Close => "Discard changes and close?", EditorExit.Refresh => "Discard changes and refresh?",
            _ => "Discard pending changes?",
        });
        ui.TextWrapped(_editorUnconfirmedSave
            ? "Unsaved local edits will be discarded. A previous save timed out, so the host may already have recorded it."
            : "Unsaved edits across every category will be discarded. The host's saved settings will be kept.");
        EditorActions(ui, [new("Keep editing", () => _editorConfirmation = EditorExit.None),
            new("Discard changes", () => FinishEditorExit(_editorConfirmation), Primary: true)],
            EditorActionPositions(ui, ui.Cursor.AvailWidth, false, "Keep editing", "Discard changes"));
    }

    private void DrawEditorFooter(UiDraw ui, float height, EditorRowItem[] positions)
    {
        bool visible = ui.BeginChild("elm-footer", 0, height, UiChildFlags.NavFlattened, StaticRegion);
        if (visible)
        {
            ui.Separator();
            string? blocking = _editorDraft?.BlockingValidation();
            int count = _editorDraft?.Changes.Count ?? 0;
            string status = count > 0 ? $"{count} pending {(count == 1 ? "change" : "changes")}" :
                _editorDraft is { Dirty: true } ? "Unsaved input" : "No pending changes";
            if (_editorDraft?.Snapshot.MiningRestart == true) status += " | Host restart required";
            if (blocking is not null) status = blocking + " | " + status;
            else if (_editorDraft?.Changes.Keys.Any(IsMiningSetting) == true) status += " | Mining takes effect after restart";
            if (_editorNotice is { } notice) status = _editorDraft is null ? notice : notice + " | " + status;
            EditorLine(ui, status, blocking is not null || _editorRefused ? EditorWarning : EditorMuted,
                ui.Cursor.AvailWidth - EditorInset);
            if (_editorDraft is not null)
            {
                bool locked = _editorConfirmation != EditorExit.None || EditorBusy;
                EditorActions(ui,
                    [new("Refresh", () => AskEditorExit(EditorExit.Refresh), locked),
                     new("Cancel", () => AskEditorExit(EditorExit.Cancel), locked),
                     new("Apply Changes", () => StartEditorRequest(SettingsOperation.Apply),
                         locked || count == 0 || blocking is not null || _editorUnconfirmedSave, true)], positions);
            }
        }
        ui.EndChild();
    }

    private static void EditorLine(UiDraw ui, string text, Color color, float width)
    {
        string shown = text;
        if (width > 0 && ui.MeasureText(shown).Width > width)
        {
            int start = 0, end = text.Length;
            while (start < end)
            {
                int middle = (start + end + 1) / 2;
                if (ui.MeasureText(text[..middle] + "...").Width <= width) start = middle;
                else end = middle - 1;
            }
            shown = text[..start] + "...";
        }
        ui.Text(color, shown);
        if (!string.Equals(shown, text, StringComparison.Ordinal)) ui.Tooltip(text);
    }

}
#pragma warning restore KILNX033
