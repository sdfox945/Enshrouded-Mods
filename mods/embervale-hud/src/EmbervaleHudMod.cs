using Kiln;

namespace EmbervaleHud;

public sealed class EmbervaleHudMod : Mod
{
    internal const string ChannelName = ExperimentalProfile.Id + ":inspect";
    internal const string FrameChannelName = ExperimentalProfile.Id + ":frame";
    internal const string SelfChannelName = ExperimentalProfile.Id + ":self";
    private EnemyServer _server = null!;
    private EnemyClient? _client;
    private HudLegend? _legend;
    private PanelEditor? _editor;
    private NetChannel? _channel,_own,_frame;
    private void RequestGains(GainRequest q,EntityId local)
    {
        if(Client.IsHosting)
            Context.Scheduler.Post(()=>
            {
                if(_feed!=null&&Client.ClientWorldSession==q.Session&&local==Client.LocalPlayer&&_personal?.Poll(local,q) is {} r)
                    _feed.GotGains(r);
            });
        else if(_frame?.ReachesServer==true)_frame.SendToServer(q);
    }
    private void RequestIdentity(FrameQuery q,EntityId local)
    {
        if(Client.IsHosting)
            Context.Scheduler.Post(()=>
            {
                if(_feed!=null&&Client.ClientWorldSession==q.World&&local==Client.LocalPlayer&&_personal?.Identify(local,q) is {} r)
                    _feed.FrameResult(r);
            });
        else if(_frame?.ReachesServer==true)_frame.SendToServer(q);
    }
    private IDisposable? _access;
    private PersonalAuthority? _personal;
    private PlayerFeed? _feed;
    private void WatchReceipts(bool active)
    {
        if(_personal==null)return;
        if(active)Context.Tick.Post+=_personal.Monitor;
        else Context.Tick.Post-=_personal.Monitor;
    }
    private void RequestOwn(OwnRequest query,EntityId player)
    {
        if(Client.IsHosting)
        {
            Context.Scheduler.Post(()=>
            {
                if(_feed==null||player!=Client.LocalPlayer||query.Session!=Client.ClientWorldSession)return;
                if(_personal?.Read(player,query) is {} answer)_feed.Receive(answer);
            });
        }
        else if(_own?.ReachesServer==true)_own.SendToServer(query);
    }
    private void RequestObject(FocusQuery q,EntityId local)
    {
        if(Client.IsHosting)
            Context.Scheduler.Post(()=>
            {
                if(_feed!=null&&Client.ClientWorldSession==q.Session&&local==Client.LocalPlayer&&_personal?.Inspect(local,q) is {} result)
                    _feed.FocusResult(result);
            });
        else if(_own?.ReachesServer==true)_own.SendToServer(q);
    }
    private void OnObjectRequest(FocusQuery q,NetContext ctx)
    {
        if(_personal?.Inspect(ctx.Player,q) is {} result)ctx.Reply(result);
    }
    private void OnOwn(OwnRequest query,NetContext ctx)
    {
        if(_personal?.Read(ctx.Player,query) is {} answer)ctx.Reply(answer);
    }
    private void OnPersonalReply(OwnReply reply,NetContext ctx)
    {
        if(ctx.Sender.IsServer)_feed?.Receive(reply);
    }
    private IDisposable? _serverPage;
    private readonly HudModules _modules = new();
    private InspectionProvider? _provider;
    private ModConfig<ClientSettings>? _preferences;
    private EventSubscription? _render;

    public override void OnLoad()
    {
        ExperimentalProfile.Verify(Environment.GetEnvironmentVariable(ExperimentalProfile.RootVariable),
            Config.Directory, () => Context.DataDirectory);
        var serverSettings = ExperimentalProfile.Register<ServerSettings>(ConfigKind.Server);
        _server = new(serverSettings);
        var access=Config.Register<AdditionalAccess>(ConfigKind.Server, ExperimentalProfile.Access);
        _personal=new(access,WatchReceipts){Wildlife=()=>serverSettings.Value.Access.Enabled&&
            serverSettings.Value.Access.AllowCrosshairPanel&&serverSettings.Value.Targets.AllowPassiveWildlifeInspection};
        _server.Extra=(player,snapshot)=>
        {
            if(_personal?.Annotate(player,snapshot,serverSettings.Value) is not {} extra)return;
            if(Client.IsClient&&Client.IsHosting&&player==Client.LocalPlayer)_feed?.ReceiveTags(extra);
            else _own?.SendTo(player,extra);
        };
        if(ServerUi.Available)_access=ServerUi.Register(new AccessWindow(access).Window);
        if (ServerUi.Available)
            _serverPage = ServerUi.Register(new ServerSettingsPage(serverSettings).Window);
        if (Network.Available)
        {
            _frame=Network.Channel(FrameChannelName,"1",required:false,maxMessageBytes:512)
                .Register<GainRequest>(3,(q,c)=>{if(_personal?.Poll(c.Player,q) is {} r)c.Reply(r);},NetDirection.ToServer)
                .Register<GainBatch>(4,(r,c)=>{if(c.Sender.IsServer)_feed?.GotGains(r);},NetDirection.ToClient)
                .Register<FrameQuery>(1,(q,c)=>{if(_personal?.Identify(c.Player,q) is {} r)c.Reply(r);},NetDirection.ToServer)
                .Register<FrameReply>(2,(r,c)=>{if(c.Sender.IsServer)_feed?.FrameResult(r);},NetDirection.ToClient);
            _own=Network.Channel(SelfChannelName,"4",required:false,maxMessageBytes:1024)
                .Register<OwnRequest>(1,OnOwn,NetDirection.ToServer)
                .Register<OwnReply>(2,OnPersonalReply,NetDirection.ToClient)
                .Register<FocusQuery>(4,OnObjectRequest,NetDirection.ToServer)
                .Register<FocusReply>(5,(message,ctx)=>{if(ctx.Sender.IsServer)_feed?.FocusResult(message);},NetDirection.ToClient)
                .Register<Annotations>(3,(message,context)=>{if(context.Sender.IsServer)_feed?.ReceiveTags(message);},NetDirection.ToClient);
            _channel = Network.Channel(ChannelName, "2", required: false, maxMessageBytes: 4096)
                .Register<InspectRequest>(1, OnInspectRequest, NetDirection.ToServer)
                .Register<EnemySnapshot>(2, OnReply, NetDirection.ToClient);
        }

        if (Client.IsClient)
        {
            _preferences = ExperimentalProfile.Register<ClientSettings>(ConfigKind.Client);
            _provider = new(_channel);
            _client = new(_preferences, _provider, Context.Files, Context.Tasks);
            _modules.Register(_client);
            _preferences.Changed += SettingsChanged;
            ApplyDemand();
            if (Ui.Available)
            {
                _legend = new(Context.Files);
                if (Hud.Available && Ui.Menus.Available)
                {
                    _editor = new PanelEditor(Context.DataDirectory, _preferences.Value.Hud.Enabled);
                    _editor.Artwork(Context.Files);
                    _client.DrawItems=_editor.DrawItems;_client.Replaced=_editor.ReplacesPanel;_client.OverheadArt=_editor.OverheadArt;
                    _feed=new(RequestOwn){Classic=()=>_client?.CurrentView,RequestFocus=RequestObject,AskFrame=RequestIdentity,
                        AskGains=RequestGains,SupportsGains=()=>Client.IsHosting||_frame?.ReachesServer==true};
                    _editor.Attach(_feed);
                    _editor.RegisterBindings();
                }
                if (!_legend.HasImage)
                    Log.Warn("The Enemy HUD Legend image is missing. The legend uses its text fallback.");
            }
        }
        Log.Info("Embervale HUD private Classic ready. Inspection protocol v2.");
    }

    // Reload and host-side settings may arrive on a different thread.
    private void SettingsChanged(ConfigChangedEvent change) => Client.Post(ApplyDemand);

    private void ApplyDemand()
    {
        if (_preferences?.Value is not { } s) return;
        _editor?.SetMaster(s.Hud.Enabled);
        _client?.InvalidateStyle();
        if (!s.Hud.Enabled || (!s.CrosshairPanel.ShowCrosshairPanel && !s.OverheadHud.ShowOverheadStrip))
        {
            // A menu hides the view temporarily. Only an explicit setting
            // change ends this player's interest in new combat events.
            _client?.Suspend();
            _provider?.Withdraw((player, request) =>
                Context.Scheduler.Post(() => _server.TryRequest(player, request, out _)));
        }
        if (!EnemyClient.HasDemand(s))
        {
            Unbind();
            return;
        }
        if (_render != null) return;
        _render = Events.On<RenderFrameEvent>(_modules.Draw);
        Client.Tick += _modules.Tick;
        Context.Tick.Post += OnHostTick;
        _modules.SetEnabled(true);
    }

    private void Unbind()
    {
        _modules.SetEnabled(false);
        if (_render == null) return;
        Client.Tick -= _modules.Tick;
        Context.Tick.Post -= OnHostTick;
        _render.Dispose();
        _render = null;
    }

    public override void OnUnload()
    {
        if (_preferences != null) _preferences.Changed -= SettingsChanged;
        _preferences = null;
        Unbind();
        _modules.Dispose();
        _client = null;
        _editor?.Dispose();
        _editor = null;
        _feed=null;
        _personal?.Dispose();
        _personal=null;
        _frame?.Dispose();_own?.Dispose();
        _access?.Dispose();
        _legend?.Dispose();
        _serverPage?.Dispose();
        _channel?.Dispose();
        ResetWorld();
    }

    private void OnInspectRequest(InspectRequest request, NetContext context)
    {
        if (_server.TryRequest(context.Player, request, out var snapshot) && !context.Reply(snapshot))
            HudDiagnostics.SendFailed();
    }

    private void OnReply(EnemySnapshot snapshot, NetContext context)
    {
        if (context.Sender.IsServer)
            _client?.OnReply(snapshot, context.Sender);
    }

    private void OnHostTick(in TickInfo tick)
    {
        if (_provider is { Waiting: true } && Client.IsHosting) _provider.Pump(_server);
    }

    [Subscribe]
    private void OnTarget(CreatureTargetEvent change) => _server.OnTarget(change);

    [Subscribe]
    private void OnDamage(EntityDamagedEvent hit) => _server.OnDamage(hit);

    [Subscribe]
    private void OnPlayerLeft(PlayerLeftEvent change) { _server.Forget(change.Player.Entity); _personal?.Forget(change.Player.Entity); }

    [Subscribe]
    private void OnServerStarted(ServerStartedEvent change)
    {
        ResetWorld();
#if HUD_LAB
        HudDiagnostics.LogCapabilities(message => Log.Info(message));
#endif
    }

    [Subscribe]
    private void OnServerStopping(ServerStoppingEvent change) => ResetWorld();

    private void ResetWorld()
    {
        _editor?.WorldChanged();
        _feed?.Reset();
        _personal?.Dispose();
        _server?.Clear();
        _provider?.Cancel();
    }
}
