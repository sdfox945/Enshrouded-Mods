using System.Globalization;
using Kiln;

namespace Embervale.LootMultipliers;

public sealed partial class EmbervaleLootMultipliersMod
{
    private sealed record Control(string Key, string Label, int Min = 1, int Max = 10, string Unit = "×");
    private sealed record Area(string Id, string Label, string Group, string Help, Control[] Controls, LootTier[]? Tiers = null);
    private sealed record Input(Control Control, string Id, object Value);
    private sealed record SettingsAction(string Name, bool Collect);
    private static readonly ServerChoice[] MultiplierChoices = Enumerable.Range(1, 10)
        .Select(rate => new ServerChoice(rate.ToString(CultureInfo.InvariantCulture), $"{rate}×")).ToArray();
    private sealed record EditPage(ServerPage Page, Input[] Inputs, Dictionary<string, SettingsAction> Actions,
        Dictionary<string, object> Originals, LootTier? Tier, bool Bonus, string Area, int Pending);

    private sealed class SettingsDraft
    {
        public readonly Dictionary<string, LootSettingsFile.Edit> Changes = new(StringComparer.OrdinalIgnoreCase);
        public string Area = "home";
        public LootTier? Tier;
        public string? Preset;
        public PresetScope Scope;
        public bool Advanced;
        public bool Preview;
        public bool MiningYields;
        public MiningGroup MiningGroup;
        public Guid? Producer;
        public bool HideCapacityWarning;
        public ServerTableRow? LiveProduction;
        public long LastUsed;
        public EditPage? Page;

        public void Stage(string key, object original, object value)
        {
            if (Changes.TryGetValue(key, out var edit)) original = edit.Original;
            if (LootSettingsFile.Same(original, value)) Changes.Remove(key);
            else Changes[key] = new(key, original, value);
        }
    }

    private const string GearGroup = "Gear and rewards";
    private const string DropsGroup = "Drop quantities";
    private const string ProductionGroup = "Production";
    private const string AdminGroup = "Administration";
    private static readonly Lazy<Area[]> Areas = new(BuildSettingsAreas);
    private static Area[] SettingsAreas() => Areas.Value;

    private static Area[] BuildSettingsAreas() =>
    [
        new("quality", "Loot quality", GearGroup, "Tune gear rarity and customize the distribution for each source.",
            [new("enabled", "Rarity tuning"), new("chestQuality", "Chest quality", 0, 200, "%"),
             new("enemyQuality", "Enemy quality", 0, 200, "%"), new("bossQuality", "Boss quality", 0, 200, "%")]),
        new("chest", "Chest loot", GearGroup, "100% uses ELM’s enhanced balance. Custom tier odds override the inherited weights.",
            [], ChestCategory.Tiers),
        new("enemy", "Enemy loot", GearGroup, "Tougher enemies receive stronger rarity boosts. Fixed drops use their own multiplier.",
            [],
            [WeakTier, RegularTier, ToughTier, EliteTier]),
        new("boss", "Boss loot", GearGroup, "Adjust random gear from bosses. Shared Gold & Boss also affects gold chests.",
            [], [BossTier, SharedTier]),
        new("bonus", "Personal rewards", GearGroup, "Fresh chest rolls can reward the opener. An enemy or boss can reward recent contributors within 80 m. Use /lootbonus claim for queued gear.",
            [new(BonusEnabledPath, "Enable personal bonus gear")]),
        new("drops", "Drop multipliers", DropsGroup, "Scale eligible fixed drops, kept fish and wild hive pickups. Inventory and native loot rules still apply.",
            [new("enemyDropMultiplier", "Enemy drops"), new("wildlifeDropMultiplier", "Wildlife drops"),
             new(FishingMultiplierPath, "Fishing catches"), new(BeehiveMultiplierPath, "Wild beehives")]),
        new("mining", "Mining", DropsGroup, "Boosts use terrain exchange rates. Effective values vary by material and changes require restarting the game or server.",
            Enum.GetValues<MiningGroup>().Select(group => new Control(MiningSettings.Key(group), MiningSettings.Label(group))).ToArray()),
        new("production", "Production", ProductionGroup, "Change the refill quantity, storage and speed of farm animals and planted fruit trees.", []),
        new("animals", "Animal production", ProductionGroup, "Applies on the next refill for supported farm variants. Normal care and collection still apply.",
            ProductionControls(ProductionTemplates.Animal, "Produce per cycle")),
        new("fruit", "Fruit trees", ProductionGroup, "Recurring refills on supported planted trees. Initial growth stays on the game’s schedule.",
            ProductionControls(ProductionTemplates.Fruit, "Fruit per cycle")),
        new("presets", "Presets", AdminGroup, "Review a gameplay preset, load it into the draft, then apply. Diagnostics retain their current values.", []),
        new("diagnostics", "Advanced", AdminGroup, "Record observed corpse, pickup, beehive and fishing quantities in the host’s Kiln log.",
            [new("logDropQuantities", "Log actual drop counts")]),
    ];

    private static bool PrimaryArea(Area area) => area.Id is "quality" or "drops" or "mining" or "production" or "bonus" or "presets" or "diagnostics";

    private static Control[] ProductionControls(string prefix, string yieldLabel)
    {
        var keys = ProductionTemplates.Keys(prefix);
        return [new(keys[0], yieldLabel), new(keys[1], "Storage capacity"), new(keys[2], "Production speed")];
    }

    private static LootTier[] TiersFor(Area area) => area.Id == "bonus" ? AllTiers.Where(t => t != SharedTier).ToArray() : area.Tiers ?? [];
    private static Control[] TierControls(bool bonus) => bonus
        ? [new("chance", "Chance per player", 0, 100, "%"), new("pieces", "Pieces per success", 0, MaxBonusPieces, "")]
        : RarityNames.Select((name, i) => new Control(RarityInputs[i], name, 0, 100, "%")).ToArray();

    private static Control[] AdvancedControls(string area) => area switch
    {
        "chest" => [new("hollowHallGoldChests.enabled", "Hollow Hall gold rule"),
            new("hollowHallGoldChests.rareWeight", "Gold Rare weight", 0, 100, ""),
            new("hollowHallGoldChests.epicWeight", "Gold Epic weight", 0, 100, ""),
            new("hollowHallGoldChests.legendaryWeight", "Gold Legendary weight", 0, 100, ""),
            new("silverChests.enabled", "Original silver chest rule"),
            new("silverChests.epicMultiplier", "Silver Epic multiplier", 0), new("silverChests.legendaryMultiplier", "Silver Legendary multiplier", 0)],
        "enemy" => [new("eliteEnemies.enabled", "Original elite enemy rule"),
            new("eliteEnemies.epicMultiplier", "Elite Epic multiplier", 0), new("eliteEnemies.legendaryMultiplier", "Elite Legendary multiplier", 0)],
        "boss" => [new("foggerBoss.enabled", "Original unarmored Fogger rule"),
            new("foggerBoss.epicWeight", "Fogger Epic weight", 0, 100, ""),
            new("foggerBoss.legendaryWeight", "Fogger Legendary weight", 0, 100, "")],
        _ => [],
    };

    private object DraftValue(SettingsDraft draft, string key) =>
        draft.Changes.TryGetValue(key, out var edit) ? edit.Value : _lootConfig.Get(key)!;

    private EditPage RenderSettings(SettingsDraft draft)
    {
        var areas = SettingsAreas();
        var area = areas.FirstOrDefault(a => a.Id == draft.Area);
        var rows = new List<ServerRow>();
        var inputs = new List<Input>();
        var actions = new Dictionary<string, SettingsAction>(StringComparer.Ordinal);
        var choices = new List<string>();
        var originals = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        var token = Guid.NewGuid().ToString("N");
        bool bonus = area?.Id == "bonus";
        var tier = draft.Tier;
        void Text(string value, ServerTextStyle style = ServerTextStyle.Normal) => rows.Add(new ServerTextRow
            { Id = $"text-{rows.Count}", Text = value, Style = style });
        void Button(string action, string label, bool collect = true)
        {
            var id = $"button-{token}-{actions.Count}";
            actions.Add(id, new(action, collect));
            rows.Add(new ServerButtonRow { Id = id, Label = label,
                Sends = collect ? inputs.Select(input => input.Id).Concat(choices).ToArray() : [] });
        }
        void Pick(string id, string label, string value, IReadOnlyList<ServerChoice> options)
        {
            choices.Add(id);
            rows.Add(new ServerChoiceRow { Id = id, Label = label, Options = options, Value = value });
        }
        void Field(Control control, object value)
        {
            var id = $"input-{inputs.Count}";
            inputs.Add(new(control, id, value));
            rows.Add(value is bool enabled ? new ServerToggleRow { Id = id, Label = control.Label, Value = enabled }
                : value is int rate && control.Min == 1 && control.Max == 10 && control.Unit == "×"
                ? new ServerChoiceRow { Id = id, Label = control.Label, Value = rate.ToString(CultureInfo.InvariantCulture), Options = MultiplierChoices }
                : new ServerFieldRow { Id = id, Label = $"{control.Label} ({control.Min}–{control.Max}{control.Unit})",
                    Kind = value is double ? ServerFieldKind.Text : ServerFieldKind.Number, MaxBytes = value is double ? 16 : 5,
                    Value = Convert.ToString(value, CultureInfo.InvariantCulture) });
        }
        void ControlField(Control control)
        {
            originals.TryAdd(control.Key, _lootConfig.Get(control.Key)!);
            Field(control, DraftValue(draft, control.Key));
        }

        if (area is null)
        {
            foreach (var item in areas.Where(PrimaryArea)) Button("area/" + item.Id, AreaSummary(item, draft));
        }
        else
        {
            Text(tier?.Name ?? area.Label, ServerTextStyle.Heading);
            if (tier is not null)
            {
                var key = bonus ? BonusPath(tier) : tier.Path;
                originals.Add(key, _lootConfig.Get(key)!);
                var stored = (int[])DraftValue(draft, key);
                if (bonus)
                {
                    Text(ChestCategory.Tiers.Contains(tier) ? "Only the opener qualifies on fresh chest loot." :
                        "Players must deal damage within three minutes and be within 80 m at the kill.", ServerTextStyle.Muted);
                    if (!BonusRule.Valid(stored)) stored = [0, 1];
                }
                else
                {
                    if (DraftValue(draft, "enabled") is false) Text("Rarity tuning is off in General.", ServerTextStyle.Muted);
                    if (tier.Note is { } note) Text(note, ServerTextStyle.Muted);
                    if (LootOdds.Parse(stored) is null)
                    {
                        var inherited = ReadInheritedStartingOdds(tier);
                        Text(inherited is not null ? "Editable starting values reflect the currently applied weights before gear eligibility. The draft still inherits the game tables."
                            : "Inherited weights are active. The editable starting split is illustrative because the tier’s effective weights could not be represented by one distribution.", ServerTextStyle.Muted);
                        stored = inherited ?? [5, 10, 20, 35, 30];
                    }
                }
                var controls = TierControls(bonus);
                for (var i = 0; i < controls.Length; i++) Field(controls[i], stored[i]);
                if (!bonus)
                {
                    rows.Add(new ServerTableRow { Id = "rarity-preview", Columns = ["Rarity", "Weight"],
                        Rows = stored.Select((n, i) => (IReadOnlyList<string>)[RarityNames[i], n + "%"]).ToArray() });
                    Text($"Total {stored.Sum()} / 100%", ServerTextStyle.Muted);
                    Button("balance", "Auto balance");
                    Button("custom", "Use custom odds");
                    Button("inherit", "Restore inherited balance", collect: false);
                }
                else Button("reset-tier", "Reset this tier", collect: false);
                Button("area/" + area.Id, "Back to " + area.Label.ToLowerInvariant());
            }
            else if (area.Id == "presets")
            {
                Text(area.Help, ServerTextStyle.Muted);
                Text("Current draft · " + CurrentPreset(draft));
                Pick("preset", "Preset", draft.Preset ?? "defaults", GameplayPresets.Select(p => new ServerChoice(p.Id, p.Label)).ToArray());
                Pick("scope", "Apply to", draft.Scope.ToString(), Enum.GetValues<PresetScope>()
                    .Select(scope => new ServerChoice(scope.ToString(), ScopeLabel(scope))).ToArray());
                Button("preview-preset", "Preview");
                if (draft.Preset is { } selected && GameplayPresets.FirstOrDefault(p => p.Id == selected) is { } preset)
                {
                    var values = PresetValues(preset, draft.Scope);
                    foreach (var key in values.Keys) originals.Add(key, _lootConfig.Get(key)!);
                    Text(preset.Label + " · " + ScopeLabel(draft.Scope), ServerTextStyle.Heading);
                    if (draft.Scope == PresetScope.All) Text(preset.Summary);
                    var changes = values.Where(pair => !LootSettingsFile.Same(DraftValue(draft, pair.Key), pair.Value)).ToArray();
                    Text(changes.Length == 0 ? "No settings would change in this scope." : $"{changes.Length} settings would change in this draft.");
                    if (changes.Length > 0)
                    {
                        rows.Add(new ServerTableRow { Id = "preset-preview", Columns = ["Setting", "Current draft", "Proposed"],
                            Rows = changes.Take(8).Select(pair => (IReadOnlyList<string>)[FriendlySettingName(pair.Key),
                                PresetValueLabel(pair.Key, DraftValue(draft, pair.Key)), PresetValueLabel(pair.Key, pair.Value)]).ToArray() });
                        if (changes.Length > 8) Text($"Showing 8 of {changes.Length} affected settings.", ServerTextStyle.Muted);
                        if (changes.Any(pair => IsMiningSetting(pair.Key))) Text("Mining changes take effect after a restart.", ServerTextStyle.Muted);
                        Text(draft.Scope == PresetScope.All
                            ? "Loading can replace custom rarity odds, advanced settings and personal bonus gear."
                            : "Only settings in this scope replace draft values. Other pending edits are kept.", ServerTextStyle.Muted);
                        Button("load-preset", "Load into draft");
                    }
                    Button("area/presets", "Cancel preset preview", collect: false);
                }
            }
            else
            {
                Text(area.Help, ServerTextStyle.Muted);
                foreach (var key in AreaKeys(area)) originals.Add(key, _lootConfig.Get(key)!);
                foreach (var control in draft.Advanced ? AdvancedControls(area.Id) : area.Controls) ControlField(control);
                if (area.Id == "quality")
                    foreach (var id in new[] { "chest", "enemy", "boss" })
                        Button("area/" + id, areas.First(child => child.Id == id).Label + " tiers & advanced");
                if (area.Id == "production")
                {
                    Button("area/animals", "Animal production");
                    Button("area/fruit", "Fruit trees");
                }
                if (area.Id == "mining")
                {
                    if (draft.MiningYields)
                    {
                        Pick("mining-group", "Resource group", draft.MiningGroup.ToString(), Enum.GetValues<MiningGroup>()
                            .Select(group => new ServerChoice(group.ToString(), MiningSettings.Label(group))).ToArray());
                        var key = MiningSettings.Key(draft.MiningGroup);
                        Text("Projections use stock reference rates. Active rates are observed by the host and may include other mods.", ServerTextStyle.Muted);
                        rows.Add(new ServerTextRow { Id = "mining-rate-state", Style = ServerTextStyle.Muted,
                            Text = MiningRateState(draft.MiningGroup, (int)_lootConfig.Get(key)!) });
                        rows.Add(MiningYieldTable(draft.MiningGroup, (int)DraftValue(draft, key)));
                    }
                    Button("mining-yields", draft.MiningYields ? "Refresh yields" : "Effective Yields");
                }
                if (area.Group == ProductionGroup && area.Controls.Length == 3)
                {
                    var data = ProductionData(area.Id).ToArray();
                    if (data.Length > 0)
                    {
                        var selected = draft.Producer ?? data[0].Base.Template;
                        Pick("producer", "Producer", selected.ToString("N"), data.Select(p => new ServerChoice(p.Base.Template.ToString("N"), p.Name)).ToArray());
                        Button("preview", "Preview");
                    }
                    else Text("Template data is unavailable for a verified preview.", ServerTextStyle.Muted);
                    Button("read-production", "Live Diagnostics");
                    if (draft.LiveProduction is { } readback) rows.Add(readback);
                    var numbers = area.Controls.Select(c => (int)DraftValue(draft, c.Key)).ToArray();
                    var factors = new ProductionFactors(numbers[0], numbers[1], numbers[2]);
                    if (draft.Preview)
                        rows.AddRange(ProductionPreviewRows(area.Id, numbers, draft.Producer));
                    var warning = ProductionWarnings(area.Id, factors) ?? ProductionNotice(area.Id);
                    if (warning is not null && !draft.HideCapacityWarning)
                        rows.Add(new ServerTextRow { Id = "production-verified-draft", Text = warning, Style = ServerTextStyle.Warning });
                    if (RequiredProductionStorage(data, factors) is > 0 and <= 10 and var storage)
                        Button($"storage/{storage}", $"Set Storage to {storage}×");
                }
                if (!draft.Advanced)
                {
                    if (AdvancedControls(area.Id).Length > 0) Button("advanced", "Advanced table settings");
                    foreach (var item in TiersFor(area))
                    {
                        var key = bonus ? BonusPath(item) : item.Path;
                        var values = (int[])DraftValue(draft, key);
                        var state = bonus ? PresetValueLabel(key, values)
                            : LootOdds.Parse(values) is null ? "Inherited" : "Custom";
                        Button("tier/" + item.Id, $"{item.Name} · {state}");
                    }
                }
                else Button("area/" + area.Id, "Back to " + area.Label.ToLowerInvariant());
                if (area.Id != "production") Button("reset-area", "Reset Defaults", collect: false);
            }
            Button("area/" + (area.Id is "animals" or "fruit" ? "production" : area.Id is "chest" or "enemy" or "boss" ? "quality" : "home"), "Back");
            if (inputs.Count > 0) Button("reopen", "Refresh", collect: false);
        }

        if (draft.Changes.Count > 0) Text($"{draft.Changes.Count} pending settings", ServerTextStyle.Muted);
        if (area is not null || draft.Changes.Count > 0)
        {
            Button("apply", "Apply Changes");
            Button("discard", "Cancel", collect: false);
        }
        return new(new ServerPage(rows), inputs.ToArray(), actions, originals, tier, bonus, draft.Area, draft.Changes.Count);
    }

    private string AreaSummary(Area area, SettingsDraft draft)
    {
        var modified = AreaKeys(area).Any(draft.Changes.ContainsKey) ? " *" : "";
        if (area.Controls.Length == 0 || area.Id is "mining" or "drops") return area.Label + modified;
        var value = DraftValue(draft, area.Controls[0].Key);
        var unit = area.Controls[0].Unit;
        var summary = value is bool enabled ? enabled ? "On" : "Off" : $"{value}{unit}";
        if (area.Group == ProductionGroup) summary += " yield";
        return $"{area.Label} · {summary}{modified}";
    }

    private static IEnumerable<string> AreaKeys(Area area)
    {
        var keys = area.Controls.Concat(AdvancedControls(area.Id)).Select(c => c.Key)
            .Concat(TiersFor(area).Select(t => area.Id == "bonus" ? BonusPath(t) : t.Path));
        return area.Id == "quality" ? keys.Concat(SettingsAreas().Where(child => child.Id is "chest" or "enemy" or "boss")
            .SelectMany(AreaKeys)).Distinct(StringComparer.OrdinalIgnoreCase) : keys;
    }

    private string? RunSettingsAction(SettingsDraft draft, SettingsAction action, out bool refused)
    {
        refused = false;
        draft.HideCapacityWarning = false;
        var page = draft.Page!;
        var areas = SettingsAreas();
        var area = areas.FirstOrDefault(item => item.Id == draft.Area);
        if (action.Name.StartsWith("area/", StringComparison.Ordinal))
        {
            draft.Area = action.Name[5..];
            draft.Tier = null;
            draft.Advanced = false;
            draft.Preset = null;
            draft.Preview = false;
            draft.Producer = null;
            draft.MiningYields = false;
            draft.LiveProduction = null;
            return null;
        }
        if (area is not null && action.Name.StartsWith("tier/", StringComparison.Ordinal))
        {
            draft.Tier = TiersFor(area).First(t => t.Id == action.Name[5..]);
            return null;
        }
        void Reset(string key) => draft.Stage(key, page.Originals[key], LootSettingsFile.Default(key));
        switch (action.Name)
        {
            case "advanced": draft.Advanced = true; break;
            case "preview": draft.Preview = true; break;
            case "preview-preset": break;
            case "mining-yields": RefreshActiveMiningRates(); draft.MiningYields = true; break;
            case "read-production" when area?.Group == ProductionGroup:
                var (table, notice) = ReadLiveProduction(area.Id);
                draft.LiveProduction = table;
                return notice;
            case "balance": return "Odds balanced to 100% in the draft.";
            case "custom": return "Custom odds staged.";
            case "inherit": Reset(page.Tier!.Path); return "Inherited balance staged.";
            case "reset-tier": Reset(BonusPath(page.Tier!)); return "Tier defaults staged.";
            case "reset-area" when area is not null:
                foreach (var key in AreaKeys(area)) Reset(key);
                return "Area defaults staged. Review and apply to save.";
            case "discard": draft.Changes.Clear(); draft.Preset = null; return "Draft discarded.";
            case "apply":
                bool miningChanged = draft.Changes.Keys.Any(IsMiningSetting);
                var failure = ApplySettingsEdits(draft.Changes.Values, out var capacityError);
                draft.HideCapacityWarning = capacityError;
                if (failure is not null)
                {
                    refused = true;
                    return failure;
                }
                draft.Changes.Clear();
                return miningChanged ? "Saved. Restart the game or dedicated server to apply mining changes." : "Saved.";
            case "load-preset":
                var preset = GameplayPresets.First(p => p.Id == draft.Preset);
                foreach (var (key, value) in PresetValues(preset, draft.Scope))
                    if (!LootSettingsFile.Same(DraftValue(draft, key), value) ||
                        !LootSettingsFile.Same(page.Originals[key], value))
                        draft.Stage(key, page.Originals[key], value);
                draft.Preset = null;
                return preset.Label + " staged. Review and apply to save.";
            default:
                if (area is { Group: ProductionGroup, Controls.Length: 3 } && action.Name.StartsWith("storage/", StringComparison.Ordinal) &&
                    int.TryParse(action.Name[8..], out var capacity))
                {
                    var key = area.Controls[1].Key;
                    draft.Stage(key, page.Originals[key], capacity);
                    return $"{capacity}× storage staged. Apply to save.";
                }
                break;
        }
        return null;
    }

    private string? ApplySettingsEdits(IReadOnlyCollection<LootSettingsFile.Edit> edits, out bool capacityError)
    {
        var keys = edits.Select(edit => edit.Key).ToArray();
        if (CanEditProduction && keys.Any(IsProductionSetting))
        {
            _nextProductionSurvey = 0;
            PollProduction(Environment.TickCount64);
        }

        bool failedProduction = false;
        var failure = _lootConfig.TryApply(edits, settings =>
        {
            var reason = ValidateProductionEdits(settings, keys);
            failedProduction = reason is not null;
            return reason;
        });
        capacityError = failedProduction;
        if (failure is not null && _lootConfig.LastWriteError is { } details)
            Log.Warn($"Could not save loot settings. {details}");
        return failure;
    }

    private string? CollectEdits(SettingsDraft draft, EditPage page, string action, Func<string, string?> text, Func<string, bool?> toggle)
    {
        if (action is "preview-preset" or "load-preset")
        {
            string preset = text("preset") ?? draft.Preset ?? "defaults";
            string scopeText = text("scope") ?? draft.Scope.ToString();
            if (!GameplayPresets.Any(item => item.Id == preset) || !Enum.TryParse<PresetScope>(scopeText, out var scope) || !Enum.IsDefined(scope))
                return "Choose a preset and scope.";
            if (action == "load-preset" && (preset != draft.Preset || scope != draft.Scope)) return "Preview that preset and scope first.";
            draft.Preset = preset;
            draft.Scope = scope;
        }
        // Parse the entire form before changing the draft, so a bad field never stages a partial edit.
        var values = new object[page.Inputs.Length];
        for (var i = 0; i < values.Length; i++)
        {
            var input = page.Inputs[i];
            if (input.Value is bool)
            {
                values[i] = toggle(input.Id) ?? (bool)input.Value;
                continue;
            }
            var entered = text(input.Id);
            if (entered is null) { values[i] = input.Value; continue; }
            if (input.Value is int && int.TryParse(entered, NumberStyles.None, CultureInfo.InvariantCulture, out var integer) &&
                integer >= input.Control.Min && integer <= input.Control.Max)
                values[i] = integer;
            else if (input.Value is double && double.TryParse(entered, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) &&
                number >= input.Control.Min && number <= input.Control.Max)
                values[i] = number;
            else return $"{input.Control.Label} must be between {input.Control.Min} and {input.Control.Max}.";
        }
        if (page.Tier is { } tier)
        {
            var numbers = values.Cast<int>().ToArray();
            bool force = action is "balance" or "custom";
            if (!force && numbers.SequenceEqual(page.Inputs.Select(input => (int)input.Value))) return null;
            if (action == "balance")
            {
                if (AutoBalance(numbers) is not { } balance) return "Enter at least one nonzero weight before balancing.";
                numbers = balance;
            }
            if (!page.Bonus && LootOdds.Parse(numbers) is null)
                return $"Rarity total is {numbers.Sum()}%. Enter 100% or use Auto balance.";
            var key = page.Bonus ? BonusPath(tier) : tier.Path;
            draft.Stage(key, page.Originals[key], numbers);
            return null;
        }
        for (var i = 0; i < values.Length; i++)
        {
            var input = page.Inputs[i];
            if (!LootSettingsFile.Same(input.Value, values[i]))
                draft.Stage(input.Control.Key, page.Originals[input.Control.Key], values[i]);
        }
        if (Guid.TryParseExact(text("producer"), "N", out var producer) && ProductionData(page.Area).Any(item => item.Base.Template == producer))
            draft.Producer = producer;
        if (action == "mining-yields" && Enum.TryParse<MiningGroup>(text("mining-group"), out var group) && Enum.IsDefined(group))
            draft.MiningGroup = group;
        return null;
    }
}
