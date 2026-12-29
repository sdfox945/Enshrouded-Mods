using System.Text;
using Kiln;

namespace EnemyWeaknessHud;

internal sealed class EnemyServer(ModConfig<ServerSettings> config)
{
    private const int TrackedPerPlayer = 24;
    private const int MinimumRequestInterval = 100;
    private const int AimScanInterval = 750;
    private const int FightAfterDamageMilliseconds = 2500;
    private static readonly float[] NoDamageReadings = Enumerable.Repeat(float.NaN, EnemyReading.DamageTypes).ToArray();
    private readonly Dictionary<EntityId, PlayerSession> _players = [];
    private readonly Dictionary<Guid, bool> _destructibleSpawnerTemplates = [];

    internal void Clear()
    {
        _players.Clear();
        _destructibleSpawnerTemplates.Clear();
    }
    internal void Forget(EntityId player)
    {
        _players.Remove(player);
        // Player entity IDs are reused when another player joins.
        foreach (var session in _players.Values)
            session.Recent.Remove(player);
    }

    internal bool TryRequest(EntityId player, InspectRequest request, out EnemySnapshot snapshot)
    {
        snapshot = default!;
        if (player.IsNone || Lifecycle.Phase != ServerPhase.Running)
            return false;

        if (!_players.TryGetValue(player, out var session))
            _players.Add(player, session = new());
        long now = Environment.TickCount64;
        if (now < session.NextRequest)
            return false;
        session.NextRequest = now + MinimumRequestInterval;
        snapshot = Read(player, request, session, now);
        return true;
    }

    internal void OnDamage(EntityDamagedEvent hit)
    {
        Remember(hit.Attacker, hit.Target, damage: true);
        Remember(hit.Target, hit.Attacker, damage: true);
    }

    internal void OnTarget(CreatureTargetEvent change) => Remember(change.Target, change.Entity);

    private void Remember(EntityId player, EntityId other, bool damage = false)
    {
        if (player == other || other.IsNone || !_players.TryGetValue(player, out var session))
            return;
        if (other.IsPlayer && (!damage || !config.Value.Targets.ShowPvpOpponents || !IsPvpOpponent(player, other)))
            return;
        long now = Environment.TickCount64;
        session.Remember(other, now);
        if (damage)
            session.DamageCombatUntil = now + FightAfterDamageMilliseconds;
    }

    private EnemySnapshot Read(EntityId player, InspectRequest request, PlayerSession session, long now)
    {
        bool fighting = now < session.DamageCombatUntil ||
            (PlayerStates.Available && PlayerStates.Check(player, PlayerStateId.InCombat) == true);
        var empty = new EnemySnapshot(request.Session, request.Sequence, request.Aim, fighting, null, []);
        var settings = config.Value;
        if (!settings.Access.Enabled || !Capabilities.Is("kiln.world") ||
            !World.TryGetPosition(player, out var origin))
            return empty;

        try
        {
            bool overheadAllowed = request.Overhead && settings.Access.AllowOverheadStrip;
            bool crosshairAllowed = request.Crosshair && settings.Access.AllowCrosshairPanel;
            if (!overheadAllowed && !crosshairAllowed)
                return empty;

            bool playerReadings = request.IncludePlayerReadings && Players.Available && Combat.Available;
            bool inspectPvp = playerReadings && settings.Targets.ShowPvpOpponents && PlayerHostility.Available;
            var aim = ReadAimed(player, request.Aim, origin, settings, inspectPvp);
            bool visibleEnemies = overheadAllowed && request.VisibleEnemyAspect >= 16;
            bool scanCreatures = aim is null && (crosshairAllowed || (overheadAllowed &&
                (settings.Targets.AllowPassiveWildlifeInspection || RangedAim.IsActive(player))));
            var camera = visibleEnemies || scanCreatures || (aim is null && inspectPvp) ? ReadCamera(player, origin) : null;
            if (camera is not null && (scanCreatures || visibleEnemies))
                RefreshAimCandidates(origin, settings, session, now);
            if (aim is null && camera is { } aimedView)
            {
                IEnumerable<EntityId> candidates = scanCreatures ? session.AimCandidates : [];
                if (inspectPvp)
                    candidates = candidates.Concat(Players.All.Where(other => other.State == PlayerState.InGame).Select(other => other.Entity));
                if (scanCreatures || inspectPvp)
                    aim = ReadCameraTarget(player, origin, aimedView, candidates, settings, inspectPvp);
            }
            if (request.IncludeTamingProgress && aim is { IsPlayer: false, IsSpawner: false } &&
                ReadTamingProgress(aim.Entity, request.IncludeTamingAlert) is { } taming)
                aim = aim with { Taming = taming };
            bool inspectMarks = request.IncludeMarks && settings.Access.AllowEnemyMarks && Capabilities.Is("abilities.buff_list");
            if (inspectMarks && aim is not null)
                aim = WithMarks(aim);
            List<EnemyReading> overhead = [];
            if (overheadAllowed)
            {
                if (aim is not null)
                {
                    overhead.Add(aim);
                    if (fighting && !aim.IsPassiveWildlife && !aim.IsPlayer)
                        session.Remember(aim.Entity, now);
                }

                if (visibleEnemies && camera is { } visibleView)
                    AddVisibleEnemies(player, origin, visibleView, request.VisibleEnemyAspect / 32.0, session.AimCandidates, settings, overhead);

                foreach (var (entity, seen) in session.Recent.OrderByDescending(pair => pair.Value).ToArray())
                {
                    if (overhead.Any(row => row.Entity == entity))
                        continue;
                    bool expired = now - seen > settings.Limits.RecentCombatSeconds * 1000L;
                    if (entity.IsPlayer ? expired || !inspectPvp || !IsPvpOpponent(player, entity)
                        : expired && (!fighting || !StillTargets(entity, player)))
                    {
                        session.Recent.Remove(entity);
                        continue;
                    }
                    if (overhead.Count < settings.Limits.MaxOverheadEnemies &&
                        ReadTarget(player, entity, origin, settings, inspectPvp) is { } reading)
                        overhead.Add(reading);
                }

                if (playerReadings && settings.Targets.ShowPlayerHealthOverhead)
                    AddNearbyPlayers(player, origin, settings, overhead);
                if (inspectMarks)
                {
                    for (int index = 0; index < overhead.Count; index++)
                        if (overhead[index].Entity != aim?.Entity)
                            overhead[index] = WithMarks(overhead[index]);
                }
            }

            var crosshair = crosshairAllowed && aim is { IsSpawner: false } ? aim : null;
            if (!request.IncludeCrosshairLevel && crosshair is not null)
                crosshair = crosshair with { Level = 0 };
            bool hasLevels = crosshair is { Level: > 0 } || overhead.Exists(reading => reading.Level > 0);
            int playerLevel = hasLevels && PlayerStates.Available
                ? PlayerStates.Read(player)?.Level ?? 0 : 0;
            return empty with
            {
                Crosshair = crosshair,
                Overhead = overhead.ToArray(),
                PlayerLevel = playerLevel,
                IncludeHealthTotals = request.IncludeHealthTotals,
            };
        }
        catch (KilnUnavailableException)
        {
            return empty;
        }
    }

    private static EnemyReading WithMarks(EnemyReading reading)
    {
        if (reading.IsPlayer || reading.IsSpawner || reading.IsPassiveWildlife)
            return reading;

        EnemyMarks marks = default;
        try
        {
            foreach (var buff in Abilities.BuffsOf(reading.Entity))
                marks = marks.Include(buff.Id);
        }
        catch (Exception error) when (error is KilnUnavailableException or NotSupportedException)
        {
            // A missing buff container or capability must not hide the other HUD readings.
            return reading;
        }
        return marks.Any ? reading with { Marks = marks } : reading;
    }

    private static PlayerAim? ReadCamera(EntityId player, WorldPosition origin) =>
        Capabilities.Is("players.aim") && PlayerStates.AimOf(player) is { } camera && camera.Origin.DistanceTo(origin) <= 25
            ? camera : null;

    private static void RefreshAimCandidates(WorldPosition origin, ServerSettings settings, PlayerSession session, long now)
    {
        if (now >= session.NextAimScan || session.ScanOrigin.DistanceTo(origin) > 12 ||
            session.ScanRange != settings.Limits.MaxDistanceMeters)
        {
            session.AimCandidates = Creatures.Available && Capabilities.Is("kiln.spawn")
                ? Creatures.Near(origin, settings.Limits.MaxDistanceMeters) : [];
            session.NextAimScan = now + AimScanInterval;
            session.ScanRange = settings.Limits.MaxDistanceMeters;
            session.ScanOrigin = origin;
        }

    }

    internal void AddVisibleEnemies(EntityId player, WorldPosition origin, PlayerAim camera, double aspect,
        IEnumerable<EntityId> candidates, ServerSettings settings, List<EnemyReading> overhead)
    {
        int limit = settings.Limits.MaxOverheadEnemies;
        if (overhead.Count >= limit)
            return;

        List<(EntityId Entity, double Distance)> inView = [];
        foreach (var entity in candidates)
        {
            if (entity.IsPlayer || overhead.Any(row => row.Entity == entity) || !World.TryGetPosition(entity, out var position))
                continue;
            double distance = origin.DistanceTo(position);
            if (distance <= settings.Limits.MaxDistanceMeters && RangedAim.WithinView(camera, position, aspect))
                inView.Add((entity, distance));
        }

        // Keep the additional authoritative reads bounded even in dense crowds.
        foreach (var candidate in inView.OrderBy(row => row.Distance).ThenBy(row => row.Entity.Value).Take(3 * limit))
        {
            if (ReadTarget(player, candidate.Entity, origin, settings, inspectPvp: false, enemiesOnly: true) is { } reading)
                overhead.Add(reading);
            if (overhead.Count >= limit)
                break;
        }
    }

    internal EnemyReading? ReadCameraTarget(EntityId player, WorldPosition origin, PlayerAim camera,
        IEnumerable<EntityId> candidates, ServerSettings settings, bool inspectPvp = false)
    {
        if (!Capabilities.Is("kiln.world"))
            return null;

        bool inspectTameable = settings.Targets.AllowPassiveWildlifeInspection && NativeTaming.Available;
        List<(EntityId Entity, double Score, double Distance, double? TameableBodyHeight)> matches = [];
        foreach (var entity in candidates)
        {
            if (entity.IsPlayer && (!inspectPvp || !IsPvpOpponent(player, entity)))
                continue;
            if (!World.TryGetPosition(entity, out var position))
                continue;
            double distance = origin.DistanceTo(position);
            if (distance > settings.Limits.MaxDistanceMeters)
                continue;
            double score = RangedAim.Score(camera, position);
            double? tameableBodyHeight = null;
            if (inspectTameable && !entity.IsPlayer)
            {
                double bodyScore = RangedAim.ScoreTameableBody(camera, position, out double height);
                if (bodyScore < score &&
                    NativeTaming.Read(entity) is { Tameable: true, Phase: not (NativeTamingPhase.Tamed or NativeTamingPhase.Dead) })
                {
                    score = bodyScore;
                    tameableBodyHeight = height;
                }
            }
            if (double.IsFinite(score))
                matches.Add((entity, score, distance, tameableBodyHeight));
        }

        foreach (var match in matches.OrderBy(match => match.Score).ThenBy(match => match.Distance).Take(4))
        {
            if (ReadTarget(player, match.Entity, origin, settings, inspectPvp, aimed: true,
                tameableBodyHeight: match.TameableBodyHeight) is { } reading)
                return reading;
        }
        return null;
    }

    private static bool StillTargets(EntityId entity, EntityId player)
    {
        if (!Creatures.Available)
            return false;
        var creature = Creatures.Of(entity);
        return creature.Exists && creature.Target == player;
    }

    private EnemyReading? ReadAimed(EntityId player, EntityId candidate, WorldPosition origin, ServerSettings settings, bool inspectPvp)
    {
        for (int level = 0; level < 3 && !candidate.IsNone; level++)
        {
            if (ReadTarget(player, candidate, origin, settings, inspectPvp, aimed: true) is { } reading)
                return reading;
            if (!Capabilities.Is("kiln.spawn") || Spawn.Inspect(candidate) is not { } discovered)
                break;
            candidate = discovered.Parent;
        }
        return null;
    }

    private EnemyReading? ReadTarget(EntityId player, EntityId entity, WorldPosition origin, ServerSettings settings, bool inspectPvp,
        bool aimed = false, double? tameableBodyHeight = null, bool enemiesOnly = false)
    {
        if (entity.IsNone || entity == player || !Capabilities.Is("kiln.world") ||
            !World.TryGetPosition(entity, out var position))
            return null;

        double distance = origin.DistanceTo(position);
        if (!double.IsFinite(distance) || distance > settings.Limits.MaxDistanceMeters)
            return null;

        if (entity.IsPlayer)
            return inspectPvp && IsPvpOpponent(player, entity) && Players.Available &&
                Players.Find(entity) is { State: PlayerState.InGame } opponent
                ? ReadPlayerTarget(player, opponent, position, (float)distance, settings) : null;
        if (!Creatures.Available)
            return null;

        var creature = Creatures.Of(entity);
        if (!creature.Exists || creature.Inspect() is not { Dead: false } info)
            return !enemiesOnly && settings.Targets.IncludeDestructibleSpawners ? ReadSpawner(player, entity, position, (float)distance, settings) : null;
        var kind = ClassifyTarget(info.Faction, info.Kind, info.HasAi, settings.Targets.IncludeWildlife,
            aimed && settings.Targets.AllowPassiveWildlifeInspection);
        if (enemiesOnly && kind != HudTargetKind.Enemy)
            return null;
        bool passive = kind == HudTargetKind.PassiveWildlife;
        // Wild dogs and cats can report 0/0 while alive. Only the native wild phases
        // can substitute for missing health, never zero health with a known maximum.
        bool hasHealth = info.Health > 0 && info.HealthMax > 0;
        bool wildWithoutHealth = passive && info.Health == 0 && info.HealthMax == 0 &&
            NativeTaming.Available && NativeTaming.Read(entity) is { Tameable: true, Phase: NativeTamingPhase.Wild
                or NativeTamingPhase.PursuingBait or NativeTamingPhase.EatingBait };
        if (kind == HudTargetKind.Excluded || (!hasHealth && !wildWithoutHealth))
            return settings.Targets.IncludeDestructibleSpawners ? ReadSpawner(player, entity, position, (float)distance, settings) : null;

        var template = creature.Template;
        if (template?.Flags.HasFlag(CreatureFlags.Weakspot) == true)
            return null;

        float scale = float.IsFinite(info.Scale) && info.Scale > 0 ? Math.Clamp(info.Scale, 0.4f, 4f) : 1f;
        bool boss = template?.Flags.HasFlag(CreatureFlags.BossHealthBar) == true;
        double height = (boss ? 3.0 : 1.9) * scale;
        if (!CanSee(player, entity, tameableBodyHeight ?? height * 0.6, settings))
            return null;

        float[] factors;
        try
        {
            factors = ReadDamageFactors(creature);
        }
        catch (Exception error) when (error is KeyNotFoundException or NotSupportedException)
        {
            // A creature part can have health and AI without its own susceptibility. Aimed reads
            // already walk to the parent when the part is rejected.
            if (Capabilities.Is("kiln.spawn") && Spawn.Inspect(entity) is { } part && !part.Parent.IsNone)
                return null;
            factors = NoDamageReadings;
        }

        string name = template?.DisplayName ?? (passive ? "Wildlife" : "Enemy");
        if (passive && (template is null || template.DisplayNameSource == DisplayNameSource.Derived))
            name = WildPetName(info.TemplateName, name);
        if (name.Length > 48)
            name = string.Concat(name.EnumerateRunes().Take(48));
        return new(entity, name, position with { Y = position.Y + height }, (float)distance,
            hasHealth ? Math.Clamp((float)info.Health / info.HealthMax, 0f, 1f) : float.NaN,
            passive ? float.NaN : ReadStun(entity),
            factors, Level: info.Level, CurrentHealth: info.Health, MaxHealth: info.HealthMax, IsPassiveWildlife: passive);
    }

    // Kiln's creature catalog can lack the names published for the corresponding pet items.
    internal static string WildPetName(string templateName, string fallback) => templateName switch
    {
        "Animal_Wildlife_Dog_01_bright_AG2" => "Ruffles",
        "Animal_Wildlife_Dog_02_dotted_AG2" => "Pompom Jr.",
        "Animal_Wildlife_Dog_03_dark_AG2" => "Ikko",
        "Animal_Wildlife_Cat_01_black_AG2" => "Captain Whiskers",
        "Animal_Wildlife_Cat_02_striped_AG2" => "Tyger",
        "Animal_Wildlife_Cat_03_bright_AG2" => "Sapphire",
        _ => fallback,
    };

    private static bool IsPvpOpponent(EntityId viewer, EntityId target) =>
        viewer.IsPlayer && target.IsPlayer && viewer != target &&
        PlayerHostility.Available && PlayerHostility.IsHostile(viewer, target);

    private static TamingProgress? ReadTamingProgress(EntityId entity, bool includeAlert)
    {
        if (!NativeTaming.Available || NativeTaming.Read(entity) is not { Tameable: true } state)
            return null;
        var status = state.Phase switch
        {
            NativeTamingPhase.Wild => TamingStatus.Wild,
            NativeTamingPhase.PursuingBait => TamingStatus.PursuingBait,
            NativeTamingPhase.EatingBait => TamingStatus.EatingBait,
            NativeTamingPhase.Tamed => TamingStatus.Tamed,
            _ => default,
        };
        var reading = new TamingProgress(state.Progress, state.Required, status)
        {
            Alert = includeAlert ? ReadTamingAlert(entity) : TamingAlert.Unavailable,
        };
        return reading.IsValid ? reading : null;
    }

    private static TamingAlert ReadTamingAlert(EntityId entity)
    {
        const string component = "keen::ecs::NetworkWildlife";
        if (GameTypes.Find(component) is not { } type ||
            type.Field("alertState") is not { Type: { Size: 1, Kind: GameTypeKind.Enum } alertType } field ||
            World.ReadBytes(entity, component) is not { } bytes || bytes.Length != type.Size)
            return TamingAlert.Unavailable;

        return DecodeTamingAlert(bytes[field.Offset], alertType.EnumValues);
    }

    internal static TamingAlert DecodeTamingAlert(byte value, IReadOnlyList<(string Name, long Value)> states) =>
        states.FirstOrDefault(state => state.Value == value).Name switch
        {
            "Low_Relaxed" => TamingAlert.Relaxed,
            "Medium_Alert" => TamingAlert.Alert,
            "High_Danger" => TamingAlert.Danger,
            _ => TamingAlert.Unavailable,
        };

    private static void AddNearbyPlayers(EntityId viewer, WorldPosition origin, ServerSettings settings, List<EnemyReading> overhead)
    {
        int limit = settings.Limits.MaxOverheadEnemies;
        if (overhead.Count >= limit || !Players.Available || !Capabilities.Is("kiln.world"))
            return;

        var camera = Capabilities.Is("players.aim") ? PlayerStates.AimOf(viewer) : null;
        if (camera is { } view && !(view.Origin.DistanceTo(origin) <= 25))
            camera = null;

        List<(Player Player, WorldPosition Position, float Distance, bool Ahead)> candidates = [];
        foreach (var other in Players.All)
        {
            if (!other.Entity.IsPlayer || other.Entity == viewer || other.State != PlayerState.InGame ||
                overhead.Exists(reading => reading.Entity == other.Entity) || !World.TryGetPosition(other.Entity, out var position))
                continue;

            var distance = origin.DistanceTo(position);
            if (double.IsFinite(distance) && distance <= settings.Limits.MaxDistanceMeters)
            {
                bool ahead = camera is { } aim && (
                    (position.X - aim.Origin.X) * aim.Direction.X +
                    (position.Y - aim.Origin.Y) * aim.Direction.Y +
                    (position.Z - aim.Origin.Z) * aim.Direction.Z > 0);
                candidates.Add((other, position, (float)distance, ahead));
            }
        }
        foreach (var candidate in candidates.OrderByDescending(row => row.Ahead).ThenBy(row => row.Distance))
        {
            if (overhead.Count >= limit)
                break;
            if (ReadPlayerTarget(viewer, candidate.Player, candidate.Position, candidate.Distance, settings) is { } reading)
                overhead.Add(reading);
        }
    }

    private static EnemyReading? ReadPlayerTarget(EntityId viewer, Player player, WorldPosition position, float distance,
        ServerSettings settings)
    {
        var target = player.Entity;
        if (!CanSee(viewer, target, 1.2, settings) || !Combat.Available ||
            Combat.GetHealth(target) is not { Current: > 0, Max: > 0, Dead: false } health)
            return null;

        string? characterName = Capabilities.Is("players.character_name") ? Players.CharacterName(target) : null;
        string displayName = string.IsNullOrWhiteSpace(characterName) ? player.Name : characterName;
        string name = string.Concat(displayName.EnumerateRunes().Where(rune => !Rune.IsControl(rune)).Take(48)).Trim();
        if (name.Length == 0)
            name = "Player";
        int level = PlayerStates.Available ? PlayerStates.Read(target)?.Level ?? 0 : 0;
        return new(target, name, position with { Y = position.Y + 1.9 }, distance,
            Math.Clamp((float)health.Current / health.Max, 0f, 1f), float.NaN, NoDamageReadings,
            Level: level, CurrentHealth: health.Current, MaxHealth: health.Max);
    }

    private static float[] ReadDamageFactors(CreatureRef creature)
    {
        var resistance = creature.Resistance;
        float physical = resistance[DamageKind.Physical];
        // Kiln returns storage slots. The derived Magical slot may be unset until the game evaluates it.
        float magical = resistance[DamageKind.MagicalBase] * resistance[DamageKind.MagicalMultiplier] +
            resistance[DamageKind.MagicalAdder];
        float[] factors =
        [
            physical * resistance[DamageKind.Cut], physical * resistance[DamageKind.Pierce],
            physical * resistance[DamageKind.Blunt], resistance[DamageKind.Poison],
            magical * resistance[DamageKind.Fire], magical * resistance[DamageKind.Ice],
            magical * resistance[DamageKind.Fog], magical * resistance[DamageKind.Lightning],
        ];
        for (int i = 0; i < factors.Length; i++)
        {
            if (!float.IsFinite(factors[i]) || factors[i] < 0)
                factors[i] = float.NaN;
        }

        return factors;
    }

    private static bool CanSee(EntityId player, EntityId entity, double offset, ServerSettings settings) =>
        !settings.Targets.RequireVoxelVisibility || (Capabilities.Is("queries.line_of_sight") &&
            Queries.VoxelLineOfSight(player, entity,
                new VoxelSightOptions { FromOffset = new(0, 1.55, 0), ToOffset = new(0, offset, 0) })
            is { Ok: true, Visible: true });

    private EnemyReading? ReadSpawner(EntityId player, EntityId entity, WorldPosition position, float distance, ServerSettings settings)
    {
        if (!Combat.Available || !Capabilities.Is("kiln.spawn") ||
            Spawn.Inspect(entity) is not { Template: Guid template, TemplateName: { } name } ||
            !IsDestructibleSpawner(template, name))
            return null;

        var health = Combat.GetHealth(entity);
        if (health is { Dead: true } or { Current: <= 0 } || !CanSee(player, entity, 0.85, settings))
            return null;

        // Destructible templates can gain their Health component on the first hit.
        float fraction = health is { Max: > 0 } live ? Math.Clamp((float)live.Current / live.Max, 0f, 1f) : 1f;
        return new(entity, "Enemy Spawner", position with { Y = position.Y + 1.55 }, distance, fraction,
            float.NaN, NoDamageReadings, IsSpawner: true, CurrentHealth: Math.Max(0, health?.Current ?? 0),
            MaxHealth: Math.Max(0, health?.Max ?? 0));
    }

    private bool IsDestructibleSpawner(Guid template, string name)
    {
        if (_destructibleSpawnerTemplates.TryGetValue(template, out bool destructible))
            return destructible;

        // The game keeps Destructible on the template even before an instance has a Health component.
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        bool spawner = (name.StartsWith("Spawnpoint", comparison) && name.Contains("Spawner", comparison)) ||
            name.StartsWith("Prop_Static_Fogger_Soldier_Calcified_Spawner", comparison) ||
            name.StartsWith("EnemySpawner_CritterEgg_", comparison);
        if (!spawner || !Capabilities.Is("kiln.gamedata"))
            return false;

        try
        {
            destructible = Content.Templates.Get(template)?.GetNumber("Destructible.maxHealth") is > 0;
        }
        catch (KeyNotFoundException)
        {
            destructible = false;
        }
        return _destructibleSpawnerTemplates[template] = destructible;
    }

    private static float ReadStun(EntityId entity) =>
        Attributes.Available && Attributes.Get(entity, GameAttribute.Stamina) is { Max: int max, Min: int min, Current: var current } && max > min
            ? Math.Clamp((float)(max - current) / (max - min), 0f, 1f)
            : float.NaN;

    internal enum HudTargetKind { Excluded, Enemy, PassiveWildlife }

    internal static HudTargetKind ClassifyTarget(Faction faction, CreatureKind kind, bool hasAi, bool includeWildlife, bool inspectPassive)
    {
        if (faction is Faction.Player or Faction.PlayerAlly or Faction.FarmAnimal or Faction.AutomatedPlayer ||
            kind == CreatureKind.Villager)
            return HudTargetKind.Excluded;
        bool wild = kind == CreatureKind.Wildlife || faction is Faction.Wildlife or Faction.WildBeast;
        bool enemyAi = hasAi || kind == CreatureKind.Enemy;
        if (kind == CreatureKind.Animal || (wild && !enemyAi))
            return inspectPassive ? HudTargetKind.PassiveWildlife : HudTargetKind.Excluded;
        return enemyAi && (!wild || includeWildlife) ? HudTargetKind.Enemy : HudTargetKind.Excluded;
    }

    private sealed class PlayerSession
    {
        public long NextRequest { get; set; }
        public long DamageCombatUntil { get; set; }
        public long NextAimScan { get; set; }
        public WorldPosition ScanOrigin { get; set; }
        public int ScanRange { get; set; }
        public IReadOnlyList<EntityId> AimCandidates { get; set; } = [];
        public Dictionary<EntityId, long> Recent { get; } = [];

        public void Remember(EntityId enemy, long now)
        {
            if (Recent.Count >= TrackedPerPlayer && !Recent.ContainsKey(enemy))
                Recent.Remove(Recent.MinBy(pair => pair.Value).Key);
            Recent[enemy] = now;
        }
    }
}
