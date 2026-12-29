using Kiln;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod : Mod
{
    private const string ModId = "embervale-lanterns";
    private const string ChannelName = ModId + ":gear";
    private const string StorageKey = "lantern";
    private const string FullStorageKey = ModId + ":" + StorageKey;
    private readonly Dictionary<EntityId, LanternParts> _models = [];
    private readonly HashSet<EntityId> _busy = [];
    private readonly Dictionary<EntityId, LightGroup> _lights = [];
    private readonly Dictionary<EntityId, GearPreferences> _preferences = [];
    private readonly Dictionary<EntityId, LanternLightState> _lightStates = [];
    private PlayerStorage? _storage;
    private ExtraEquipmentSlot? _sheet;
    private bool _sheetChanged;
    private readonly HashSet<EntityId> _sheetRemovals=[];
    private bool HasEquipment => _storage is not null || _sheet is not null;
    private ModConfig<LanternGameplay>? _gameplay;
    private IDisposable? _gameWindow;
    private NetChannel? _channel;
    private ModConfig<PlayerSettings>? _appearance;
    private ModConfig<DiagnosticSettings>? _diagnosticConfig;
    private ModConfig<LanternLightingConfig>? _lighting;
    private IDisposable? _lightingWindow;
    private UiWindow? _lanternWindow;
    private IDisposable? _pose;
    private DisplayEntry[] _lastBroadcast = [];
    private DisplayEntry[] _clientEntries = [];
    private volatile bool _requestPending;
    private bool _modelRefusalLogged;
    private long _nextModelAttemptAt;
    private uint _clientSession;
    private uint _serverSession;
    private ulong _clientStep;
    private long _requestDeadline;
    private long _nextPreferenceSendAt;
    private GearPreferences? _lastPreferencesSent;

    public override void OnLoad()
    {
        _traceEnabled=false;
        UpgradeShroudConfig();
        _lighting = Config.Register<LanternLightingConfig>(ConfigKind.Server, "lighting");
        _gameplay = Config.Register<LanternGameplay>(ConfigKind.Server, "gameplay");
        if (_gameplay.Value.RegisterModifiers) DeclareStatuses();
        if (ServerUi.Available)
        {
            _lightingWindow = ServerUi.Register(new LightingWindow(_lighting).Window);
            _gameWindow = ServerUi.Register(new GameplayWindow(this,_gameplay).Window);
        }
        if (PlayerStorage.Available)
        {
            var filter=StorageFilter.Items(Tiers.Select(tier=>tier.Item).ToArray());
            if (_gameplay.Value.CharacterSlot)
            {
                // Explicit empty-slot cutover only. Never copy or inspect parked records.
                _sheet=Items.RegisterEquipmentSlot(StorageKey,"Lantern",EmptyLanternIcon,filter,group:"Accessories",order:10);
                Events.On<ExtraEquipmentChangedEvent>(OnEquipmentChanged);
            }
            else
                _storage=Items.RegisterPlayerStorage(StorageKey,1,filter,StorageDeath.Keep);
        }

        _channel = Network.Channel(ChannelName, "15")
            .Register<FitCard>((card,_)=>Client.Post(()=>ReceiveFit(card)),NetDirection.ToClient)
            .Register<FitPatch>((patch,context)=>AcceptFit(context.Player,patch),NetDirection.ToServer)
            .Register<GearRequest>(ReceiveRequest, NetDirection.ToServer)
            .Register<GearReply>((message, _) => AcceptReply(message), NetDirection.ToClient)
            .Register<GearDisplay>((message, _) => Volatile.Write(ref _clientEntries, message.Entries), NetDirection.ToClient)
            .Register<GearPreferences>((message, context) => SetPreferences(context.Player, message), NetDirection.ToServer)
            .Register<FieldDisplay>((message, _) => Volatile.Write(ref _clientField,message), NetDirection.ToClient)
            .Register<FieldFlash>((message, _) => Client.Post(()=>ShowFlash(message)), NetDirection.ToClient)
            .Register<LanternHint>((message, _) => Client.Post(()=>Hud.Toast(message.Text, seconds: message.Text.StartsWith("Embervale Lanterns warning.", StringComparison.Ordinal) ? 12 : 4)), NetDirection.ToClient);

        Events.On<PlayerEquipmentChangedEvent>(e=> { if(_fits.TryGetValue(e.Player.Entity,out var cached)) cached.CheckAt=0; });
        Context.Tick.Pre += UpdateServer;
        Context.Tick.Post += CompleteShroudClaims;
        if (Client.Available && Client.IsClient)
        {
            try { PlayerSettingsImport.CopyLegacy(Config.Directory); }
            catch(Exception e) { Log.Warn($"Could not import local controls. Legacy files retained: {e.Message}"); }
            _appearance=Config.Register<PlayerSettings>(ConfigKind.Client,"controls");
            _diagnosticConfig=Config.Register<DiagnosticSettings>(ConfigKind.Client,"tools");
            Context.Tick.Pre += UpdateArcaneBindings;
            Client.Tick += UpdateClient;
            RegisterLanternUi();
            RegisterFitting();
            RegisterCrafting();
            AddDescriptions();

            if (Capabilities.Is(EcsPrograms.ClientWorldCapability))
            {
                var binding = EcsPrograms.TryBind("embervale_lanterns_pose", ApplyClientPose, WorldKind.Client);
                _pose = binding.Handle;
                if (!binding.Ok)
                    Log.Warn($"Embervale Lanterns pose: {binding.Reason}");
            }
        }

        Log.Info($"Embervale Lanterns loaded. Server storage: {HasEquipment}, Character slot: {_sheet is not null}.");
    }

    public override void OnUnload()
    {
        Context.Tick.Pre -= UpdateServer;
        Context.Tick.Post -= CompleteShroudClaims;
        Context.Tick.Pre -= UpdateArcaneBindings;
        _lightingWindow?.Dispose();
        _gameWindow?.Dispose();
        foreach (var line in _tips) line.Dispose();
        foreach(var group in _lights.Values) group.Stop();
        _lights.Clear();
        ClearOrbViews(stop:true);
        ResetField(unload:true);
        _lightingWindow = null;
        foreach(var heading in _headings) heading.Dispose();
        _headings.Clear();
        _fitActions?.Dispose();
        _fitWindow?.Dispose();
        UnregisterLanternUi();
        _pose?.Dispose();
        ClearWarmthViews();
        UnloadArcaneVisuals();
        if (Client.Available && Client.IsClient)
            Client.Tick -= UpdateClient;
        _channel?.Dispose();
        if (HasEquipment && _serverSession == Client.ServerWorldSession && ModelWorldReady)
        {
            foreach (var model in _models.Values)
                RemoveModels(model);
            foreach (var placed in _placed.Values)
                RemovePlacedModels(placed);
            foreach (var old in _retiring) RemoveModel(old);
        }
        // Kiln disposes VFX handles owned by this mod, including on client unload.
    }

    private void ReceiveRequest(GearRequest request, NetContext context)
    {
        var player = context.Player;
        if (player.IsNone || !Capabilities.Is("kiln.players") || Players.Find(player) is not { InGame: true })
            return;
        _ = ApplyRequest(player, request, text =>
        {
            if (!context.Reply(new GearReply(text)))
                Log.Info($"Lantern result could not reach the player: {text}");
        });
    }

    private void SetPreferences(EntityId player, GearPreferences preferences)
    {
        if (player.IsNone || !Capabilities.Is("kiln.players") || Players.Find(player) is not { InGame: true })
            return;

        if (!_preferences.TryGetValue(player, out var previous) && preferences.Startup != LanternStartup.Lit)
            _lightStates.Remove(player);
        else if (previous.AutoAtNight != preferences.AutoAtNight && _lightStates.TryGetValue(player, out var state))
            state.ClearOverride();
        if ((preferences.HiddenTorso!=previous.HiddenTorso || preferences.HiddenLegs!=previous.HiddenLegs || preferences.VisibleMask!=previous.VisibleMask) &&
            _fits.TryGetValue(player,out var cache)) cache.CheckAt=0;
        _preferences[player] = preferences;
    }

    private async Task ApplyRequest(EntityId player, GearRequest request, Action<string> reply)
    {
        if (!_busy.Add(player))
        {
            reply("A lantern move is already in progress.");
            return;
        }
        string message;
        try
        {
            SetPreferences(player, request.Preferences);
            message = await ChangeGear(player, request);
            if (HasEquipment && (Client.IsDedicatedServer || Client.IsHosting))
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

    private async Task<string> ChangeGear(EntityId player, GearRequest request)
    {
        if (!EquipmentReady(player))
            return "Lantern storage unavailable or still pairing. Items are preserved. Check storage status in Kiln and reconnect if pairing remains incomplete.";
        if (IsDead(player))
            return "The lantern is unavailable while down.";

        var action = request.Action;
        var equipped = EquippedTier(player);
        if (equipped is not null && action is GearAction.Light or GearAction.Extinguish or GearAction.Toggle)
        {
            var preferences = _preferences.GetValueOrDefault(player);
            var night = preferences.AutoAtNight ? ReadNight() : null;
            var state = LightState(player, preferences.Startup);
            var light = action == GearAction.Light || (action == GearAction.Toggle && !state.IsLit(night));
            state.SetManual(light, night);
            PersistLight(player, state, light);
            return light ? "Lantern lit." : "Lantern extinguished.";
        }
        if (action == GearAction.PlaceOrReclaim && equipped is not null)
        {
            if (_placed.ContainsKey(player)) return Recall(player);
            if (World.Position(player) is not { } feet)
                return "Your character's position is unavailable.";
            var preferences = _preferences.GetValueOrDefault(player);
            var lit = LightState(player, preferences.Startup).IsLit(preferences.AutoAtNight ? ReadNight() : null);
            return PlaceOrReclaim(player, equipped, lit, feet);
        }
        if (_sheet is not null || _storage is null)
            return "Use the Lantern slot on the Character tab.";
        if (_placed.ContainsKey(player))
            return "Hold your lantern key to recall it first.";

        if (action == GearAction.Remove && equipped is not null)
        {
            var result = await _storage.Retrieve(player, 0, count: 1);
            if (!result.Succeeded)
                return result.Status == ItemsStatus.NoRoom ? "Free a backpack slot first." : $"Lantern stays equipped ({result.Status}).";
            _lightStates.Remove(player);
            return "Lantern returned to your backpack.";
        }

        if (action != GearAction.Equip || equipped is not null)
            return equipped is not null ? "Your lantern is already equipped." : "The lantern slot is empty.";

        var inventory = Items.Read(player);
        var candidate = inventory?.Slots
            .Where(slot => !slot.IsEmpty && !slot.IsEquipped && slot.Category == InventoryCategory.Generic)
            .Select(slot => (Slot: slot, Tier: TierOf(slot.Item)))
            .Where(entry => entry.Tier is not null);
        var selection = request.Source.IsNone
            ? candidate?.OrderByDescending(entry => entry.Tier!.Rank).FirstOrDefault()
            : candidate?.FirstOrDefault(entry => entry.Slot.Slot == request.Source && entry.Slot.Item == request.Item);
        if (selection is not { Slot: { } item, Tier: { } tier })
            return request.Source.IsNone ? "Craft a Embervale Lanterns and put it in your backpack." :
                "The dragged lantern is no longer in that backpack slot.";

        var moved = await _storage.Store(player, item.Slot, count: 1);
        if (!moved.Succeeded)
            return $"Lantern stays in your backpack ({moved.Status}).";
        _lightStates.Remove(player);
        return $"{tier.Name} equipped.";
    }

    private void OnEquipmentChanged(ExtraEquipmentChangedEvent e)
    {
        if (e.Slot!=_sheet) return;
        // Kiln also reports a null cell while a holder cannot be read.
        // Confirm a trusted empty holder before treating this as a return.
        if (e.Previous is not null && e.Current is null && NativeReturnConfirmed(e.Slot.Status(e.Player)))
            _sheetRemovals.Add(e.Player);
        _sheetChanged=true;
    }

    private static bool TrustedNative(PlayerStorageStatus status) =>
        status.Restored && (status.Paired || status.Source==PlayerStorageSource.New) &&
        status.Parked==0 && status.Quarantined==0;

    private static bool NativeReturnConfirmed(PlayerStorageStatus status) =>
        TrustedNative(status) && status.Stacks==0;

    private bool EquipmentReady(EntityId player) => _sheet is null
        ? _storage is not null && TrustedNative(_storage.Status(player))
        : TrustedNative(_sheet.Status(player));

    private bool AwaitingEquipment(EntityId player)
    {
        if (Players.Find(player) is not { InGame:true } || IsDead(player)) return false;
        return _sheet is null ? !EquipmentReady(player) : !NativeReturnConfirmed(_sheet.Status(player));
    }

    private LanternTier? EquippedTier(EntityId player)
    {
        if (!EquipmentReady(player)) return null;
        if (_sheet is not null)
            return _sheet.Equipped(player) is { Count:1 } held ? TierOf(held.Item) : null;
        return _storage?.Read(player)?.Slots.FirstOrDefault(slot => slot.Count == 1) is { } slot ? TierOf(slot.Item) : null;
    }

    private static bool IsDead(EntityId player) =>
        PlayerStates.Available && PlayerStates.Read(player)?.Check(PlayerStateId.Dead) == true;

    private static bool? ReadNight() => Time.Available && Time.TryGetState(out var state) ? !state.IsDay : null;

    private LanternLightState LightState(EntityId player, LanternStartup startup)
    {
        if (_lightStates.TryGetValue(player, out var state))
            return state;
        bool? remembered = null;
        if (startup == LanternStartup.RememberLastState && Saves.Available &&
            CharacterData.KeyOf(player) is { IsNone: false } character &&
            CharacterData.TryGet<LanternSavedLight>(character, "last-light", out var saved))
            remembered = saved.Lit;
        state = new LanternLightState(LanternLightState.Initial(startup, remembered)) { SavedLit = remembered };
        _lightStates[player] = state;
        return state;
    }

    private static void PersistLight(EntityId player, LanternLightState state, bool lit)
    {
        if (state.SavedLit == lit || !Saves.Available || CharacterData.KeyOf(player) is not { IsNone: false } character)
            return;
        CharacterData.Set(character, "last-light", new LanternSavedLight(lit));
        state.SavedLit = lit;
    }

    private void UpdateServer(in TickInfo tick)
    {
        if (!HasEquipment || !(Client.IsDedicatedServer || Client.IsHosting))
            return;
        UseServerWorld(Client.ServerWorldSession);
        if (tick.Step % 50 == 0 && _retiring.Count!=0 && ModelWorldReady)
            foreach (var old in _retiring.Take(8).ToArray())
            {
                _retiring.Remove(old);
                Retire(old);
            }
        if (tick.Step % 10 == 0 || _sheetChanged)
        {
            _sheetChanged=false;
            // A refused request (for example, a full bag) leaves both the
            // held item and the deployed representation alone.
            foreach (var player in _sheetRemovals)
            {
                if (_placed.ContainsKey(player)) Recall(player);
                _lightStates.Remove(player);
            }
            _sheetRemovals.Clear();
            UpdateDisplay(force: tick.Step % 100 == 0, prepareShroudClaims: true);
        }
    }

    private void UseServerWorld(uint session)
    {
        if (_serverSession == session)
            return;
        _serverSession = session;
        // These transient entities and player ids belonged to the previous world.
        _models.Clear();
        _placed.Clear();
        _terrainProfiles.Clear();
        _retiring.Clear(); _sheetRemovals.Clear(); _busy.Clear();
        ResetField();
        _lightStates.Clear();
        _preferences.Clear();
        _fits.Clear();
        _lastBroadcast = [];
        _nextModelAttemptAt = 0;
        _modelRefusalLogged = false;
    }

    private void UpdateDisplay(bool force = false, bool prepareShroudClaims = false)
    {
        if (!Capabilities.Is("kiln.players"))
            return;
        var equipped = Players.All.Where(player => player.InGame)
            .Select(player => (Player: player.Entity, Tier: EquippedTier(player.Entity)))
            .Where(entry => entry.Tier is not null)
            .ToDictionary(entry => entry.Player, entry => entry.Tier!);
        var active = equipped.Keys.Where(player => !IsDead(player)).ToHashSet();

        foreach (var player in _placed.Keys.Where(player => !active.Contains(player)).ToArray())
        {
            // A temporarily unreadable holder is not evidence of a completed
            // unequip. Suspend rewards until the same character is ready.
            if (AwaitingEquipment(player)) continue;
            ForgetPlacement(player);
        }
        foreach (var player in _models.Keys.Where(player => !active.Contains(player) || _placed.ContainsKey(player)).ToArray())
        {
            if (RemoveModels(_models[player]))
                _models.Remove(player);
        }
        foreach (var player in _lightStates.Keys.Where(player => !equipped.ContainsKey(player) && !AwaitingEquipment(player)).ToArray())
            _lightStates.Remove(player);
        foreach (var player in _preferences.Keys.Where(player => Players.Find(player) is not { InGame: true }).ToArray())
            _preferences.Remove(player);

        foreach(var id in _fits.Keys.Where(id=>!active.Contains(id)).ToArray()) _fits.Remove(id);
        var night = ReadNight();
        int terrainBudget = 8;
        var entries = active.OrderBy(player => player.Value).Select(player =>
        {
            var tier = equipped[player];
            var hasPreferences = _preferences.TryGetValue(player, out var preferences);
            var state = LightState(player, preferences.Startup);
            var lit = state.IsLit(preferences.AutoAtNight ? night : null);
            // Wait for the wearer's preferences before saving a reconnect's
            // provisional default over their previously remembered state.
            if (hasPreferences)
                PersistLight(player, state, lit);
            var tuning = _lighting?.Value.ForLantern(tier.GlowName) ?? LightTuning.Default;
            var fit=ResolveFit(player,tier,preferences,force);
            if (_placed.TryGetValue(player,out var candidate))
            {
                if (candidate.Template!=tier.GroundLitTemplate && candidate.Template!=tier.GroundUnlitTemplate)
                    ForgetPlacement(player);
                else CheckRecall(player,candidate,preferences);
            }
            if (_placed.TryGetValue(player, out var placed))
            {
                RefreshPlacedModel(player, tier, lit, placed);
                // The swap can replace both visual ids. Motion stays on each viewer.
                placed = _placed[player];
                return new DisplayEntry(player, tier.Item == ArcanistItem ? placed.Body.Id : default,
                    default, tier.Item, lit, default, tuning, placed.Surface.Base, placed.Crystal.Id, placed.Yaw, placed.Reach,
                    TerrainFor(player, tier, placed.Surface.Base, lit, ref terrainBudget), placed.Beam);
            }
            var parts = EnsureModels(player, tier.Template(lit));
            return new DisplayEntry(player, parts.Body.Id, parts.Clip.Id, tier.Item, lit,
                fit, tuning, Crystal: parts.Crystal.Id,Hanger:parts.Hanger.Id);
        }).ToArray();
        try { UpdateField(entries,force,prepareShroudClaims); }
        catch(Exception ex) { WarnField(ex); }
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
            ClearWarmthViews(stopMotes:false);
            ClearArcaneVisuals();
            ClearOrbViews(stop:false);
            Volatile.Write(ref _clientField,FieldDisplay.Empty);
            _lights.Clear(); // These are handles in the previous client world.
            _swings.Clear();
            Volatile.Write(ref _clientEntries, []);
            _requestPending = false;
            _nextPreferenceSendAt = 0;
            _lastPreferencesSent = null;
            ResetFitClient();
        }
        if (!Client.InGame)
            return;

        var entries = Volatile.Read(ref _clientEntries);
        UpdateArcaneVisuals(entries);
        UpdateOrbViews();
        UpdateWarmthViews(entries);
        if (++_clientStep % 5 != 0)
            return;
        SyncPreferences();
        SyncFit(entries);
        foreach (var (player, _) in _swings)
            if (Array.FindIndex(entries, entry => entry.Player == player) < 0)
                _swings.TryRemove(player, out _);

        if (!Vfx.Available)
            return;
        UpdateLights(entries);
    }

    private static bool SameLight(DisplayEntry previous, DisplayEntry current) =>
        previous.Item == current.Item && previous.Light == current.Light && previous.Ground == current.Ground &&
        previous.Yaw == current.Yaw && previous.Reach == current.Reach && previous.Beam==current.Beam &&
        (current.Ground.HasValue || (previous.Fit == current.Fit));

    private GearPreferences LocalPreferences => _appearance?.Value.Preferences ?? default;

    private void SyncPreferences()
    {
        var player = Client.LocalPlayer;
        var now = Environment.TickCount64;
        if (player.IsNone || now < _nextPreferenceSendAt || _appearance is null)
            return;

        var preferences = LocalPreferences;
        if (_lastPreferencesSent == preferences)
            return;

        _nextPreferenceSendAt = now + 500;
        if (Client.IsHosting)
        {
            Context.Scheduler.Post(() => SetPreferences(player, preferences));
            _lastPreferencesSent = preferences;
        }
        else if (_channel?.SendToServer(preferences) == true)
            _lastPreferencesSent = preferences;
    }

    private void Request(GearAction action, SlotId source = default, ItemId item = default)
    {
        if (_requestPending && Environment.TickCount64 < _requestDeadline)
            return;
        _requestDeadline = Environment.TickCount64 + 8_000;
        _requestPending = true;
        var request = new GearRequest(action, LocalPreferences, source, item);
        if (Client.IsHosting)
        {
            var player = Client.LocalPlayer;
            var session = Client.ServerWorldSession;
            Context.Scheduler.Post(() =>
            {
                if (Client.ServerWorldSession != session || !Capabilities.Is("kiln.players") ||
                    Players.Find(player) is not { InGame: true })
                {
                    _requestPending = false;
                    return;
                }
                _ = ApplyRequest(player, request, text => Client.Post(() => AcceptReply(new GearReply(text))));
            });
        }
        else if (_channel?.SendToServer(request) != true)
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
