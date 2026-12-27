using Kiln;

namespace EnemyWeaknessHud;

public sealed class EnemyWeaknessHudMod : Mod
{
    internal const string ChannelName = "enemy-weakness-hud:inspect";
    private EnemyServer _server = null!;
    private EnemyClient? _client;
    private HudLegend? _legend;
    private NetChannel? _channel;
    private IDisposable? _serverPage;
    private HostRequest? _hostRequest;
    private EnemySnapshot? _hostResponse;

    public override void OnLoad()
    {
        SettingsUpgrade.Upgrade<ServerSettings>(Path.Combine(Config.Directory, "enemy-weakness-hud-server.json"));
        if (Client.IsClient)
            SettingsUpgrade.Upgrade<ClientSettings>(Path.Combine(Config.Directory, "enemy-weakness-hud-client.json"));

        var serverSettings = Config.Register<ServerSettings>(ConfigKind.Server);
        _server = new(serverSettings);
        if (ServerUi.Available)
            _serverPage = ServerUi.Register(new ServerSettingsPage(serverSettings).Window);
        if (Network.Available)
        {
            _channel = Network.Channel(ChannelName, "2", required: false, maxMessageBytes: 4096)
                .Register<InspectRequest>(1, OnInspectRequest, NetDirection.ToServer)
                .Register<EnemySnapshot>(2, OnReply, NetDirection.ToClient);
        }

        if (Client.IsClient)
        {
            var clientSettings = Config.Register<ClientSettings>(ConfigKind.Client);
            _client = new(clientSettings, _channel, Context.Files, Context.Tasks,
                request => Volatile.Write(ref _hostRequest, new HostRequest(Client.LocalPlayer, request)),
                () => Volatile.Read(ref _hostResponse));
            Client.Tick += _client.OnTick;
            Context.Tick.Post += OnHostTick;
            Events.On<RenderFrameEvent>(_client.Draw);
            if (Ui.Available)
            {
                _legend = new(Context.Files, clientSettings);
                if (!_legend.HasImage)
                    Log.Warn("The Enemy HUD Legend image is missing. The legend uses its text fallback.");
            }
        }
        Log.Info("Enemy Weakness HUD ready. Live enemy defenses are served only to clients with the mod.");
    }

    public override void OnUnload()
    {
        if (_client is not null)
        {
            Client.Tick -= _client.OnTick;
            _client.Dispose();
        }
        Context.Tick.Post -= OnHostTick;
        _legend?.Dispose();
        _serverPage?.Dispose();
        _channel?.Dispose();
        ResetWorld();
    }

    private void OnInspectRequest(InspectRequest request, NetContext context)
    {
        if (_server.TryRequest(context.Player, request, out var snapshot))
            _ = context.Reply(snapshot);
    }

    private void OnReply(EnemySnapshot snapshot, NetContext context)
    {
        if (context.Sender.IsServer)
            _client?.OnReply(snapshot, context.Sender);
    }

    private void OnHostTick(in TickInfo tick)
    {
        if (!Client.IsHosting || Interlocked.Exchange(ref _hostRequest, null) is not { } pending)
            return;
        if (_server.TryRequest(pending.Player, pending.Request, out var snapshot))
            Volatile.Write(ref _hostResponse, snapshot);
    }

    [Subscribe]
    private void OnTarget(CreatureTargetEvent change) => _server.OnTarget(change);

    [Subscribe]
    private void OnDamage(EntityDamagedEvent hit) => _server.OnDamage(hit);

    [Subscribe]
    private void OnPlayerLeft(PlayerLeftEvent change) => _server.Forget(change.Player.Entity);

    [Subscribe]
    private void OnServerStarted(ServerStartedEvent change) => ResetWorld();

    [Subscribe]
    private void OnServerStopping(ServerStoppingEvent change) => ResetWorld();

    private void ResetWorld()
    {
        _server.Clear();
        Volatile.Write(ref _hostRequest, null);
        Volatile.Write(ref _hostResponse, null);
    }

    private sealed record HostRequest(EntityId Player, InspectRequest Request);
}
