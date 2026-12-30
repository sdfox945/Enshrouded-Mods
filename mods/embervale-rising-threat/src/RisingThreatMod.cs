using Kiln;

namespace Embervale.RisingThreat;

public sealed partial class RisingThreatMod : Mod
{
    private const string Id = "embervale-rising-threat";
    private const string IdentityCapability = "world.entity_incarnation";
    private const CreatureFlags ProtectedFlags = CreatureFlags.Saved |
        CreatureFlags.Ally | CreatureFlags.Weakspot |
        CreatureFlags.Runtime;

    private readonly ThreatTracker _tracker = new();
    private readonly List<IDisposable> _worldSubscriptions = [];
    private ThreatSettingsFile _settings = null!;
    private bool _world;
    private bool _watching;
    private bool _watchingNatural;
    private bool _ready;
    private bool _competition;
    private bool _flameDirty;
    private ulong _targetRevision;
    private int? _flame;
    private int? _target;
    private SettingsFileState _lastConfigState;
    private bool _initializeConfig;
    private string? _lastRuntimeStatus;
    private long _nextConfig;
    private long _nextProbe;
    private long _nextFlame;
    private long _nextAudit;
    private long _nextDiscovery;
    private ThreatSettings _policy = new();

    public override void OnLoad()
    {
        _settings = new(Path.Combine(Config.Directory, Id + "-server.json"));
        _settingsWindow = CreateSettingsWindowRegistration();
        RefreshSettings();
        Context.Tick.Pre += Tick;
        if (Lifecycle.IsServerRunning) StartWorld();
    }

    public override void OnUnload()
    {
        Context.Tick.Pre -= Tick;
        StopWorld();
    }

    [Subscribe]
    private void OnStarted(ServerStartedEvent _) => StartWorld();

    [Subscribe]
    private void OnStopping(ServerStoppingEvent _) => StopWorld();

    [Subscribe]
    private void OnFlameChanged(FlameLevelChangedEvent _) => _flameDirty = true;

    private void StartWorld()
    {
        if (_world) return;
        _world = true;
        _initializeConfig = true;
        _flameDirty = true;
        _nextConfig = _nextProbe = _nextFlame = _nextAudit = _nextDiscovery = 0;
        _nextPlayer = 0;
    }

    private void StopWorld()
    {
        _world = _watching = _watchingNatural = _ready = _competition = false;
        foreach (var subscription in _worldSubscriptions) subscription.Dispose();
        _worldSubscriptions.Clear();
        _settingsWindow?.CloseWorld();
        _settingsEditor = null;
        _lastConfigState = SettingsFileState.Unchecked;
        StopTelemetry();
        _healthSamples.Clear();
        _healthOrder.Clear();
        _tracker.Clear();
        _nearby.Clear();
        _nearbyPlayers.Clear();
        _runtimeDefinitions.Clear();
        _nextPositionRefresh = 0;
        _nearbyDetected = 0;
        _players = 0;
        _nextConflictWarning = _nextUnsupportedTrace = 0;
        _totalRaised = _totalLowered = _totalProtected = _totalFailed = _totalConflicts = 0;
        _guardWrites = _summonWrites = 0;
        _flame = _target = null;
        _lastRuntimeStatus = null;
        _targetRevision = 0;
    }

    private void Tick(in TickInfo tick)
    {
        if (!_world) return;
        long now = Environment.TickCount64;
        if (now >= _nextConfig)
        {
            _nextConfig = now + 5_000;
            bool initialize = _initializeConfig;
            _initializeConfig = false;
            RefreshSettings(initialize: initialize);
        }
        if (now >= _nextProbe)
        {
            _nextProbe = now + 2_000;
            ProbeWorld();
        }
        if (_flameDirty || now >= _nextFlame)
        {
            _flameDirty = false;
            _nextFlame = now + 2_000;
            ReadFlame();
        }
        if (!_ready) return;
        if (Observing) DiscoverNearby(now);
        ProcessPending(now);
        if (now >= _nextAudit)
        {
            _nextAudit = now + 250;
            Audit();
            SampleHealth(now);
        }
        Summarize(now);
    }

    private void ProbeWorld()
    {
        bool competing = Mods.All.Any(mod => mod.IsLoaded &&
            (string.Equals(mod.Name, "Enemy Leveler", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(mod.Id, "enemy-leveler", StringComparison.OrdinalIgnoreCase)));
        if (_competition != competing)
        {
            _competition = competing;
            _targetRevision++;
        }

        _settingsWindow.Probe();
        if (!_watching && Gameplay.EntityEventsAvailable && Capabilities.Is("kiln.creatures") &&
            Capabilities.Is("spawn.owner") && Capabilities.Is("kiln.combat"))
        {
            var subscriptions = new List<IDisposable>();
            try
            {
                subscriptions.Add(Gameplay.WatchEntities(EntityCategories.Creature));
                subscriptions.Add(Events.On<EntityJoinLevelEvent>(OnJoin));
                subscriptions.Add(Events.On<EntityLeaveLevelEvent>(OnLeave));
                subscriptions.Add(Events.On<CreatureChangedEvent>(OnCreatureChanged));
                subscriptions.Add(Events.On<EntitySpawnedByOwnerEvent>(OnOwnedSpawn));
                // The after-hit notification observes combat without requesting the pre-hit hold.
                subscriptions.Add(Events.On<EntityDamagedEvent>(OnDamaged));
                if (Capabilities.Is("events.death")) subscriptions.Add(Events.On<EntityDeathEvent>(OnDeath));
                _worldSubscriptions.AddRange(subscriptions);
                _watching = true;
            }
            catch (Exception error) when (ApiRefused(error))
            {
                foreach (var subscription in subscriptions) subscription.Dispose();
                RuntimeStatus($"Creature event registration pending. {error.Message}");
                return;
            }
        }

        if (!_watchingNatural && Capabilities.Is("gameplay.spawn_replace"))
        {
            try
            {
                _worldSubscriptions.Add(Events.On<NaturalSpawnEvent>(OnNaturalSpawn, EventPriority.Low));
                _watchingNatural = true;
            }
            catch (Exception error) when (ApiRefused(error)) { }
        }

        _ready = _watching && Capabilities.Is("gameplay.entities_hooks") &&
            Capabilities.Is(IdentityCapability) && Capabilities.Is("creatures.ready") &&
            Capabilities.Is("kiln.creatures") && Capabilities.Is("kiln.knowledge") &&
            Capabilities.Is("spawn.entities") && Capabilities.Is("spawn.templates") &&
            Capabilities.Is("kiln.players") && Capabilities.Is("players.positions");

        RuntimeStatus(_competition ? "Enemy Leveler is loaded. Scaling is suspended." :
            _ready ? $"Proximity and lifecycle discovery ready on Kiln {Game.KilnVersion}, Mod API {Mods.RuntimeApiVersion}." :
            "Waiting for creature lifecycle, incarnation, player positions and world progression services.");
        ConfigureTelemetry();
    }

    private void RuntimeStatus(string message)
    {
        if (_lastRuntimeStatus == message) return;
        _lastRuntimeStatus = message;
        Log.Info(message);
    }

    private void ReadFlame()
    {
        int? flame = null;
        if (Capabilities.Is("kiln.knowledge"))
        {
            try { flame = ThreatSettings.ValidFlame(WorldProgress.FlameLevel); }
            catch (Exception error) when (ApiRefused(error)) { }
        }
        if (flame == _flame) return;
        _flame = flame;
        UpdateTarget();
    }

    private void RefreshSettings(bool force = false, bool initialize = false)
    {
        string? creationError = null;
        if (initialize) creationError = _settings.InitializeAuthority();
        else _settings.Refresh(force);
        if (_world) ReportConfiguration(creationError);

        var next = _settings.Value;
        if (next == _policy) return;
        bool diagnosticsChanged = _policy.EnableDiagnostics != next.EnableDiagnostics;
        if (_policy with { EnableDiagnostics = next.EnableDiagnostics } != next) _targetRevision++;
        if (next.DetectionRadius != _policy.DetectionRadius || !next.AdjustsEnemies && !next.EnableDiagnostics)
            _nearby.Clear();
        _policy = next;
        UpdateTarget();
        if (!diagnosticsChanged || !_world) return;
        ConfigureTelemetry();
    }

    private void ReportConfiguration(string? creationError)
    {
        var state = _settings.State;
        if (state == _lastConfigState && creationError is null) return;
        bool recovered = _lastConfigState is not (SettingsFileState.Unchecked or SettingsFileState.Missing or SettingsFileState.Loaded);
        _lastConfigState = state;
        if (_settings.Error is { } error)
        {
            string action = _settings.Usable ? "Keeping the previous valid settings" : "Scaling suspended until configuration is valid";
            Log.Warn($"{action}. Settings configuration {state}: {error}");
        }
        else if (creationError is not null)
            Log.Warn($"Could not create the default settings configuration. Using defaults in memory. {creationError}");
        else if (state == SettingsFileState.Missing)
            Log.Info("Embervale Rising Threat settings configuration is missing. Using defaults in memory.");
        else
            Log.Info(recovered ? "Embervale Rising Threat settings configuration recovered." :
                "Embervale Rising Threat settings configuration ready.");
    }

    private void UpdateTarget()
    {
        var target = _policy.Target(_flame);
        if (target != _target) _targetRevision++;
        _target = target;
        if (_policy.EnableDiagnostics)
            Log.Info($"Flame {Show(_flame)} · target {Show(_target)} · revision {_targetRevision}.");
    }

    private static string Show(int? value) => value?.ToString() ?? "unavailable";

    private static LifeKey Capture(EntityId entity)
    {
        if (entity.IsNone || !Capabilities.Is(IdentityCapability)) return default;
        var reference = EntityRef.Of(entity);
        return reference.HasSerial ? new(entity.Value, reference.Serial) : default;
    }

    private static EntityId IdOf(LifeKey key) => new(key.Id);
    private static bool IsLive(LifeKey key) => key.Serial != 0 && Capabilities.Is(IdentityCapability) &&
        new EntityRef(IdOf(key), key.Serial).IsAlive;

}
