using System.Numerics;
using Kiln;

namespace VeinMining;

public sealed class VeinMiningMod : Mod
{
    private const int SampleInterval = 100;
    private const int SampleLifetime = 300;
    private const double ImpactTolerance = 1.5;
    private const int SampleEdge = 5;

    private readonly Dictionary<EntityId, MiningState> _players = new();
    private readonly Dictionary<EntityId, PendingChain> _pending = new();
    private ModConfig<VeinMiningConfig> _config = null!;
    private CommandRegistration? _toggleCommand;
    private CommandRegistration? _settingsCommand;
    private VeinMiningAdminPanel? _adminPanel;
    private VoxelMaterialCatalog? _excavationCatalog;
    private bool[]? _excavationMaterials;
    private IDisposable? _adminWindow;
    private NetChannel? _gestures;
    private NetChannel? _previewChannel;
    private VeinMiningClient? _client;
    private volatile HostedMiningView? _hostedView;
    private bool _running;

    public override void OnLoad()
    {
        _running = true;
        _config = Config.Register<VeinMiningConfig>(ConfigKind.Server);
        if (IsServerWorld)
            RegisterServerControls();

        NetChannel? legacy = null;
        if (Network.Available)
        {
            legacy = Network.Channel(VeinControls.Channel, VeinControls.Version, required: false)
                .Register<VeinToggleRequest>(OnRemoteToggle, NetDirection.ToServer)
                .Register<VeinToggleReply>(OnRemoteResult, NetDirection.ToClient);
            _gestures = Network.Channel(VeinControls.GestureChannel, VeinControls.Version, required: false)
                .Register<MiningGesture>(OnGesture, NetDirection.ToServer)
                .Register<MiningModeState>((modes, context) => _client?.ReceiveModes(modes, context), NetDirection.ToClient)
                .Register<VeinToggleReply>(OnRemoteResult, NetDirection.ToClient);
            _previewChannel = Network.Channel(VeinControls.PreviewChannel, VeinControls.PreviewVersion, required: false)
                .Register<VeinPreviewRequest>(OnPreviewRequested, NetDirection.ToServer)
                .Register<VeinPreviewState>((preview, context) => _client?.ReceivePreview(preview, context), NetDirection.ToClient);
        }

        if (Client.IsClient && Ui.Available)
        {
            MigrateClientConfig();
            _client = new VeinMiningClient(SubmitHostedGesture, SubmitHostedToggle, () => _hostedView);
            _client.Start(legacy, _gestures, _previewChannel);
        }

        Context.Tick.Pre += SampleAim;
        _config.Changed += change =>
        {
            _excavationMaterials = null;
            foreach (var (player, state) in _players)
            {
                ChangeMode(state, state.Mode);
                if (_gestures is not null && Network.Available && Network.PeerOf(player) is { State: NetPeerState.Ready } peer &&
                    peer.HasChannel(VeinControls.GestureChannel))
                    _ = _gestures.SendTo(peer, ModeState(state));
                PublishPreview(player);
            }
        };
    }

    private void RegisterServerControls()
    {
        _toggleCommand ??= Commands.Register("vein", OnToggleCommand, usage: "/vein [status]",
            description: "Toggle vein mining or show its status.");
        _settingsCommand ??= Commands.Register("veinsettings", OnSettings, CommandPermission.Admin,
            usage: "/veinsettings [key] [value]", description: "Read or change the world's live vein mining settings.");
        if (_adminWindow is null && ServerUi.Available)
        {
            _adminPanel = new VeinMiningAdminPanel(_config);
            _adminWindow = ServerUi.Register(_adminPanel.Window);
        }
    }

    private void MigrateClientConfig()
    {
        var legacy = Path.Combine(Config.Directory, "vein-mining-keys-client.json");
        var current = Path.Combine(Config.Directory, "vein-mining-client.json");
        if (!File.Exists(legacy) || File.Exists(current))
            return;

        try
        {
            File.Copy(legacy, current, overwrite: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not copy the legacy Vein Mining Keys preferences: {exception.Message}");
        }
    }

    public override void OnUnload()
    {
        _running = false;
        _client?.Stop();
        EndWorld(restore: IsServerWorld);
    }

    [Subscribe]
    private void Draw(RenderFrameEvent frame) => _client?.Draw(frame);

    private static bool IsServerWorld => Client.IsDedicatedServer || Client.IsHosting;

    internal static bool IsLocalHostPlayer(EntityId player) =>
        !player.IsNone && Client.IsHosting && Client.LocalPlayer == player;

    private void OnSettings(CommandContext command)
    {
        if (command.Count == 0)
        {
            command.Reply(string.Join("\n", _config.Entries.Select(entry => $"{entry.Path} = {entry.Value}")));
            return;
        }

        var setting = _config.Entries.FirstOrDefault(entry => string.Equals(entry.Path, command.Args[0], StringComparison.OrdinalIgnoreCase));
        if (setting is null || command.Count > 2)
        {
            command.Reply("Use /veinsettings to list keys, then /veinsettings <key> [value].");
            return;
        }

        if (command.Count == 1)
        {
            command.Reply($"{setting.Path} = {setting.Value}. {setting.Comment}");
            return;
        }

        command.Reply(VeinMiningConfig.TrySaveSetting(_config, setting.Path, command.Args[1], out var error)
            ? $"{setting.Path} = {_config.Get(setting.Path)}. Saved and applied to the next chain."
            : error);
    }

    private void OnToggleCommand(CommandContext command)
    {
        var player = command.Source.Player;
        if (!command.Source.IsPlayer || player.IsNone)
        {
            command.Reply("Use /vein in game.");
            return;
        }

        if (command.Count != 0)
        {
            if (command.Count != 1 || !string.Equals(command.Args[0], "status", StringComparison.OrdinalIgnoreCase))
                command.Reply("Use /vein or /vein status.");
            else if (_players.TryGetValue(player, out var enabled))
                command.Reply($"Mining {(enabled.Active(Environment.TickCount64) ? "on" : "off")}. " +
                    $"Mode: {VeinControls.ModeName(enabled.Mode)}. Target: {enabled.TargetStatus}. Last strike: {enabled.StrikeStatus}.");
            else
                command.Reply("Vein mining off. Use /vein to turn it on.");
            return;
        }

        command.Reply(Toggle(player).Message);
        PublishPreview(player);
    }

    private void OnRemoteToggle(VeinToggleRequest request, NetContext context)
    {
        if (!IsServerWorld || context.Player.IsNone || context.Sender.State != NetPeerState.Ready)
            return;

        var reply = Toggle(context.Player);
        if (!context.Reply(reply))
            Log.Warn("Could not return the vein mining setting to the requesting player.");
        PublishPreview(context.Player);
    }

    private void OnPreviewRequested(VeinPreviewRequest request, NetContext context)
    {
        if (IsServerWorld && !context.Player.IsNone && context.Sender.State == NetPeerState.Ready &&
            !context.Reply(PreviewOf(context.Player)))
            Log.Warn("Could not return the vein mining preview state.");
    }

    private void OnGesture(MiningGesture gesture, NetContext context)
    {
        var player = context.Player;
        if (!IsServerWorld || player.IsNone || context.Sender.State != NetPeerState.Ready)
            return;

        var (modes, reply) = ApplyGesture(player, gesture);
        if (modes is { } state)
            _ = context.Reply(state);
        if (reply is { } result)
            _ = context.Reply(result);
    }

    private (MiningModeState? Modes, VeinToggleReply? Reply) ApplyGesture(EntityId player, MiningGesture gesture)
    {
        var state = StateFor(player);
        long now = Environment.TickCount64;
        MiningModeState? modes = null;
        VeinToggleReply? reply = null;
        switch (gesture.Action)
        {
            case MiningGestureAction.Query:
                return (ModeState(state), null);
            case MiningGestureAction.KeepToggleArmed:
            case MiningGestureAction.DisarmOnToolSwitch:
                bool keepArmed = gesture.Action == MiningGestureAction.KeepToggleArmed;
                if (state.KeepToggleArmed != keepArmed)
                {
                    state.KeepToggleArmed = keepArmed;
                    state.NextSample = 0;
                }
                return default;
            case MiningGestureAction.CycleMode when Capabilities.Is("kiln.players") && CanMine(player) && !IsGliding(player) &&
                Players.Find(player) is { } actor && ReadMiningTool(actor).Pickaxe:
                ChangeMode(state, ModeState(state).Cycle(state.Mode, 1));
                modes = ModeState(state);
                break;
            case MiningGestureAction.Hold when gesture.PressId != 0 && CanMine(player):
                bool began = state.PressId != gesture.PressId;
                if (began)
                {
                    state.PressId = gesture.PressId;
                    state.StrikeDuringPress = false;
                    state.NextSample = 0;
                }

                var previous = state.Mode;
                ChangeMode(state, gesture.Mode);
                state.HoldUntil = now + VeinControls.HoldLeaseMilliseconds;
                if (began || previous != state.Mode)
                    modes = ModeState(state);
                break;
            case MiningGestureAction.Release when state.PressId == gesture.PressId:
            case MiningGestureAction.Tap when state.PressId == gesture.PressId:
                if (gesture.Action == MiningGestureAction.Tap && state.IsHeld(now) && !state.StrikeDuringPress)
                    reply = Toggle(player);
                state.PressId = 0;
                state.HoldUntil = 0;
                break;
            default:
                return default;
        }

        if (!state.Active(now))
            state.Aim = null;
        PublishPreview(player);
        return (modes, reply);
    }

    private bool SubmitHostedGesture(MiningGesture gesture) => QueueHostedInput(player =>
    {
        var (_, reply) = ApplyGesture(player, gesture);
        return reply;
    });

    private bool SubmitHostedToggle() => QueueHostedInput(player => Toggle(player));

    private bool QueueHostedInput(Func<EntityId, VeinToggleReply?> action)
    {
        var session = HostedMiningSession.Capture();
        if (!session.IsCurrent)
            return false;

        // Client input is on the main thread. The host owns the mining state and world writes.
        Context.Scheduler.Post(() =>
        {
            if (session.IsCurrent && action(session.Player) is { } result)
                ShowHostedResult(session, result);
        });
        return true;
    }

    private static void ShowHostedResult(HostedMiningSession session, VeinToggleReply result) =>
        Client.Post(() =>
        {
            if (session.IsCurrent)
                VeinMiningClient.ShowResult(result);
        });

    private static void OnRemoteResult(VeinToggleReply result, NetContext context)
    {
        var sender = context.Sender;
        if (Client.IsRemote && sender == Network.Server)
            Client.Post(() =>
            {
                if (Client.IsRemote && Network.Available && sender == Network.Server)
                    VeinMiningClient.ShowResult(result);
            });
    }

    private MiningModeState ModeState(MiningState state) => new(state.Mode, _config.Value.EnabledModes);

    private void ChangeMode(MiningState state, MiningMode mode)
    {
        if (!ModeState(state).Allows(mode))
            mode = MiningMode.Vein;
        if (state.Mode == mode)
            return;

        state.Mode = mode;
        state.NextSample = 0;
        state.Aim = null;
    }

    private MiningState StateFor(EntityId player)
    {
        if (!_players.TryGetValue(player, out var state))
            _players.Add(player, state = new MiningState());
        return state;
    }

    private VeinPreviewState PreviewOf(EntityId player) =>
        _players.TryGetValue(player, out var state) && state.Active(Environment.TickCount64) && CanMine(player)
            ? new(true, state.Aim?.OreName ?? "")
            : new(false, "");

    private void PublishPreview(EntityId player)
    {
        if (IsLocalHostPlayer(player) || _previewChannel is null || !Network.Available ||
            !_players.TryGetValue(player, out var state))
            return;

        var preview = PreviewOf(player);
        if (state.LastPublishedPreview == preview ||
            Network.PeerOf(player) is not { State: NetPeerState.Ready } peer || !peer.HasChannel(VeinControls.PreviewChannel))
            return;

        // Periodic client requests always get a fresh reply, even when this push is unchanged.
        if (_previewChannel.SendTo(peer, preview))
            state.LastPublishedPreview = preview;
        else
            Log.Warn("Could not update a player's vein mining preview.");
    }

    private VeinToggleReply Toggle(EntityId player)
    {
        var state = StateFor(player);
        if (state.Latched)
        {
            state.Latched = false;
            state.Aim = null;
            return new(VeinToggleState.Off);
        }
        if (!CanMine(player))
            return new(VeinToggleState.Unavailable);

        state.Latched = true;
        state.NextSample = 0;
        return new(VeinToggleState.On);
    }

    [Subscribe]
    private void OnPlayerLeft(PlayerLeftEvent e)
    {
        _players.Remove(e.Player.Entity);
        _adminPanel?.Forget(e.Player.Entity);
    }

    [Subscribe]
    private void OnWorldStarted(ServerStartedEvent e)
    {
        if (Client.IsHosting)
        {
            EndWorld(restore: false);
            RegisterServerControls();
        }
    }

    [Subscribe]
    private void OnWorldStopping(ServerStoppingEvent e) => EndWorld(restore: true);

    private void EndWorld(bool restore)
    {
        _excavationCatalog = null;
        _excavationMaterials = null;
        _hostedView = null;
        _players.Clear();
        _adminPanel?.Clear();
        _adminWindow?.Dispose();
        _adminWindow = null;
        _adminPanel = null;
        _toggleCommand?.Dispose();
        _toggleCommand = null;
        _settingsCommand?.Dispose();
        _settingsCommand = null;
        // A combined mod survives leaving a hosted world. Retire its in-flight writes before another world can start.
        bool canRestore = restore && Capabilities.Is("kiln.build");
        foreach (var chain in _pending.Values)
        {
            if (canRestore && !chain.PayoutStarted)
                for (int i = chain.Committed.Count - 1; i >= 0; i--)
                    RestoreWrite(chain, i);
            chain.WorldEnded = true;
        }
        _pending.Clear();
    }

    private void SampleAim(in TickInfo tick)
    {
        if (!IsServerWorld)
            return;

        VoxelMaterialCatalog? materials = null;
        long now = Environment.TickCount64;
        var settings = _config.Value;
        foreach (var (entity, state) in _players)
        {
            if (!state.Active(now))
            {
                if (state.Aim is not null || state.LastPublishedPreview is { Active: true })
                {
                    state.Aim = null;
                    PublishPreview(entity);
                }
                continue;
            }
            if (now < state.NextSample)
                continue;

            state.NextSample = now + SampleInterval;
            string? previous = state.Aim?.OreName;
            state.Aim = ReadAim(entity, state, ref materials, now, settings, _pending.ContainsKey(entity), out var status);
            state.TargetStatus = status;
            if (state.ToolDisarmed)
            {
                state.ToolDisarmed = false;
                var result = new VeinToggleReply(VeinToggleState.ToolSwitched);
                if (IsLocalHostPlayer(entity))
                    ShowHostedResult(HostedMiningSession.Capture(), result);
                else if (_gestures is { } gestures && Network.Available &&
                    Network.PeerOf(entity) is { State: NetPeerState.Ready } peer && peer.HasChannel(VeinControls.GestureChannel))
                    _ = gestures.SendTo(peer, result);
                PublishPreview(entity);
            }
            else if (previous != state.Aim?.OreName)
                PublishPreview(entity);
        }
        if (Client.IsHosting)
            UpdateHostedView();
    }

    private void UpdateHostedView()
    {
        var session = HostedMiningSession.Capture();
        if (session.Player.IsNone)
        {
            _hostedView = null;
            return;
        }

        var modes = _players.TryGetValue(session.Player, out var state)
            ? ModeState(state) : new MiningModeState(MiningMode.Vein, _config.Value.EnabledModes);
        var preview = PreviewOf(session.Player);
        var previous = _hostedView;
        if (previous is null || previous.Session != session || previous.Modes != modes || previous.Preview != preview)
            _hostedView = new(session, modes, preview);
    }

    private static OreAim? ReadAim(EntityId entity, MiningState state, ref VoxelMaterialCatalog? materials, long now, VeinMiningConfig settings,
        bool chainInProgress, out string status)
    {
        status = "server target services unavailable";
        if (!Capabilities.Is("kiln.players") || !Capabilities.Is("queries.voxel_ray") ||
            !Capabilities.Is("kiln.build") || !CanMine(entity))
            return null;

        status = "player position unavailable";
        if (Players.Find(entity) is not { Position: { } position } player || Build.Grid is not { CellSize: > 0 } grid)
            return null;

        if (IsGliding(entity))
        {
            state.ObserveTool(known: true, miningTool: false);
            status = "mining is paused while gliding";
            return null;
        }

        var (item, name, known, pickaxe, sieve) = ReadMiningTool(player);
        state.ObserveTool(known, pickaxe || sieve);
        if (!pickaxe && !sieve)
        {
            status = $"no supported pickaxe held ({(string.IsNullOrEmpty(name) ? "unknown item" : name)})";
            return null;
        }

        status = "mining chain in progress";
        if (chainInProgress)
            return null;

        status = "player aim unavailable";
        if (ReadView(entity) is not { } aim)
            return null;

        // Pickaxe targeting needs the first voxel and its material. The spell aim point may
        // return the ground beneath a miss or a creature, and does not expose the hit voxel.
        double maxStrikeDistance = settings.MaxStrikeDistanceMeters;
        double cameraOffset = aim.Origin.DistanceTo(position);
        double start = Math.Max(0, Math.Min(aim.Distance, cameraOffset) - 0.5);
        var from = aim.At(start);
        var to = aim.At(cameraOffset + maxStrikeDistance);
        status = "aim ray is invalid or exceeds Kiln's ray limit";
        if (!IsValidAimRay(from, to))
            return null;

        var ray = Queries.RaycastVoxels(from, to);
        if (!ray.Ok || ray.Hit is not { } hit)
        {
            status = ray.Reason ?? "aim missed terrain";
            return null;
        }

        status = "aimed terrain is outside the configured strike distance";
        if (position.DistanceTo(hit.Position) > maxStrikeDistance)
            return null;

        var hitVoxel = new Voxel(hit.Voxel);
        uint reportedMaterial = hitVoxel.IsAir ? hit.Material : hitVoxel.Material;
        if (reportedMaterial is 0 or >= 128)
        {
            status = $"aimed surface is not an eligible deposit (material {reportedMaterial})";
            return null;
        }

        materials ??= Content.TryGetVoxelMaterials();
        if (materials is not { Available: true })
        {
            status = materials?.Reason is { Length: > 0 } reason ? reason : "waiting for the terrain material catalog";
            return null;
        }

        byte materialId = (byte)reportedMaterial;
        var material = materials.Get(materialId);
        if (material is null)
        {
            status = $"aimed surface is not an eligible deposit (material {reportedMaterial})";
            return null;
        }

        var group = VeinEligibility.GroupOf(material, sieve);
        if (state.Mode == MiningMode.Vein)
        {
            if (!settings.Includes(material.LootItem, group))
            {
                status = $"{material.DisplayName} is not enabled for this tool";
                return null;
            }
        }
        else
        {
            if (sieve || !settings.AllowsExcavation(material))
            {
                status = $"{material.DisplayName} is unsuitable for excavation";
                return null;
            }
        }

        var cell = Build.CellOf(hit.Position);
        var sampleBox = new CellBox(cell.X - 2, cell.Y - 2, cell.Z - 2, SampleEdge, SampleEdge, SampleEdge);
        status = "target terrain is not fully loaded";
        // ReadAim returns before this point while a chain owns the accepted strike's snapshot.
        var before = state.AimCells ??= new Voxel[sampleBox.Count];
        if (!Build.ReadInto(sampleBox, before))
            return null;

        // Terrain triangles can end over an empty interpolation cell. Use the closest matching solid voxel.
        status = "ore was reported but no matching solid cell was near the surface";
        var seed = VeinSelection.FindSurfaceCell(sampleBox, before, materialId, grid.CellSize * 1.3, grid, hit.Position);
        if (seed is not { } oreCell)
            return null;

        status = state.Mode == MiningMode.Vein ? material.DisplayName : $"{VeinControls.ModeName(state.Mode)} · {material.DisplayName}";
        return new OreAim(now, hit.Position, oreCell, sampleBox, before, materialId, material.LootItem,
            material.ExchangeRate.GetValueOrDefault(1), status, group, state.Mode, item,
            ExcavationShape.CardinalDirection(aim.Direction.X, aim.Direction.Z));
    }

    private static bool IsGliding(EntityId player) => PlayerStates.Is(player, PlayerStateId.Gliding);

    private static (ItemId Item, string? Name, bool Known, bool Pickaxe, bool Sieve) ReadMiningTool(Player player)
    {
        var equipment = player.Equipment;
        var held = equipment?.Held ?? default;
        var item = new ItemId(held.Id);
        if (equipment is null && Capabilities.Is("items.instances"))
            item = Items.Held(player.Entity).Item;

        string? name = held.Name;
        bool sieve = VeinEligibility.IsMiningSieve(item);
        bool pickaxe = !sieve && VeinEligibility.IsPickaxe(item, name ?? Items.Get(item)?.Name, out name);
        return (item, name, equipment is not null || !item.IsNone, pickaxe, sieve);
    }

    private static MiningView? ReadView(EntityId player)
    {
        if (Capabilities.Is("players.aim") && PlayerStates.AimOf(player) is { } aim)
            return new(aim.Origin, aim.Direction, aim.Distance);

        // The host's own camera is in this process, even when no replicated camera sample is available.
        if (IsLocalHostPlayer(player) && Ui.Available && Render.Camera is { Valid: true, AgeMs: <= 250 } camera)
            return new(camera.Position, camera.Forward, camera.Distance);

        return null;
    }

    private readonly record struct MiningView(WorldPosition Origin, Vector3 Direction, float Distance)
    {
        public WorldPosition At(double meters) =>
            new(Origin.X + Direction.X * meters, Origin.Y + Direction.Y * meters, Origin.Z + Direction.Z * meters);
    }

    internal static bool IsValidAimRay(WorldPosition from, WorldPosition to)
    {
        if (from.DistanceTo(to) is not (> 0 and <= Queries.MaxRayLength))
            return false;

        // Kiln also validates the single-precision endpoints sent to the game.
        var delta = to.ToVector3() - from.ToVector3();
        float gameLength = MathF.Sqrt(delta.X * delta.X + delta.Y * delta.Y + delta.Z * delta.Z);
        return gameLength is > 1e-20f and <= (float)Queries.MaxRayLength;
    }

    [Subscribe]
    private void OnDig(BuildEvent e)
    {
        if (!IsServerWorld || e.Kind != BuildKind.Terraform || e.TerraformType != 0 || !_players.TryGetValue(e.Player, out var state))
            return;

        long now = Environment.TickCount64;
        if (!state.Active(now))
            return;
        if (state.IsHeld(now))
            state.StrikeDuringPress = true;
        state.StrikeStatus = $"game reported {e.Outcome}";
        if (e.Outcome != BuildOutcome.Done)
            return;

        state.StrikeStatus = "no recent eligible mining target";
        if (state.Aim is not { } aim || now - aim.Milliseconds > SampleLifetime ||
            !CanMine(e.Player) || IsGliding(e.Player) || !Capabilities.Is("kiln.build") || !ModeState(state).Allows(aim.Mode) ||
            (aim.Mode == MiningMode.Vein && !_config.Value.Includes(aim.Loot, aim.Group)))
            return;

        state.StrikeStatus = "strike did not match the aimed ore";
        if (e.Position.DistanceTo(aim.Point) > ImpactTolerance || Build.Grid is not { CellSize: > 0 } grid)
            return;
        Span<Voxel> after = stackalloc Voxel[SampleEdge * SampleEdge * SampleEdge];
        if (!Build.ReadInto(aim.Box, after))
            return;

        // Confirm ore loss in the part of the vein connected to the observed surface, even when the
        // game removed an adjacent ore cell instead of the exact one under the center of the cursor.
        state.StrikeStatus = "no connected ore near the impact lost material";
        var seed = VeinSelection.FindStruckCell(aim.Box, aim.Before, after, aim.Seed, aim.Material, ImpactTolerance, grid, e.Position);
        if (seed is not { } struck)
            return;

        var options = new BuildOptions { Actor = e.Player, Flags = BuildFlags.RespectZones | BuildFlags.GameSave, Journal = false };
        var chain = new PendingChain(options, aim.Point);
        if (!_pending.TryAdd(e.Player, chain))
            return;

        // Consume the observation so a second report cannot extend the same strike.
        state.Aim = null;
        state.StrikeStatus = "verifying the chain";
        PublishPreview(e.Player);
        _ = MineAsync(e.Player, state, aim with { Seed = struck }, chain);
    }

    private async Task MineAsync(EntityId player, MiningState state, OreAim aim, PendingChain chain)
    {
        var committed = chain.Committed;
        try
        {
            if (Build.Grid is not { CellSize: > 0 } grid)
                return;

            var settings = _config.Value;
            ItemSelection? wearTool = null;
            if (settings.ExtraWearMultiplier > 0)
            {
                wearTool = SelectWearTool(player, aim.Tool);
                if (wearTool is null)
                {
                    state.StrikeStatus = "could not confirm the striking tool for durability";
                    return;
                }
            }

            bool excavating = aim.Mode != MiningMode.Vein;
            var plan = excavating
                ? await PlanExcavation(player, aim, grid, settings, state)
                : await PlanChain(player, state, aim, grid, settings.LimitsFor(aim.Group));
            if (plan is null)
                return;

            double wearRate = settings.ExtraWearMultiplier / (255.0 * settings.CellsPerDurability);
            if (wearTool is not null)
            {
                plan = LimitForWear(plan, wearTool, wearRate);
                if (plan.Writes.Count == 0)
                {
                    state.StrikeStatus = "the tool does not have enough durability for a mining batch";
                    return;
                }
            }

            long unitsPerItem = 255L * aim.ExchangeRate;
            const GiveOptions give = GiveOptions.AllOrNothing;
            if (!excavating)
            {
                int plannedItems = (int)(plan.Writes.Sum(write => (long)write.Fill) / unitsPerItem);
                state.StrikeStatus = "too little connected material for one extra item";
                if (plannedItems == 0)
                    return;

                var capacity = await Items.Give(player, aim.Loot, plannedItems, options: give | GiveOptions.DryRun);
                state.StrikeStatus = "inventory could not accept the full chain";
                if (capacity.Done != plannedItems || !StillMining(player, state))
                    return;
            }

            foreach (var write in plan.Writes)
            {
                if (!StillMining(player, state))
                    break;
                var edit = Build.WriteIfUnchanged(write.Box, write.After, write.Before, chain.Options, write.Mask);
                if (!edit.Ok || !edit.Verified || edit.CellsChanged != write.Count)
                {
                    state.StrikeStatus = $"chain stopped at a refused or unverified edit ({edit.Refusal})";
                    if (edit.CellsChanged > 0)
                        Log.Warn($"Unverified vein edit at {aim.Point}: {edit.Reason}. No payout for that batch.");
                    break;
                }

                committed.Add(write);
                if (committed.Count % 2 == 0 && committed.Count < plan.Writes.Count)
                    await Context.Scheduler.NextTick();
            }

            if (committed.Count == 0)
                return;

            if (!StillMining(player, state))
            {
                state.StrikeStatus = "chain canceled before payout";
                await RestoreChain(chain);
                return;
            }

            long changedFill = committed.Sum(write => (long)write.Fill);
            int count = excavating ? 0 : (int)(changedFill / unitsPerItem);
            if (!excavating && count == 0)
            {
                state.StrikeStatus = "too little cleared material for one extra item";
                await RestoreChain(chain);
                return;
            }

            if (wearTool is not null)
            {
                if (!await TryPayWear(player, chain, wearTool, (int)Math.Ceiling(changedFill * wearRate)))
                {
                    state.StrikeStatus = "durability debit refused; restoring the cut";
                    await RestoreChain(chain);
                    return;
                }
            }

            if (excavating)
            {
                chain.PayoutStarted = true;
                state.StrikeStatus = $"{VeinControls.ModeName(aim.Mode)} cleared {committed.Sum(write => write.Count)} extra cells";
                if (plan.WearLimited)
                    state.StrikeStatus += " (limited by tool durability)";
                return;
            }

            chain.PayoutStarted = true;
            var payout = await Items.Give(player, aim.Loot, count, options: give | GiveOptions.Notify);
            state.StrikeStatus = $"awarded {payout.Done} extra {aim.OreName}";
            if (committed.Count < plan.Writes.Count)
                state.StrikeStatus += " before terrain changed, was protected, or the chain was canceled";
            else if (plan.ReachedLimit)
                state.StrikeStatus += " (cell cap reached)";
            else if (plan.ReachedUnloadedTerrain)
                state.StrikeStatus += " (stopped at unloaded terrain)";
            else if (plan.WearLimited)
                state.StrikeStatus += " (limited by tool durability)";

            if (payout.Done > 0)
            {
                if (!chain.WorldEnded)
                    await GrantBonusXp(player, payout.Done);
                if (payout.Done < count)
                    Log.Warn($"Vein payout at {aim.Point} delivered {payout.Done}/{count}: {payout.Message}.");
                return;
            }

            state.StrikeStatus = "the inventory changed before the payout";
            chain.PayoutStarted = false;
            await RestoreChain(chain);
            await RefundWear(chain);
        }
        catch (Exception exception)
        {
            state.StrikeStatus = "chain failed, see the server log";
            Log.Warn($"Vein mining failed at {aim.Point}: {exception.Message}");
            if (!chain.PayoutStarted)
            {
                await RestoreChain(chain);
                await RefundWear(chain);
            }
        }
        finally
        {
            if (_pending.TryGetValue(player, out var current) && ReferenceEquals(current, chain))
                _pending.Remove(player);
        }
    }

    private static ItemSelection? SelectWearTool(EntityId player, ItemId expected)
    {
        if (!Capabilities.Is("items.costs.wear") || !Capabilities.Is("items.costs.exact") ||
            !Capabilities.Is("items.instances") || !Capabilities.Is("kiln.items"))
            return null;

        var held = Items.Held(player);
        if (held.IsNone || held.Item != expected || Items.Read(player) is not { } inventory)
            return null;

        var slot = inventory.Slots.FirstOrDefault(s => s.Ref == held);
        return slot is null ? null : ItemSelection.Of(EntityRef.Of(player), slot);
    }

    private static ChainPlan LimitForWear(ChainPlan plan, ItemSelection tool, double rate)
    {
        var writes = plan.Writes.ToArray();
        var fill = new long[writes.Length + 1];
        for (int i = 0; i < writes.Length; i++)
            fill[i + 1] = fill[i] + writes[i].Fill;

        int lower = 0, upper = writes.Length;
        while (lower < upper)
        {
            int pivot = lower + (upper - lower + 1) / 2;
            if (ItemCosts.Check(tool, (int)Math.Ceiling(fill[pivot] * rate)) is null)
                lower = pivot;
            else
                upper = pivot - 1;
        }
        return lower == writes.Length ? plan : new(writes[..lower], false, false, true);
    }

    private async Task<bool> TryPayWear(EntityId player, PendingChain chain, ItemSelection tool, int units)
    {
        if (!Capabilities.Is("items.instances") || !Capabilities.Is("items.costs.wear") ||
            !Capabilities.Is("items.costs.exact") || Items.Held(player) != tool.Instance)
            return false;

        var receipt = await ItemCosts.Wear(tool, units, Guid.NewGuid());
        if (receipt.Committed)
        {
            chain.Wear = receipt;
            return true;
        }

        Log.Warn($"Vein mining wear was refused at {chain.Point}: {receipt.Reason}.");
        return false;
    }

    private async Task RefundWear(PendingChain chain)
    {
        if (chain.WorldEnded || chain.Wear is not { Taken: > 0 } wear || chain.RestoreFailed || chain.Committed.Count != 0 ||
            !Capabilities.Is("items.costs.exact"))
            return;

        chain.Wear = null;
        var refunded = await ItemCosts.Refund(wear, Guid.NewGuid());
        if (!refunded.Committed)
            Log.Warn($"Vein mining wear could not be refunded at {chain.Point}: {refunded.Reason}.");
    }

    private async Task<ChainPlan?> PlanChain(EntityId player, MiningState state, OreAim aim, VoxelGrid grid, VeinLimits limits)
    {
        if (!Capabilities.Is("kiln.build"))
            return null;

        if (limits.WholeVein)
        {
            state.StrikeStatus = "finding the connected deposit";
            var scan = new WholeVeinScan(grid, aim.Seed, aim.Box, aim.Before, aim.Material, limits.MaxExtraCells);
            while (!scan.Advance(box => Build.TryRead(box, out var cells) ? cells : null, 4, 256))
            {
                await Context.Scheduler.NextTick();
                if (!StillMining(player, state))
                    return null;
            }

            return new(scan.Writes, scan.ReachedLimit, scan.ReachedUnloadedTerrain);
        }

        double radiusInCells = limits.RadiusMeters / grid.CellSize;
        int reach = (int)Math.Ceiling(radiusInCells);
        var extent = new CellPos(reach, reach, reach);
        var box = CellBox.FromCorners(aim.Seed - extent, aim.Seed + extent);
        state.StrikeStatus = "chain area is not fully loaded";
        if (!Build.TryRead(box, out var after))
            return null;

        var selection = VeinSelection.Find(box, after, aim.Seed, aim.Box, aim.Before, aim.Material,
            limits.MaxExtraCells, radiusInCells);
        var write = new VeinWrite(box, after);
        foreach (int index in selection)
            write.Add(index);
        return new([write], selection.Count == limits.MaxExtraCells, false);
    }

    private async Task<ChainPlan?> PlanExcavation(EntityId player, OreAim aim, VoxelGrid grid,
        VeinMiningConfig settings, MiningState state)
    {
        if (!Capabilities.Is("kiln.build") || Content.TryGetVoxelMaterials() is not { Available: true } materials)
            return null;

        state.StrikeStatus = "the struck material is not enabled for excavation in this mode";
        if (_excavationMaterials is null || !ReferenceEquals(_excavationCatalog, materials))
        {
            _excavationCatalog = materials;
            _excavationMaterials = new bool[128];
            foreach (var material in materials)
            {
                if (settings.AllowsExcavation(material))
                    _excavationMaterials[material.CellId] = true;
            }
        }

        // A running cut retains the rules it started with if an admin changes them between slices.
        var allowedMaterials = _excavationMaterials;
        if (!allowedMaterials[aim.Material])
            return null;
        var writes = new List<VeinWrite>();
        const int slicesPerTick = 8;
        int slicesRead = 0;
        foreach (var slice in ExcavationShape.Slices(aim.Mode, aim.Seed, aim.Direction, grid.CellSize,
                      settings.TunnelLengthMeters, settings.StairSteps, settings.ExcavationWidthMeters,
                      settings.ExcavationHeadroomMeters))
        {
            if (slicesRead > 0 && slicesRead % slicesPerTick == 0)
            {
                await Context.Scheduler.NextTick();
                if (!StillMining(player, state))
                    return null;
            }
            slicesRead++;

            state.StrikeStatus = "excavation stopped at unloaded terrain";
            if (!Build.TryRead(slice.Box, out var cells))
                break;

            var floor = cells[VeinSelection.Index(slice.Box, slice.Floor)];
            state.StrikeStatus = "excavation stopped where the floor has no support";
            if (floor.IsAir)
                break;

            state.StrikeStatus = "excavation stopped at terrain not enabled for this mode";
            if (!ExcavationShape.TryPrepareSlice(slice.Box, cells, allowedMaterials, out var write))
                break;
            if (write is not null)
                writes.Add(write);
        }

        return writes.Count > 0 ? new(writes, false, false) : null;
    }

    private bool StillMining(EntityId player, MiningState state) =>
        _running && CanMine(player) && _players.TryGetValue(player, out var current) && current == state;

    private async Task RestoreChain(PendingChain chain)
    {
        for (int i = chain.Committed.Count - 1; _running && !chain.WorldEnded && IsServerWorld && i >= 0; i--)
        {
            RestoreWrite(chain, i);
            if (i > 0 && i % 2 == 0)
                await Context.Scheduler.NextTick();
        }
    }

    private void RestoreWrite(PendingChain chain, int index)
    {
        var write = chain.Committed[index];
        chain.Committed.RemoveAt(index);
        try
        {
            var restored = Build.WriteIfUnchanged(write.Box, write.Before, write.After, chain.Options, write.Mask);
            if (!restored.Ok || !restored.Verified)
            {
                chain.RestoreFailed = true;
                Log.Warn($"Vein rollback at {chain.Point} was refused: {restored.Reason}.");
            }
        }
        catch (Exception exception)
        {
            chain.RestoreFailed = true;
            Log.Warn($"Vein rollback at {chain.Point} failed: {exception.Message}");
        }
    }

    private async Task GrantBonusXp(EntityId entity, int extraOre)
    {
        var settings = _config.Value;
        if (!_running || !settings.AwardBonusXp || !Settings.Available || !Capabilities.Is("settings.ready") ||
            !Capabilities.Is("kiln.players") || Progression.Status is not { Levels: true, Program: true, World: true } ||
            Players.Find(entity) is not { } player ||
            Settings.Get("experienceMiningFactor") is not double multiplier)
            return;

        uint amount = settings.BonusExperience(extraOre, multiplier);
        if (amount == 0)
            return;

        var result = await player.Progression.AddExperience(amount, ExperienceSource.Mining);
        if (!result.Ok)
            Log.Warn($"Vein mining XP for entity {entity} was refused: {result.Reason}.");
    }

    private static bool CanMine(EntityId player) =>
        CanMineWorld() && (Capabilities.Is("players.aim") || IsLocalHostPlayer(player));

    private static bool CanMineWorld() =>
        IsServerWorld && Capabilities.Is("gameplay.terraform_hooks") &&
        Capabilities.Is("queries.voxel_ray") && Capabilities.Is("kiln.build") && Capabilities.Is("kiln.players") &&
        Capabilities.Is("kiln.content") && Capabilities.Is("kiln.items");

    internal sealed class MiningState
    {
        public long NextSample { get; set; }
        public uint PressId { get; set; }
        public long HoldUntil { get; set; }
        public bool Latched { get; set; }
        public bool KeepToggleArmed { get; set; }
        public bool StrikeDuringPress { get; set; }
        public bool HadMiningTool { get; set; }
        public bool ToolDisarmed { get; set; }
        public MiningMode Mode { get; set; }
        public OreAim? Aim { get; set; }
        public Voxel[]? AimCells { get; set; }
        public VeinPreviewState? LastPublishedPreview { get; set; }
        public string TargetStatus { get; set; } = "waiting for first aim sample";
        public string StrikeStatus { get; set; } = "no pickaxe strike observed yet";
        public bool IsHeld(long now) => HoldUntil > now;
        public bool Active(long now) => Latched || IsHeld(now);

        public void ObserveTool(bool known, bool miningTool)
        {
            if (!known)
                return;
            if (miningTool)
                HadMiningTool = true;
            else if (Latched && HadMiningTool && !KeepToggleArmed)
            {
                Latched = false;
                ToolDisarmed = true;
                StrikeDuringPress = true;
            }
        }
    }

    internal sealed record OreAim(long Milliseconds, WorldPosition Point, CellPos Seed, CellBox Box, Voxel[] Before,
        byte Material, ItemId Loot, int ExchangeRate, string OreName, VeinMaterialGroup Group,
        MiningMode Mode, ItemId Tool, CellPos Direction);

    private sealed record ChainPlan(IReadOnlyCollection<VeinWrite> Writes, bool ReachedLimit, bool ReachedUnloadedTerrain,
        bool WearLimited = false);

    private sealed record PendingChain(BuildOptions Options, WorldPosition Point)
    {
        public List<VeinWrite> Committed { get; } = new();
        public bool WorldEnded { get; set; }
        public bool PayoutStarted { get; set; }
        public bool RestoreFailed { get; set; }
        public CostReceipt? Wear { get; set; }
    }
}
