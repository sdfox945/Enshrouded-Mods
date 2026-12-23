using Kiln;
using Kiln.Testing;

namespace VeinMining;

public static class VeinMiningTests
{
    [KilnTest]
    public static void AimRayRejectsInvalidSegmentsBeforeQueryingTerrain()
    {
        var origin = new WorldPosition(3642.9, 2090.4, -38.5);
        if (!VeinMiningMod.IsValidAimRay(origin, origin with { Y = 2082.4 }) ||
            !VeinMiningMod.IsValidAimRay(default, new WorldPosition(0, Queries.MaxRayLength, 0)))
            throw new InvalidOperationException("Valid aim rays must reach the original endpoint.");

        if (VeinMiningMod.IsValidAimRay(origin, new WorldPosition(3642.9, 150.4, -36.8)) ||
            VeinMiningMod.IsValidAimRay(default, new WorldPosition(150, 150, 150)) ||
            VeinMiningMod.IsValidAimRay(origin, origin) ||
            VeinMiningMod.IsValidAimRay(origin, origin with { Z = double.NaN }) ||
            VeinMiningMod.IsValidAimRay(origin, origin with { X = origin.X + 0.000001 }) ||
            VeinMiningMod.IsValidAimRay(new WorldPosition(4256.00026, 0, 0), new WorldPosition(4000.00027, 0, 0)))
            throw new InvalidOperationException("Aim rays must meet Kiln's length limit in both coordinate precisions.");
    }

    [KilnTest]
    public static async Task ExcavationMaterialRulesAreSharedAndKeepVeinSeparate()
    {
        var catalog = await Content.LoadVoxelMaterialsAsync();
        var settings = new VeinMiningConfig();
        foreach (var material in catalog)
        {
            if (settings.AllowsExcavation(material) != VeinEligibility.IsExcavatable(material))
                throw new InvalidOperationException("An empty override list must preserve the old terrain rules.");
        }

        var coins = VeinMiningAdminPanel.FindExcavationMaterials(catalog, "gold coins")
            .First(material => material.LootItem.Value == 0x995ab3e1);
        var stone = catalog.First(VeinEligibility.IsExcavatable);
        if (settings.AllowsExcavation(coins) ||
            !VeinMiningAdminPanel.FindExcavationMaterials(catalog, $"#{coins.CellId}").Contains(coins))
            throw new InvalidOperationException("The picker must find new opt-in terrain by name and cell ID.");

        settings.ExcavationMaterialOverrides = settings.WithExcavationRule(coins, VeinMaterialRule.Enabled);
        settings.ExcavationMaterialOverrides = settings.WithExcavationRule(stone, VeinMaterialRule.Disabled);
        if (!settings.AllowsExcavation(coins) || settings.AllowsExcavation(coins with { CellId = 128 }) ||
            settings.AllowsExcavation(coins with { Hardness = "Unbreakable" }) || settings.AllowsExcavation(stone) ||
            settings.RuleFor(coins.LootItem) != VeinMaterialRule.Group)
            throw new InvalidOperationException("Shared excavation rules must respect terrain and leave Vein alone.");

        settings.ExcavationMaterialOverrides = settings.WithExcavationRule(coins, VeinMaterialRule.Group);
        if (settings.AllowsExcavation(coins) || settings.AllowsExcavation(stone))
            throw new InvalidOperationException("Restoring one default must leave other rules in place.");

        if (Config.Find("vein-mining-server") is not ModConfig<VeinMiningConfig> config)
            throw new InvalidOperationException("Vein Mining's server config is unavailable.");
        var before = config.Value.ExcavationMaterialOverrides.ToArray();
        try
        {
            var entry = settings.WithExcavationRule(coins, VeinMaterialRule.Enabled);
            if (!config.TrySet("excavationMaterialOverrides", entry, out var error))
                throw new InvalidOperationException(error);
            if (!config.Value.AllowsExcavation(coins) ||
                !File.ReadAllText(config.FilePath).Contains($"\"{coins.Name}=enabled\"", StringComparison.Ordinal))
                throw new InvalidOperationException("The excavation setting must apply live and persist to config.");
        }
        finally
        {
            if (!config.TrySet("excavationMaterialOverrides", before, out var error))
                throw new InvalidOperationException($"Could not restore the original excavation rules. {error}");
        }
    }

    [KilnTest]
    public static void LegacyExcavationRulesArePreservedAndCanBeReset()
    {
        var terrain = new VoxelMaterial(23, VoxelMaterialKind.Terrain, Guid.Empty, "TerrainGoldCoins",
            new ItemId(0x995ab3e1), 8, [], "Soft", 2, "Gold Coins", VoxelMaterialLabelSource.LootItem);
        var settings = new VeinMiningConfig
        {
            ExcavationMaterialOverrides = ["Tunnel:TerrainGoldCoins=enabled", "StairUp:TerrainStone=disabled"],
        };
        if (settings.ExcavationRuleFor(terrain) != VeinMaterialRule.Enabled)
            throw new InvalidOperationException("A prior per-mode opt-in must carry over to Excavation.");

        settings.ExcavationMaterialOverrides = [.. settings.ExcavationMaterialOverrides, "StairDown:TerrainGoldCoins=disabled"];
        if (settings.ExcavationRuleFor(terrain) != VeinMaterialRule.Disabled)
            throw new InvalidOperationException("A conflicting legacy exclusion must take precedence.");

        settings.ExcavationMaterialOverrides = settings.WithExcavationRule(terrain, VeinMaterialRule.Enabled);
        if (settings.ExcavationRuleFor(terrain) != VeinMaterialRule.Enabled ||
            !settings.ExcavationMaterialOverrides.SequenceEqual(["StairUp:TerrainStone=disabled", "TerrainGoldCoins=enabled"]))
            throw new InvalidOperationException("Saving a shared rule must replace only its own legacy rules.");

        settings.ExcavationMaterialOverrides = settings.WithExcavationRule(terrain, VeinMaterialRule.Group);
        if (settings.ExcavationRuleFor(terrain) != VeinMaterialRule.Group || settings.ExcavationMaterialOverrides.Length != 1)
            throw new InvalidOperationException("Restoring the default must remove the saved rule.");
    }

    [KilnTest]
    public static async Task MaterialPickerFindsSupportedLootAndPersistsIndividualRules()
    {
        var materials = await Content.LoadVoxelMaterialsAsync();
        var matches = VeinMiningAdminPanel.FindMaterials(materials, "archaic vii");
        if (matches.Count != 1 || matches[0].Name != "Archaic Essence VII")
            throw new InvalidOperationException("The material picker should find a single essence tier by name.");

        var copper = VeinMiningAdminPanel.FindMaterials(materials, "copper").Single();
        var gold = VeinMiningAdminPanel.FindMaterials(materials, "gold coins").Single();
        var dirt = VeinMiningAdminPanel.FindMaterials(materials, "Springlands Dirt")
            .Single(match => match.Name == "Springlands Dirt");
        if (VeinMiningAdminPanel.FindMaterials(materials, "deep mud").Single() != dirt)
            throw new InvalidOperationException("Deep Mud must resolve to the existing Springlands Dirt rule.");
        if (gold.Item.Value != 0x995ab3e1 || gold.Pickaxe != VeinMaterialGroup.OptIn ||
            gold.Sieve != VeinMaterialGroup.Unsupported ||
            VeinMiningAdminPanel.FindMaterials(materials, gold.Item.ToString()).Single() != gold ||
            dirt.Pickaxe != VeinMaterialGroup.OptIn)
            throw new InvalidOperationException("The picker must find additional mineable terrain by name and loot ID.");

        var coinTerrain = materials.First(row => row.LootItem == gold.Item && VeinEligibility.HasTerrainLoot(row));
        if (VeinEligibility.GroupOf(coinTerrain with { CellId = 128 }, sieve: false) != VeinMaterialGroup.Unsupported ||
            VeinEligibility.GroupOf(coinTerrain with { Hardness = "Unbreakable" }, sieve: false) != VeinMaterialGroup.Unsupported ||
            VeinEligibility.GroupOf(coinTerrain with { LootItem = default }, sieve: false) != VeinMaterialGroup.Unsupported)
            throw new InvalidOperationException("Opt-in requires breakable terrain that yields loot.");

        if (Config.Find("vein-mining-server") is not ModConfig<VeinMiningConfig> config)
            throw new InvalidOperationException("Vein Mining's server config is unavailable.");

        var before = config.Value.MaterialOverrides.ToArray();
        double radius = config.Value.RadiusMeters;
        try
        {
            if (!config.TrySet("materialOverrides", config.Value.WithMaterialRule(copper.Item, VeinMaterialRule.Disabled), out var error))
                throw new InvalidOperationException(error);
            if (config.Value.Includes(copper.Item, copper.Pickaxe) || config.Value.Includes(copper.Item, copper.Sieve) ||
                config.Value.RadiusMeters != radius)
                throw new InvalidOperationException("A disabled material must be excluded without changing other settings.");
            if (!File.ReadAllText(config.FilePath).Contains($"{copper.Item.Value:x8}=disabled", StringComparison.Ordinal))
                throw new InvalidOperationException("The material override was not saved.");

            if (!config.TrySet("materialOverrides", config.Value.WithMaterialRule(copper.Item, VeinMaterialRule.Group), out error))
                throw new InvalidOperationException(error);
            if (config.Value.RuleFor(copper.Item) != VeinMaterialRule.Group ||
                config.Value.Includes(copper.Item, copper.Pickaxe) != config.Value.Includes(copper.Pickaxe))
                throw new InvalidOperationException("Following the group should restore normal eligibility.");

            if (new VeinMiningConfig().Includes(gold.Item, gold.Pickaxe))
                throw new InvalidOperationException("Additional terrain must be off by default.");
            if (!config.TrySet("materialOverrides", config.Value.WithMaterialRule(gold.Item, VeinMaterialRule.Enabled), out error))
                throw new InvalidOperationException(error);
            if (!config.Value.Includes(gold.Item, gold.Pickaxe) || config.Value.Includes(gold.Item, gold.Sieve) ||
                !File.ReadAllText(config.FilePath).Contains("995ab3e1=enabled", StringComparison.Ordinal))
                throw new InvalidOperationException("An opted-in material must work for the pickaxe only and be saved.");
            if (!config.TrySet("materialOverrides", config.Value.WithMaterialRule(gold.Item, VeinMaterialRule.Group), out error))
                throw new InvalidOperationException(error);
            if (config.Value.Includes(gold.Item, gold.Pickaxe))
                throw new InvalidOperationException("Restoring the default must turn off additional terrain.");
        }
        finally
        {
            if (!config.TrySet("materialOverrides", before, out var error))
                throw new InvalidOperationException($"Could not restore the original overrides. {error}");
        }
    }

    [KilnTest]
    public static void LongExcavationSettingsReachTheNewCaps()
    {
        if (Config.Find("vein-mining-server") is not ModConfig<VeinMiningConfig> config)
            throw new InvalidOperationException("Vein Mining's server config is unavailable.");

        double tunnelLength = config.Value.TunnelLengthMeters;
        int stairSteps = config.Value.StairSteps;
        try
        {
            if (!config.TrySet("tunnelLengthMeters", 32d, out var error) ||
                !config.TrySet("stairSteps", 32, out error))
                throw new InvalidOperationException(error);
            if (config.Value.TunnelLengthMeters != 32 || config.Value.StairSteps != 32)
                throw new InvalidOperationException("Both excavation settings must accept 32.");

            var forward = new CellPos(1, 0, 0);
            foreach (var mode in new[] { MiningMode.Tunnel, MiningMode.StairUp, MiningMode.StairDown })
            {
                var cut = ExcavationShape.Slices(mode, new CellPos(0, 0, 0), forward, 0.5,
                    config.Value.TunnelLengthMeters, config.Value.StairSteps).ToArray();
                int rise = cut[^1].Floor.Y - cut[0].Floor.Y;
                int expectedRise = mode == MiningMode.Tunnel ? 0 : mode == MiningMode.StairUp ? 31 : -31;
                if (cut.Length != 64 || cut[^1].Floor.X != 63 || rise != expectedRise)
                    throw new InvalidOperationException($"The longer {mode} shape has incorrect reach or grade.");
            }
        }
        finally
        {
            bool tunnelRestored = config.TrySet("tunnelLengthMeters", tunnelLength, out var tunnelError);
            bool stairsRestored = config.TrySet("stairSteps", stairSteps, out var stairsError);
            if (!tunnelRestored || !stairsRestored)
                throw new InvalidOperationException($"Could not restore the original excavation settings. {tunnelError} {stairsError}");
        }
    }

    [KilnTest]
    public static void ExplicitMaterialEnableDoesNotBypassToolSupport()
    {
        var copper = new ItemId(731732847);
        var settings = new VeinMiningConfig { IncludeUnderwaterMaterials = false };
        settings.MaterialOverrides = settings.WithMaterialRule(copper, VeinMaterialRule.Enabled);
        if (!settings.Includes(copper, VeinMaterialGroup.Underwater) ||
            settings.Includes(copper, VeinMaterialGroup.Unsupported) ||
            VeinMiningAdminPanel.MayEdit(EntityId.None))
            throw new InvalidOperationException("Overrides must respect tool support and the panel must require a player.");
    }

    [KilnTest]
    public static void HoldExpiresAndToolSwitchClearsLatchedMining()
    {
        var state = new VeinMiningMod.MiningState { Latched = true, HoldUntil = 1000 };
        state.ObserveTool(known: true, miningTool: true);
        state.ObserveTool(known: false, miningTool: false);
        if (!state.Latched)
            throw new InvalidOperationException("An unknown tool sample disabled the toggle.");

        state.ObserveTool(known: true, miningTool: false);
        if (state.Latched || !state.ToolDisarmed || !state.StrikeDuringPress || !state.Active(999) || state.Active(1000))
            throw new InvalidOperationException("Switching tools did not clear the toggle while preserving the timed hold.");

        state.ObserveTool(known: true, miningTool: true);
        if (state.Active(1001))
            throw new InvalidOperationException("Re-equipping a pickaxe rearmed the toggle.");

        state = new VeinMiningMod.MiningState { Latched = true, KeepToggleArmed = true, HoldUntil = 1000 };
        state.ObserveTool(known: true, miningTool: true);
        state.ObserveTool(known: true, miningTool: false);
        if (!state.Latched || state.ToolDisarmed || state.IsHeld(1000) || !state.Active(1000))
            throw new InvalidOperationException("Sticky toggle must survive a tool change without extending Hold.");
        state.KeepToggleArmed = false;
        state.ObserveTool(known: true, miningTool: false);
        if (state.Latched || !state.ToolDisarmed)
            throw new InvalidOperationException("Turning sticky toggle off must restore auto-disarm.");
    }

    [KilnTest]
    public static void MiningGesturesAndAllowedModesRoundTrip()
    {
        var gesture = new MiningGesture(MiningGestureAction.Hold, 42, MiningMode.StairDown);
        var writer = new NetWriter();
        gesture.Encode(writer);
        var reader = new NetReader(writer.WrittenSpan);
        if (MiningGesture.Decode(ref reader) != gesture)
            throw new InvalidOperationException("The mode and held key did not survive serialization.");
        var allowed = new MiningModeState(MiningMode.Vein, 0b_0011);
        if (!allowed.Allows(MiningMode.Tunnel) || allowed.Allows(MiningMode.StairDown) || allowed.Allows((MiningMode)255))
            throw new InvalidOperationException("The mode picker accepted an unavailable mode.");
        if (allowed.Cycle(MiningMode.Tunnel, 1) != MiningMode.Vein || allowed.Cycle(MiningMode.Vein, -1) != MiningMode.Tunnel ||
            (allowed with { EnabledModes = 1 }).Cycle(MiningMode.Vein, 1) != MiningMode.Vein)
            throw new InvalidOperationException("Mode cycling must wrap and skip disabled modes.");
    }

    [KilnTest]
    public static void MixedActivationWaitsForTheFinalReleaseEvenWhenTheFirstDeviceChanges()
    {
        if (!VeinMiningClient.IsTap(VeinActivation.Toggle, allowTap: true, used: false, elapsed: 100) ||
            VeinMiningClient.IsTap(VeinActivation.Hold, allowTap: true, used: false, elapsed: 100) ||
            VeinMiningClient.IsTap(VeinActivation.Toggle, allowTap: false, used: false, elapsed: 100) ||
            VeinMiningClient.IsTap(VeinActivation.Toggle, allowTap: true, used: true, elapsed: 100) ||
            VeinMiningClient.IsTap(VeinActivation.Toggle, allowTap: true, used: false, elapsed: VeinControls.TapMilliseconds))
            throw new InvalidOperationException("Only a quick unused Toggle gesture should latch on release.");

        var keyboard = new MiningPhysicalInput(0xc0, -1);
        var controller = new MiningPhysicalInput(0x203, 0);
        foreach (var (first, second) in new[] { (keyboard, controller), (controller, keyboard) })
        {
            var holds = new MiningInputHolds();
            if (holds.Press(first) != MiningInputAction.Press ||
                holds.Press(second) != MiningInputAction.None ||
                holds.Release(first, canceled: false) != MiningInputAction.None ||
                holds.Release(second, canceled: false) != MiningInputAction.Release ||
                holds.Release(second, canceled: false) != MiningInputAction.None)
                throw new InvalidOperationException("Overlapping keys must produce exactly one press and a final release.");
        }
    }

    [KilnTest]
    public static void LosingTheControllerCancelsOnlyItsOwnPress()
    {
        var keyboard = new MiningPhysicalInput(0xc0, -1);
        var controller = new MiningPhysicalInput(0x203, 0);
        var holds = new MiningInputHolds();
        holds.Press(controller);
        holds.Press(keyboard);
        if (holds.CancelControllers() || holds.Release(controller, canceled: false) != MiningInputAction.None ||
            holds.Release(keyboard, canceled: false) != MiningInputAction.Release)
            throw new InvalidOperationException("A keyboard hold must survive a controller-only cancellation.");

        if (holds.Press(controller) != MiningInputAction.Press || !holds.CancelControllers() ||
            holds.Release(controller, canceled: false) != MiningInputAction.None ||
            holds.Press(controller) != MiningInputAction.Press ||
            holds.Release(controller, canceled: true) != MiningInputAction.Cancel)
            throw new InvalidOperationException("A lost controller press must cancel without generating a tap.");
    }

    [KilnTest]
    public static void ExcavationClearanceChangesInHalfMeterStepsWithoutMovingFloors()
    {
        var strike = new CellPos(100, 100, 100);
        foreach (var mode in new[] { MiningMode.Tunnel, MiningMode.StairUp, MiningMode.StairDown })
        foreach (var forward in new[] { new CellPos(1, 0, 0), new CellPos(-1, 0, 0), new CellPos(0, 0, 1), new CellPos(0, 0, -1) })
        {
            var defaults = ExcavationShape.Slices(mode, strike, forward, 0.5, 4, 4).ToArray();
            var adjusted = ExcavationShape.Slices(mode, strike, forward, 0.5, 4, 4, 2.0, 1.5).ToArray();
            if (!defaults.Select(slice => slice.Floor).SequenceEqual(adjusted.Select(slice => slice.Floor)))
                throw new InvalidOperationException("Changing clearance moved the supporting floor.");
            if (defaults.Any(slice => slice.Box.SizeX * slice.Box.SizeZ != 3 || slice.Box.SizeY != 6) ||
                adjusted.Any(slice => slice.Box.SizeX * slice.Box.SizeZ != 4 || slice.Box.SizeY != 4))
                throw new InvalidOperationException("Configured width and headroom must use exact half-meter increments.");
        }
    }

    [KilnTest]
    public static void ExcavationClearanceSettingsValidateAndSave()
    {
        if (Config.Find("vein-mining-server") is not ModConfig<VeinMiningConfig> config)
            throw new InvalidOperationException("Vein Mining's server config is unavailable.");

        const string widthKey = "excavationWidthMeters";
        const string headroomKey = "excavationHeadroomMeters";
        double beforeWidth = config.Value.ExcavationWidthMeters;
        double beforeHeadroom = config.Value.ExcavationHeadroomMeters;
        try
        {
            if (!VeinMiningConfig.TrySaveSetting(config, widthKey, "2.0", out var error) ||
                !VeinMiningConfig.TrySaveSetting(config, headroomKey, "1.5", out error))
                throw new InvalidOperationException(error);
            string saved = File.ReadAllText(config.FilePath);
            if (VeinMiningConfig.TrySaveSetting(config, widthKey, "2.25", out _) ||
                VeinMiningConfig.TrySaveSetting(config, headroomKey, "4.5", out _) ||
                config.Value.ExcavationWidthMeters != 2 || config.Value.ExcavationHeadroomMeters != 1.5 ||
                File.ReadAllText(config.FilePath) != saved ||
                !saved.Contains("\"excavationHeadroomMeters\": 1.5", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid clearance edits must leave the running and saved values intact.");
        }
        finally
        {
            if (!config.TrySet(widthKey, beforeWidth, out var error) || !config.TrySet(headroomKey, beforeHeadroom, out error))
                throw new InvalidOperationException($"Could not restore the original clearance settings. {error}");
        }
    }

    [KilnTest]
    public static void ExcavationShapesPreserveFloorsAndWearScalesWithFill()
    {
        var strike = new CellPos(100, 100, 100);
        var forward = ExcavationShape.CardinalDirection(1, -0.1);
        var tunnel = ExcavationShape.Slices(MiningMode.Tunnel, strike, forward, 0.5, 4, 4).ToArray();
        var stairsUp = ExcavationShape.Slices(MiningMode.StairUp, strike, forward, 0.5, 4, 4).ToArray();
        var stairsDown = ExcavationShape.Slices(MiningMode.StairDown, strike, forward, 0.5, 4, 4).ToArray();
        if (tunnel.Length != 8 || tunnel.Any(slice => slice.Floor.Y != 98 || slice.Box.SizeY != 6) ||
            stairsUp[^1].Floor.Y != 101 || stairsDown[^1].Floor.Y != 95 || stairsUp[^1].Floor.X != 107)
            throw new InvalidOperationException("The excavation floor or step dimensions are incorrect.");

        var settings = new VeinMiningConfig();
        if (settings.ExtraWear(16 * 255) != 0)
            throw new InvalidOperationException("Extra wear must start off.");
        settings.ExtraWearMultiplier = 0.5;
        if (settings.ExtraWear(16 * 255) != 1)
            throw new InvalidOperationException("Half-rate wear was not applied.");
        settings.ExtraWearMultiplier = 2;
        if (settings.ExtraWear(16 * 255) != 4)
            throw new InvalidOperationException("Double-rate wear was not applied.");
    }

    [KilnTest]
    public static void LiveSettingsCommandRequiresAdmin()
    {
        var source = CommandSource.Remote("vein settings permissions test", admin: false);
        var result = Commands.Execute(source, "veinsettings quarryMaxExtraCells 1");
        if (!result.Found || !result.Denied)
            throw new InvalidOperationException("Vein Mining settings must reject a non-admin caller.");
    }

    [KilnTest]
    public static void WholeVeinCrossesRadiusLimitAndStopsAtCapOrGap()
    {
        const byte ore = 26;
        var grid = new VoxelGrid(0.5, new WorldPosition(0, 0, 0), 96, 96, 16, 6) { BlockEdge = 8 };
        var seed = new CellPos(1, 8, 8);
        var sample = new CellBox(1, 8, 8, 1, 1, 1);
        int reads = 0;

        Voxel[]? Read(CellBox box)
        {
            reads++;
            var cells = new Voxel[(int)box.Count];
            for (int x = Math.Max(2, box.X); x < box.End.X; x++)
            {
                var cell = new CellPos(x, 8, 8);
                if (box.Contains(cell) && (x <= 30 || x is >= 32 and <= 40))
                    cells[VeinSelection.Index(box, cell)] = Voxel.Of(ore);
            }
            return cells;
        }

        WholeVeinScan Scan(int limit)
        {
            var scan = new WholeVeinScan(grid, seed, sample, [Voxel.Of(ore)], ore, limit);
            for (int tick = 0; tick < 200; tick++)
            {
                int before = reads;
                bool done = scan.Advance(Read, 1, 12);
                if (reads - before > 1)
                    throw new InvalidOperationException("The discovery slice exceeded its read budget.");
                if (done)
                    return scan;
            }
            throw new InvalidOperationException("Discovery did not converge.");
        }

        var whole = Scan(64);
        if (whole.Count != 29 || whole.ReachedLimit || !whole.Writes.Any(block => block.Box.X == 24))
            throw new InvalidOperationException("Whole mode lost distant cells or jumped an air gap.");

        var capped = Scan(10);
        if (capped.Count != 10 || !capped.ReachedLimit || capped.Writes.Sum(block => block.Count) != 10)
            throw new InvalidOperationException("Whole mode ignored its cap.");
    }

    [KilnTest]
    public static async Task MaterialGroupsUseTheirOwnLimitsAndMatchTerrainLoot()
    {
        var settings = new VeinMiningConfig();
        if (settings.LimitsFor(VeinMaterialGroup.Ore) != new VeinLimits(true, 2.5, 4096) ||
            settings.LimitsFor(VeinMaterialGroup.Quarry) != new VeinLimits(false, 2.5, 64))
            throw new InvalidOperationException("The default ore and quarry profiles should be independent.");

        settings.QuarryWholeVeinEnabled = true;
        settings.QuarryMaxExtraCells = 32;
        settings.IncludeGemDeposits = false;
        if (settings.LimitsFor(VeinMaterialGroup.Quarry) != new VeinLimits(true, 2.5, 32) ||
            settings.LimitsFor(VeinMaterialGroup.Ore).MaxExtraCells != 4096 || settings.Includes(VeinMaterialGroup.Gems))
            throw new InvalidOperationException("A group or quarry setting affected the wrong profile.");

        var catalog = await Content.LoadVoxelMaterialsAsync();
        if (catalog.Get(1) is not { } dirt || catalog.Get(2) is not { } stone || catalog.Get(26) is not { } copper ||
            catalog.Get(32) is not { } growth || !VeinEligibility.IsExcavatable(dirt) || !VeinEligibility.IsExcavatable(stone) ||
            VeinEligibility.IsExcavatable(copper) || VeinEligibility.IsExcavatable(growth))
            throw new InvalidOperationException("Excavation must allow ordinary ground and preserve ore and growth deposits.");

        (uint Id, VeinMaterialGroup Group, bool Sieve)[] expected =
        [
            (3152907053, VeinMaterialGroup.Crafting, false), (1925006089, VeinMaterialGroup.Crafting, false),
            (1862351329, VeinMaterialGroup.Crafting, false), (1564406835, VeinMaterialGroup.Common, false),
            (2179075323, VeinMaterialGroup.Crafting, false), (1782638906, VeinMaterialGroup.Crafting, false),
            (1323406480, VeinMaterialGroup.Crafting, false), (3928746815, VeinMaterialGroup.Crafting, false),
            (3561488499, VeinMaterialGroup.Crafting, false), (3844432901, VeinMaterialGroup.Crafting, false),
            (417655603, VeinMaterialGroup.Crafting, false), (2135602472, VeinMaterialGroup.Crafting, false),
            (1586398842, VeinMaterialGroup.Common, false), (2348656032, VeinMaterialGroup.Common, false),
            (2819734894, VeinMaterialGroup.Common, false), (3044860358, VeinMaterialGroup.Gems, false),
            (1997243371, VeinMaterialGroup.Gems, false), (3376734441, VeinMaterialGroup.Gems, false),
            (1476017101, VeinMaterialGroup.Gems, false), (2530601241, VeinMaterialGroup.Quarry, false),
            (3865976041, VeinMaterialGroup.Quarry, false), (3445636557, VeinMaterialGroup.Quarry, false),
            (1401630464, VeinMaterialGroup.Quarry, false), (1068232992, VeinMaterialGroup.Underwater, true),
            (1476017101, VeinMaterialGroup.Underwater, true),
        ];
        foreach (var (id, group, sieve) in expected)
        {
            var item = new ItemId(id);
            if (VeinEligibility.GroupOf(item, sieve) != group ||
                !catalog.WithLootItem(item).Any(row => row.CellId < 128 && row.ExchangeRate > 0))
                throw new InvalidOperationException($"No matching terrain loot found for {Items.DisplayNameIn(item, "en-us")} ({id}).");
        }

        if (!VeinEligibility.IsMiningSieve(new ItemId(2261499623)))
            throw new InvalidOperationException("The Mining Sieve is not recognized.");
    }

    [KilnTest]
    public static void BonusExperienceRespectsToggleYieldAndWorldMultiplier()
    {
        var settings = new VeinMiningConfig();
        if (settings.BonusExperience(12, 1) != 0)
            throw new InvalidOperationException("Bonus XP is on by default.");

        settings.AwardBonusXp = true;
        settings.BonusXpPerOre = 2;
        if (settings.BonusExperience(12, 0.5) != 12 || settings.BonusExperience(3, 0.25) != 1 ||
            settings.BonusExperience(12, 0) != 0 || settings.BonusExperience(0, 2) != 0)
            throw new InvalidOperationException("Bonus XP must scale once by the amount paid and the world multiplier.");

        if (!Settings.Available || !Capabilities.Is("settings.ready") ||
            Settings.Get("experienceMiningFactor") is not double multiplier || !double.IsFinite(multiplier))
            throw new InvalidOperationException("The server's mining XP multiplier is unavailable.");
    }

    [KilnTest]
    public static void PreviewStateRoundTrips()
    {
        foreach (var expected in new[] { new VeinPreviewState(true, "Copper Ore"), new VeinPreviewState(false, "") })
        {
            var writer = new NetWriter();
            expected.Encode(writer);
            var reader = new NetReader(writer.WrittenSpan);
            if (VeinPreviewState.Decode(ref reader) != expected)
                throw new InvalidOperationException("Preview state changed during transport encoding.");
        }
    }

    [KilnTest]
    public static async Task CatalogIdentifiesCopperOreAndPickaxes()
    {
        var catalog = await Content.LoadVoxelMaterialsAsync();
        if (!catalog.Available)
            throw new InvalidOperationException(catalog.Reason);

        // Stable loot IDs verified in the game catalog. The dedicated lab has no item table when nobody is joined.
        foreach (var (id, name) in new[] { (731732847u, "Copper Ore"), (3749540900u, "Tin Ore"), (3222775602u, "Silver Ore") })
        {
            var item = new ItemId(id);
            if (!VeinEligibility.IsOre(item) ||
                !catalog.WithLootItem(item).Any(row => row.DisplayName == name && row.ExchangeRate > 0))
                throw new InvalidOperationException($"The game catalog did not identify {name} as mineable.");
        }

        if (!VeinEligibility.IsPickaxe(new ItemId(256634933), null, out var nameOfTool) || nameOfTool != "Scrappy Pickaxe")
            throw new InvalidOperationException("The game catalog did not identify the scrap pickaxe.");
    }

    [KilnTest]
    public static void SurfaceAndImpactCanSelectAdjacentOre()
    {
        var box = new CellBox(0, 0, 0, 5, 1, 1);
        const byte ore = 12;
        Voxel[] before = [Voxel.Air, Voxel.Of(ore), Voxel.Of(ore), Voxel.Air, Voxel.Of(ore)];
        Voxel[] after = [Voxel.Air, Voxel.Of(ore), Voxel.Air, Voxel.Air, Voxel.Air];
        var grid = new VoxelGrid(0.5, new WorldPosition(-0.25, -0.25, -0.25), 64, 64, 8, 0);
        var aimed = VeinSelection.FindSurfaceCell(box, before, ore, 0.65, grid, new WorldPosition(0.2, 0, 0));
        if (aimed != new CellPos(1, 0, 0))
            throw new InvalidOperationException("The air cell hid the adjacent solid ore.");

        var struck = VeinSelection.FindStruckCell(box, before, after, aimed.Value, ore, 3, grid, new WorldPosition(2, 0, 0));
        if (struck != new CellPos(2, 0, 0))
            throw new InvalidOperationException("The adjacent ore strike was missed or crossed an air gap.");
    }

    [KilnTest]
    public static void SurfaceSelectionUsesThreeDimensionalGridAndRequiresTheHitMaterial()
    {
        const byte ore = 12, stone = 4;
        var grid = new VoxelGrid(0.5, new WorldPosition(-4, 12, -16), 64, 64, 8, 0);
        var box = new CellBox(1, 2, 3, 3, 3, 3);
        var low = new CellPos(1, 2, 4);
        var high = new CellPos(2, 3, 4);
        var cells = new Voxel[box.Count];
        cells[VeinSelection.Index(box, low)] = Voxel.Of(stone);
        cells[VeinSelection.Index(box, high)] = Voxel.Of(ore);

        // The near stone is at a different height and must remain the authoritative material when the ray hit it.
        var near = new WorldPosition(-3.25, 13.25, -13.75);
        if (VeinSelection.FindSurfaceCell(box, cells, stone, 0.65, grid, near) != low ||
            VeinSelection.FindSurfaceCell(box, cells, ore, 0.65, grid, near) is not null)
            throw new InvalidOperationException("The surface search confused materials or ignored its 3D range.");

        var steep = new WorldPosition(-2.73, 13.80, -13.77);
        if (VeinSelection.FindSurfaceCell(box, cells, ore, 0.65, grid, steep) != high)
            throw new InvalidOperationException("The surface search missed the ore on the raised face.");
    }

    [KilnTest]
    public static void ExcavationSlicePreservesEveryFloorRowAndRefusesProtectedMaterials()
    {
        const byte dirt = 4, excluded = 12;
        var allowed = new bool[128];
        allowed[dirt] = true;
        foreach (var box in new[] { new CellBox(3, 5, 7, 3, 5, 1), new CellBox(3, 5, 7, 1, 5, 3) })
        {
            var cells = Enumerable.Repeat(Voxel.Of(dirt), (int)box.Count).ToArray();
            if (!ExcavationShape.TryPrepareSlice(box, cells, allowed, out var write) || write is null)
                throw new InvalidOperationException("A cut through allowed terrain was refused.");
            for (int z = 0; z < box.SizeZ; z++)
            for (int y = 0; y < box.SizeY; y++)
            for (int x = 0; x < box.SizeX; x++)
            {
                if (write.Mask[box.Index(x, y, z)] != (y > 0))
                    throw new InvalidOperationException("The cut's exact footprint or floor changed.");
            }

            cells[^1] = Voxel.Of(excluded);
            if (ExcavationShape.TryPrepareSlice(box, cells, allowed, out write) || write is not null)
                throw new InvalidOperationException("A cut containing excluded terrain was accepted.");

            cells[^1] = Voxel.Of(128);
            if (ExcavationShape.TryPrepareSlice(box, cells, allowed, out write) || write is not null)
                throw new InvalidOperationException("A cut containing a building voxel was accepted.");
        }
    }

    [KilnTest]
    public static void SelectionUsesConfirmedStrikeAndConnectedOre()
    {
        var box = new CellBox(0, 0, 0, 6, 4, 3);
        CellPos seed = new(1, 1, 1);
        const byte ore = 12;
        var before = new Voxel[(int)box.Count];
        before[VeinSelection.Index(box, seed)] = Voxel.Of(ore);
        var removedNeighbor = new CellPos(2, 1, 1);
        before[VeinSelection.Index(box, removedNeighbor)] = Voxel.Of(ore);
        var connected = new CellPos(3, 1, 1);
        before[VeinSelection.Index(box, connected)] = Voxel.Of(ore, 240);
        var touching = new CellPos(4, 1, 1);
        before[VeinSelection.Index(box, touching)] = Voxel.Of(ore);
        var wrongMaterial = new CellPos(3, 2, 1);
        before[VeinSelection.Index(box, wrongMaterial)] = Voxel.Of(13);
        var diagonal = new CellPos(3, 2, 2);
        before[VeinSelection.Index(box, diagonal)] = Voxel.Of(ore);
        var building = new CellPos(3, 1, 0);
        before[VeinSelection.Index(box, building)] = Voxel.Of(128, 0);

        var withoutStrike = VeinSelection.Find(box, before, seed, box, before, ore, 128, 5);
        if (withoutStrike.Count != 0)
            throw new InvalidOperationException("An unchanged strike cell yielded extra ore.");

        var after = (Voxel[])before.Clone();
        after[VeinSelection.Index(box, seed)] = Voxel.Air;
        after[VeinSelection.Index(box, removedNeighbor)] = Voxel.Of(ore, 0);
        var selection = VeinSelection.Find(box, after, seed, box, before, ore, 128, 5);
        int[] expected = [VeinSelection.Index(box, connected), VeinSelection.Index(box, touching)];
        if (!selection.SequenceEqual(expected) || selection.Sum(index => after[index].Fill) != 495)
            throw new InvalidOperationException("The selection crossed a material boundary or paid for empty cells.");

        var limited = VeinSelection.Find(box, after, seed, box, before, ore, 1, 5);
        if (limited.Count != 1 || after[limited[0]].Fill != 240)
            throw new InvalidOperationException("The cell limit was ignored.");

        var bounded = VeinSelection.Find(box, after, seed, box, before, ore, 128, 2);
        if (bounded.Count != 1 || after[bounded[0]].Fill != 240)
            throw new InvalidOperationException("Connected cells beyond the radius were selected.");
    }
}
