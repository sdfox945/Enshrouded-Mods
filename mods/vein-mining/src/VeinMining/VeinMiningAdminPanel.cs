using System.Globalization;
using Kiln;

namespace VeinMining;

internal sealed class VeinMiningAdminPanel(ModConfig<VeinMiningConfig> config)
{
    private const int MaterialChoiceLimit = 64;
    // Deep Mud is a ground effect on Springlands Dirt variants, which share this loot item.
    private const uint SpringlandsDirt = 0x5cdef690;
    private const string DeepMudSearchName = "Deep Mud";

    private static readonly Setting[] MiningSettings =
    [
        new("wholeVeinEnabled", "Whole Vein mode"),
        new("wholeVeinMaxExtraCells", "Whole Vein cell cap"),
        new("radiusMeters", "Chain radius (meters)"),
        new("maxExtraCells", "Radius-mode cell cap"),
        new("maxStrikeDistanceMeters", "Maximum strike distance (meters)"),
        new("awardBonusXp", "Award bonus XP"),
        new("bonusXpPerOre", "Base bonus XP per item"),
    ];

    private static readonly Setting[] GroupSettings =
    [
        new("includeCraftingDeposits", "Crafting deposits"),
        new("includeCommonDeposits", "Common deposits"),
        new("includeGemDeposits", "Gem deposits"),
        new("includeUnderwaterMaterials", "Underwater materials"),
        new("includeQuarryMaterials", "Quarry materials"),
        new("quarryWholeVeinEnabled", "Quarry Whole Vein mode"),
        new("quarryRadiusMeters", "Quarry radius (meters)"),
        new("quarryMaxExtraCells", "Quarry cell cap"),
    ];

    private static readonly Setting[] ToolSettings =
    [
        new("enableTunnel", "Enable Tunnel"),
        new("enableStairs", "Enable Stairs"),
        new("tunnelLengthMeters", "Tunnel length (meters)"),
        new("stairSteps", "Stair steps"),
        new("excavationWidthMeters", "Excavation width", VeinMiningConfig.MinWidthMeters, VeinMiningConfig.DefaultWidthMeters),
        new("excavationHeadroomMeters", "Excavation headroom", VeinMiningConfig.MinHeadroomMeters, VeinMiningConfig.DefaultHeadroomMeters),
        new("extraWearMultiplier", "Extra wear multiplier"),
        new("cellsPerDurability", "Full cells per durability unit"),
    ];

    private readonly Dictionary<EntityId, PanelView> _views = new();

    internal ServerWindow Window => new()
    {
        Id = "settings",
        Title = "Vein Mining Settings",
        Visible = viewer => MayEdit(viewer.Player),
        Page = viewer => BuildPage(ViewFor(viewer.Player)),
        Submit = submit => ValueTask.FromResult(Submit(submit)),
    };

    internal static bool MayEdit(EntityId player) =>
        !player.IsNone && (VeinMiningMod.IsLocalHostPlayer(player) ||
            Capabilities.Is("kiln.chat") && Commands.IsAdmin(CommandSource.ForPlayer(player)));

    internal void Forget(EntityId player) => _views.Remove(player);
    internal void Clear() => _views.Clear();

    private PanelView ViewFor(EntityId player)
    {
        if (!_views.TryGetValue(player, out var view))
            _views.Add(player, view = new PanelView());
        return view;
    }

    private ServerPage BuildPage(PanelView view)
    {
        List<ServerRow> rows =
        [
            Button("mining", "Mining and XP"),
            Button("groups", "Groups and quarry"),
            Button("tools", "Excavation and wear"),
            Button("materials", "Individual materials"),
        ];

        if (view.Section == PanelSection.Materials)
            AddMaterialRows(rows, view);
        else
            AddSettingsRows(rows, view.Section);

        return new ServerPage(rows);
    }

    private void AddSettingsRows(List<ServerRow> rows, PanelSection section)
    {
        if (section == PanelSection.Tools)
            rows.Add(Notice("excavation-help", "Width and headroom apply to Tunnel and both Stair modes. Saved changes apply to the next cut."));
        var entries = config.Entries.ToDictionary(entry => entry.Path, StringComparer.Ordinal);
        foreach (var setting in SettingsFor(section))
        {
            if (!entries.TryGetValue(setting.Key, out var entry))
                continue;

            if (setting.MinimumMeters is { } min && setting.DefaultMeters is { } defaultMeters && entry.Value is double meters)
            {
                var choices = new List<ServerChoice>();
                for (double size = min; size <= VeinMiningConfig.MaxClearanceMeters; size += VeinMiningConfig.ClearanceStepMeters)
                {
                    string display = size.ToString("0.0", CultureInfo.InvariantCulture);
                    choices.Add(new(display, $"{display} m" + (size == defaultMeters ? " (default)" : "")));
                }
                rows.Add(new ServerChoiceRow
                {
                    Id = setting.InputId, Label = setting.Label, Options = choices,
                    Value = meters.ToString("0.0", CultureInfo.InvariantCulture),
                });
            }
            else if (entry.Value is bool enabled)
                rows.Add(new ServerToggleRow { Id = setting.InputId, Label = setting.Label, Value = enabled });
            else
                rows.Add(new ServerFieldRow
                {
                    Id = setting.InputId,
                    Label = setting.Label,
                    Kind = entry.Value is int ? ServerFieldKind.Number : ServerFieldKind.Text,
                    Value = Convert.ToString(entry.Value, CultureInfo.InvariantCulture),
                    MaxBytes = 32,
                });

            rows.Add(Button(setting.SaveId, $"Save {setting.Label.ToLowerInvariant()}", setting.InputId));
        }
    }

    private void AddMaterialRows(List<ServerRow> rows, PanelView view)
    {
        rows.Add(Notice("material-mode", view.Excavation
            ? "Editing Excavation materials for Tunnel, Stair Up, and Stair Down."
            : "Editing materials for Vein mode."));
        rows.Add(Button("material-mode-vein", "Vein"));
        rows.Add(Button("material-mode-excavation", "Excavation"));
        rows.Add(new ServerFieldRow
        {
            Id = "material-search",
            Label = "Search materials",
            Value = view.Search,
            Hint = view.Excavation ? "Terrain name or cell ID…" : "Copper, Gold Coins, or loot ID…",
            MaxBytes = 96,
        });
        rows.Add(Button("search", "Search", "material-search"));
        rows.Add(Button("clear-search", "Clear search"));

        var materials = Content.TryGetVoxelMaterials();
        if (materials is not { Available: true })
        {
            rows.Add(Notice("catalog-status", materials?.Reason is { Length: > 0 } reason
                ? reason : "The terrain catalog is loading. Search again in a moment."));
            return;
        }

        var settings = config.Value;
        ServerChoice[] matches = view.Excavation
            ? FindExcavationMaterials(materials, view.Search)
                .Select(material => new ServerChoice(ExcavationKey(material), ExcavationLabel(material, settings))).ToArray()
            : FindMaterials(materials, view.Search)
                .Select(match => new ServerChoice(KeyOf(match.Item), MaterialLabel(match, settings))).ToArray();
        if (matches.Length == 0)
        {
            view.MaterialPage = 0;
            rows.Add(Notice("material-status", "No eligible terrain materials match your search."));
            return;
        }

        int lastPage = (matches.Length - 1) / MaterialChoiceLimit;
        view.MaterialPage = Math.Clamp(view.MaterialPage, 0, lastPage);
        int first = view.MaterialPage * MaterialChoiceLimit;
        if (lastPage > 0)
        {
            int last = Math.Min(first + MaterialChoiceLimit, matches.Length);
            rows.Add(Notice("material-status", $"Showing {first + 1}–{last} of {matches.Length} materials."));
            if (view.MaterialPage > 0)
                rows.Add(Button("materials-previous", "Previous materials"));
            if (view.MaterialPage < lastPage)
                rows.Add(Button("materials-next", "Next materials"));
        }

        var options = matches.Skip(first).Take(MaterialChoiceLimit).ToArray();
        rows.Add(new ServerChoiceRow
        {
            Id = "material",
            Label = "Material",
            Options = options,
            Value = options.Any(match => match.Value == view.Selected) ? view.Selected : options[0].Value,
        });
        rows.Add(Button("material-enable", "Enable selected material", "material"));
        rows.Add(Button("material-disable", "Disable selected material", "material"));
        rows.Add(Button("material-group", "Restore default", "material"));
    }

    private ServerUiReply Submit(ServerUiSubmit submit)
    {
        if (!MayEdit(submit.Viewer.Player))
            return ServerUiReply.Refuse("Only server admins can change Vein Mining settings.");

        var view = ViewFor(submit.Viewer.Player);
        switch (submit.Button)
        {
            case "mining": view.Section = PanelSection.Mining; return ServerUiReply.Done();
            case "groups": view.Section = PanelSection.Groups; return ServerUiReply.Done();
            case "tools": view.Section = PanelSection.Tools; return ServerUiReply.Done();
            case "materials": view.Section = PanelSection.Materials; return ServerUiReply.Done();
            case "material-mode-vein": view.SetMaterialList(excavation: false); return ServerUiReply.Done();
            case "material-mode-excavation": view.SetMaterialList(excavation: true); return ServerUiReply.Done();
            case "search": view.SetSearch(submit.Text("material-search")?.Trim() ?? ""); return ServerUiReply.Done();
            case "clear-search": view.SetSearch(""); return ServerUiReply.Done();
            case "materials-previous": view.MaterialPage--; return ServerUiReply.Done();
            case "materials-next": view.MaterialPage++; return ServerUiReply.Done();
            case "material-enable": return SaveMaterial(view, submit.Text("material"), VeinMaterialRule.Enabled);
            case "material-disable": return SaveMaterial(view, submit.Text("material"), VeinMaterialRule.Disabled);
            case "material-group": return SaveMaterial(view, submit.Text("material"), VeinMaterialRule.Group);
        }

        var setting = SettingsFor(view.Section).FirstOrDefault(option => option.SaveId == submit.Button);
        if (setting is null || config.Get(setting.Key) is not { } current)
            return ServerUiReply.Refuse("This setting is unavailable.");

        object? value = current is bool ? submit.Toggle(setting.InputId) : submit.Text(setting.InputId);
        return VeinMiningConfig.TrySaveSetting(config, setting.Key, value, out var error)
            ? ServerUiReply.Done($"{setting.Label} saved.")
            : ServerUiReply.Refuse(error);
    }

    private ServerUiReply SaveMaterial(PanelView view, string? value, VeinMaterialRule rule)
    {
        if (Content.TryGetVoxelMaterials() is not { Available: true } materials)
            return ServerUiReply.Refuse("The terrain catalog is unavailable.");

        if (view.Excavation)
        {
            var terrain = materials.FirstOrDefault(material => VeinEligibility.IsBreakableTerrain(material) &&
                ExcavationKey(material) == value);
            if (terrain is null)
                return ServerUiReply.Refuse("Select an eligible terrain material.");

            if (!config.TrySet("excavationMaterialOverrides", config.Value.WithExcavationRule(terrain, rule), out var issue))
                return ServerUiReply.Refuse(issue);

            view.Selected = value;
            return MaterialSaved(terrain.DisplayName, "Excavation", rule);
        }

        if (!uint.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var id) ||
            FindMaterials(materials, "").FirstOrDefault(match => match.Item.Value == id) is not { } selected)
            return ServerUiReply.Refuse("Select an eligible terrain material.");

        if (!config.TrySet("materialOverrides", config.Value.WithMaterialRule(selected.Item, rule), out var error))
            return ServerUiReply.Refuse(error);

        view.Selected = KeyOf(selected.Item);
        return MaterialSaved(selected.Name, "Vein", rule);
    }

    private static ServerUiReply MaterialSaved(string name, string list, VeinMaterialRule rule) =>
        ServerUiReply.Done(rule switch
        {
            VeinMaterialRule.Enabled => $"{name} enabled for {list}.",
            VeinMaterialRule.Disabled => $"{name} disabled for {list}.",
            _ => $"Default restored for {name} in {list}.",
        });

    internal static IReadOnlyList<VoxelMaterial> FindExcavationMaterials(VoxelMaterialCatalog catalog, string query)
    {
        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return catalog.Where(VeinEligibility.IsBreakableTerrain)
            .Where(material => words.All(word =>
                material.DisplayName.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                material.Name.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                material.CellId.ToString(CultureInfo.InvariantCulture) == word.TrimStart('#') ||
                (material.LootItem.Value == SpringlandsDirt && DeepMudSearchName.Contains(word, StringComparison.OrdinalIgnoreCase))))
            .OrderBy(material => material.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(material => material.CellId)
            .ToArray();
    }

    private static string ExcavationKey(VoxelMaterial material) => material.CellId.ToString(CultureInfo.InvariantCulture);

    private static string ExcavationLabel(VoxelMaterial material, VeinMiningConfig settings)
    {
        string status = settings.ExcavationRuleFor(material) switch
        {
            VeinMaterialRule.Enabled => "Enabled",
            VeinMaterialRule.Disabled => "Disabled",
            _ => VeinEligibility.IsExcavatable(material) ? "On (default)" : "Off (opt-in)",
        };
        string suffix = $" · #{material.CellId} · {status}";
        return material.DisplayName[..Math.Min(material.DisplayName.Length, 128 - suffix.Length)] + suffix;
    }

    internal static IReadOnlyList<MaterialMatch> FindMaterials(VoxelMaterialCatalog catalog, string query)
    {
        string[] words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return catalog.Where(VeinEligibility.HasTerrainLoot)
            .GroupBy(row => row.LootItem)
            .Select(group =>
            {
                var item = group.Key;
                return new MaterialMatch(item, Items.DisplayNameIn(item, "en-us") ?? group.First().DisplayName,
                    group.Select(row => VeinEligibility.GroupOf(row, sieve: false))
                        .FirstOrDefault(kind => kind != VeinMaterialGroup.Unsupported),
                    group.Select(row => VeinEligibility.GroupOf(row, sieve: true))
                        .FirstOrDefault(kind => kind != VeinMaterialGroup.Unsupported));
            })
            .Where(match => match.Pickaxe != VeinMaterialGroup.Unsupported || match.Sieve != VeinMaterialGroup.Unsupported)
            .Where(match => words.All(word => match.Name.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                match.Item.ToString().Contains(word, StringComparison.OrdinalIgnoreCase) ||
                (match.Item.Value == SpringlandsDirt && DeepMudSearchName.Contains(word, StringComparison.OrdinalIgnoreCase))))
            .OrderBy(match => match.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(match => match.Item.Value)
            .ToArray();
    }

    private static string MaterialLabel(MaterialMatch material, VeinMiningConfig settings)
    {
        string status = settings.RuleFor(material.Item) switch
        {
            VeinMaterialRule.Enabled => "Enabled",
            VeinMaterialRule.Disabled => "Disabled",
            _ when material.Pickaxe == VeinMaterialGroup.OptIn => "Off (opt-in)",
            _ when material.Pickaxe != VeinMaterialGroup.Unsupported && material.Sieve != VeinMaterialGroup.Unsupported &&
                settings.Includes(material.Pickaxe) != settings.Includes(material.Sieve) => "Varies by tool",
            _ => settings.Includes(material.Pickaxe) || settings.Includes(material.Sieve) ? "On (group)" : "Off (group)",
        };
        string label = $"{material.Name} · {status}";
        return label.Length <= 128 ? label : label[..128];
    }

    private static IReadOnlyList<Setting> SettingsFor(PanelSection section) => section switch
    {
        PanelSection.Mining => MiningSettings,
        PanelSection.Groups => GroupSettings,
        PanelSection.Tools => ToolSettings,
        _ => [],
    };

    private static ServerButtonRow Button(string id, string label, params string[] sends) =>
        new() { Id = id, Label = label, Sends = sends };

    private static ServerTextRow Notice(string id, string text) =>
        new() { Id = id, Text = text, Style = ServerTextStyle.Muted };

    private static string KeyOf(ItemId item) => $"{item.Value:x8}";

    internal sealed record MaterialMatch(ItemId Item, string Name, VeinMaterialGroup Pickaxe, VeinMaterialGroup Sieve);

    private sealed record Setting(string Key, string Label, double? MinimumMeters = null, double? DefaultMeters = null)
    {
        public string InputId => $"value-{Key.ToLowerInvariant()}";
        public string SaveId => $"save-{Key.ToLowerInvariant()}";
    }

    private sealed class PanelView
    {
        public PanelSection Section { get; set; }
        public string Search { get; private set; } = "";
        public string? Selected { get; set; }
        public bool Excavation { get; private set; }
        public int MaterialPage { get; set; }

        public void SetSearch(string search)
        {
            Search = search;
            MaterialPage = 0;
        }

        public void SetMaterialList(bool excavation)
        {
            Section = PanelSection.Materials;
            Excavation = excavation;
            MaterialPage = 0;
            Selected = null;
        }
    }

    private enum PanelSection
    {
        Mining,
        Groups,
        Tools,
        Materials,
    }
}
