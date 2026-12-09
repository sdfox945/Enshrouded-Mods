using Kiln;

namespace SkillPointRewards;

public sealed partial class SkillPointRewardsMod
{
    private const string ChannelName = "skill-point-rewards:applied";
    private ModConfig<SkillPointSettings> _settings = null!;
    private NetChannel? _channel;
    private volatile ServerRewardSnapshot? _serverRewards;
    private RewardSnapshot? _clientRewards;
    private ReceivedRewards? _remote;
    private ulong _clientSession;
    private bool _readWarning;
    private bool _clientTickRegistered;
    private volatile AltarDisplay _display = new(null, null, "", "", "");

    public override void OnLoad()
    {
        _settings = Config.Register<SkillPointSettings>();
        if (Network.Available)
        {
            _channel = Network.Channel(ChannelName, required: false, maxMessageBytes: 4096)
                .Register<RewardSnapshot>(1, ReceiveServerRewards, NetDirection.ToClient);
            _channel.Ready += OnChannelReady;
        }

        Context.Tick.Post += OnServerTick;
        if (Client.IsClient)
        {
            Client.Tick += OnClientTick;
            _clientTickRegistered = true;
            RegisterAltarRewardScreen();
        }
    }

    public override void OnUnload()
    {
        Context.Tick.Post -= OnServerTick;
        if (_clientTickRegistered)
            Client.Tick -= OnClientTick;
        if (_channel is not null)
        {
            _channel.Ready -= OnChannelReady;
            _channel.Dispose();
        }
    }

    private void OnServerTick(in TickInfo tick)
    {
        if (_serverRewards is not null || Lifecycle.Phase != ServerPhase.Running || tick.Step % 60 != 0)
            return;
        var session = Client.ServerWorldSession;
        if (ReadSnapshot() is not { } rewards)
            return;

        _serverRewards = new(session, rewards);
        if (rewards.FitsChannel)
            _channel?.SendToAll(rewards);
    }

    [Subscribe]
    private void OnServerStopping(ServerStoppingEvent e) => _serverRewards = null;

    [Subscribe]
    private void OnServerStarted(ServerStartedEvent e) => _serverRewards = null;

    private RewardSnapshot? ReadSnapshot()
    {
        try
        {
            return RewardSnapshot.ReadApplied();
        }
        catch (KilnUnavailableException exception)
        {
            if (!_readWarning)
            {
                _readWarning = true;
                Log.Warn($"Applied skill-point values are temporarily unavailable: {exception.Message}");
            }
            return null;
        }
    }

    private void OnChannelReady(NetPeer peer)
    {
        if (!peer.IsServer && _serverRewards?.Rewards is { FitsChannel: true } rewards && _channel is { } channel)
            channel.SendTo(peer, rewards);
    }

    private void ReceiveServerRewards(RewardSnapshot rewards, NetContext context)
    {
        if (context.Sender.IsServer)
            _remote = new ReceivedRewards(context.Sender, rewards);
    }

    private void OnClientTick(in TickInfo tick)
    {
        var session = Client.ClientWorldSession;
        if (_clientSession != session)
        {
            _clientSession = session;
            _clientRewards = null;
            _display = new(null, null, "", "", "");
        }

        if (tick.Step % 30 != 0)
            return;

        var state = Client.State;
        // A hosted game has a separate server tick thread. Reuse its snapshot for this world.
        var rewards = state switch
        {
            ClientState.Hosting when _serverRewards is { } hosted && hosted.Session == Client.ServerWorldSession
                => hosted.Rewards,
            ClientState.Remote when Game.IsTickThread => _clientRewards ??= ReadSnapshot(),
            _ => null
        };
        if (rewards is null)
            return;

        var peer = state == ClientState.Remote && Network.Available ? Network.Server : null;
        var server = _remote is { } received && ReferenceEquals(peer, received.Peer) ? received.Rewards : null;
        var comparison = server is not null ? rewards.CompareTo(server)
            : state == ClientState.Remote ? "Server values unavailable" : "";
        _display = new(RewardValues.From(rewards), server is null ? null : RewardValues.From(server),
            DescribePendingSettings(), comparison, server is null ? "" : rewards.FirstWorldDifference(server));
    }

    private string DescribePendingSettings()
    {
        var pending = _settings.PendingRestart;
        if (pending.Count == 0)
            return "";

        var saved = _settings.Entries
            .Where(entry => pending.Contains(entry.Path, StringComparer.OrdinalIgnoreCase))
            .Select(entry => entry.Path switch
            {
                "pointsPerLevel" => $"level {entry.FileValue}",
                "pointsPerShroudRoot" => $"roots {entry.FileValue}",
                "pointsPerElixirWell" => $"wells {entry.FileValue}",
                _ => "location overrides"
            });
        return $"After restart: {string.Join(", ", saved)}";
    }

    private void RegisterAltarRewardScreen()
    {
        var screen = HudScreen.FlameAltar;
        var support = Ui.GameScreenRows.Support(screen);
        if (!Ui.Available || !support.Available || !support.ActionRows)
        {
            Log.Warn($"Flame Altar reward display is unavailable: {support.UnavailableReason}");
            return;
        }

        var details = Ui.Screen("Skill Point Rewards", DrawAltarRewards,
            new UiScreenOptions { Style = UiStyle.Game, Width = 440, Height = 490 });
        var result = Ui.GameScreenRows.Set("rewards", new GameScreenRow(screen, "Skill Point Rewards")
        {
            Place = GameScreenRowPlace.After,
            OnPress = _ => details.Open()
        });
        if (!result.Ok)
            Log.Warn($"Could not add the Flame Altar reward action: {result.Reason}");
    }

    private static void DrawRewardValues(UiDraw ui, RewardValues values)
    {
        ui.Text($"Per level: {values.Level}");
        ui.Text($"Shroud Root: {values.Root}");
        ui.Text($"Elixir Well: {values.Well}");
        ui.Text($"Cold Heights split: {values.Cold}");
    }

    private void DrawAltarRewards(UiDraw ui)
    {
        var display = _display;
        ui.Separator("Applied rewards");
        if (display.Local is { } local)
            DrawRewardValues(ui, local);
        else
            ui.Text("Waiting for game data");

        if (display.Pending.Length != 0)
            ui.TextWrapped(display.Pending);

        if (display.Comparison.Length != 0)
        {
            ui.Separator("Server rewards");
            ui.TextWrapped(display.Comparison);
            if (display.Server is { } server)
                DrawRewardValues(ui, server);
            if (display.Location.Length != 0)
                ui.TextWrapped($"First differing location: {display.Location}");
        }
    }

    [Subscribe]
    private void OnLevelChanged(PlayerLevelChangedEvent e)
    {
        if (e.Request != 0 || e.Player is null || e.OldLevel < 1 || e.NewLevel <= e.OldLevel)
            return;
        if (_serverRewards?.Rewards is { } rewards)
            Notify(e.Entity, (e.NewLevel - e.OldLevel) * rewards.Level, "level-up");
    }

    [Subscribe]
    private void OnKnowledgeChanged(KnowledgeChangedEvent e)
    {
        if (!e.Gained || e.IsWorld || e.ByKiln || e.Player is null)
            return;
        if (_serverRewards?.Rewards.TryWorldReward(e.Id, out var reward) != true)
            return;

        var source = reward.Kind switch
        {
            RewardKind.ColdHeights => "Cold Heights well root",
            RewardKind.Well => "Elixir Well",
            _ => "Shroud Root"
        };
        Notify(e.Target, reward.Points, source);
    }

    private void Notify(EntityId player, int points, string source)
    {
        if (_settings.Value.RewardNotifications && points > 0 && Chat.Available
            && !Chat.Tell(player, $"Skill Point Rewards: +{points} skill {(points == 1 ? "point" : "points")} ({source})."))
            Log.Debug("The player left before their skill-point receipt could be delivered.");
    }

    private sealed record ServerRewardSnapshot(uint Session, RewardSnapshot Rewards);
    private sealed record ReceivedRewards(NetPeer Peer, RewardSnapshot Rewards);
    private sealed record AltarDisplay(RewardValues? Local, RewardValues? Server, string Pending, string Comparison,
        string Location);

    private sealed record RewardValues(string Level, string Root, string Well, string Cold)
    {
        public static RewardValues From(RewardSnapshot rewards) => new($"+{rewards.Level}",
            rewards.Describe(RewardKind.Root), rewards.Describe(RewardKind.Well), rewards.ColdSplit());
    }
}
