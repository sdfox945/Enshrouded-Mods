using Kiln;
using Kiln.Testing;

namespace EmbervaleHud;

public static class ClassicChecks
{
    private static void Require(bool pass)
    {
        if (!pass) throw new InvalidOperationException("Classic invariant failed");
    }

    [KilnTest]
    public static void MasterDisablesDotAndAllReadings()
    {
        var prefs = new ClientSettings();
        Require(EnemyClient.HasDemand(prefs));
        prefs.OverheadHud.ShowOverheadStrip = prefs.CrosshairPanel.ShowCrosshairPanel = false;
        Require(!EnemyClient.HasDemand(prefs));
        prefs.AimDot.ShowCrosshairDot = true;
        Require(EnemyClient.HasDemand(prefs));
        prefs.Hud.Enabled = false;
        Require(!EnemyClient.HasDemand(prefs));
        prefs.OverheadHud.ShowOverheadStrip = prefs.CrosshairPanel.ShowCrosshairPanel = true;
        Require(!EnemyClient.HasDemand(prefs));
        var transport = new InspectionProvider(null);
        transport.QueueLocal(new(2), new(3, 4, default, true, true));
        Require(transport.Waiting);
        transport.Cancel();
        Require(!transport.Waiting && transport.Response == null);
    }

    [KilnTest]
    public static void V2GoldenAndPadding()
    {
        var q = new InspectRequest(27,42,new(0x1111),true,true,true,true,true);
        var w = new NetWriter();
        q.Encode(w);
        Require(Convert.ToHexString(w.WrittenSpan) == "1B0000002A000000111100000101010101");
        var empty = new EnemySnapshot(27,42,new(2048),true,null,[]);
        var encoded = new NetWriter();
        empty.Encode(encoded);
        Require(Convert.ToHexString(encoded.WrittenSpan) == "1B0000002A00000000080000010000");
        var invalid = Convert.FromHexString("1B0000002A0000000008000001000001");
        var r = new NetReader(invalid);
        try { EnemySnapshot.Decode(ref r); }
        catch (FormatException) { return; }
        throw new InvalidOperationException("Nonzero padding accepted");
    }

    [KilnTest]
    public static void LifecycleAndNoDisabledCallbacks()
    {
        var modules = new HudModules();
        var probe = new Probe();
        modules.Register(probe);
        bool denied = false;
        try { modules.Register(new Probe()); } catch (InvalidOperationException) { denied = true; }
        Require(denied);
        Require(modules.SetEnabled(true) && !modules.SetEnabled(true));
        modules.SetVisibility(true);
        modules.Tick(default);
        Require(probe.Ticks == 1);
        modules.SetVisibility(false);
        modules.Tick(default);
        modules.Tick(default);
        Require(probe.Stops == 1);
        modules.SetVisibility(true);
        modules.Tick(default);
        Require(modules.SetEnabled(false) && !modules.SetEnabled(false));
        for (int i = 0; i < 600; i++)
        {
            modules.Tick(default);
            modules.Draw(default!);
        }
        modules.Dispose();
        modules.Dispose();
        Require(probe.Ticks == 2 && probe.Stops == 2 && probe.Releases == 1 && !modules.SetEnabled(true));
    }

    [KilnTest]
    public static void PolicyGuards()
    {
        var settings = Config.All.OfType<ModConfig<ServerSettings>>().Single();
        var server = new EnemyServer(settings);
        Require(!server.TryRequest(EntityId.None, new(1, 1, new(2), true, true), out _));
        Require(!ServerSettingsPage.MayEdit(EntityId.None));
    }

    private sealed class Probe : IHudModule
    {
        internal int Ticks, Stops, Releases;
        public string Id => "probe";
        public void Tick(in TickInfo tick) => Ticks++;
        public void Draw(RenderFrameEvent frame) => throw new InvalidOperationException("Disabled draw");
        public void Suspend() => Stops++;
        public void Dispose() => Releases++;
    }
}
