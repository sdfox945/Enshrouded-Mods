using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Kiln;
using Kiln.TestKit;

internal static class MilestoneFixture
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    public static void Run(KilnHarness kiln, string folder, string configPath, string modId, bool baselineReset = false)
    {
        File.WriteAllText(configPath, """
            // old configuration remains editable
            {"enemyDropMultiplier":4,"logDropQuantities":true,"extra":{"keep":true}}
            """);
        var handle = kiln.LoadFolder(folder);
        kiln.Step(4);
        Require(handle.IsLoaded, "0.9 package loads in the dedicated TestKit host");
        var first = kiln.Players.Join("First admin", steamId: 301, rights: PlayerPermissions.KickBan);
        var second = kiln.Players.Join("Second admin", steamId: 302, rights: PlayerPermissions.KickBan);
        var visitor = kiln.Players.Join("Visitor", steamId: 303);
        kiln.Step(3);
        ExerciseSettings(kiln, handle, first, second, visitor, configPath, modId, baselineReset);
        kiln.Unload(handle);
        Console.WriteLine("PASS 0.8 settings upgrade, server forms, independent drafts, atomic apply, reset/discard, presets, rarity, width rules and unload");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ExerciseSettings(KilnHarness kiln, ModHandle handle, FakePlayer first, FakePlayer second,
        FakePlayer visitor, string configPath, string modId, bool baselineReset)
    {
        var mod = handle.Instance;
        var type = mod.GetType();
        var config = type.GetField("_lootConfig", Instance)!.GetValue(mod)!;
        object? Read(string key) => Invoke(config, "Get", key);
        var drafts = (IDictionary)type.GetField("_settingDrafts", Instance)!.GetValue(mod)!;

        kiln.As(handle, () =>
        {
            Permissions.Register(modId + ".settings.edit", PermissionLevel.Admin, "Fixture settings permission");
            object Open(FakePlayer player)
            {
                var viewer = new ServerUiViewer(player.Entity, "Fixture", 0, 0, false);
                Validate((ServerPage)Invoke(mod, "OpenServerSettings", viewer)!);
                return drafts.Contains(player.Entity) ? drafts[player.Entity]! : null!;
            }

            var a = Open(first);
            var b = Open(second);
            Open(visitor);
            Require(!drafts.Contains(visitor.Entity), "ordinary guests cannot create settings drafts");
            Require(!ReferenceEquals(a, b), "administrators own separate drafts");
            Require((int)Read("animalProduceMultiplier")! == 1 && (int)Read("fruitTreeStorageMultiplier")! == 1 &&
                (int)Read("enemyDropMultiplier")! == 4, "0.8 file preserves old settings and defaults new settings to 1×");

            string? Action(object draft, string name, string?[]? values = null, Dictionary<string, string>? fields = null)
            {
                var page = draft.GetType().GetField("Page", Instance)!.GetValue(draft)!;
                var choices = (IDictionary)page.GetType().GetProperty("Actions")!.GetValue(page)!;
                var action = choices.Values.Cast<object>().SingleOrDefault(v => v.GetType().GetProperty("Name")!.GetValue(v) is string s && s == name)
                    ?? throw new InvalidOperationException($"No '{name}' action on {page.GetType().GetProperty("Area")!.GetValue(page)}.");
                var collects = (bool)action.GetType().GetProperty("Collect")!.GetValue(action)!;
                if (collects && Invoke(mod, "CollectEdits", draft, page, name,
                        (Func<string, string?>)(id => fields?.GetValueOrDefault(id) ??
                            (values is not null && id.StartsWith("input-") && int.TryParse(id.AsSpan(6), out int i) && i < values.Length ? values[i] : null)),
                        (Func<string, bool?>)(id => values is not null && id.StartsWith("input-") &&
                            int.TryParse(id.AsSpan(6), out int i) && i < values.Length && bool.TryParse(values[i], out bool b) ? b : null)) is string failed)
                    return failed;
                var notice = (string?)Invoke(mod, "RunSettingsAction", draft, action, false);
                var next = Invoke(mod, "RenderSettings", draft)!;
                draft.GetType().GetField("Page", Instance)!.SetValue(draft, next);
                Validate((ServerPage)next.GetType().GetProperty("Page")!.GetValue(next)!);
                return notice;
            }
            string Area(object draft) => (string)draft.GetType().GetField("Area", Instance)!.GetValue(draft)!;
            const string drops = "drops";
            string?[] Fish(string value) => [null, null, value, null];
            void Navigate(object draft, string destination)
            {
                while (Area(draft) != "home")
                {
                    var parent = baselineReset ? "home" : Area(draft) switch
                    {
                        "animals" or "fruit" => "production",
                        "chest" or "enemy" or "boss" => "quality",
                        _ => "home",
                    };
                    Action(draft, "area/" + parent);
                }
                if (destination is "chest" or "enemy" or "boss") Action(draft, "area/quality");
                if (destination is "animals" or "fruit") Action(draft, "area/production");
                Action(draft, "area/" + destination);
            }

            void Preset(object draft, string id, string scope = "All") =>
                Action(draft, "preview-preset", fields: new() { ["preset"] = id, ["scope"] = scope });

            if (baselineReset)
            {
                Navigate(a, "fishing"); Action(a, "apply", ["2"]);
                Navigate(b, "fishing"); Action(b, "apply", ["5"]);
                Action(a, "reset-setting");
                Action(a, "apply");
                Require((int)Read("fishingCatchMultiplier")! == 1, "reproduce dev.1 stale reset overwriting a newer save");
                Console.WriteLine("REPRODUCED dev.1 stale reset overwrote the 5× change with 1×.");
                return;
            }
            Navigate(a, drops); Action(a, "apply", Fish("2"));
            Navigate(b, drops); Action(b, "apply", Fish("5"));
            Action(a, "reset-area");
            var resetResult = Action(a, "apply");
            Require(resetResult!.Contains("changed on the host") && (int)Read("fishingCatchMultiplier")! == 5,
                "an old category reset cannot overwrite a newer save");
            Action(a, "discard");

            Navigate(a, "animals");
            Require(Action(a, "apply", ["2", "1", "1"])!.Contains("unavailable"), "unverified production cannot be applied from the UI");
            Action(a, "discard");
            var previewType = type.GetNestedType("ProductionPreview", BindingFlags.NonPublic)!;
            var kindType = type.Assembly.GetType("Embervale.LootMultipliers.ProductionKind")!;
            var previews = Array.CreateInstance(previewType, 2);
            previews.SetValue(Activator.CreateInstance(previewType, Enum.Parse(kindType, "FarmAnimal"), "Farm goat",
                new ProduceTemplate(Guid.NewGuid(), TimeSpan.FromMinutes(10), [new(new ItemId(8), 1, 8) { Stored = 37 }])), 0);
            previews.SetValue(Activator.CreateInstance(previewType, Enum.Parse(kindType, "FruitTree"), "Example fruit",
                new ProduceTemplate(Guid.NewGuid(), TimeSpan.FromMinutes(2), [new(new ItemId(9), 1, 0), new(new ItemId(10), 2, 6)])), 1);
            type.GetField("_productionPreviews", Instance)!.SetValue(mod, previews);
            ServerTableRow Preview(int[] values) => ((IEnumerable<ServerRow>)Invoke(mod, "ProductionPreviewRows", "animals", values, null)!)
                .OfType<ServerTableRow>().Single();
            Require(Preview([3, 5, 2]).Rows[3][2] == "36" && Preview([3, 5, 2]).Rows[4][2] == "36" &&
                Preview([3, 1, 1]).Rows[3][2] == "18" && Preview([3, 1, 1]).Rows[4][2] == "6",
                "preview separates collection rate from whole-batch accumulation");
            Require(Action(a, "apply", ["10", "1", "1"]) is { } capacity && capacity.Contains("Farm goat") && capacity.Contains("at least 2×") &&
                (int)Read("animalProduceMultiplier")! == 1, "impossible goat batch is refused with capacity guidance");
            Action(a, "discard");
            Action(a, "apply", ["8", "1", "1"]);
            Require((int)Read("animalProduceMultiplier")! == 8, "equal-capacity batch is structurally valid despite stored inventory");
            Navigate(a, "fruit");
            Require(Action(a, "apply", ["4", "1", "1"])!.Contains("capacity 6"), "one finite item blocks a multi-item refill even when another item is unlimited");
            Action(a, "discard");
            Navigate(a, "animals");
            Action(a, "apply", ["1", "1", "1"]);
            Require(Action(a, "area/production", ["11", "1", "1"])!.Contains("between") && (int)Read("animalProduceMultiplier")! == 1,
                "invalid 11× leaves file and draft intact");
            Action(a, "area/production", ["3", "5", "2"]);
            Navigate(b, drops);
            Action(b, "apply", Fish("8"));
            Require((int)Read("fishingCatchMultiplier")! == 8 && (int)Read("animalProduceMultiplier")! == 1,
                "separate admin apply does not commit another editor's production draft");
            Action(a, "apply");
            Require((int)Read("fishingCatchMultiplier")! == 8 && (int)Read("animalProduceMultiplier")! == 3 &&
                (int)Read("animalStorageMultiplier")! == 5 && (int)Read("animalProductionSpeedMultiplier")! == 2,
                "navigated draft commits all three values without overwriting a different admin's edit");
            Require(File.ReadAllText(configPath).Contains("// old configuration remains editable") &&
                File.ReadAllText(configPath).Contains("\"extra\":{\"keep\":true}"), "batch writes retain comments and unknown fields");

            Navigate(a, drops);
            Navigate(b, drops);
            Action(a, "apply", Fish("4"));
            Require(Action(b, "apply", Fish("7"))!.Contains("changed on the host") && (int)Read("fishingCatchMultiplier")! == 4,
                "stale same-field apply is refused");
            Action(b, "discard");
            Navigate(a, "animals");
            Action(a, "reset-area");
            Require((int)Read("animalProduceMultiplier")! == 3, "category reset is staged only");
            Action(a, "discard");
            Action(a, "apply");
            Require((int)Read("animalProduceMultiplier")! == 3, "discarded reset cannot change saved values");
            Action(a, "reset-area");
            Action(a, "apply");
            Require((int)Read("animalProduceMultiplier")! == 1 && (int)Read("fishingCatchMultiplier")! == 4,
                "applying category reset does not touch fishing");

            foreach (var (area, tiers) in new[] { ("chest", new[] { "wood", "silver", "gold", "shared" }),
                ("enemy", new[] { "weak", "regular", "tough", "elite" }), ("boss", new[] { "boss", "shared" }),
                ("bonus", new[] { "wood", "silver", "gold", "weak", "regular", "tough", "elite", "boss" }) })
                foreach (var tier in tiers)
                {
                    Navigate(a, area);
                    Action(a, "tier/" + tier);
                }
            Navigate(a, "boss");
            Action(a, "tier/shared");
            Require(Action(a, "custom", ["1", "1", "1", "0", "0"])!.Contains("total"), "an invalid custom distribution is refused");
            Require(Action(a, "balance", ["0", "0", "0", "0", "0"])!.Contains("nonzero"), "zero weights stay explicit");
            Action(a, "balance", ["1", "1", "1", "0", "0"]);
            Action(a, "apply");
            Require(((int[])Read("tierOdds.sharedGoldAndBoss")!).SequenceEqual([34, 33, 33, 0, 0]), "largest remainder with deterministic rarity-order ties");
            Action(a, "inherit");
            Action(a, "apply");
            Require(((int[])Read("tierOdds.sharedGoldAndBoss")!).Length == 0, "inheritance clears only the saved custom odds");

            void OpenTier(object draft, string area, string tier)
            { Navigate(draft, area); Action(draft, "tier/" + tier); }
            void StaleReset(string reset, string key, Action openA, Action editB)
            {
                openA(); editB();
                var current = Read(key);
                var bytes = File.ReadAllText(configPath);
                Action(a, reset);
                var result = Action(a, "apply");
                Require(result!.Contains("changed on the host") && bytes == File.ReadAllText(configPath) &&
                    Equals(current, Read(key)), $"stale {reset} keeps the newer {key} and refuses the whole write");
                Action(a, "discard");
            }
            OpenTier(a, "boss", "shared"); Action(a, "apply", ["60", "20", "10", "5", "5"]);
            StaleReset("inherit", "tierOdds.sharedGoldAndBoss", () => OpenTier(a, "boss", "shared"),
                () => { OpenTier(b, "boss", "shared"); Action(b, "apply", ["50", "20", "10", "10", "10"]); });
            OpenTier(a, "bonus", "gold"); Action(a, "apply", ["40", "3"]);
            StaleReset("reset-tier", "bonusRewards.goldChests", () => OpenTier(a, "bonus", "gold"),
                () => { OpenTier(b, "bonus", "gold"); Action(b, "apply", ["65", "4"]); });
            // An off-page advanced member is captured by the ordinary category page's reset snapshot.
            Navigate(a, "chest"); Action(a, "advanced"); Action(a, "apply", ["true", "8"]);
            StaleReset("reset-area", "hollowHallGoldChests.rareWeight", () => Navigate(a, "quality"),
                () => { Navigate(b, "chest"); Action(b, "advanced"); Action(b, "apply", ["true", "12"]); });
            StaleReset("reset-area", "hollowHallGoldChests.rareWeight",
                () => { Navigate(a, "chest"); Action(a, "advanced"); },
                () => { Navigate(b, "chest"); Action(b, "advanced"); Action(b, "apply", ["true", "14"]); });

            Navigate(a, "diagnostics");
            Navigate(a, drops); Action(a, "area/home", [null, "6"]);
            Navigate(a, "presets"); Preset(a, "farmer", "Production");
            Action(a, "area/presets");
            Preset(a, "farmer", "Production"); Action(a, "load-preset"); Action(a, "apply");
            Require((int)Read("wildlifeDropMultiplier")! == 6 && ((int[])Read("tierOdds.sharedGoldAndBoss")!)[0] == 50 &&
                ((int[])Read("bonusRewards.goldChests")!)[0] == 65 && (double)Read("hollowHallGoldChests.rareWeight")! == 14,
                "production scope and cancel preserve pending loot plus saved odds, bonus and legacy settings");
            Preset(a, "farmer", "Production");
            var noOpPage = a.GetType().GetField("Page", Instance)!.GetValue(a)!;
            Require(((ServerPage)noOpPage.GetType().GetProperty("Page")!.GetValue(noOpPage)!).Rows.OfType<ServerTextRow>()
                .Any(row => row.Text.Contains("No settings would change")), "unchanged preset scope is reported");
            Action(a, "area/presets");
            Preset(a, "abundance", "Drops");
            Navigate(b, drops); Action(b, "apply", Fish("3"));
            Action(a, "load-preset");
            var beforePreset = File.ReadAllText(configPath);
            Require(Action(a, "apply")!.Contains("fishingCatchMultiplier") && File.ReadAllText(configPath) == beforePreset,
                "stale preset rejects every scoped write atomically");
            Action(a, "discard"); Preset(a, "abundance", "Drops"); Action(a, "load-preset"); Action(a, "apply");
            Require((int)Read("fishingCatchMultiplier")! == 5 && (int)Read("animalProduceMultiplier")! == 3 &&
                ((int[])Read("bonusRewards.goldChests")!)[0] == 65 && (bool)Read("logDropQuantities")!, "drop scope preserves production, bonus and diagnostics");

            Navigate(a, "presets");
            Preset(a, "farmer");
            Action(a, "load-preset");
            Require((int)Read("fruitTreeProduceMultiplier")! == 3 && (int)Read("fishingCatchMultiplier")! == 5, "loading a preset does not save it");
            Action(a, "apply");
            Require((int)Read("fruitTreeProduceMultiplier")! == 3 && (int)Read("animalStorageMultiplier")! == 3 &&
                (int)Read("animalProductionSpeedMultiplier")! == 1 && (bool)Read("logDropQuantities")!, "Farmer keeps speed and diagnostics independent");
            Preset(a, "vanilla"); Action(a, "load-preset"); Action(a, "apply");
            Require(!(bool)Read("enabled")! && (int)Read("fruitTreeProduceMultiplier")! == 1 && !(bool)Read("bonusRewards.enabled")!, "Vanilla removes gameplay changes");
            Preset(a, "defaults"); Action(a, "load-preset"); Action(a, "apply");
            Require((bool)Read("enabled")! && (int)Read("chestQuality")! == 100, "ELM Defaults restores the original enhanced balance");

            var narrow = Array.CreateInstance(previewType, 1);
            narrow.SetValue(Activator.CreateInstance(previewType, Enum.Parse(kindType, "FarmAnimal"), "Test animal",
                new ProduceTemplate(Guid.NewGuid(), TimeSpan.FromMinutes(10), [new(new ItemId(8), 2, 1)])), 0);
            type.GetField("_productionPreviews", Instance)!.SetValue(mod, narrow);
            Preset(a, "farmer", "Production"); Action(a, "load-preset");
            Require(Action(a, "apply")!.Contains("Test animal") && (int)Read("animalProduceMultiplier")! == 1,
                "loading a production preset cannot bypass capacity validation");
            Action(a, "discard");

            VerifyPresets(type);
            Navigate(a, "mining");
            Navigate(b, "mining");
            Require(Action(a, "apply", ["11"])!.Contains("between") && (int)Read("mining.terrain")! == 1,
                "invalid mining multiplier is refused");
            Action(a, "mining-yields", [null, null, "3"]);
            var miningPage = a.GetType().GetField("Page", Instance)!.GetValue(a)!;
            var standardForm = (ServerPage)miningPage.GetType().GetProperty("Page")!.GetValue(miningPage)!;
            Require(standardForm.Rows.OfType<ServerChoiceRow>().Count() == 8 && standardForm.Rows.OfType<ServerTableRow>().Any(),
                "standard settings preserves dropdowns and effective-yield tables");
            Validate(standardForm);
            Action(a, "mining-yields", fields: new() { ["mining-group"] = "Metals" });
            miningPage = a.GetType().GetField("Page", Instance)!.GetValue(a)!;
            var projected = ((ServerPage)miningPage.GetType().GetProperty("Page")!.GetValue(miningPage)!).Rows
                .OfType<ServerTableRow>().Single();
            Require(projected.Rows.Any(row => row[0].StartsWith("Copper Ore") && row[1].StartsWith("2.67×") && row[2] == "Unavailable"),
                "copper projection remains distinct from an unavailable active catalog");
            Require(Action(a, "apply")!.Contains("Restart") && (int)Read("mining.metals")! == 3,
                "mining write saves with a restart notice");
            Require(Action(b, "apply", [null, null, "4"])!.Contains("changed on the host"),
                "same-group stale write is refused");
            Action(b, "discard");
            Navigate(b, "mining");
            Action(b, "apply", [null, "2"]);
            Require((int)Read("mining.metals")! == 3 && (int)Read("mining.stone")! == 2,
                "different mining groups commit independently");
            Navigate(a, drops);
            Action(a, "area/home", [null, "7"]);
            Navigate(a, "presets");
            Preset(a, "builder", "Mining");
            Action(a, "load-preset");
            Require(Action(a, "apply")!.Contains("Restart") && (int)Read("mining.stone")! == 5 &&
                (int)Read("mining.terrain")! == 3 && (int)Read("wildlifeDropMultiplier")! == 7 && (int)Read("fishingCatchMultiplier")! == 1,
                "Mining Only stages exactly mining settings and retains the independent drop draft");
            var access = type.GetMethod("AllowsRemoteSettings", Static)!;
            foreach (var authority in new[] { false, true })
                foreach (var inGame in new[] { false, true })
                    foreach (var permission in new[] { false, true })
                        Require((bool)access.Invoke(null, [authority, inGame, permission])! == (authority && inGame && permission),
                            "remote authorization requires an active authoritative host and permitted connected player");
            Console.WriteLine("PASS mining draft boundaries, restart notice, stale conflicts, scoped preset, and remote authorization");

            VerifyGraphicalEditor(mod, first.Entity, second.Entity, Read,
                () => { Navigate(b, "mining"); Action(b, "apply", [null, null, "6"]); });
            GraphicalLayoutFixture.Run(mod, configPath);
        });
        second.Leave();
        kiln.Step(3);
        Require(!drafts.Contains(second.Entity), "disconnect releases the administrator draft");
        var graphical = (IDictionary)type.GetField("_editorAuthorities", Instance)!.GetValue(mod)!;
        Require(!graphical.Contains(second.Entity), "disconnect releases the enhanced editor’s authority snapshot");
        var kind = Enum.Parse(type.Assembly.GetType("Embervale.LootMultipliers.ProductionKind")!, "FarmAnimal");
        var snapshot = new ProduceState(new EntityId(42), new Guid("39128716-8fed-4286-938f-bd2c557e4f4d"),
            TimeSpan.FromSeconds(200), TimeSpan.FromSeconds(75), [new(new ItemId(8), 2, 80) { Stored = 4 }]);
        var excluded = snapshot with { Template = Guid.Empty };
        var rows = (IReadOnlyList<string>[])type.GetMethod("LiveProductionRows", Static)!.Invoke(null, [new[] { snapshot, excluded }, kind])!;
        Require(rows.Length == 1 && rows[0][2] == "2" && rows[0][3] == "4 / 80" && rows[0][4] == "3 min 20 sec" && rows[0][5] == "1 min 15 sec",
            "live diagnostic uses runtime yield, stock, capacity and timing, excluding unknown producers");
        Console.WriteLine("PASS live production diagnostic readback and template filter");
        CheckProduction(type.Assembly);
        kiln.As(handle, () => CheckFileProduction(mod, config, configPath));
    }

    private static void VerifyGraphicalEditor(object mod, EntityId first, EntityId second, Func<string, object?> read,
        Action saveFromServerUi)
    {
        var type = mod.GetType();
        var commandType = type.GetNestedType("SettingsRequest", BindingFlags.NonPublic)!;
        var operationType = type.GetNestedType("SettingsOperation", BindingFlags.NonPublic)!;
        var itemType = type.GetNestedType("EditorChange", BindingFlags.NonPublic)!;
        var draftType = type.GetNestedType("EditorDraft", BindingFlags.NonPublic)!;
        var areaType = type.GetNestedType("EditorArea", BindingFlags.NonPublic)!;
        var exitType = type.GetNestedType("EditorExit", BindingFlags.NonPublic)!;
        long sequence = 0;

        object Request(EntityId actor, string operation, Guid token, params (string Key, object Value)[] edits)
        {
            var items = Array.CreateInstance(itemType, edits.Length);
            for (int i = 0; i < edits.Length; i++)
                items.SetValue(Activator.CreateInstance(itemType, edits[i].Key, JsonSerializer.SerializeToElement(edits[i].Value)), i);
            var command = Activator.CreateInstance(commandType, ++sequence, token, Enum.Parse(operationType, operation), items)!;
            return Invoke(mod, "HandleEditorRequest", actor, command)!;
        }

        object? Property(object item, string name) => item.GetType().GetProperty(name)!.GetValue(item);
        Guid Token(object snapshot) => (Guid)Property(snapshot, "Token")!;
        var firstSnapshot = Property(Request(first, "Read", Guid.Empty), "Snapshot")!;
        _ = Request(second, "Read", Guid.Empty);
        var json = JsonSerializer.Serialize(firstSnapshot, firstSnapshot.GetType());
        var decoded = JsonSerializer.Deserialize(json, firstSnapshot.GetType())!;
        Require(Token(decoded) == Token(firstSnapshot) && json.Length < 32768 &&
            ((Array)Property(decoded, "Producers")!).Length == 1 && (bool)Property(decoded, "MiningRestart")!,
            "enhanced protocol snapshot round trips producer data, authority session and saved mining status");
        var draft = Activator.CreateInstance(draftType, decoded)!;
        var value = draftType.GetMethod("Value")!.MakeGenericMethod(typeof(int));
        var stage = draftType.GetMethod("Stage")!;
        Require((int)value.Invoke(draft, ["wildlifeDropMultiplier"])! == 7 &&
            (string)Invoke(draft, "PresetName", true)! == "Custom profile", "overview model uses the host's saved values and recognizes Custom");
        var expectedAreas = new[] { "Overview", "Quality", "Rewards", "Drops", "Mining", "Production", "Presets", "Advanced" };
        Require(Enum.GetNames(areaType).SequenceEqual(expectedAreas), "all eight enhanced categories are ordered");
        var setting = type.GetMethod("FriendlySettingName", Static)!;
        var settingsFile = type.Assembly.GetType("Embervale.LootMultipliers.LootSettingsFile")!;
        var keys = (IEnumerable<string>)settingsFile.GetProperty("Keys", Static)!.GetValue(null)!;
        Require(keys.All(key => (string)setting.Invoke(null, [key])! != "Setting"), "every setting and advanced override has a player-facing control label");

        stage.Invoke(draft, ["enemyDropMultiplier", 3]);
        stage.Invoke(draft, ["mining.metals", 7]);
        type.GetField("_editorDraft", Instance)!.SetValue(mod, draft);
        foreach (string area in expectedAreas) Invoke(mod, "OpenEditorArea", Enum.Parse(areaType, area));
        Invoke(mod, "NavigateEditorParent");
        Require(type.GetField("_editorArea", Instance)!.GetValue(mod)!.ToString() == "Overview" &&
            (int)value.Invoke(draft, ["enemyDropMultiplier"])! == 3 && (int)read("enemyDropMultiplier")! != 3,
            "navigation preserves local draft without writing host settings");
        foreach (string exit in new[] { "Cancel", "Close", "Refresh" })
        {
            Invoke(mod, "AskEditorExit", Enum.Parse(exitType, exit));
            Require(type.GetField("_editorConfirmation", Instance)!.GetValue(mod)!.ToString() == exit &&
                (bool)Property(draft, "Dirty")!, "destructive editor action asks before replacing drafts");
        }

        stage.Invoke(draft, ["tierOdds.silverChests", new[] { 10, 10, 10, 10, 10 }]);
        Require(((string)Invoke(draft, "BlockingValidation")!).Contains("100%"), "invalid rarity draft blocks Apply");
        stage.Invoke(draft, ["tierOdds.silverChests", Array.Empty<int>()]);
        var numeric = type.GetMethod("TryEditorNumber", Static)!;
        bool Accept(string text, bool whole) => (bool)numeric.Invoke(null, [text, 1, 10, whole, 0])!;
        Require(Accept("1", true) && Accept("10", true) && !Accept("11", true) && !Accept("1.5", true) &&
            Accept("1.5", false) && !Accept("Infinity", false), "numeric entry honors boundaries and precision");

        saveFromServerUi();
        var stale = Request(first, "Apply", Token(decoded), ("mining.metals", 2), ("fishingCatchMultiplier", 8));
        Require((bool)Property(stale, "Refused")! && (int)read("mining.metals")! == 6 && (int)read("fishingCatchMultiplier")! == 1,
            "a newer ServerUi edit rejects the entire conflicting enhanced transaction");
        var fresh = Property(Request(first, "Read", Guid.Empty), "Snapshot")!;
        var invalid = Request(first, "Apply", Token(fresh), ("fake.permission", true));
        Require((bool)Property(invalid, "Refused")!, "unknown fields are refused");
        var apply = Request(first, "Apply", Token(fresh), ("fishingCatchMultiplier", 4), ("chestQuality", 125));
        Require(!(bool)Property(apply, "Refused")! && (int)read("fishingCatchMultiplier")! == 4 && (int)read("chestQuality")! == 125,
            "fresh enhanced Apply uses the same authoritative atomic writer");
        Require((bool)Property(Request(first, "Apply", Token(fresh), ("chestQuality", 105)), "Refused")!,
            "a successful apply rotates the token and refuses a replay");

        var ordering = type.GetMethod("CanAcceptEditorReply", Static)!;
        Require((bool)ordering.Invoke(null, [4L, 4L, true])! && !(bool)ordering.Invoke(null, [4L, 3L, true])! &&
            !(bool)ordering.Invoke(null, [4L, 4L, false])!, "outdated and timed-out responses cannot replace a view");
        var throttle = type.GetMethod("CountEditorRequests", Static)!;
        Require(((ValueTuple<long, int>)throttle.Invoke(null, [1200L, 1199L, 1])!).Item2 == 2 &&
            ((ValueTuple<long, int>)throttle.Invoke(null, [2200L, 1199L, 9])!).Item2 == 1,
            "rapid legitimate requests fit the burst while the limit recovers");
        Invoke(mod, "ResetEditorView");
        Console.WriteLine("PASS enhanced authority snapshot and wire round trip, all category labels, guarded exits, local drafts, bounds, stale conflicts, token replay and request ordering");

    }

    private static void Validate(ServerPage page)
    {
        Require(page.Rows.Count <= 200, "Kiln server row limit");
        var ids = page.Rows.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
        Require(ids.Count == page.Rows.Count && ids.All(id => id.Length <= 64), "page IDs are unique and bounded");
        Require(page.Rows.OfType<ServerButtonRow>().All(button => button.Sends.All(ids.Contains)), "all submitted fields exist on the current page");
    }

    private static void VerifyPresets(Type type)
    {
        var presets = (Array)type.GetField("GameplayPresets", Static)!.GetValue(null)!;
        var scope = Enum.Parse(type.GetNestedType("PresetScope", BindingFlags.NonPublic)!, "All");
        var defaults = type.Assembly.GetType("Embervale.LootMultipliers.LootSettingsFile")!.GetMethod("Default", Static)!;
        var amounts = new[] { "enemyDropMultiplier", "wildlifeDropMultiplier", "fishingCatchMultiplier", "beehiveDropMultiplier",
            "animalProduceMultiplier", "animalStorageMultiplier", "fruitTreeProduceMultiplier", "fruitTreeStorageMultiplier" };
        var expected = new Dictionary<string, (string Key, object Value)[]>
        {
            ["defaults"] = [], ["builder"] = [], ["vanilla"] = [("enabled", false)], ["vanilla-plus"] = [(amounts[0], 2), (amounts[1], 2)],
            ["balanced"] = amounts.Select(key => (key, (object)2)).ToArray(), ["abundance"] = amounts.Select(key => (key, (object)5)).ToArray(),
            ["farmer"] = amounts.Skip(4).Select(key => (key, (object)3)).ToArray(),
            ["adventurer"] = [("chestQuality", 150), ("enemyQuality", 150), ("bossQuality", 150), (amounts[0], 2)],
        };
        Require(presets.Length == expected.Count, "eight gameplay presets");
        string[] groups = ["terrain", "stone", "metals", "minerals", "gems", "crafting", "essence"];
        var mining = new Dictionary<string, int[]>
        {
            ["vanilla-plus"] = [1, 1, 2, 2, 1, 1, 1],
            ["balanced"] = [1, 2, 2, 2, 2, 2, 1],
            ["builder"] = [3, 5, 3, 3, 1, 3, 1],
            ["abundance"] = [3, 5, 5, 5, 5, 5, 3],
        };
        foreach (var preset in presets)
        {
            var id = (string)preset!.GetType().GetProperty("Id")!.GetValue(preset)!;
            var nonDefault = expected[id].ToDictionary(x => x.Key, x => x.Value);
            if (mining.TryGetValue(id, out var miningValues))
                for (int i = 0; i < groups.Length; i++) nonDefault["mining." + groups[i]] = miningValues[i];
            var values = (Dictionary<string, object>)type.GetMethod("PresetValues", Static)!.Invoke(null, [preset, scope])!;
            Require(!values.ContainsKey("logDropQuantities") && nonDefault.Keys.All(values.ContainsKey), "preset preserves diagnostics and contains its expected changes");
            foreach (var (key, value) in values)
            {
                var wanted = nonDefault.TryGetValue(key, out var chosen) ? chosen : defaults.Invoke(null, [key]);
                Require(value is int[] array && wanted is int[] original ? array.SequenceEqual(original) : Equals(value, wanted),
                    $"{id} retains the established value of {key}");
            }
        }
    }

    private static void CheckProduction(Assembly mod)
    {
        var list = (Array)mod.GetType("Embervale.LootMultipliers.ProductionTemplates", true)!.GetField("Known", Static)!.GetValue(null)!;
        var supported = list.Cast<System.Runtime.CompilerServices.ITuple>().ToDictionary(item => (Guid)item[0]!, item => item[2]!.ToString());
        Require(supported.Values.Count(kind => kind == "FarmAnimal") == 8 && supported.Values.Count(kind => kind == "FruitTree") == 5 &&
            supported[new("39128716-8fed-4286-938f-bd2c557e4f4d")] == "FarmAnimal" &&
            supported[new("133919d1-e838-4fbc-b2dc-6d3dafefd21f")] == "FruitTree" &&
            supported[new("7105ee61-f16b-46e1-a315-dbacc971ca18")] == "FruitTree", "verified farm and fruit GUIDs classify");
        foreach (var id in new Guid[] { new("1a2d46a7-cdc5-4592-829e-c13ebf0e14ae"), new("52b5fdd0-bf11-473d-b935-10df558b7b5f"),
            new("bc7fb3d7-49c3-419c-9792-d2dee912929e"), new("b047f8b4-7970-4e49-bf8f-636bf13eb0d5"), Guid.Empty })
            Require(!supported.ContainsKey(id), "wild, test, unfinished and unclassified producer exclusions");

        var factors = mod.GetType("Embervale.LootMultipliers.ProductionFactors", true)!;
        var layers = Activator.CreateInstance(mod.GetType("Embervale.LootMultipliers.ProductionLayers", true)!)!;
        object Factors(int y, int c, int s) => Activator.CreateInstance(factors, y, c, s)!;
        var goat = Guid.NewGuid();
        var item = new ProduceItem(new ItemId(8), 1, 8) { Stored = 37 };
        var original = new ProduceTemplate(goat, TimeSpan.FromSeconds(600), [item]);
        ProduceTemplate? own = null;
        var other = original;
        int applications = 0;
        bool available = true, refuseReset = false, partialFailure = false;
        Func<Guid, ProduceTemplate?> read = _ => available ? own ?? other : null;
        Func<Guid, bool> reset = _ => { if (refuseReset) return false; var edited = own is not null; own = null; return edited; };
        void Write(ProduceTemplate basis, object factor)
        {
            var (yield, max) = ((int?, int?))Invoke(factor, "Adjust", basis.Items[0])!;
            own = basis with { Cycle = (TimeSpan)Invoke(factor, "Interval", basis.Cycle)!,
                Items = [basis.Items[0] with { PerCycle = yield ?? basis.Items[0].PerCycle, Max = max ?? basis.Items[0].Max }] };
            applications++;
            if (partialFailure) throw new InvalidOperationException("fixture partial write");
        }
        var write = WriteDelegate(factors, Write);
        void Apply(int y, int c, int s) => Invoke(layers, "Update", goat, Factors(y, c, s), read, reset, write);

        Apply(1, 1, 1);
        Require(applications == 0, "1× makes no writes");
        Apply(3, 5, 2); Apply(3, 5, 2);
        Require(applications == 1 && own is { Cycle.TotalSeconds: 300 } && own.Items[0].PerCycle == 3 && own.Items[0].Max == 40,
            "3× yield, 5× storage and 2× speed apply idempotently");
        var hourly = (long)factors.GetMethod("Hourly", Static)!.Invoke(null, [3, 40, TimeSpan.FromSeconds(300)])!;
        Require(hourly == 36, "goat hourly projection from empty");
        other = original with { Items = [item with { Max = 10 }] };
        Apply(5, 1, 1);
        Require(own is not null && own.Items[0].PerCycle == 5 && own.Items[0].Max == 10 && own.Items[0].Stored == 37,
            "changing quantity reads underneath the old layer, preserving other capacity and existing stock");
        Apply(1, 1, 1);
        Require(own is null && other.Items[0].Max == 10, "reset reveals the unrelated mod layer");
        Apply(10, 10, 10);
        Invoke(layers, "Clear", reset);
        Require(own is null, "lifecycle cleanup removes owned writes");
        Apply(3, 2, 1);
        available = false;
        Apply(5, 2, 1);
        Require(own!.Items[0].PerCycle == 3, "missing template data does not start a new layer");
        available = true;
        refuseReset = true;
        void Refused(Action action)
        {
            try { action(); }
            catch (TargetInvocationException e) when (e.InnerException is InvalidOperationException) { return; }
            throw new InvalidOperationException("Expected layer update to fail safely");
        }
        Refused(() => Apply(5, 2, 1));
        Require(own!.Items[0].PerCycle == 3, "failed reset keeps the existing layer and does not compound it");
        refuseReset = false;
        Apply(5, 2, 1);
        Require(own!.Items[0].PerCycle == 5, "recovery applies from the unmodified base");
        own = null;
        Apply(5, 2, 1);
        Require(own!.Items[0].PerCycle == 5, "a lost layer is reconciled even when factors are unchanged");
        partialFailure = true;
        Refused(() => Apply(4, 2, 1));
        Require(own is null, "failure after a partial write withdraws the attempted layer");
        partialFailure = false;
        Invoke(layers, "Clear", reset);
        Apply(2, 1, 1);
        Require(own!.Items[0].PerCycle == 2 && own.Items[0].Max == 10, "world reinitialization uses underlying values");

        var extreme = Factors(10, 10, 10);
        var cap = ((int?, int?))Invoke(extreme, "Adjust", new ProduceItem(new ItemId(9), int.MaxValue, 0))!;
        Require(cap.Item1 == int.MaxValue && cap.Item2 is null && (TimeSpan)Invoke(extreme, "Interval", TimeSpan.FromTicks(1))! == TimeSpan.FromTicks(1),
            "saturated quantity, unlimited storage and positive cycle floor");
        Console.WriteLine("PASS production template scope, identity, repeat/change/reset, independent fields, capacity and preview overflow, unrelated layer and stock preservation");
    }

    private static void CheckFileProduction(object mod, object config, string path)
    {
        var goat = new Guid("39128716-8fed-4286-938f-bd2c557e4f4d");
        var fruit = new Guid("133919d1-e838-4fbc-b2dc-6d3dafefd21f");
        var baseline = new Dictionary<Guid, ProduceTemplate>
        {
            [goat] = new(goat, TimeSpan.FromMinutes(10), [new(new ItemId(8), 1, 8) { Stored = 37 }]),
            [fruit] = new(fruit, TimeSpan.FromMinutes(2), [new(new ItemId(9), 1, 0)]),
        };
        var owned = new Dictionary<Guid, ProduceTemplate>();
        Func<Guid, ProduceTemplate?> read = id => baseline.ContainsKey(id) ? owned.GetValueOrDefault(id) ?? baseline[id] : null;
        Func<Guid, bool> reset = owned.Remove;
        var write = WriteDelegate(mod.GetType().Assembly.GetType("Embervale.LootMultipliers.ProductionFactors", true)!, (basis, factor) =>
        {
            var (yield, max) = ((int?, int?))Invoke(factor, "Adjust", basis.Items[0])!;
            owned[basis.Template] = basis with { Cycle = (TimeSpan)Invoke(factor, "Interval", basis.Cycle)!,
                Items = [basis.Items[0] with { PerCycle = yield ?? basis.Items[0].PerCycle, Max = max ?? basis.Items[0].Max }] };
        });
        long now = 1_000_000;
        void Survey(bool available = true) => Invoke(mod, "ReconcileProduction", now += 46_000, available, read, reset, write);
        void Edit(int animal, int storage)
        {
            var json = $$"""{"animalProduceMultiplier":{{animal}},"animalStorageMultiplier":{{storage}},"fruitTreeProduceMultiplier":3,"enemyDropMultiplier":7}""";
            File.WriteAllText(path, json);
            Invoke(config, "Load", false);
            Survey();
            Require(File.ReadAllText(path) == json && (int)Invoke(config, "Get", "animalProduceMultiplier")! == animal &&
                (int)Invoke(config, "Get", "enemyDropMultiplier")! == 7, "runtime fallback leaves JSON and unrelated values intact");
        }

        Edit(10, 1);
        Require(!owned.ContainsKey(goat) && owned[fruit].Items[0].PerCycle == 3 && owned[fruit].Items[0].Max == 0,
            "invalid startup animal factors leave native production while unlimited fruit remains active");
        Edit(3, 1);
        Edit(10, 1);
        Require(owned[goat].Items[0].PerCycle == 3 && owned[goat].Items[0].Stored == 37,
            "invalid live edit keeps the previously safe batch and existing inventory");
        Edit(10, 2);
        Require(owned[goat].Items[0].PerCycle == 10 && owned[goat].Items[0].Max == 16, "valid file correction restores the requested production");
        Survey(available: false);
        owned.Remove(goat);
        Survey();
        Require(owned[goat].Items[0].PerCycle == 10, "capability recovery restores missing owner layer without compounding");
        Edit(1, 1);
        Require(!owned.ContainsKey(goat) && owned.ContainsKey(fruit), "1× clears the animal layer and keeps fruit active");
        Console.WriteLine("PASS file-loaded capacity fallback, category isolation, recovery, unlimited storage and inventory preservation");
    }

    private static Delegate WriteDelegate(Type factors, Action<ProduceTemplate, object> write)
    {
        var templateParam = Expression.Parameter(typeof(ProduceTemplate));
        var factorsParam = Expression.Parameter(factors);
        return Expression.Lambda(typeof(Action<,>).MakeGenericType(typeof(ProduceTemplate), factors),
            Expression.Invoke(Expression.Constant(write), templateParam, Expression.Convert(factorsParam, typeof(object))),
            templateParam, factorsParam).Compile();
    }

    private static object? Invoke(object instance, string member, params object?[] args) =>
        instance.GetType().GetMethod(member, Instance)!.Invoke(instance, args);

    private static void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
    }
}
