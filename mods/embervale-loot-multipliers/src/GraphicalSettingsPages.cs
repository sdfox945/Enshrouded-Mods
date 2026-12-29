using System.Globalization;
using Kiln;

namespace Embervale.LootMultipliers;

#pragma warning disable KILNX033 // Native custom settings UI controls.
public sealed partial class EmbervaleLootMultipliersMod
{
    private static readonly Color[] EditorRarities =
        [new(166, 179, 190), new(109, 199, 143), new(109, 176, 238), new(194, 155, 236), new(242, 185, 91)];
    private static readonly string[] DropDescriptions =
        ["Eligible fixed drops from enemies.", "Eligible meat, hides and feathers.", "Fish you keep after a rod catch.", "Honey and wax from wild hives."];
    private static readonly string[] DropArt = ["enemy", "wildlife", "fishing", "hive"];
    private static readonly string[] Multipliers = Enumerable.Range(1, 10).Select(value => $"{value}×").ToArray();
    private static readonly string[] PieceQuantities = Enumerable.Range(0, MaxBonusPieces + 1).Select(value => value.ToString()).ToArray();
    private readonly Dictionary<ProductionKind, Guid> _editorProducer = [];
    private readonly Dictionary<SettingsOperation, (ServerTableRow? Table, string? Notice)> _productionDiagnostics = [];
    private LootTier? _editorTier;
    private Area? _editorAdvanced;
    private MiningGroup _editorMiningGroup = MiningGroup.Metals;
    private int _editorPreset;
    private int _editorScope;
    private bool _editorPresetPreview;

    private void DrawEditorCategory(UiDraw ui, EditorDraft draft)
    {
        if (_editorTier is { } tier)
        {
            EditorSection(ui, "rarity-details", () => DrawEditorRarity(ui, draft, tier),
                Math.Min(ui.Cursor.AvailWidth, Math.Max(U(620), ui.Cursor.FontSize * 34)));
            return;
        }
        if (_editorAdvanced is { } advanced)
        {
            EditorSection(ui, "advanced-quality", () => DrawEditorSpecialQuality(ui, draft, advanced),
                Math.Min(ui.Cursor.AvailWidth, Math.Max(U(620), ui.Cursor.FontSize * 34)));
            return;
        }

        switch (_editorArea)
        {
            case EditorArea.Overview: DrawEditorOverview(ui, draft); break;
            case EditorArea.Quality: DrawEditorQuality(ui, draft); break;
            case EditorArea.Rewards: DrawEditorRewards(ui, draft); break;
            case EditorArea.Drops: DrawEditorDrops(ui, draft); break;
            case EditorArea.Mining: DrawEditorMining(ui, draft); break;
            case EditorArea.Production:
                EditorSplit(ui, "production-pair", 310,
                    () => DrawEditorProduction(ui, draft, ProductionKind.FarmAnimal),
                    () => DrawEditorProduction(ui, draft, ProductionKind.FruitTree));
                break;
            case EditorArea.Presets: DrawEditorPresets(ui, draft); break;
            case EditorArea.Advanced: DrawEditorAdvanced(ui, draft); break;
        }
    }

    private static Area EditorSettingsArea(string id) => SettingsAreas().First(area => area.Id == id);

    private void EditorSplit(UiDraw ui, string id, float minColumn, Action left, Action right, float height = 0)
    {
        float available = ui.Cursor.AvailWidth;
        float gap = Math.Max(EditorGap, U(13));
        float half = Math.Max(1, (available - gap - EditorInset) / 2);
        bool paired = half >= Math.Max(U(minColumn), ui.Cursor.FontSize * 13 + U(24));
        if (!paired)
        {
            EditorSection(ui, id + "-left", left);
            ui.Spacing();
            EditorSection(ui, id + "-right", right);
            return;
        }
        EditorSection(ui, id + "-left", left, half, height);
        ui.SameLine(0, gap);
        EditorSection(ui, id + "-right", right, half, height);
        ui.Spacing();
    }

    private void EditorHeading(UiDraw ui, string title, string? art = null)
    {
        if (art is not null && EditorImage(art) is { } picture)
        {
            float icon = Math.Max(U(20), ui.Cursor.FontSize);
            ui.Image(picture, icon, icon);
            ui.SameLine(0, EditorGap);
        }
        using (ui.Font(UiFont.GameBold)) ui.Text(EditorGold, title);
        ui.Separator();
    }

    private static (float Width, float Height) FitEditorArtwork(float width, float height, float aspect)
    {
        float fitted = Math.Min(width, height * aspect);
        return (fitted, fitted / aspect);
    }

    private void DrawEditorOverview(UiDraw ui, EditorDraft draft)
    {
        var at = ui.Cursor;
        float height = Math.Max(U(116), at.LineHeight * 3.9f + EditorInset);
        float width = Math.Max(1, at.AvailWidth - EditorInset);
        // The legacy overload draws on the foreground list, over the image and normal text.
        ui.DrawRect(UiLayer.Window, at.ScreenX, at.ScreenY, at.ScreenX + width, at.ScreenY + height, EditorIndigo, 0, 0);
        float textWidth = width - U(30);
        if (width > Math.Max(U(365), at.FontSize * 18) &&
            EditorImage("landscape") is { } landscape)
        {
            float artRoom = Math.Min(width * 0.64f, width - Math.Max(U(212), at.FontSize * 12));
            var art = FitEditorArtwork(artRoom, height - 2, 1000f / 220);
            ui.SetCursor(at.X + width - art.Width - 1, at.Y + height - art.Height - 1);
            ui.Image(landscape, art.Width, art.Height);
            textWidth -= art.Width;
        }
        ui.DrawRect(UiLayer.Window, at.ScreenX, at.ScreenY, at.ScreenX + width, at.ScreenY + height, EditorBorder, 0, 1);
        foreach (float x in new[] { at.ScreenX, at.ScreenX + width - U(4) })
            foreach (float y in new[] { at.ScreenY, at.ScreenY + height - U(4) })
                ui.DrawRect(UiLayer.Window, x, y, x + U(4), y + U(4), EditorGold, 0, 0);

        ui.SetCursor(at.X + U(15), at.Y + EditorGap);
        ui.Text(EditorGold, draft.Dirty ? "Draft settings" : "Saved settings");
        ui.SetCursor(at.X + U(15), at.Y + at.LineHeight + EditorGap);
        using (ui.Font(UiFont.GameBold))
        using (ui.FontSize(_editorScale.Text * 1.34f / _editorFontFactor))
            EditorLine(ui, draft.PresetName(!draft.Dirty), EditorCream, textWidth);
        if (draft.Dirty)
        {
            ui.SetCursor(at.X + U(15), at.Y + at.LineHeight * 2.35f + EditorGap);
            EditorLine(ui, "Saved: " + draft.PresetName(true), EditorMuted, textWidth);
        }
        ui.SetCursor(at.X, at.Y + height + EditorGap);
        ui.Spacing();

        float lines = ui.Cursor.LineHeight;
        float tall = U(28) + lines * 6.1f;
        float shortPanel = U(28) + lines * 3.9f;
        EditorSplit(ui, "summary-1", 250,
            () => OverviewCard(ui, EditorArea.Drops, tall, () =>
            {
                foreach (var control in EditorSettingsArea("drops").Controls)
                    SummaryLine(ui, control.Label, $"{draft.Value<int>(control.Key)}×");
            }),
            () => OverviewCard(ui, EditorArea.Production, tall, () =>
            {
                var animal = draft.Factors("animals");
                var fruit = draft.Factors("fruit");
                SummaryLine(ui, "Farm animals", $"{animal.Yield}× yield");
                EditorHelp(ui, $"{animal.Capacity}× storage / {animal.Speed}× speed");
                SummaryLine(ui, "Fruit trees", $"{fruit.Yield}× yield");
                EditorHelp(ui, $"{fruit.Capacity}× storage / {fruit.Speed}× speed");
            }), tall);
        EditorSplit(ui, "summary-2", 250,
            () => OverviewCard(ui, EditorArea.Quality, tall, () =>
            {
                SummaryLine(ui, "Rarity tuning", draft.Value<bool>("enabled") ? "On" : "Off");
                foreach (var control in EditorSettingsArea("quality").Controls.Skip(1))
                    SummaryLine(ui, control.Label, $"{draft.Value<int>(control.Key)}%");
            }),
            () => OverviewCard(ui, EditorArea.Mining, tall, () =>
            {
                SummaryLine(ui, "Boosted groups", $"{Enum.GetValues<MiningGroup>().Count(group => draft.Value<int>(MiningSettings.Key(group)) > 1)} of 7");
                SummaryLine(ui, "Terrain identities", MiningCatalog.Materials.Length.ToString(CultureInfo.InvariantCulture));
                EditorHelp(ui, MiningSnapshotStatus(draft));
            }), tall);
        EditorSplit(ui, "summary-3", 250,
            () => OverviewCard(ui, EditorArea.Rewards, shortPanel, () =>
            {
                bool enabled = draft.Value<bool>(BonusEnabledPath);
                int sources = AllTiers.Where(tier => tier != SharedTier).Count(tier =>
                    draft.Value<int[]>(BonusPath(tier)) is { } rule && BonusRule.Valid(rule) && rule[0] > 0 && rule[1] > 0);
                SummaryLine(ui, "Personal bonus gear", enabled ? "On" : "Off");
                SummaryLine(ui, "Active sources", enabled ? sources.ToString(CultureInfo.InvariantCulture) : "0");
            }),
            () => OverviewCard(ui, EditorArea.Presets, shortPanel,
                () => SummaryLine(ui, "Current configuration", draft.PresetName(!draft.Dirty))), shortPanel);
    }

    private void OverviewCard(UiDraw ui, EditorArea area, float height, Action body)
    {
        var start = ui.Cursor;
        using var id = ui.Id("overview-card-" + area);
        if (ui.Selectable("##open", false, Math.Max(1, start.AvailWidth - EditorInset / 2), Math.Max(1, height - U(19)), UiSelectableFlags.None))
            OpenEditorArea(area);
        ui.SetCursor(start.X, start.Y);
        EditorHeading(ui, EditorAreaNames[(int)area], EditorAreaArt[(int)area]);
        body();
    }

    private void SummaryLine(UiDraw ui, string label, string value)
    {
        var cursor = ui.Cursor;
        float valueWidth = ui.MeasureText(value).Width;
        float gap = EditorGap * 2;
        float room = Math.Min(cursor.AvailWidth - EditorInset, Math.Max(U(354), cursor.FontSize * 21));
        if (ui.MeasureText(label).Width + valueWidth + gap <= room)
        {
            ui.Text(label);
            ui.SameLine(cursor.X + room - valueWidth, 0);
            ui.Text(EditorGold, value);
        }
        else
        {
            ui.TextWrapped(label);
            using (ui.PushColor(UiColorSlot.Text, EditorGold)) ui.TextWrapped(value);
        }
    }

    private void DrawEditorDrops(UiDraw ui, EditorDraft draft)
    {
        var controls = EditorSettingsArea("drops").Controls;
        for (int row = 0; row < 2; row++)
        {
            int first = row * 2;
            EditorSplit(ui, "drops-" + row, 246, () => Card(first), () => Card(first + 1));
        }
        EditorHelp(ui, "1× uses the game's amount. Native loot settings and inventory limits still apply.");

        void Card(int index)
        {
            var control = controls[index];
            EditorHeading(ui, control.Label, DropArt[index]);
            EditorHelp(ui, DropDescriptions[index]);
            DrawEditorSteps(ui, control.Key, draft.Value<int>(control.Key), 1, 10, Multipliers, value => draft.Stage(control.Key, value));
        }
    }

    private void DrawEditorQuality(UiDraw ui, EditorDraft draft)
    {
        EditorSplit(ui, "loot-quality", 292, () =>
        {
            EditorHeading(ui, "Rarity tuning");
            foreach (var control in EditorSettingsArea("quality").Controls)
                DrawEditorControl(ui, draft, control);
            EditorHelp(ui, "100% uses ELM's established rarity balance.");
            ui.Spacing();
            EditorHeading(ui, "Advanced loot table rules");
            foreach (var key in new[] { "chest", "enemy", "boss" })
            {
                var area = EditorSettingsArea(key);
                if (ui.Selectable(area.Label, false)) _editorAdvanced = area;
            }
        }, () =>
        {
            EditorHeading(ui, "Tier distribution");
            foreach (var tier in AllTiers)
            {
                bool custom = LootOdds.Parse(draft.Value<int[]>(tier.Path)) is not null;
                string status = draft.Changes.ContainsKey(tier.Path) && !custom && draft.Value<int[]>(tier.Path).Length > 0
                    ? "Needs review" : custom ? "Custom" : "Inherited";
                var size = ui.Cursor;
                var label = $"{tier.Name}  [{status}]";
                if (ui.MeasureText(label).Width > size.AvailWidth - EditorInset) label = tier.Name;
                if (ui.Selectable(label + "##tier-" + tier.Id, false, Math.Max(1, size.AvailWidth - EditorInset), ControlHeight(ui), UiSelectableFlags.None))
                    _editorTier = tier;
                if (label == tier.Name) ui.Tooltip(status);
            }
        });
    }

    private void DrawEditorSpecialQuality(UiDraw ui, EditorDraft draft, Area area)
    {
        EditorHelp(ui, "These rules affect the original specialized loot tables for this source.");
        foreach (var control in AdvancedControls(area.Id)) DrawEditorControl(ui, draft, control);
        if (EditorAction(ui, "Reset Defaults", EditorBusy))
            foreach (var control in AdvancedControls(area.Id))
            {
                draft.Invalid.Remove(control.Key);
                draft.Stage(control.Key, LootSettingsFile.Default(control.Key));
            }
    }

    private void DrawEditorRarity(UiDraw ui, EditorDraft draft, LootTier tier)
    {
        if (tier.Note is { } note) ui.TextWrapped(note);
        var raw = draft.Value<int[]>(tier.Path);
        bool custom = raw.Length == 5 && raw.All(value => value is >= 0 and <= 100);
        int[] values = custom ? (int[])raw.Clone() : draft.Snapshot.Inherited.GetValueOrDefault(tier.Id) ?? [5, 10, 20, 35, 30];
        EditorHelp(ui, custom ? "Custom odds apply when the five weights total 100%." :
            draft.Snapshot.Inherited.ContainsKey(tier.Id)
                ? "Inherited. The editable starting weights reflect the host's applied tables."
                : "Inherited. The host's tables vary or could not be read. The starting split is illustrative.");

        int total = values.Sum();
        var bar = ui.Cursor;
        float width = Math.Max(1, bar.AvailWidth - EditorInset);
        float height = Math.Max(6, U(13)), x = bar.ScreenX;
        ui.Progress(0, "", width, height);
        if (total > 0)
            for (int index = 0; index < values.Length; index++)
            {
                float end = x + width * values[index] / total;
                if (end > x) ui.DrawRect(UiLayer.Window, x, bar.ScreenY, end, bar.ScreenY + height, EditorRarities[index], 0, 0);
                x = end;
            }

        for (int index = 0; index < values.Length; index++)
        {
            int which = index;
            EditorSettingLabel(ui, RarityNames[index], PercentageWidth(ui), EditorRarities[index]);
            DrawEditorNumber(ui, draft, tier.Path + "/" + index, values[index], 0, 100, "%", value =>
            {
                values[which] = (int)value;
                draft.Stage(tier.Path, (int[])values.Clone());
            });
        }
        total = values.Sum();
        ui.Text(total == 100 ? EditorReady : EditorWarning, $"Total {total} / 100%");
        EditorActions(ui,
            [new("Auto Balance", () =>
                {
                    if (AutoBalance(values) is not { } balanced) return;
                    ClearRarityInput(draft, tier);
                    draft.Stage(tier.Path, balanced);
                }, EditorBusy || total == 0),
             new("Restore inherited", () =>
                {
                    ClearRarityInput(draft, tier);
                    draft.Stage(tier.Path, Array.Empty<int>());
                }, EditorBusy)],
            EditorActionPositions(ui, ui.Cursor.AvailWidth, false, "Auto Balance", "Restore inherited"));
    }

    private static void ClearRarityInput(EditorDraft draft, LootTier tier)
    {
        for (int i = 0; i < 5; i++) draft.Invalid.Remove(tier.Path + "/" + i);
    }

    private void DrawEditorRewards(UiDraw ui, EditorDraft draft)
    {
        EditorSection(ui, "reward-table", () =>
        {
            DrawEditorControl(ui, draft, EditorSettingsArea("bonus").Controls[0]);
            EditorHelp(ui, "Fresh chests can reward the opener. Enemy and boss kills can reward recent contributors within 80 m. Use /lootbonus claim for queued gear.");
            var tiers = AllTiers.Where(tier => tier != SharedTier).ToArray();
            float sourceWidth = tiers.Max(tier => ui.MeasureText(tier.Name + "  (Off)").Width) + U(24);
            float chanceWidth = PercentageWidth(ui) + U(20);
            float piecesWidth = QuantitySize(ui, PieceQuantities).Width + EditorInset;
            bool inline = sourceWidth + chanceWidth + piecesWidth + EditorGap < ui.Cursor.AvailWidth;
            if (inline)
            {
                var header = ui.Cursor;
                ui.Text(EditorGold, "Source");
                ui.SameLine(header.X + sourceWidth, 0);
                ui.Text(EditorGold, "Chance");
                ui.SameLine(header.X + sourceWidth + chanceWidth, 0);
                ui.Text(EditorGold, "Pieces");
            }
            foreach (var tier in tiers)
            {
                ui.Separator();
                string key = BonusPath(tier);
                var values = draft.Value<int[]>(key);
                int chance = BonusRule.Valid(values) ? values[0] : 0;
                int pieces = BonusRule.Valid(values) ? values[1] : 1;
                var cursor = ui.Cursor;
                string caption = chance > 0 && pieces > 0 ? tier.Name : tier.Name + "  (Off)";
                if (inline)
                    ui.SetCursor(cursor.X, cursor.Y + EditorPaddingY);
                ui.Text(chance > 0 && pieces > 0 ? EditorCream : EditorMuted, caption);
                if (inline) ui.SetCursor(cursor.X + sourceWidth, cursor.Y);
                else EditorHelp(ui, "Chance");
                DrawEditorNumber(ui, draft, key + "/chance", chance, 0, 100, "%", value =>
                {
                    chance = (int)value;
                    draft.Stage(key, new[] { chance, pieces });
                });
                if (inline) ui.SetCursor(cursor.X + sourceWidth + chanceWidth, cursor.Y);
                else EditorHelp(ui, "Pieces");
                DrawEditorSteps(ui, key + "/pieces", pieces, 0, MaxBonusPieces, PieceQuantities, value =>
                {
                    pieces = value;
                    draft.Stage(key, new[] { chance, pieces });
                });
            }
        }, Math.Min(ui.Cursor.AvailWidth, Math.Max(U(740), ui.Cursor.FontSize * 34)));
    }

    private void DrawEditorMining(UiDraw ui, EditorDraft draft)
    {
        EditorHelp(ui, "Mining changes take effect after the host restarts. Effective yields use whole terrain cells.");
        EditorSplit(ui, "mining-layout", 313, () =>
        {
            EditorHeading(ui, "Mining groups");
            float selector = Enum.GetValues<MiningGroup>().Max(group => ui.MeasureText(MiningSettings.Label(group)).Width) + EditorGap;
            foreach (var group in Enum.GetValues<MiningGroup>())
            {
                string key = MiningSettings.Key(group);
                using var row = ui.Id(key);
                var at = ui.Cursor;
                float steps = QuantitySize(ui, Multipliers).Width;
                bool inline = selector + steps + 2 * EditorInset <= at.AvailWidth;
                if (ui.Selectable(MiningSettings.Label(group), _editorMiningGroup == group,
                        inline ? selector : Math.Max(1, at.AvailWidth - EditorInset), ControlHeight(ui), UiSelectableFlags.None))
                    _editorMiningGroup = group;
                if (inline) ui.SetCursor(at.X + selector + EditorInset, at.Y);
                DrawEditorSteps(ui, key, draft.Value<int>(key), 1, 10, Multipliers, value =>
                {
                    draft.Stage(key, value);
                    _editorMiningGroup = group;
                });
            }
        }, () =>
        {
            var group = _editorMiningGroup;
            var key = MiningSettings.Key(group);
            int requested = draft.Value<int>(key), saved = draft.Saved<int>(key);
            EditorHeading(ui, MiningSettings.Label(group));
            SummaryLine(ui, "Saved setting", $"{saved}×");
            SummaryLine(ui, "Draft setting", $"{requested}×");
            var entries = MiningCatalog.Materials.Where(material => material.Group == group).ToArray();
            var repeatedNames = entries.GroupBy(material => material.Name).Where(slots => slots.Count() > 1)
                .Select(slots => slots.Key).ToHashSet(StringComparer.Ordinal);
            DrawEditorTable(ui, new ServerTableRow
            {
                Id = "mining-projections", Columns = ["Material", "Stock to draft", "Active rate"],
                Rows = entries.Select(material =>
                {
                    int rate = MiningSettings.AdjustRate(material.BaseRate, requested);
                    string ceiling = rate == MiningSettings.AdjustRate(material.BaseRate, 10) ? " (max)" : "";
                    string active = draft.Snapshot.ActiveMining.TryGetValue(material.Cell, out var activeRate) ?
                        $"{activeRate} cells ({EffectiveRate(material.BaseRate, activeRate)})" : "Unavailable";
                    string label = repeatedNames.Contains(material.Name) ? $"{material.Name} ({material.Cell})" : material.Name;
                    return (IReadOnlyList<string>)[label,
                        $"{material.BaseRate} to {rate} cells ({EffectiveRate(material.BaseRate, rate)}){ceiling}", active];
                }).ToArray(),
            }, entries.Select(material => $"Terrain cell {material.Cell}").ToArray());
            EditorHelp(ui, MiningSnapshotStatus(draft));
        });
    }

    private void DrawEditorProduction(UiDraw ui, EditorDraft draft, ProductionKind kind)
    {
        bool animal = kind == ProductionKind.FarmAnimal;
        string id = animal ? "animals" : "fruit";
        using var section = ui.Id(id);
        EditorHeading(ui, animal ? "Farm animals" : "Fruit trees");
        foreach (var control in EditorSettingsArea(id).Controls)
            DrawEditorControl(ui, draft, control);
        var factors = draft.Factors(id);
        var producers = draft.Producers.Where(value => value.Kind == kind).ToArray();
        if (producers.Length > 0)
        {
            Guid savedChoice = _editorProducer.GetValueOrDefault(kind);
            int index = Math.Max(0, Array.FindIndex(producers, producer => producer.Base.Template == savedChoice));
            if (DrawEditorCombo(ui, "Producer", ref index, producers.Select(value => value.Name).ToArray()))
                _editorProducer[kind] = producers[index].Base.Template;
            var required = RequiredProductionStorage(producers, factors);
            if (CapacityWarning(kind, producers, factors, item => draft.ItemNames.GetValueOrDefault(item.Item.Value) ?? item.Item.ToString()) is { } warning)
            {
                using (ui.PushColor(UiColorSlot.Text, EditorWarning)) ui.TextWrapped(warning);
                if (required is > 0 and <= 10 && EditorAction(ui, $"Set storage to {required}×", EditorBusy))
                {
                    string storage = EditorSettingsArea(id).Controls[1].Key;
                    draft.Invalid.Remove(storage);
                    draft.Stage(storage, (int)required);
                }
            }
            foreach (var row in BuildProductionRows(kind, producers, [factors.Yield, factors.Capacity, factors.Speed], producers[index].Base.Template,
                         item => draft.ItemNames.GetValueOrDefault(item.Item.Value) ?? item.Item.ToString()))
            {
                if (row is ServerTableRow table) DrawEditorTable(ui, table);
                else if (row is ServerTextRow note) EditorHelp(ui, note.Text);
            }
        }
        else EditorHelp(ui, "Verified host templates are unavailable. Refresh after the world finishes loading.");

        var operation = animal ? SettingsOperation.AnimalDiagnostics : SettingsOperation.FruitDiagnostics;
        if (EditorAction(ui, "Live Diagnostics", EditorBusy || !draft.Snapshot.DiagnosticsAvailable))
            StartEditorRequest(operation);
        if (_productionDiagnostics.TryGetValue(operation, out var diagnostic))
        {
            if (diagnostic.Table is { } table) DrawEditorTable(ui, table);
            else if (diagnostic.Notice is { } notice) EditorHelp(ui, notice);
        }
    }

    private void DrawEditorPresets(UiDraw ui, EditorDraft draft)
    {
        var scopes = Enum.GetValues<PresetScope>();
        EditorSplit(ui, "preset-layout", 292, () =>
        {
            EditorHeading(ui, "Gameplay presets");
            SummaryLine(ui, "Saved configuration", draft.PresetName(true));
            if (draft.Dirty) SummaryLine(ui, "Draft configuration", draft.PresetName(false));
            DrawEditorCombo(ui, "Preset", ref _editorPreset, GameplayPresets.Select(preset => preset.Label).ToArray());
            EditorHelp(ui, GameplayPresets[_editorPreset].Summary);
            DrawEditorCombo(ui, "Apply to", ref _editorScope, scopes.Select(ScopeLabel).ToArray());
            if (!_editorPresetPreview && EditorAction(ui, "Preview Changes")) _editorPresetPreview = true;
        }, () =>
        {
            EditorHeading(ui, "Proposed changes");
            if (!_editorPresetPreview)
            {
                EditorHelp(ui, "Choose a preset and scope, then select Preview Changes.");
                return;
            }
            var preset = GameplayPresets[_editorPreset];
            var scope = scopes[_editorScope];
            var values = PresetValues(preset, scope);
            var changes = values.Where(pair => !LootSettingsFile.Same(pair.Value, draft.Value<object>(pair.Key))).ToArray();
            ui.Text(EditorCream, $"{changes.Length} {(changes.Length == 1 ? "setting" : "settings")} affected");
            if (changes.Any(pair => IsMiningSetting(pair.Key))) ui.Text(EditorWarning, "Mining changes need a host restart.");
            if (changes.Length > 0)
            {
                EditorHelp(ui, scope == PresetScope.All ? "This scope can replace custom rarity odds and personal rewards."
                    : "Pending edits outside this scope are kept.");
                DrawEditorTable(ui, new ServerTableRow
                {
                    Id = "preset-review", Columns = ["Setting", "Current draft", "Proposed"],
                    Rows = changes.Select(pair => (IReadOnlyList<string>)[FriendlySettingName(pair.Key),
                        PresetValueLabel(pair.Key, draft.Value<object>(pair.Key)), PresetValueLabel(pair.Key, pair.Value)]).ToArray(),
                });
            }
            else EditorHelp(ui, "The current draft already matches this preset and scope.");
            EditorActions(ui, [new("Cancel Preview", () => _editorPresetPreview = false),
                new("Load into Draft", () =>
                {
                    foreach (var (key, value) in values)
                    {
                        draft.Stage(key, value);
                        foreach (var invalid in draft.Invalid.Keys.Where(item => item.Equals(key, StringComparison.OrdinalIgnoreCase) ||
                                     item.StartsWith(key + "/", StringComparison.OrdinalIgnoreCase)).ToArray())
                            draft.Invalid.Remove(invalid);
                    }
                    _editorNotice = $"{preset.Label} loaded into the draft.";
                    _editorRefused = false;
                    _editorPresetPreview = false;
                }, changes.Length == 0 || EditorBusy, true)],
                EditorActionPositions(ui, ui.Cursor.AvailWidth, false, "Cancel Preview", "Load into Draft"));
        });
    }

    private void DrawEditorAdvanced(UiDraw ui, EditorDraft draft)
    {
        EditorSplit(ui, "advanced-panels", 290, () => DrawEditorAppearance(ui), () =>
        {
            EditorHeading(ui, "Diagnostics");
            DrawEditorControl(ui, draft, EditorSettingsArea("diagnostics").Controls[0]);
            EditorHelp(ui, "Reports observed corpse drops, pickups, beehive rewards and fishing deliveries in the host log.");
            if (EditorAction(ui, "Production diagnostics")) OpenEditorArea(EditorArea.Production);
            ui.Spacing();
            EditorHeading(ui, "Runtime");
            SummaryLine(ui, "ELM version", EditorVersion);
            SummaryLine(ui, "Host Kiln version", draft.Snapshot.KilnVersion);
            SummaryLine(ui, "Settings authority", Client.IsHosting ? "Local host" : "Connected host");
            SummaryLine(ui, "Production diagnostics", draft.Snapshot.DiagnosticsAvailable ? "Available" : "Unavailable");
            EditorHelp(ui, MiningSnapshotStatus(draft));
        });
    }

    private void DrawEditorControl(UiDraw ui, EditorDraft draft, Control control)
    {
        var current = draft.Value<object>(control.Key);
        if (current is bool enabled)
        {
            using var id = ui.Id(control.Key);
            if (ui.Checkbox(control.Label, ref enabled) && !EditorBusy) draft.Stage(control.Key, enabled);
            return;
        }
        string label = control.Label + (draft.Changes.ContainsKey(control.Key) ? " *" : "");
        if (control is { Min: 1, Max: 10, Unit: "×" } && current is int integer)
        {
            EditorSettingLabel(ui, label, QuantitySize(ui, Multipliers).Width, EditorCream);
            DrawEditorSteps(ui, control.Key, integer, 1, 10, Multipliers, value => draft.Stage(control.Key, value));
        }
        else
        {
            EditorSettingLabel(ui, label, control.Unit == "%" ? PercentageWidth(ui) : U(130), EditorCream);
            DrawEditorNumber(ui, draft, control.Key, current, control.Min, control.Max, control.Unit,
                value => draft.Stage(control.Key, value));
        }
    }

    private void EditorSettingLabel(UiDraw ui, string label, float width, Color color)
    {
        var start = ui.Cursor;
        float labelWidth = ui.MeasureText(label).Width;
        float offset = Math.Max(Math.Min(U(151), start.FontSize * 9), labelWidth + 2 * EditorGap);
        if (offset + width + EditorInset <= start.AvailWidth)
        {
            ui.SetCursor(start.X, start.Y + EditorPaddingY);
            ui.Text(color, label);
            ui.SetCursor(start.X + offset, start.Y);
        }
        else
        {
            using var foreground = ui.PushColor(UiColorSlot.Text, color);
            ui.TextWrapped(label);
        }
    }

    private void DrawEditorTable(UiDraw ui, ServerTableRow table, string[]? tooltips = null)
    {
        float[] measure = table.Columns.Select((column, index) =>
        {
            float longest = table.Rows.Select(row => ui.MeasureText(row[index]).Width).DefaultIfEmpty().Max();
            float safe = Math.Max(ui.MeasureText(column).Width, Math.Min(longest, ui.Cursor.FontSize * (index == 0 ? 12 : 9)));
            return safe + 2 * U(7) + 2;
        }).ToArray();
        bool tableFits = measure.Sum() + EditorInset <= ui.Cursor.AvailWidth;
        if (!tableFits)
        {
            for (int row = 0; row < table.Rows.Count; row++)
            {
                var cells = table.Rows[row];
                ui.Separator(cells[0]);
                if (tooltips is not null) ui.Tooltip(tooltips[row]);
                for (int index = 1; index < cells.Count; index++)
                    SummaryLine(ui, table.Columns[index], cells[index]);
            }
            return;
        }

        var columns = table.Columns.Select((label, index) => new UiTableColumn(label, measure[index], NoResize: true)).ToArray();
        if (!ui.BeginTableWith(table.Id, columns)) return;
        try
        {
            for (int row = 0; row < table.Rows.Count; row++)
            {
                ui.NextRow();
                var cells = table.Rows[row];
                for (int index = 0; index < cells.Count; index++)
                {
                    if (!ui.NextColumn()) continue;
                    ui.TextWrapped(cells[index]);
                    if (index == 0 && tooltips is not null) ui.Tooltip(tooltips[row]);
                }
            }
        }
        finally { ui.EndTable(); }
    }
}
#pragma warning restore KILNX033
