using System.Reflection;
using Embervale.RisingThreat;
using Kiln;

internal static class ServerSettingsChecks
{
    private static readonly Assembly Blocks = typeof(ServerPage).Assembly;
    private static readonly Type Wire = Blocks.GetType("Kiln.ServerUiWire", throwOnError: true)!;
    private static readonly Type Plan = Blocks.GetType("Kiln.ServerUiPagePlan", throwOnError: true)!;
    private static readonly MethodInfo Compile = Plan.GetMethod("Of", BindingFlags.Public | BindingFlags.Static)!;

    public static void Run(Action<bool, string> check)
    {
        void Equal<T>(T expected, T actual, string label) =>
            check(EqualityComparer<T>.Default.Equals(expected, actual), $"{label}: expected {expected}, got {actual}");

        bool reproduced = false;
        try
        {
            ValidateFrameworkPage(new ServerPage([new ServerButtonRow { Id = "p1-Scaling", Label = "Scaling" }]));
        }
        catch (TargetInvocationException error) when (error.InnerException is ArgumentException invalid &&
            invalid.Message.Contains("p1-Scaling", StringComparison.Ordinal) &&
            invalid.Message.Contains("is not a row id", StringComparison.Ordinal))
        {
            reproduced = true;
        }
        Equal(true, reproduced, "framework rejects the original production row ID");

        string path = Path.Combine(Path.GetTempPath(), $"rising-threat-native-{Guid.NewGuid():N}.json");
        var file = new ThreatSettingsFile(path);
        var admin = new ServerUiViewer(new EntityId(11), "Admin", 11, 11, false);
        var second = new ServerUiViewer(new EntityId(12), "Second admin", 12, 12, false);
        var guest = new ServerUiViewer(new EntityId(13), "Guest", 13, 13, false);
        var host = new ServerUiViewer(new EntityId(1), "Local host", 0, 0, true);
        var allowed = new HashSet<EntityId> { admin.Player, second.Player };
        long now = 1_000;
        var live = new ServerSettingsStatus(6, true, false, 2, 27, 21, 16, 13, 2, 34, 1, 7, 0, 0, 3);
        int refreshed = 0;
        bool forceRefresh = false;
        var editor = new ServerSettingsEditor(file,
            viewer => SettingsDraft.CanEdit(!viewer.Player.IsNone, viewer.Hosted, allowed.Contains(viewer.Player)),
            () => live, force => { refreshed++; forceRefresh = force; file.Refresh(force); }, () => now);
        int widestPage = 0;
        int largestPayload = 0;
        var tested = new HashSet<string>(StringComparer.Ordinal);
        ServerPage Verify(ServerPage page, string name)
        {
            int bytes = ValidateFrameworkPage(page);
            widestPage = Math.Max(page.Rows.Count, widestPage);
            largestPayload = Math.Max(bytes, largestPayload);
            Equal(true, bytes > 0, name + " passes Kiln's page compiler and wire limit");
            tested.Add(name.Split(' ')[0]);
            return page;
        }
        ServerUiReply Click(ServerUiViewer viewer, ServerPage page, string label,
            Dictionary<string, string>? edits = null, string? omit = null)
        {
            var button = page.Rows.OfType<ServerButtonRow>().Single(row => row.Label == label);
            return editor.Submit(Submission(viewer, page, button, edits, omit));
        }
        ServerPage Go(ServerUiViewer viewer, ServerPage page, string label,
            Dictionary<string, string>? edits = null)
        {
            var reply = Click(viewer, page, label, edits);
            Equal(true, reply.Ok, label + " accepted");
            return Verify(reply.Page ?? throw new InvalidOperationException(label + " needs a page"), label + " reply");
        }

        try
        {
            var main = Verify(editor.Open(admin), "Overview initial");
            var overview = main.Rows.OfType<ServerTableRow>().Single(row => row.Id == "world");
            Equal("Flame|Target|Range|Elite|Boss|Radius", string.Join("|", overview.Columns), "compact overview labels");
            Equal("Flame|Ordinary|Elite|Boss", string.Join("|", main.Rows.OfType<ServerTableRow>()
                .Single(row => row.Id == "progression").Columns), "progression preview labels");
            Equal("6|28|26–28|28|28|80 m", string.Join("|", overview.Rows.Single()), "authoritative Flame 6 overview");
            Equal("Enemies|Variation|Diagnostics|Reset Defaults|Save|Refresh|Cancel",
                string.Join("|", main.Rows.OfType<ServerButtonRow>().Select(row => row.Label)), "four-page root navigation");
            Equal(7, main.Rows.Count(row => row is ServerChoiceRow or ServerToggleRow or ServerFieldRow), "overview and scaling share a page");
            Equal(true, main.Rows.OfType<ServerButtonRow>().Single(row => row.Label == "Reset Defaults").Confirm is { Length: > 0 },
                "reset requests native confirmation");
            var secondMain = Verify(editor.Open(second), "Overview second administrator");
            var denied = Verify(editor.Open(guest), "Denied guest");
            Equal(0, denied.Rows.OfType<ServerButtonRow>().Count(), "unauthorized viewer gets no actions");
            Equal(true, editor.Open(host).Rows.OfType<ServerButtonRow>().Any(), "local host uses the same editor");
            Equal(false, Click(guest, main, "Save").Ok, "forged guest action denied");
            allowed.Remove(admin.Player);
            Equal(false, Click(admin, main, "Save").Ok, "permissions rechecked at submission");
            allowed.Add(admin.Player);

            var oldOverview = main;
            var enemy = Go(admin, main, "Enemies", new()
            {
                ["enabled"] = "false", ["weaker"] = "false", ["higher"] = "true",
                ["per-flame"] = "6", ["offset"] = "-3", ["maximum"] = "50", ["radius"] = "97",
            });
            Equal(12, enemy.Rows.Count(row => row is ServerToggleRow or ServerChoiceRow), "all enemy controls accessible");
            Equal("Ordinary|Elite|Boss", string.Join("|", enemy.Rows.OfType<ServerTableRow>().Single().Columns), "rank preview labels");
            Equal(false, Click(admin, oldOverview, "Save").Ok, "previous page action rejected");
            enemy = editor.Open(admin);
            main = Go(admin, enemy, "Back", new()
            {
                ["fell"] = "false", ["scavengers"] = "false", ["vukah"] = "false", ["wildlife"] = "false",
                ["other"] = "false", ["dungeon"] = "false", ["summons"] = "false", ["elite"] = "false", ["boss"] = "false",
                ["elite-offset"] = "3", ["boss-offset"] = "-2", ["lower-boss"] = "true",
            });
            Equal("97", main.Rows.OfType<ServerFieldRow>().Single(row => row.Id == "radius").Value, "numeric draft persists across pages");
            Equal("80 m", main.Rows.OfType<ServerTableRow>().Single(row => row.Id == "world").Rows.Single()[5], "active radius remains saved");
            var draftRow = main.Rows.OfType<ServerTableRow>().Single(row => row.Id == "progression")
                .Rows.Single(row => row[0] == "6 (current)");
            Equal("31–33", draftRow[1], "draft progression uses the gameplay formula");
            Equal("Off", draftRow[2], "draft preview reflects the elite switch");
            var variation = Go(admin, main, "Variation");
            Equal(6, variation.Rows.Count(row => row is ServerToggleRow or ServerFieldRow or ServerChoiceRow), "all variation controls accessible");
            main = Go(admin, variation, "Back", new()
            {
                ["variation"] = "false", ["chance"] = "37", ["below"] = "4", ["above"] = "2",
                ["vary-elite"] = "true", ["vary-boss"] = "true",
            });
            Equal("33", main.Rows.OfType<ServerTableRow>().Single(row => row.Id == "progression")
                .Rows.Single(row => row[0] == "6 (current)")[1], "preview updates with staged variation");
            var diagnostics = Go(admin, main, "Diagnostics");
            int previousRefreshes = refreshed;
            diagnostics = Go(admin, diagnostics, "Refresh", new() { ["diagnostics"] = "true" });
            Equal(previousRefreshes + 1, refreshed, "refresh requests authoritative status");
            Equal(true, forceRefresh, "manual refresh forces a fresh read of the configuration");
            Equal(true, diagnostics.Rows.OfType<ServerToggleRow>().Single().Value, "refresh preserves an unsaved edit");
            Equal(false, File.Exists(path), "navigation and refresh leave the config file alone");

            var previousRevision = file.Revision;
            var save = Click(admin, diagnostics, "Save");
            Equal(true, save.Ok, "save succeeds");
            Equal(previousRevision + 1, file.Revision, "one authoritative save revision");
            Equal<string?>(null, save.Message, "successful save has no duplicate reply message");
            var savedPage = Verify(save.Page!, "Diagnostics saved");
            Equal<string?>(null, savedPage.Notice, "save feedback is only in the styled row");
            Equal(ServerTextStyle.Success, savedPage.Rows.OfType<ServerTextRow>()
                .Single(row => row.Text == "Settings saved.").Style, "exactly one styled success row");
            var afterSave = Go(admin, savedPage, "Refresh");
            Equal(false, afterSave.Rows.OfType<ServerTextRow>().Any(row => row.Id == "saved"), "next action clears previous save feedback");
            var expected = new ThreatSettings
            {
                Enabled = false, ScaleWeakerEnemies = false, ScaleHigherEnemies = true, LevelsPerFlame = 6, TargetLevelOffset = -3,
                MaximumScalingTarget = 50, DetectionRadius = 97, ScaleFell = false, ScaleScavengers = false, ScaleVukah = false,
                ScaleHostileWildlife = false, ScaleOtherHostiles = false, ScaleDungeonEnemies = false, ScaleHostileSummons = false, ScaleEliteEnemies = false,
                ScaleBosses = false, EliteLevelOffset = 3, BossLevelOffset = -2, LowerBosses = true, EnableLevelVariation = false,
                VariationChance = 37, MaximumLevelsBelow = 4, MaximumLevelsAbove = 2, VaryEliteLevels = true, VaryBossLevels = true,
                EnableDiagnostics = true,
            };
            Equal(expected, file.Value, "every editable setting submits with its chosen value");
            var reopen = new ThreatSettingsFile(path);
            reopen.Refresh();
            Equal(expected, reopen.Value, "every setting round-trips through the actual server config");
            Equal(false, Click(second, secondMain, "Save", new() { ["radius"] = "115" }).Ok, "stale editor cannot overwrite saved settings");
            Equal(expected, file.Value, "stale editor leaves the saved file alone");
            var current = Go(second, editor.Open(second), "Cancel");
            Equal("97", current.Rows.OfType<ServerFieldRow>().Single(row => row.Id == "radius").Value, "cancel reloads saved settings");
            var beforeReset = File.ReadAllText(path);
            current = Go(second, current, "Reset Defaults");
            Equal("80", current.Rows.OfType<ServerFieldRow>().Single(row => row.Id == "radius").Value, "reset stages defaults");
            Equal(beforeReset, File.ReadAllText(path), "reset needs a separate save");
            var invalid = Click(second, current, "Save", new() { ["radius"] = "121" });
            Equal(false, invalid.Ok, "out-of-range number rejected");
            current = Verify(invalid.Page!, "Invalid number response");
            invalid = Click(second, current, "Save", new() { ["maximum"] = "999" });
            Equal(false, invalid.Ok, "unknown choice rejected");
            current = Verify(invalid.Page!, "Invalid choice response");
            invalid = Click(second, current, "Save", omit: "enabled");
            Equal(false, invalid.Ok, "missing submission control rejected");
            Equal(expected, file.Value, "invalid input does not modify the saved file");

            editor.Forget(second.Player);
            var forgotten = Click(second, invalid.Page!, "Save");
            Equal(false, forgotten.Ok, "disconnected player's old action cannot apply");
            Equal("97", Verify(forgotten.Page!, "Reconnect fresh Overview").Rows.OfType<ServerFieldRow>()
                .Single(row => row.Id == "radius").Value, "reconnect discards an abandoned draft");
            current = editor.Open(second);
            now += 300_001;
            Equal(false, Click(second, current, "Save").Ok, "expired draft refuses old actions");

            live = live with { Flame = null, Ready = false, Players = null };
            var unknown = Verify(editor.Open(guest with { Hosted = true }), "Overview unavailable world");
            Equal("—", unknown.Rows.OfType<ServerTableRow>().Single(row => row.Id == "world").Rows.Single()[0], "unknown Flame displayed safely");
            File.WriteAllText(path, """{"detectionRadius":121}""");
            file.Refresh(force: true);
            Verify(editor.Open(host), "Overview invalid file state");
            Equal(expected, file.Value, "invalid external edit retains last valid config");
            Console.WriteLine($"Native UI compiler and envelope checks: {tested.Count} states, up to {widestPage} rows, " +
                $"{largestPayload} wire bytes ({typeof(ServerPage).Assembly.GetName().Version}).");
        }
        finally { File.Delete(path); }
    }

    private static ServerUiSubmit Submission(ServerUiViewer viewer, ServerPage page, ServerButtonRow button,
        Dictionary<string, string>? edits, string? omit)
    {
        var texts = new Dictionary<string, string>();
        var toggles = new Dictionary<string, bool>();
        foreach (var id in button.Sends)
        {
            if (id == omit) continue;
            var row = page.Rows.Single(r => r.Id == id);
            string? edit = edits?.GetValueOrDefault(id);
            if (row is ServerToggleRow toggle) toggles.Add(id, edit is null ? toggle.Value : bool.Parse(edit));
            else if (row is ServerChoiceRow choice) texts.Add(id, edit ?? choice.Value!);
            else if (row is ServerFieldRow field) texts.Add(id, edit ?? field.Value!);
            else throw new InvalidOperationException($"Unexpected input {id}.");
        }
        var ctor = typeof(ServerUiSubmit).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(candidate => candidate.GetParameters().Length == 6);
        return (ServerUiSubmit)ctor.Invoke([viewer, "settings", button.Id, texts, toggles,
            Activator.CreateInstance(ctor.GetParameters()[5].ParameterType)!]);
    }

    private static int ValidateFrameworkPage(ServerPage page)
    {
        // The same compiler and serialization path used by ServerUiHost.Build.
        var compiled = Compile.Invoke(null, [page])!;
        var rows = Plan.GetProperty("Rows")!.GetValue(compiled);
        var bodyType = Wire.GetNestedType("PageBody", BindingFlags.NonPublic)!;
        var messageType = Wire.GetNestedType("Page", BindingFlags.NonPublic)!;
        var body = Activator.CreateInstance(bodyType, page.Notice, rows);
        var message = Activator.CreateInstance(messageType, new string('a', 32), "embervale-rising-threat/settings",
            "18446744073709551615", body, false, null);
        var encode = Wire.GetMethod("Encode", BindingFlags.Static | BindingFlags.Public)!.MakeGenericMethod(messageType);
        var bytes = (byte[])encode.Invoke(null, [message])!;
        int limit = (int)Wire.GetField("MaxChannelBytes")!.GetRawConstantValue()! - 64;
        if (bytes.Length > limit) throw new InvalidOperationException($"Framework page exceeds its wire limit ({bytes.Length}/{limit}).");
        return bytes.Length;
    }
}
