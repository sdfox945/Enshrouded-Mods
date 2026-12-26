using Kiln;

namespace EmbervaleProvisions;

public sealed partial class EmbervaleProvisionsMod : Mod
{
    private const string ModId = "embervale-provisions";
    private const int ReserveSlots = View.ReserveRows;
    internal static readonly ItemId Silhouette = new(Abilities.IdOf(new Guid("41db45c3-1212-40cf-9504-d4b03c56f349")));
    private ModConfig<WorldSettings>? _settings;
    private static readonly Guid BagGuid = new("55f3ad18-38bf-4c9a-ac32-8e1d3698d39f");
    internal static readonly ItemId BagItem = new(Abilities.IdOf(BagGuid));
    private static bool NativeUseArmed => Capabilities.Is("abilities.sequences") &&
        Capabilities.Is("abilities.buff_list") && Capabilities.Is("kiln.gamedata") && Capabilities.Is("kiln.items");
    private static readonly Dictionary<uint, Provision> Catalog = BuildCatalog();
    private static readonly HashSet<uint> KnownEffects = Catalog.Values.Select(x => x.Effect).ToHashSet();
    private sealed record Provision(uint Item, uint Effect, string Category);

    private NetChannel? _channel;
    private PlayerStorage? _reserve;
    private ExtraEquipmentSlot? _equipment;
    private ProvisionsScreen? _ui;
    private readonly HostMailbox<Hosted> _local = new();
    private bool _world;
    private int _worldEpoch;
    private int _nextVisitEpoch;
    private long _nextView = Random.Shared.NextInt64(1, long.MaxValue / 2);
    private readonly Dictionary<EntityId, Visit> _visits = [];
    private readonly Dictionary<EntityId, PendingUse> _consumptions = [];
    private readonly HashSet<CharacterKey> _writing = [];

    private sealed record Hosted(int Epoch, uint Session, EntityId Actor, Request Command);
    private sealed record Cell(EntityId Owner, InventorySlot Stack, bool Reserve)
    {
        public long Identity { get; set; }
    }
    private sealed record Storage(InventoryContents? Ready, InventoryContents? Reserve, bool Paired, bool Equipped, string Status, ReserveState State = ReserveState.Ready);
    private sealed class Visit(CharacterKey owner, int epoch)
    {
        public CharacterKey Owner { get; } = owner;
        public int Epoch { get; } = epoch;
        public VisitGuard Guard { get; } = new();
        public Cell[] Items { get; set; } = [];
        public EntityBuff[] Buffs { get; set; } = [];
        public View? LastView { get; set; }
        public long LastRead { get; set; } = -1000;
        public long LastInvalidation { get; set; } = -5000;
        public bool Consumed { get; set; }
        public EntityId ReserveOwner { get; set; }
        public long NextIdentity { get; set; } = Random.Shared.NextInt64(1, long.MaxValue / 2);
        public InventorySlot? Worn { get; set; }
        public long SnapshotAt { get; set; }
    }

    public override void OnLoad()
    {
        _settings = Config.Register<WorldSettings>(ConfigKind.Server);
        Context.Messages.On("migrate-book", ReceiveBook);
        if (PlayerStorage.Available)
        {
            _reserve = Items.RegisterPlayerStorage("reserve", ReserveSlots,
                StorageFilter.Items(Catalog.Keys.Select(id => new ItemId(id)).ToArray()), StorageDeath.Keep);
            _equipment = Items.RegisterEquipmentSlot("provisions-bag", "Provisions Bag", Silhouette,
                StorageFilter.Items(BagItem), group: "Accessories", order: 20);
            Log.Info($"Registered {_reserve.FullKey} with {_reserve.Slots} cells and {_equipment.FullId} for {BagItem}.");
        }

        if (Network.Available)
            _channel = Network.Channel(ModId + ":ui", Request.ChannelVersion, required: false, maxMessageBytes: View.MessageBudget)
                .Register<Request>(1, OnRequest, NetDirection.ToServer)
                .Register<View>(2, OnView, NetDirection.ToClient)
                .Register<ReserveChanged>(3, OnReserveChanged, NetDirection.ToClient);

        _world = Client.IsDedicatedServer || Lifecycle.IsServerRunning;
        if (Client.IsClient) Context.Tick.Pre += PumpHost;
        if (Client.IsClient && Ui.Available)
            _ui = new ProvisionsScreen(Send, _local.CancelRead, Preferences.Register());
    }

    [Subscribe]
    private void RenderWheel(RenderFrameEvent frame) => _ui?.RingLayer(frame);

    public override void OnUnload()
    {
        if (Client.IsClient) Context.Tick.Pre -= PumpHost;
        ResetWorld();
        _ui?.Dispose();
        _channel?.Dispose();
    }

    [Subscribe]
    private void OnStart(ServerStartedEvent _) { ResetWorld(); _world = true; }

    [Subscribe]
    private void OnStop(ServerStoppingEvent _) => ResetWorld();

    [Subscribe]
    private void OnPlayerLeft(PlayerLeftEvent change)
    {
        _visits.Remove(change.Player.Entity);
        _consumptions.Remove(change.Player.Entity);
    }

    private void ResetWorld()
    {
        _world = false;
        Interlocked.Increment(ref _worldEpoch);
        _local.Take();
        _visits.Clear();
        _consumptions.Clear();
        _writing.Clear();
        _imports.Clear();
    }

    private bool Send(Request request)
    {
        if (!Client.IsHosting)
            return _channel is { ReachesServer: true } channel && channel.SendToServer(request);

        uint session = Client.ServerWorldSession;
        if (session == 0 || Client.LocalPlayer is not { IsNone: false } person)
            return false;
        var local = new Hosted(Volatile.Read(ref _worldEpoch), session, person, request);
        return _local.Submit(local, request.Operation);
    }

    private void PumpHost(in TickInfo tick)
    {
        if (!_world)
            return;
        var pending = _local.Take();
        if (pending is not null && Client.IsHosting && HostMailbox<Hosted>.Current(pending.Epoch, _worldEpoch, pending.Session, Client.ServerWorldSession, Client.LocalPlayer == pending.Actor))
        {
            _ = Answer(pending.Actor, pending.Command, reply => _ui?.Receive(reply));
        }
    }

    private void OnRequest(Request request, NetContext context)
    {
        if (!context.Player.IsNone)
            _ = Answer(context.Player, request, result => context.Reply(result));
    }

    [Subscribe]
    private void OnReserveRestored(PlayerStorageRestoredEvent e)
    {
        if (!_world || e.Key != _reserve?.FullKey && e.Key != ModId + ":_e1.provisions-bag" ||
            !_visits.TryGetValue(e.Player, out var visit) || visit.Owner.Id != e.Character ||
            !Owns(e.Player, visit.Owner, visit.Epoch) || visit.LastView is not { Ticket: > 0 } shown)
            return;
        // Route through the owning connection. No new view until the client explicitly reads.
        if (Client.IsHosting && Client.LocalPlayer == e.Player) _ui?.StorageChanged(shown.Ticket);
        else _channel?.SendTo(e.Player, new ReserveChanged(shown.Ticket));
    }

    private void OnReserveChanged(ReserveChanged hint, NetContext context)
    {
        if (context.Sender.IsServer) _ui?.StorageChanged(hint.Ticket);
    }

    private void OnView(View reply, NetContext context)
    {
        if (context.Sender.IsServer)
            _ui?.Receive(reply);
    }

    private bool Owns(EntityId actor, CharacterKey key, int epoch) => _world && !key.IsNone && !key.IsAccountOnly &&
        _visits.TryGetValue(actor, out var current) && current.Epoch == epoch && current.Owner == key &&
        CharacterData.KeyOf(actor) == key && Players.Available && Players.Find(actor)?.InGame == true;

    private async Task Answer(EntityId actor, Request request, Action<View> reply)
    {
        var epoch = _worldEpoch;
        try
        {
            await ProcessRequest(actor, request, reply);
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or KilnUnavailableException or ArgumentException)
        {
            // A failed native read can happen before admission or while refreshing
            // after a completed write. Never retry the write or report a refund.
            if (!_world || epoch != _worldEpoch || !_visits.TryGetValue(actor, out var visit) ||
                !Owns(actor, visit.Owner, visit.Epoch)) return;
            visit.Guard.Issue(0);
            visit.LastView = null;
            Log.Warn($"Provisions snapshot unavailable ({error.GetType().Name}).");
            reply(Busy(request.Sequence) with { Storage = ReserveState.Failed,
                Notice = "Could not verify inventory. Refresh before trying again." });
        }
    }

    private async Task ProcessRequest(EntityId actor, Request request, Action<View> reply)
    {
        if (!_world || !Players.Available || Players.Find(actor)?.InGame != true || request.Sequence <= 0 ||
            !Enum.IsDefined(request.Operation))
            return;

        if (!Capabilities.Is("kiln.saves"))
        {
            reply(Busy(request.Sequence) with { Notice = "Character storage is unavailable.", Storage = ReserveState.Failed });
            return;
        }
        var key = CharacterData.KeyOf(actor);
        if (!_visits.TryGetValue(actor, out var visit) || visit.Owner != key)
            _visits[actor] = visit = new Visit(key, ++_nextVisitEpoch);
        int epoch = visit.Epoch;
        int worldEpoch = _worldEpoch;
        var now = Environment.TickCount64;
        if (request.Operation == Operation.Read)
        {
            if (!visit.Guard.AcceptRead(request.Sequence)) return;
            if (now - visit.LastRead >= 100)
            {
                visit.LastRead = now;
                var previous = visit.LastView;
                var fresh = Snapshot(actor, visit, request.Sequence, "");
                reply(fresh.ForRead(previous, request.View));
            }
            else
                reply(Busy(request.Sequence));
            return;
        }

        if (!Owns(actor, key, epoch))
        {
            reply(Snapshot(actor, visit, request.Sequence, "Wait for this character’s identity to finish pairing."));
            return;
        }
        if (!visit.Guard.Take(request.View, request.Sequence))
        {
            if (!visit.Guard.IsNew(request.Sequence)) return;
            // A delayed command from another session cannot invalidate a newer ticket.
            Invalidate(visit, "superseded or already used view");
            reply(Busy(request.Sequence) with { Notice = "Selection expired. Refresh and select again." });
            return;
        }
        if (_writing.Contains(key) || _consumptions.ContainsKey(actor))
        {
            reply(Busy(request.Sequence));
            return;
        }
        // All synchronous admission checks share one observation. Any continuation
        // that can commit further work takes a new observation after its await.
        var state = Inspect(actor);
        if (PlayerStates.Read(actor)?.Is(PlayerStateId.Dead) == true ||
            visit.Worn != _equipment?.Equipped(actor) || (state.Reserve?.Entity ?? default) != visit.ReserveOwner)
        {
            Invalidate(visit, "bag equipment changed");
            reply(Snapshot(actor, visit, request.Sequence, "Your bag changed. Check the current inventory."));
            return;
        }
        _writing.Add(key);

        visit.Consumed = false;
        string notice;
        try
        {
            notice = await Execute(actor, visit, request, epoch, state);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or InvalidDataException or KilnUnavailableException)
        {
            visit.Consumed = false;
            Log.Warn($"Provisions action {request.Operation} stopped ({error.GetType().Name}).");
            notice = "The action stopped. Check the refreshed inventory and effects before trying again.";
        }
        finally
        {
            if (_worldEpoch == worldEpoch)
                _writing.Remove(key);
        }

        if (Owns(actor, key, epoch))
            reply(Snapshot(actor, visit, request.Sequence, notice) with { Consumed = visit.Consumed });
    }

    private Storage Inspect(EntityId actor)
    {
        var ordinary = Capabilities.Is("kiln.items") ? Items.Read(actor) : null;
        Storage Blocked(ReserveState reason) => new(ordinary, null, false, false, ReserveAccess.Title(reason), reason);
        if (_reserve is null || _equipment is null) return Blocked(ReserveState.Failed);
        var key = CharacterData.KeyOf(actor);
        var status = _reserve.Status(actor);
        var state = ReserveAccess.Classify(status, !key.IsNone && !key.IsAccountOnly,
            status.Restored && status.Paired && _reserve.IsReady(actor));
        if (state != ReserveState.Ready) return Blocked(state);
        var equipment = _equipment.Status(actor);
        var gear = ReserveAccess.Classify(equipment, true, equipment.Restored);
        if (gear is ReserveState.Unverified or ReserveState.Recovery or ReserveState.Failed) return Blocked(gear);
        var reserve = _reserve.Read(actor);
        if (reserve is not { Initialized: true } || reserve.Inventories.Count != ReserveSlots / 8)
            return Blocked(ReserveState.Failed);
        foreach (var cell in reserve.Slots)
            if (ReserveAccess.At(reserve, cell.Link * 8 + cell.Slot.Index) != cell.Slot)
                return Blocked(ReserveState.Failed);
        bool worn = gear == ReserveState.Ready && _equipment.Equipped(actor)?.Item == BagItem;
        return new(ordinary, reserve, true, worn, worn ? "Equipped" : "Withdraw only");
    }

    private void Invalidate(Visit visit, string reason)
    {
        long now = Environment.TickCount64;
        if (now - visit.LastInvalidation < 5000) return;
        visit.LastInvalidation = now;
        Log.Debug($"Selection invalidated: {reason}.");
    }

    private static View Busy(long sequence) => new(sequence, 0, "Refreshing provisions...", "Busy",
        0, ReserveSlots, false, false, false, [], [], [], [], [], false, Storage: ReserveState.Waiting);

    private View Snapshot(EntityId actor, Visit visit, long sequence, string notice)
    {
        if (_writing.Contains(visit.Owner))
            return Busy(sequence);

        var storage = Inspect(actor);
        bool effectsKnown = Capabilities.Is("abilities.buff_list");
        var buffs = ReadBuffs(actor);
        var timings = new Dictionary<uint, EffectTime>();
        foreach (var buff in buffs)
            if (KnownEffects.Contains(buff.Id))
            {
                if (!timings.TryAdd(buff.Id, EffectTime.Single(buff.Remaining)))
                    timings[buff.Id] = new(EffectTime.Unknown);
            }
        var noMatch = new EffectTime(effectsKnown ? EffectTime.Absent : EffectTime.Unknown);
        bool owns = Owns(actor, visit.Owner, visit.Epoch);
        var book = owns ? Book(visit.Owner) : null;
        var worn = _equipment?.Equipped(actor);
        var previous = visit.Items;
        visit.Items = Rows(storage).ToArray();
        // Fast path for the usual unchanged slot order. Sparse changes resolve
        // by the authoritative owner and slot, never by a projected row number.
        Dictionary<(EntityId, SlotId), Cell>? moved = null;
        for (int i = 0; i < visit.Items.Length; i++)
        {
            var c = visit.Items[i];
            Cell? last = null;
            if (visit.Worn == worn && previous.Length > 0)
            {
                if (i < previous.Length && previous[i].Owner == c.Owner && previous[i].Stack.Slot == c.Stack.Slot)
                    last = previous[i];
                else
                {
                    moved ??= previous.ToDictionary(v => (v.Owner, v.Stack.Slot));
                    moved.TryGetValue((c.Owner, c.Stack.Slot), out last);
                }
            }
            c.Identity = last != null && last.Stack == c.Stack && last.Reserve == c.Reserve
                ? last.Identity : ++visit.NextIdentity;
        }
        visit.Worn = worn;
        visit.ReserveOwner = storage.Reserve?.Entity ?? default;
        var bars = ReadBars(actor);
        var names = book?.Loadouts.Keys.Order(StringComparer.Ordinal).ToArray() ?? [];
        visit.Buffs = buffs.Where(b => b.Slot is "Food" or "Buff" && (b.Remaining is null || b.Remaining.Value.Ticks > 0))
            .OrderByDescending(b => b.Slot == "Food").Take(View.BuffRowsLimit).ToArray();
        visit.SnapshotAt = Environment.TickCount64;
        var ticket = ++_nextView;
        visit.Guard.Issue(ticket);
        var favorites = book is null ? [] : new FavoriteRow[book.Favorites.Count];
        for (int i = 0; i < favorites.Length; i++)
        {
            uint id = book!.Favorites[i];
            int count = 0;
            foreach (var c in visit.Items)
                if (c.Stack.Item.Value == id) count += c.Stack.Count;
            favorites[i] = new(id, ItemLabel(id), count);
        }
        var ingredients = new uint[names.Length][];
        for (int i = 0; i < names.Length; i++)
            ingredients[i] = book!.Loadouts[names[i]].ToArray();
        var repeat = book?.LastComplete.ToArray() ?? [];
        var rows = new ItemRow[visit.Items.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            var c = visit.Items[i];
            var provision = Catalog[c.Stack.Item.Value];
            rows[i] = new(provision.Item, Label(c.Stack.DisplayName), provision.Category, c.Stack.Count,
                c.Reserve, provision.Effect, timings.GetValueOrDefault(provision.Effect, noMatch), c.Identity,
                c.Stack.Link * 8 + c.Stack.Slot.Index,
                !c.Reserve && !bars.Allows(c.Stack.Slot.Inventory.Value));
        }
        return visit.LastView = new View(sequence, ticket, notice, storage.Status, storage.Reserve?.UsedSlots ?? 0, ReserveSlots,
            storage.Paired && storage.Equipped, owns, NativeUseArmed, rows, BuffRows(visit.Buffs, buffs),
            favorites, names, repeat, book is not null, ingredients, Mods.IsLoaded(LegacyId), storage.State);
    }

    private static string Label(string name) => View.DisplayText(name);
    private static string ItemLabel(uint id) => Label(Items.DisplayName(new ItemId(id)) ?? "Provision");
    private static IEnumerable<Cell> Rows(Storage storage) =>
        InventoryRows(storage.Ready, false).Take(View.ReadyRows).Concat(InventoryRows(storage.Reserve, true).Take(ReserveSlots));
    private static IEnumerable<Cell> InventoryRows(InventoryContents? inventory, bool reserve) =>
        inventory is { Initialized: true }
            ? inventory.Slots.Where(s => IsProvision(s) && s.Category == InventoryCategory.Generic)
                .Select(s => new Cell(inventory.Entity, s, reserve))
            : [];

    private static bool IsProvision(InventorySlot cell) => !cell.IsEmpty && Catalog.ContainsKey(cell.Item.Value) &&
        cell.ItemEntity.IsNone && cell.Level == 0 && cell.ItemState == 0 && !cell.IsEquipped;

    private static MealBook? Book(CharacterKey key)
    {
        if (key.IsNone || key.IsAccountOnly || !Capabilities.Is("kiln.saves"))
            return null;
        try
        {
            if (!CharacterData.TryGet<MealBook>(key, "meals-v1", out var book))
                return CharacterData.Contains(key, "meals-v1") ? null : new MealBook();
            return book.Valid() ? book : null;
        }
        catch (InvalidDataException)
        {
            // An unreadable existing book must not turn into a writable empty book.
            return null;
        }
    }

    private static void Save(CharacterKey key, MealBook book) => CharacterData.Set(key, "meals-v1", book);

    private static EntityBuff[] ReadBuffs(EntityId actor) => Capabilities.Is("abilities.buff_list")
        ? Abilities.BuffsOf(actor).ToArray()
        : [];

    private bool AllowedDismissal() => Capabilities.Is("abilities.buffs") &&
        _settings?.Value.AllowGuidedReplacement is true && NativeUseArmed;

    private BuffRow[] BuffRows(EntityBuff[] displayed, EntityBuff[] all)
    {
        bool allowed = AllowedDismissal();
        return displayed.Select(b => new BuffRow(b.Id, Label(b.DisplayName),
            EffectTime.Single(b.Remaining).Seconds,
            allowed && b.Slot == "Food" && b.Remaining is { Ticks: > 0 } && KnownEffects.Contains(b.Id) &&
            all.Count(other => other.Id == b.Id) == 1)).ToArray();
    }

    private static Cell? Pick(Visit visit, int row) => (uint)row < (uint)visit.Items.Length ? visit.Items[row] : null;
    private static InventorySlot? Live(EntityId owner, SlotId slot) => SlotIn(Items.Read(owner), slot);
    private static bool Same(Cell cell) => Live(cell.Owner, cell.Stack.Slot) == cell.Stack;
}
