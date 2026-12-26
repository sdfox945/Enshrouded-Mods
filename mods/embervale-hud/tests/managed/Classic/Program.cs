using System.Globalization;
using System.Diagnostics;
using System.Text.Json;
using System.Security.Cryptography;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json.Nodes;
using Kiln;

internal static class Program
{
    private static void Main(string[] args)
    {
        string runtime = Path.GetFullPath(args[0]);
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            var path = Path.Combine(runtime, name.Name + ".dll");
            return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        };
        Environment.SetEnvironmentVariable("KILN_ROOT", Path.GetFullPath(args[2]));
        var mod = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[1]));
        HudChecks.Run(mod);
    }
}

internal static unsafe class HudChecks
{
    private const string Key = "enemyLevelColorThreshold";
    private const BindingFlags StaticMethods = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private const BindingFlags Constructors = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly List<(string Text, uint Color, uint Flags, float Size, float Y)> TextCalls = [];
    private static RenderNative.Table* _table;

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Run(Assembly mod)
    {
        var testClass = mod.GetType("EmbervaleHud.LabChecks");
        if (testClass != null)
        foreach (var name in new[] {
            "LockMarkerUsesTheCombatTarget", "AffinityUsesZeroAndConfigurableThreshold",
            "WireRoundTripPreservesTargetAndCombatState", "TransportPaddingPreservesLevelsAndEmptyReplies",
            "NeutralEnemiesAndEmptyStunFollowHudSettings", "LevelColorComparesEnemyToViewer",
            "HealthTotalsAreOptInAndStayWithTheRightTarget", "GroupedSettingsKeepValuesAndPreferNewKeys",
            "LockedPanelStaysOnItsTargetAndHealthTextUsesAvailableReadings", "PassiveWildlifeEligibilityIsIndependentOfNeutralRows", "PvpRequestIsOptInAndPreservesOlderRequestFlags", "PvpReadingsReuseHealthAndLevelWithoutCreatureIndicators"
        })
        {
            testClass.GetMethod(name)!.Invoke(null, null);
            Console.WriteLine($"PASS {name}");
        }

        _table = (RenderNative.Table*)NativeMemory.AllocZeroed((nuint)sizeof(RenderNative.Table));
        _table->Header = new ServiceHeader { Size = (uint)sizeof(RenderNative.Table), Version = 1 };
        _table->Line = &Line;
        _table->Rect = &Rect;
        _table->Triangle = &Triangle;
        _table->Circle = &Circle;
        _table->Text = &Text;
        _table->TextSize = &Measure;
        var backend = Backend.Current;
        Backend.Current = new OfflineBackend();
        try
        {
            RenderNative.ResetForTests();
            var settings = CheckPersistence(mod);
            CheckDrawCommands(mod, settings);
        }
        finally
        {
            Backend.Current = backend;
            RenderNative.ResetForTests();
            NativeMemory.Free(_table);
        }
    }

    private static object CheckPersistence(Assembly mod)
    {
        bool dev = mod.GetType("EmbervaleHud.ExperimentalProfile") != null;
        var settingsType = mod.GetType("EmbervaleHud.ClientSettings", throwOnError: true)!;
        var serverType = mod.GetType("EmbervaleHud.ServerSettings", throwOnError: true)!;
        var migrate = mod.GetType("EmbervaleHud.SettingsUpgrade", throwOnError: true)!
            .GetMethod("Upgrade", StaticMethods)!;
        string directory = Path.Combine(Environment.GetEnvironmentVariable("KILN_ROOT")!, "config");
        Directory.CreateDirectory(directory);
        var client = Load(settingsType, ConfigKind.Client, """
            // Existing player preferences
            {
              "showCrosshairDot": true, "crosshairDotSize": 2, "crosshairPanelPosition": "BottomLeft",
              "crosshairSizePercent": 160, "overheadSizePercent": 150, "displayDistanceMeters": 160,
              "colorEnemyLevels": false, "showEmptyStunGauge": true
            }
            """);
        Check(client.Get("aimDot.showAimDot") is true && client.Get("scaleAndAppearance.aimDotDiameter") is 2 &&
            client.Get("crosshairPanel.panelPosition")?.ToString() == "BottomLeft" &&
            client.Get("scaleAndAppearance.crosshairPanelScale") is 160 &&
            client.Get("scaleAndAppearance.overheadBarGroupScale") is 150 &&
            client.Get("scaleAndAppearance.overheadDamageIconScale") is 150 &&
            client.Get("positionAndRange.hudDisplayDistance") is 160 &&
            client.Get("enemyLevels.colorEnemyLevels") is false && client.Get("overheadHud.showEmptyStunGauge") is true,
            "Kiln must load migrated client preferences");
        Check(client.Get("crosshairPanel.keepPanelOnLockedTarget") is false &&
            client.Get("crosshairPanel.showPanelHealthBar") is false &&
            client.Get("crosshairPanel.panelHealthText")?.ToString() == "Off" &&
            client.Get("overheadHud.overheadHealthText")?.ToString() == "Off", "new controls are opt-in");
        Check(client.Entries.All(entry => !string.IsNullOrEmpty(entry.Comment)) &&
            client.Entries.Select(entry => entry.Path.Split('.')[0]).Distinct().Count() == (dev ? 8 : 7),
            "Kiln must expose all labeled client settings groups with descriptions");
        Check(client.TrySet("scaleAndAppearance.overheadDamageIconScale", 210, out var error), error);
        var reload = Load(settingsType, ConfigKind.Client);
        Check(reload.Get("scaleAndAppearance.overheadDamageIconScale") is 210 &&
            reload.Get("scaleAndAppearance.overheadBarGroupScale") is 150, "editing icon scale persists independently");
        var server = Load(serverType, ConfigKind.Server,
            """{"includeWildlife":false,"maxDistanceMeters":60,"allowCrosshairPanel":false,"requireVoxelVisibility":false}""");
        Check(server.Get("targets.includeHostileWildlife") is false && server.Get("limits.maximumHudDistance") is 60 &&
            server.Get("access.allowCrosshairPanel") is false && server.Get("targets.requireClearVoxelLineOfSight") is false &&
            server.Get("targets.allowPassiveWildlifeInspection") is false && server.Get("targets.showPVPOpponents") is false, "Kiln must load migrated server preferences");
        Check(server.Entries.All(entry => !string.IsNullOrEmpty(entry.Comment)) &&
            server.Entries.Select(entry => entry.Path.Split('.')[0]).Distinct().Count() == 3,
            "Kiln must expose three groups for server settings");
        const string playerBarsKey = "targets.showPlayerHealthOverhead";
        const string pvpKey = "targets.showPVPOpponents";
        Check(server.Get(playerBarsKey) is false && server.Get(pvpKey) is false,
            "player bars and PvP settings default off independently");
        var pageType = mod.GetType("EmbervaleHud.ServerSettingsPage", throwOnError: true)!;
        var page = Activator.CreateInstance(pageType, Constructors, null, [server], null)!;
        var buildPage = pageType.GetMethod("BuildPage", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var apply = pageType.GetMethod("ApplySetting", BindingFlags.NonPublic | BindingFlags.Instance)!;
        static string Id(object row) => (string)row.GetType().GetProperty("Id")!.GetValue(row)!;
        object[] Rows()
        {
            var built = buildPage.Invoke(page, null)!;
            return ((System.Collections.IEnumerable)built.GetType().GetProperty("Rows")!.GetValue(built)!).Cast<object>().ToArray();
        }
        bool Apply(string button, string? number = null)
        {
            var reply = apply.Invoke(page, [button, (Func<string, string?>)(_ => number)])!;
            return reply.GetType().GetProperty("Ok")!.GetValue(reply) is true;
        }
        var initialRows = Rows();
        Check(initialRows.All(row => row.GetType().Name != "ServerToggleRow") &&
            initialRows.Count(row => Id(row).StartsWith("save-")) == 3 &&
            initialRows.Any(row => Id(row) == "enable-targets-showplayerhealthoverhead"),
            "booleans use one server action and only numeric fields have Apply");
        Check(Apply("enable-targets-showplayerhealthoverhead") && Apply("enable-targets-showplayerhealthoverhead") &&
            server.Get(playerBarsKey) is true && server.Get(pvpKey) is false,
            "one click and a repeated request set the desired state independently of PvP");
        Check(Rows().Any(row => Id(row) == "disable-targets-showplayerhealthoverhead"),
            "the rebuilt page presents the new off action");
        Check(Load(serverType, ConfigKind.Server).Get(playerBarsKey) is true, "the On action persists on disk");
        Check(Apply("disable-targets-showplayerhealthoverhead") &&
            Load(serverType, ConfigKind.Server).Get(playerBarsKey) is false, "the Off action persists on disk");
        Check(Apply("enable-targets-showpvpopponents") && server.Get(pvpKey) is true &&
            server.Get(playerBarsKey) is false, "the PvP control is independent");
        Check(!Apply("save-targets-showplayerhealthoverhead") && !Apply("enable-limits-maximumhuddistance") &&
            !Apply("save-limits-maximumhuddistance", "1000") && server.Get("limits.maximumHudDistance") is 60,
            "the input type and range are validated");
        Check(Apply("save-limits-maximumhuddistance", "85") &&
            Load(serverType, ConfigKind.Server).Get("limits.maximumHudDistance") is 85,
            "numeric limits still save through Apply");
        Console.WriteLine("PASS server page actions, immediate boolean persistence, independent player/PvP settings, and numeric Apply validation");
        if (dev)
        {
            Check(client.Get("hud.enabled") is true && client.TrySet("hud.enabled", false, out _) &&
                Load(settingsType, ConfigKind.Client).Get("hud.enabled") is false, "master persistence");
            Check(client.TrySet("hud.enabled",true,out _), "master reenable");
            var pageMayEdit = pageType.GetMethod("MayEdit",StaticMethods)!;
            Check(pageMayEdit.Invoke(null,[EntityId.None]) is false,"missing viewer denied");
            Console.WriteLine("PASS master persistence and missing admin rejection");
        }
        var schema = client.Entries.Concat(server.Entries).Where(e=>e.Path!="hud.enabled")
            .Select(e=>new {e.Path,e.Type,e.Default,e.Comment,e.Options,e.Min,e.Max,e.Step,e.Synced,e.RequiresRestart}).ToArray();
        Check(schema.Length==48,"legacy key count");
        File.WriteAllText(Path.Combine(directory,"../legacy-schema.json"),JsonSerializer.Serialize(schema));
        if (dev)
        {
            var verify=mod.GetType("EmbervaleHud.ExperimentalProfile")!.GetMethod("Verify",StaticMethods)!;
            string profile=Path.GetFullPath(Path.Combine(directory,".."));
            string data=Path.Combine(profile,"data","embervale-hud");
            bool Valid(string? root,string configPath,string dataPath)
            {
                try {verify.Invoke(null,[root,configPath,(Func<string>)(()=>dataPath)]);return true;}
                catch(TargetInvocationException ex) when(ex.InnerException is InvalidOperationException){return false;}
            }
            Check(!Valid(null,directory,data) && !Valid(profile,directory,data),"absence of root and marker must fail");
            Directory.CreateDirectory(data);
            foreach(var location in new[]{directory,data})
                File.WriteAllText(Path.Combine(location,".embervale-hud-independent-v1"),"embervale-hud-independent-v1");
            Check(Valid(profile,directory,data)&&!Valid(profile,data,data)&&!Valid(profile,directory,directory),"root confinement");
            string sentinel=Path.Combine(directory,"enemy-weakness-hud-server.json");
            File.WriteAllText(sentinel,"do not read or migrate");
            Check(Valid(profile,directory,data) && File.ReadAllText(sentinel)=="do not read or migrate","foreign settings are untouched");
            string oldData=Path.Combine(profile,"data","enemy-weakness-hud");
            Directory.CreateDirectory(oldData);
            File.WriteAllText(Path.Combine(oldData,".embervale-hud-independent-v1"),"embervale-hud-independent-v1");
            Check(!Valid(profile,directory,oldData),"foreign data directory must fail");
            Check(mod.GetType("EmbervaleHud.LegacyTransfer")==null,"legacy importer excluded");
            var entry=mod.GetType("EmbervaleHud.EmbervaleHudMod",throwOnError:true)!;
            var channels=new[] {"ChannelName","SelfChannelName","FrameChannelName"}
                .Select(name=>(string)entry.GetField(name,StaticMethods)!.GetRawConstantValue()!).ToArray();
            Check(channels.SequenceEqual(new[] {"embervale-hud:inspect","embervale-hud:self","embervale-hud:frame"}),"independent channels");
            Console.WriteLine("PASS isolated Embervale directory and coexistence guards");
            string cases=Path.Combine(profile,"negative");
            Directory.CreateDirectory(cases);
            int i=0;
            foreach(string invalid in new[]{"{","[]","{ \"schemaVersion\": 12 }","{ \"targets\":7, \"includeWildlife\":true }"})
            {
                var path=Path.Combine(cases,++i+".json");
                File.WriteAllText(path,invalid);
                bool refused=false;
                try {migrate.MakeGenericMethod(serverType).Invoke(null,[path]);}
                catch(TargetInvocationException ex) when(ex.InnerException is JsonException){refused=true;}
                Check(refused && File.ReadAllText(path)==invalid,"invalid config preserved");
            }
            Console.WriteLine("PASS malformed, array, future and conflicting configs untouched");
        }
        var backups = Directory.GetFiles(directory, "*.before-hud-groups.bak");
        Check(backups.Length == 2 && backups.Any(path => File.ReadAllText(path).Contains("// Existing player preferences")),
            "each migrated config must retain its untouched original");
        Console.WriteLine("PASS Kiln grouped client and server schemas, migration backups, preserved preferences and independent scale persistence");
        foreach(var backup in backups)
        {
            var current=backup[..backup.IndexOf(".json.",StringComparison.Ordinal)]+".json";
            var original=File.ReadAllBytes(backup);
            var stable=File.ReadAllBytes(current);
            var upgrade=migrate.MakeGenericMethod(current.Contains("-server.json")?serverType:settingsType);
            upgrade.Invoke(null,[current]);
            Check(File.ReadAllBytes(current).SequenceEqual(stable),"grouped idempotence");
            var copy=current+".restore";
            File.WriteAllBytes(copy,original);
            File.Replace(copy,current,current+".pre-rollback");
            Check(File.ReadAllBytes(current).SequenceEqual(original) &&
                File.ReadAllBytes(current+".pre-rollback").SequenceEqual(stable),"original and newer bytes recovered");
            upgrade.Invoke(null,[current]);
            var again=File.ReadAllBytes(current);
            upgrade.Invoke(null,[current]);
            Check(File.ReadAllBytes(current).SequenceEqual(again),"upgrade after rollback");
        }
        Console.WriteLine("PASS client and server rollback, backup verification, re-upgrade and idempotence");
        return reload.GetType().GetProperty("Value")!.GetValue(reload)!;

        ConfigFile Load(Type type, ConfigKind kind, string? legacy = null)
        {
            string id = "embervale-hud-" + kind.ToString().ToLowerInvariant();
            var file = Path.Combine(directory, id + ".json");
            if (legacy is not null)
                File.WriteAllText(file, legacy);
            migrate.MakeGenericMethod(type).Invoke(null, [file]);
            var cfg = (ConfigFile)Activator.CreateInstance(typeof(ModConfig<>).MakeGenericType(type), Constructors, null,
                [null, id, kind], null)!;
            Check(cfg.FilePath == file, "the test config must stay in the disposable directory");
            typeof(ConfigFile).GetMethod("Load", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(cfg, [true, null]);
            return cfg;
        }
    }

    private static void CheckDrawCommands(Assembly mod, object settings)
    {
        Type TypeNamed(string name) => mod.GetType("EmbervaleHud." + name, throwOnError: true)!;
        var styleType = TypeNamed("OverlayStyle");
        var readingType = TypeNamed("EnemyReading");
        var displayType = TypeNamed("EnemyDisplay");
        var viewType = TypeNamed("OverlayView");
        var overlay = TypeNamed("EnemyOverlay").GetMethod("Draw", StaticMethods)!;
        var from = styleType.GetMethod("From", StaticMethods)!;
        var make = displayType.GetMethod("Make", StaticMethods)!;
        var frame = new RenderFrameEvent {
            Width = 1920, Height = 1080, Scale = 1,
            Camera = new RenderCamera(default, Quaternion.Identity, MathF.PI / 3)
        };
        var entity = new EntityId(2048);
        var reading = Activator.CreateInstance(readingType, Constructors, null,
            [entity, "Fixture", new WorldPosition(0, 0, 10), 10f, 0.73f, 0.45f, new float[]{2,1,1,1,1,1,1,1},
                false, 24, 730, 1000, false], null)!;
        var panelSettings = Group("CrosshairPanel");
        var overheadSettings = Group("OverheadHud");
        var scale = Group("ScaleAndAppearance");
        Set(Group("DamageReadings"), "ShowOverheadMultipliers", true);
        Set(panelSettings, "PanelHealthText", Enum.Parse(TypeNamed("HealthTextMode"), "Both"));
        Set(overheadSettings, "OverheadHealthText", Enum.Parse(TypeNamed("HealthTextMode"), "Percent"));
        Draw();
        Check(TextCalls.Count(call => call.Text == "73%") == 1 &&
            TextCalls.All(call => call.Text != "730 / 1,000 (73%)"), "panel health stays hidden when its bar is off");
        Set(panelSettings, "ShowPanelHealthBar", true);
        Set(scale, "OverheadDamageIconScale", 100);
        Draw();
        var firstIcon = TextCalls.First(call => call.Text == "×2");
        var firstOverheadHealth = TextCalls.Single(call => call.Text == "73%");
        Check(TextCalls.Any(call => call.Text == "730 / 1,000 (73%)"), "the panel bar emits its exact and percent labels");
        Set(scale, "OverheadDamageIconScale", 200);
        Draw();
        var secondIcon = TextCalls.First(call => call.Text == "×2");
        var secondOverheadHealth = TextCalls.Single(call => call.Text == "73%");
        Check(secondIcon.Size == firstIcon.Size * 2 && secondOverheadHealth.Size == firstOverheadHealth.Size &&
            secondOverheadHealth.Y == firstOverheadHealth.Y && TextCalls.Any(call => call.Text == "730 / 1,000 (73%)"),
            "overhead icons scale independently of both health bars");
        Console.WriteLine("PASS real HUD draw commands for optional panel bar, both health formats, and independent overhead icon scale");

        entity = new EntityId(2);
        reading = Activator.CreateInstance(readingType, Constructors, null,
            [entity, "PvP Fixture", new WorldPosition(0, 0, 10), 10f, 0.73f, 0.45f, new float[]{2,1,1,1,1,1,1,1},
                false, 24, 730, 1000, false], null)!;
        Set(panelSettings, "ShowPanelHealthBar", false);
        Set(Group("DamageReadings"), "ShowNeutralInCrosshair", true);
        Draw();
        Check(TextCalls.Count(call => call.Text == "PvP Fixture") == 2 &&
            TextCalls.Count(call => call.Text == "24") == 2 &&
            TextCalls.Any(call => call.Text == "730 / 1,000 (73%)") &&
            TextCalls.Any(call => call.Text == "73%") &&
            TextCalls.All(call => !call.Text.StartsWith("×") && call.Text != "Damage modifiers unavailable"),
            "both rendered PvP displays show name, level, and health without creature badges or empty defense text");
        Console.WriteLine("PASS actual overhead and panel draw commands for PvP name, level, and health");
        var data = new SortedDictionary<string,string>();
        var wire = new SortedDictionary<string,string>();
        var requestType = TypeNamed("InspectRequest");
        var snapshotType = TypeNamed("EnemySnapshot");
        byte[] Encode(object value)
        {
            var w = new NetWriter();
            value.GetType().GetMethod("Encode")!.Invoke(value,[w]);
            return w.ToArray();
        }
        for (int flags=0; flags<8; flags++)
        {
            var req=Activator.CreateInstance(requestType, Constructors, null,
                [27u, 42u, new EntityId(0x1111),true,true,(flags&1)>0,(flags&2)>0,(flags&4)>0],null)!;
            wire["request-"+flags] = Convert.ToHexString(Encode(req));
        }
        var bench = new List<object>();
        void MeasureLoop(string name, Action action, int count)
        {
            for(int i=0;i<500;i++)action();
            var times=new double[25];
            long bytes=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<times.Length;i++)
            {
                var start=Stopwatch.GetTimestamp();
                for(int j=0;j<count;j++)action();
                times[i]=Stopwatch.GetElapsedTime(start).TotalMicroseconds/count;
            }
            long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            Array.Sort(times);
            bench.Add(new {name,p50us=times[12],p95us=times[23],bytes=allocated/(double)(times.Length*count),samples=times});
        }
        var dir=Environment.GetEnvironmentVariable("KILN_ROOT")!;
        foreach (int count in new[]{0,1,4,8})
        {
            var entries=Array.CreateInstance(readingType,count);
            var displays=Array.CreateInstance(displayType,count);
            Set(panelSettings,"ShowPanelHealthBar",true);
            var style=from.Invoke(null,[settings])!;
            for(int i=0;i<count;i++)
            {
                var entry=Activator.CreateInstance(readingType, Constructors, null,
                    [new EntityId((uint)(2048+i)), "Fixture-000"+i, new WorldPosition(i%3-1, i/3, 10), 10f,
                    0.73f,0.45f,new float[]{2,0.5f,0,1,1.2f,1,0.5f,1},false,24,730,1000,false],null)!;
                entries.SetValue(entry,i);
                displays.SetValue(make.Invoke(null,[entry,style,false]),i);
            }
            object? first = count==0?null:entries.GetValue(0);
            var aim=new EntityId(2048);
            foreach(bool totals in new[]{false,true})
            {
                var snap=Activator.CreateInstance(snapshotType, Constructors, null,[27u,42u,aim,true,first,entries,20,totals],null)!;
                var payload=Encode(snap);
                wire[$"reply-{count}-{totals}"]=Convert.ToHexString(payload);
                if(count==4) MeasureLoop($"encode-{count}-{totals}",()=>Encode(snap),300);
            }
            if(first==null) continue;
            var model=make.Invoke(null,[first,style,true]);
            var view=Activator.CreateInstance(viewType,Constructors,null,[1u,aim,true,true,aim,style,model,displays,20,long.MaxValue,aim],null);
            void Present()
            {
                TextCalls.Clear();
                frame.Draw.Begin();
                try { overlay.Invoke(null,[frame,view,null]); } finally { frame.Draw.End(); }
            }
            Present();
            data[$"text-{count}"]=JsonSerializer.Serialize(TextCalls,new JsonSerializerOptions{IncludeFields=true});
            MeasureLoop("draw-"+count,Present,100);
        }
        File.WriteAllText(Path.Combine(dir,"wire.json"),JsonSerializer.Serialize(wire));
        File.WriteAllText(Path.Combine(dir,"draw.json"),JsonSerializer.Serialize(data));
        File.WriteAllText(Path.Combine(dir,"bench.json"),JsonSerializer.Serialize(bench));
        Console.WriteLine("PASS captured 16 v2 vectors and 3 draw command traces");
        object Group(string name) => settings.GetType().GetProperty(name)!.GetValue(settings)!;
        static void Set(object obj, string name, object value) => obj.GetType().GetProperty(name)!.SetValue(obj, value);
        void Draw()
        {
            var style = from.Invoke(null, [settings])!;
            var panel = make.Invoke(null, [reading, style, true]);
            var overhead = Array.CreateInstance(displayType, 1);
            overhead.SetValue(make.Invoke(null, [reading, style, false]), 0);
            var view = Activator.CreateInstance(viewType, Constructors, null,
                [1u, entity, true, true, default(EntityId), style, panel, overhead, 20, long.MaxValue, entity], null);
            TextCalls.Clear();
            frame.Draw.Begin();
            try { overlay.Invoke(null, [frame, view, null]); }
            finally { frame.Draw.End(); }
        }
    }
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class OfflineBackend : IKilnBackend
    {
        public string Version => "hud-offline";
        public bool IsTickThread => true;
        public bool HasFeature(string name) => false;
        public void Log(ulong owner, LogLevel level, string text) { }
        public nint Service(string name, uint minVersion) => name == "kiln.render" && minVersion == 1 ? (nint)_table : 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Circle(float x, float y, float r, uint color, int segments, float width, int filled) { }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Line(float x0, float y0, float x1, float y1, uint color, float thickness) { }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Triangle(float x0, float y0, float x1, float y1, float x2, float y2, uint color, float thickness, int filled) { }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Rect(float x0, float y0, float x1, float y1, uint color, float rounding, float thickness, int filled) { }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Text(float x, float y, uint color, float size, uint flags, NativeStr text) =>
        TextCalls.Add((Encoding.UTF8.GetString(text.Ptr, (int)text.Len), color, flags, size, y));

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Measure(NativeStr text, float size, float* width, float* height)
    {
        *width = (int)text.Len * size * 0.5f;
        *height = size;
    }
}
