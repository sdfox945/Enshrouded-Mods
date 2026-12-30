using System.Text.Json;
using Embervale.RisingThreat;

internal static class SettingsReliabilityChecks
{
    public static void Run(Action<bool, string> check)
    {
        var root = Directory.CreateTempSubdirectory("rising-threat-settings-");
        try
        {
            Configuration(root, check);
            Registration(check);
        }
        finally { root.Delete(recursive: true); }
    }

    private static void Configuration(DirectoryInfo root, Action<bool, string> check)
    {
        const string name = "embervale-rising-threat-server.json";
        var defaults = new ThreatSettings();
        var variant = defaults with
        {
            EliteLevelOffset = 1, BossLevelOffset = 2, MaximumLevelsAbove = 2, VaryEliteLevels = true, VaryBossLevels = true,
        };
        int flame6 = variant.Target(6)!.Value;
        check(flame6 == 28 && ThreatPolicy.Preview(defaults, flame6, EnemyRank.Ordinary) == (26, 28) &&
            ThreatPolicy.Preview(defaults, flame6, EnemyRank.Elite) == (28, 28) &&
            ThreatPolicy.Preview(defaults, flame6, EnemyRank.Boss) == (28, 28), "shipped Flame 6 preview");
        check(ThreatPolicy.Preview(variant, flame6, EnemyRank.Ordinary) == (26, 30) &&
            ThreatPolicy.Preview(variant, flame6, EnemyRank.Elite) == (27, 31) &&
            ThreatPolicy.Preview(variant, flame6, EnemyRank.Boss) == (28, 32), "custom Flame 6 preview");

        using var example = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "embervale-rising-threat-server.example.json")));
        var exampleFields = Fields(example);
        var guestPath = Path.Combine(root.FullName, "guest", name);
        new ThreatSettingsFile(guestPath).Refresh();
        check(!File.Exists(guestPath), "ordinary config reads never create an authority file");

        foreach (var authority in new[] { "solo", "hosted", "dedicated" })
        {
            var folder = Path.Combine(root.FullName, authority);
            if (authority == "dedicated") Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, name);
            var file = new ThreatSettingsFile(path);
            check(file.InitializeAuthority() is null && file.Usable && file.State == SettingsFileState.Loaded &&
                file.Value == defaults, authority + " initializes the shared authority file");
            var text = File.ReadAllText(path);
            using var created = JsonDocument.Parse(text);
            check(exampleFields.Count == 26 && Fields(created).OrderBy(pair => pair.Key)
                .SequenceEqual(exampleFields.OrderBy(pair => pair.Key)), authority + " serializes all 26 exact defaults and keys");
            check(text.Contains(Environment.NewLine + "  \"levelsPerFlame\"", StringComparison.Ordinal),
                "generated JSON is indented");
            var time = File.GetLastWriteTimeUtc(path);
            var revision = file.Revision;
            check(file.InitializeAuthority() is null && file.Revision == revision && File.GetLastWriteTimeUtc(path) == time &&
                File.ReadAllText(path) == text, authority + " keeps an already initialized file and revision");
        }

        var livePath = Path.Combine(root.FullName, "solo", name);
        const string custom = "{\"eliteLevelOffset\":1,\"bossLevelOffset\":2,\"detectionRadius\":105}";
        File.WriteAllText(livePath, custom);
        var live = new ThreatSettingsFile(livePath);
        check(live.InitializeAuthority() is null && live.Value.DetectionRadius == 105 && File.ReadAllText(livePath) == custom,
            "upgrade reads a custom file without replacing or expanding it");
        var valid = live.Value;
        var beforeLock = File.GetLastWriteTimeUtc(livePath);
        var length = new FileInfo(livePath).Length;
        var beforeError = live.Revision;
        // Change only the observed timestamp first, to force a normal poll through the read path.
        File.SetLastWriteTimeUtc(livePath, beforeLock.AddSeconds(5));
        var lockedStamp = File.GetLastWriteTimeUtc(livePath);
        using (File.Open(livePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            live.Refresh();
            check(live.Usable && live.Value == valid && live.Error is not null && live.Revision == beforeError,
                "temporary sharing failure keeps the last valid values");
            live.Refresh();
            check(live.Error is not null && live.Revision == beforeError, "locked polling stays in the same diagnostic state");
        }
        check(File.GetLastWriteTimeUtc(livePath) == lockedStamp && new FileInfo(livePath).Length == length,
            "unlock changes neither timestamp nor file size");
        live.Refresh();
        check(live.Error is null && live.State == SettingsFileState.Loaded && live.Value == valid && live.Revision == beforeError,
            "ordinary polling recovers after unlock without resetting custom settings");

        foreach (var (invalid, state) in new[]
        {
            ("", SettingsFileState.InvalidJson), ("{", SettingsFileState.InvalidJson),
            ("{\"detectionRadius\":121}", SettingsFileState.InvalidValues),
            (new string(' ', 16_385), SettingsFileState.TooLarge),
        })
        {
            File.WriteAllText(livePath, invalid);
            var cold = new ThreatSettingsFile(livePath);
            check(cold.InitializeAuthority() is null && !cold.Usable && cold.State == state &&
                File.ReadAllText(livePath) == invalid, "startup preserves existing " + state);
            live.Refresh();
            check(live.Usable && live.Value == valid && live.State == state &&
                live.Save(defaults, live.Revision) is not null && File.ReadAllText(livePath) == invalid,
                "running authority retains good settings while the file is " + state);
        }
        File.WriteAllText(livePath, custom);
        live.Refresh();
        check(live.Error is null && live.Value == valid, "ordinary polling accepts external JSON correction");
        var draft = new SettingsDraft(live.Value, live.Revision);
        File.WriteAllText(livePath, custom.Replace("105", "107", StringComparison.Ordinal));
        check(draft.Save(live) is not null && live.Value.DetectionRadius == 107, "external edit retains draft conflict protection");
        File.Delete(livePath);
        live.Refresh();
        live.Refresh();
        check(live.Value == defaults && live.State == SettingsFileState.Missing && !File.Exists(livePath),
            "active deletion uses defaults without recreating the file");
        check(new ThreatSettingsFile(livePath).InitializeAuthority() is null && File.Exists(livePath),
            "next authority startup recreates the intentionally deleted file");

        // A blocked parent is a portable failure to create, without changing test-user ACLs.
        string blockedParent = Path.Combine(root.FullName, "blocked-parent");
        File.WriteAllText(blockedParent, "retain me");
        var blocked = new ThreatSettingsFile(Path.Combine(blockedParent, name));
        check(blocked.InitializeAuthority() is not null && blocked.State == SettingsFileState.Missing &&
            blocked.Usable && blocked.Value == defaults && File.ReadAllText(blockedParent) == "retain me",
            "failed default creation leaves safe defaults in memory and preserves the obstruction");

        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText(livePath, custom);
            File.SetAttributes(livePath, File.GetAttributes(livePath) | FileAttributes.ReadOnly);
            try
            {
                check(live.InitializeAuthority() is null && live.Value == valid && File.ReadAllText(livePath) == custom,
                    "read-only existing config loads without an attempted startup rewrite");
                check(live.Save(defaults, live.Revision) is not null && File.ReadAllText(livePath) == custom,
                    "denied replacement preserves existing custom bytes");
            }
            finally { File.SetAttributes(livePath, File.GetAttributes(livePath) & ~FileAttributes.ReadOnly); }
        }

        string racing = Path.Combine(root.FullName, "concurrent", name);
        var initializers = Enumerable.Range(0, 8).Select(_ => new ThreatSettingsFile(racing)).ToArray();
        Parallel.ForEach(initializers, initializer =>
        {
            if (initializer.InitializeAuthority() is { } error) throw new InvalidOperationException(error);
        });
        check(initializers.All(initializer => initializer.State == SettingsFileState.Loaded && initializer.Value == defaults),
            "concurrent initializers converge on one complete winner");
        check(!root.EnumerateFiles("*.tmp", SearchOption.AllDirectories).Any(),
            "success, denied replacement and racing initializers leave no temporary files");
    }

    private static Dictionary<string, string> Fields(JsonDocument json) => json.RootElement.EnumerateObject()
        .ToDictionary(property => property.Name, property => property.Value.GetRawText(), StringComparer.Ordinal);

    private static void Registration(Action<bool, string> check)
    {
        bool available = false;
        bool failWindow = true;
        int permissions = 0, windows = 0, withdrawn = 0;
        var info = new List<string>();
        var warnings = new List<string>();
        var registration = new SettingsWindowRegistration(() => available, () => permissions++, () =>
        {
            windows++;
            if (failWindow) throw new InvalidOperationException("temporary fixture failure");
            return new Lease(() => withdrawn++);
        }, info.Add, warnings.Add);

        registration.Probe();
        registration.Probe();
        check(info.Count == 1 && permissions == 0 && windows == 0, "waiting for Server UI is reported once per world");
        available = true;
        registration.Probe();
        registration.Probe();
        check(permissions == 1 && windows == 2 && warnings.Count == 1,
            "partial registration retries without duplicate permission or repeated warnings");
        failWindow = false;
        registration.Probe();
        registration.Probe();
        check(windows == 3 && info.Count == 2 && info[^1].Contains("registered after retry", StringComparison.Ordinal),
            "window registers once after recovery and reports the navigation path");
        registration.CloseWorld();
        registration.CloseWorld();
        check(withdrawn == 1, "repeated teardown disposes the window once");
        registration.Probe();
        check(permissions == 1 && windows == 4 && info[^1].Contains("Insert > Server", StringComparison.Ordinal),
            "next world registers a new window with the existing permission");
        registration.CloseWorld();
        check(withdrawn == 2, "the second world owns its own window");
    }

    private sealed class Lease(Action withdraw) : IDisposable
    {
        public void Dispose() => withdraw();
    }
}
