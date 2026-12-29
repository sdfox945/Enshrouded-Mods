using Kiln;

namespace Embervale.LootMultipliers;

public sealed partial class EmbervaleLootMultipliersMod : Mod
{
    private const string ModId = "embervale-loot-multipliers";
    internal static bool OwnsWorld(bool dedicated, bool hosting) => dedicated || hosting;
    private static bool OwnsWorldNow => OwnsWorld(Client.IsDedicatedServer, Client.IsHosting);

    public override void OnLoad()
    {
        if (OwnsWorldNow) StartAuthority();
        RegisterRemoteSettings();
        RegisterLocalLootMenu();
        if (!Client.IsDedicatedServer) Context.Tick.Pre += KeepClientSettingsAvailable;
    }

    public override void OnUnload()
    {
        StopAuthority();
        Context.Tick.Pre -= KeepClientSettingsAvailable;
        UnregisterRemoteSettings();
        InvalidateLocalLootPage();
        _localLootMenu?.Dispose();
        _graphicalSettings?.Dispose();
        _editorTheme?.Dispose();
        foreach (var asset in _editorImages.Values) asset?.Dispose();
    }

    [Subscribe]
    private void StartHostedAuthority(ServerStartingEvent _)
    {
        if (OwnsWorldNow) StartAuthority();
    }

    [Subscribe]
    private void StopHostedAuthority(ServerStoppingEvent _) => StopAuthority();

    private void StartAuthority()
    {
        if (_lootConfig is not null) return;
        RegisterLootSettings();
        RegisterLootSettingsWindow();
    }

    private void StopAuthority()
    {
        if (_lootConfig is null) return;
        StopBonusRewards();
        StopDropLogging();
        _beehiveDrops?.Dispose();
        _beehiveDrops = null;
        StopFishingCatches();
        StopProduction();
        _settingDrafts.Clear();
        _editorAuthorities.Clear();
        _remoteRequests.Clear();
        InvalidateLocalLootPage();
        _lootSettingsWindow?.Dispose();
        _lootSettingsWindow = null;
        Context.Tick.Pre -= PollLootSettings;
        _lootConfig.Changed -= LootSettingsChanged;
        _lootConfig = null!;
        _activeMiningRates = new Dictionary<int, int>();
    }
}
