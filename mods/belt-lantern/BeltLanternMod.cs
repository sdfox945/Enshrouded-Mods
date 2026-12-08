using Kiln;

namespace BeltLantern;

public sealed partial class BeltLanternMod : Mod
{
    private const string ModId = "belt-lantern";
    private const string ChannelName = ModId + ":gear";
    private const string StorageKey = "lantern";
    private const string FullStorageKey = ModId + ":" + StorageKey;
    private readonly Dictionary<EntityId, LanternParts> _models = [];
    private readonly HashSet<EntityId> _busy = [];
    private readonly Dictionary<EntityId, (ItemId Item, VfxHandle Handle)> _lights = [];
    private readonly HashSet<EntityId> _dark = [];
    private PlayerStorage? _storage;
    private NetChannel? _channel;
    private IDisposable? _panel;
    private IDisposable? _leftPanel;
    private UiWindow? _lanternWindow;
    private IDisposable? _pose;
    private DisplayEntry[] _lastBroadcast = [];
    private DisplayEntry[] _clientEntries = [];
    private volatile bool _requestPending;
    private bool _modelRefusalLogged;
    private long _nextModelAttemptAt;
    private uint _clientSession;
    private ulong _clientStep;
    private long _requestDeadline;

    public override void OnLoad()
    {
        if (PlayerStorage.Available)
            _storage = Items.RegisterPlayerStorage(StorageKey, 1, StorageFilter.Items(Tiers.Select(tier => tier.Item).ToArray()), StorageDeath.Keep);

        _channel = Network.Channel(ChannelName, "3")
            .Register<GearRequest>(ReceiveRequest, NetDirection.ToServer)
            .Register<GearReply>((message, _) => AcceptReply(message), NetDirection.ToClient)
            .Register<GearDisplay>((message, _) => Volatile.Write(ref _clientEntries, message.Entries), NetDirection.ToClient);

        Context.Tick.Pre += UpdateServer;
        if (Client.Available && Client.IsClient)
        {
            Client.Tick += UpdateClient;
            RegisterLanternUi();

            if (Capabilities.Is(EcsPrograms.ClientWorldCapability))
            {
                var binding = EcsPrograms.TryBind("belt_lantern_pose", ApplyClientPose, WorldKind.Client);
                _pose = binding.Handle;
                if (!binding.Ok)
                    Log.Warn($"Belt lantern pose: {binding.Reason}");
            }
        }

        Log.Info($"Belt lantern loaded. Server storage: {_storage is not null}.");
    }

    public override void OnUnload()
    {
        Context.Tick.Pre -= UpdateServer;
        _panel?.Dispose();
        _leftPanel?.Dispose();
        _lanternWindow?.Dispose();
        _pose?.Dispose();
        if (Client.Available && Client.IsClient)
            Client.Tick -= UpdateClient;
        _channel?.Dispose();
        if (_storage is not null && Spawn.Available)
        {
            foreach (var model in _models.Values)
                RemoveModels(model);
        }
        // Kiln disposes VFX handles owned by this mod, including on client unload.
    }

    private void ReceiveRequest(GearRequest request, NetContext context)
    {
        var player = context.Player;
        if (player.IsNone || !Capabilities.Is("kiln.players") || Players.Find(player) is not { InGame: true })
            return;
        _ = ApplyRequest(player, request.Action, text =>
        {
            if (!context.Reply(new GearReply(text)))
                Log.Info($"Lantern result could not reach the player: {text}");
        });
    }

    private async Task ApplyRequest(EntityId player, GearAction action, Action<string> reply)
    {
        if (!_busy.Add(player))
        {
            reply("A lantern move is already in progress.");
            return;
        }
        string message;
        try
        {
            message = await ChangeGear(player, action);
            if (_storage is not null && (Client.IsDedicatedServer || Client.IsHosting))
                UpdateDisplay();
        }
        catch (Exception error)
        {
            Log.Warn($"Lantern action failed: {error.Message}");
            message = "The server could not complete the lantern action.";
        }
        finally
        {
            _busy.Remove(player);
        }
        reply(message);
    }

    private async Task<string> ChangeGear(EntityId player, GearAction action)
    {
        if (_storage is null || !_storage.IsReady(player))
            return "The lantern slot is still loading.";
        if (IsDead(player))
            return "The lantern is unavailable while down.";

        var equipped = EquippedTier(player);
        if (equipped is not null && action is GearAction.Light or GearAction.Extinguish or GearAction.Toggle)
        {
            var light = action == GearAction.Light || (action == GearAction.Toggle && _dark.Contains(player));
            if (light)
                _dark.Remove(player);
            else
                _dark.Add(player);
            return light ? "Lantern lit." : "Lantern extinguished.";
        }
        if (action == GearAction.Remove && equipped is not null)
        {
            var result = await _storage.Retrieve(player, 0, count: 1);
            if (!result.Succeeded)
                return result.Status == ItemsStatus.NoRoom ? "Free a backpack slot first." : $"Lantern stays equipped ({result.Status}).";
            _dark.Remove(player);
            return "Lantern returned to your backpack.";
        }

        if (action != GearAction.Equip || equipped is not null)
            return equipped is not null ? "Your lantern is already equipped." : "The lantern slot is empty.";

        var inventory = Items.Read(player);
        var candidate = inventory?.Slots
            .Where(slot => !slot.IsEmpty && !slot.IsEquipped && slot.Category == InventoryCategory.Generic)
            .Select(slot => (Slot: slot, Tier: TierOf(slot.Item)))
            .Where(entry => entry.Tier is not null)
            .OrderByDescending(entry => entry.Tier!.Rank)
            .FirstOrDefault();
        if (candidate is not { Slot: { } item, Tier: { } tier })
            return "Craft a Belt Lantern and put it in your backpack.";

        var moved = await _storage.Store(player, item.Slot, count: 1);
        if (!moved.Succeeded)
            return $"Lantern stays in your backpack ({moved.Status}).";
        _dark.Remove(player);
        return $"{tier.Name} equipped.";
    }

    private LanternTier? EquippedTier(EntityId player) => _storage?.Read(player)?.Slots
        .FirstOrDefault(slot => slot.Count == 1) is { } slot ? TierOf(slot.Item) : null;

    private static bool IsDead(EntityId player) =>
        PlayerStates.Available && PlayerStates.Read(player)?.Check(PlayerStateId.Dead) == true;

    private void UpdateServer(in TickInfo tick)
    {
        if (_storage is not null && tick.Step % 10 == 0 && (Client.IsDedicatedServer || Client.IsHosting))
            UpdateDisplay(force: tick.Step % 100 == 0);
    }

    private void UpdateDisplay(bool force = false)
    {
        if (!Capabilities.Is("kiln.players"))
            return;
        var equipped = Players.All.Where(player => player.InGame)
            .Select(player => (Player: player.Entity, Tier: EquippedTier(player.Entity)))
            .Where(entry => entry.Tier is not null)
            .ToDictionary(entry => entry.Player, entry => entry.Tier!);
        var active = equipped.Keys.Where(player => !IsDead(player)).ToHashSet();

        foreach (var player in _models.Keys.Where(player => !active.Contains(player)).ToArray())
        {
            if (RemoveModels(_models[player]))
                _models.Remove(player);
        }
        _dark.RemoveWhere(player => !equipped.ContainsKey(player));

        var entries = active.OrderBy(player => player.Value).Select(player =>
        {
            var tier = equipped[player];
            var lit = !_dark.Contains(player);
            var parts = EnsureModels(player, tier.Template(lit));
            return new DisplayEntry(player, parts.Body.Id, parts.Clip.Id, tier.Item, lit);
        }).ToArray();
        if (!force && entries.AsSpan().SequenceEqual(_lastBroadcast))
            return;
        _lastBroadcast = entries;
        if (Client.IsHosting)
            Volatile.Write(ref _clientEntries, entries);
        _channel?.SendToAll(new GearDisplay(entries));
    }

    private void UpdateClient(in TickInfo tick)
    {
        var session = Client.ClientWorldSession;
        if (_clientSession != session || !Client.InGame)
        {
            _clientSession = session;
            _lights.Clear(); // These are handles in the previous client world.
            _swings.Clear();
            Volatile.Write(ref _clientEntries, []);
            _requestPending = false;
        }
        if (!Client.InGame || ++_clientStep % 5 != 0)
            return;

        var entries = Volatile.Read(ref _clientEntries);
        foreach (var (player, _) in _swings)
            if (Array.FindIndex(entries, entry => entry.Player == player) < 0)
                _swings.TryRemove(player, out _);

        if (!Vfx.Available)
            return;
        var lit = entries.Where(entry => entry.Lit && TierOf(entry.Item) is not null)
            .ToDictionary(entry => entry.Player, entry => entry.Item);
        foreach (var player in _lights.Keys.Where(player => !lit.TryGetValue(player, out var item) || _lights[player].Item != item).ToArray())
        {
            Vfx.Stop(_lights[player].Handle, immediate: true);
            _lights.Remove(player);
        }
        foreach (var (player, item) in lit)
        {
            if (!_lights.TryGetValue(player, out var light) || !Vfx.IsPlaying(light.Handle))
                _lights[player] = (item, Vfx.PlayOn(TierOf(item)!.Glow, player, Slot.Pelvis, new Offset(GlowOffset)));
        }
    }

    private void Request(GearAction action)
    {
        if (_requestPending && Environment.TickCount64 < _requestDeadline)
            return;
        _requestDeadline = Environment.TickCount64 + 8_000;
        _requestPending = true;
        if (Client.IsHosting)
        {
            var player = Client.LocalPlayer;
            Context.Scheduler.Post(() =>
            {
                _ = ApplyRequest(player, action, text => Client.Post(() => AcceptReply(new GearReply(text))));
            });
        }
        else if (_channel?.SendToServer(new GearRequest(action)) != true)
        {
            AcceptReply(new GearReply("The server did not receive the request."));
        }
    }

    private void AcceptReply(GearReply reply)
    {
        _requestPending = false;
        Hud.Toast(reply.Text);
    }
}
