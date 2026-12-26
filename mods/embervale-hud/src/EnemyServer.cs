using System.Text;
using Kiln;

namespace EmbervaleHud;

internal sealed class EnemyServer(ModConfig<ServerSettings> config)
{
    internal Action<EntityId,EnemySnapshot>? Extra;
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

        // Sequence zero is never issued by the Classic request loop. This one
        // empty v2 request withdraws the sender's interest only. Keep the rate
        // limit intact, and never allocate state for a withdrawal.
        if (request == InspectionProvider.Withdrawal(request.Session))
        {
            if (_players.TryGetValue(player, out var previous) && previous.Session == request.Session)
                previous.Withdraw();
            return false;
        }

        if (!_players.TryGetValue(player, out var session))
            _players.Add(player, session = new());
        long now = Environment.TickCount64;
        if (now < session.NextRequest)
            return false;
        session.NextRequest = now + MinimumRequestInterval;
        session.Session = request.Session;
        session.Listening = true;
#if HUD_LAB
        using var measurement = HudDiagnostics.MeasureServer();
#endif
        snapshot = Read(player, request, session, now);
        if(Extra!=null)
        {
            try{Extra(player,snapshot);}
            catch(Exception e) when(e is KilnUnavailableException or InvalidOperationException or KeyNotFoundException){HudDiagnostics.SendFailed();}
        }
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
        if (!session.Listening || !config.Value.Access.Enabled)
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
#if HUD_LAB
        long phase=System.Diagnostics.Stopwatch.GetTimestamp();
#endif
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
#if HUD_LAB
            phase=HudDiagnostics.Mark(ref HudDiagnostics.State,phase);
#endif
            var aim = ReadAimed(player, request.Aim, origin, settings, inspectPvp);
#if HUD_LAB
            phase=HudDiagnostics.Mark(ref HudDiagnostics.Direct,phase);
#endif
            if (aim is null)
            {
                bool scanCreatures = crosshairAllowed || (overheadAllowed &&
                    (settings.Targets.AllowPassiveWildlifeInspection || RangedAim.IsActive(player)));
                if (scanCreatures || inspectPvp)
                    aim = FindCameraTarget(player, origin, settings, session, now, scanCreatures, inspectPvp);
            }
#if HUD_LAB
            phase=HudDiagnostics.Mark(ref HudDiagnostics.Camera,phase);
#endif
            List<EnemyReading> overhead = [];
            if (overheadAllowed)
            {
                if (aim is not null)
                {
                    overhead.Add(aim);
                    if (fighting && !aim.IsPassiveWildlife && !aim.IsPlayer)
                        session.Remember(aim.Entity, now);
                }

                Span<(EntityId Entity,long Seen)> recent=stackalloc (EntityId,long)[TrackedPerPlayer];
                int saved=0;
                foreach(var pair in session.Recent)
                    PushRecent(recent,ref saved,pair.Key,pair.Value);
                foreach (var (entity, seen) in recent[..saved])
                {
                    if (entity == aim?.Entity)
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
            }

#if HUD_LAB
            phase=HudDiagnostics.Mark(ref HudDiagnostics.Tracking,phase);
            using var levelPhase=new HudDiagnostics.Section(ref HudDiagnostics.Level);
#endif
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

    private EnemyReading? FindCameraTarget(EntityId player, WorldPosition origin, ServerSettings settings, PlayerSession session, long now,
        bool scanCreatures, bool inspectPvp)
    {
        if (!Capabilities.Is("players.aim") ||
            PlayerStates.AimOf(player) is not { } camera || !(camera.Origin.DistanceTo(origin) <= 25))
            return null;

        if (scanCreatures && (now >= session.NextAimScan || session.ScanOrigin.DistanceTo(origin) > 12 ||
            session.ScanRange != settings.Limits.MaxDistanceMeters))
        {
            session.AimCandidates = Creatures.Available && Capabilities.Is("kiln.spawn")
                ? Creatures.Near(origin, settings.Limits.MaxDistanceMeters) : [];
            session.NextAimScan = now + AimScanInterval;
            session.ScanRange = settings.Limits.MaxDistanceMeters;
            session.ScanOrigin = origin;
        }

        IEnumerable<EntityId> candidates = scanCreatures ? session.AimCandidates : [];
        if (inspectPvp)
            candidates = candidates.Concat(Players.All.Where(other => other.State == PlayerState.InGame).Select(other => other.Entity));
        return ReadCameraTarget(player, origin, camera, candidates, settings, inspectPvp);
    }

    internal EnemyReading? ReadCameraTarget(EntityId player, WorldPosition origin, PlayerAim camera,
        IEnumerable<EntityId> candidates, ServerSettings settings, bool inspectPvp = false)
    {
        if (!Capabilities.Is("kiln.world"))
            return null;

        Span<(EntityId Entity,double Score,double Distance)> matches=stackalloc (EntityId,double,double)[4];
        int count=0;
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
            if (double.IsFinite(score))
                PushMatch(matches,ref count,entity,score,distance);
        }

        foreach (var match in matches[..count])
        {
            if (ReadTarget(player, match.Entity, origin, settings, inspectPvp, aimed: true) is { } reading)
                return reading;
        }
        return null;
    }

    // The Classic selector inspects at most four candidates in stable score/distance order.
    internal static void PushMatch(Span<(EntityId Entity,double Score,double Distance)> matches,ref int count,
        EntityId entity,double score,double distance)
    {
        int j=0;
        while(j<count)
        {
            ref readonly var m=ref matches[j];
            int order=m.Score.CompareTo(score);
            if(order>0 || order==0&&m.Distance.CompareTo(distance)>0)break;
            j++;
        }
        if(j>=matches.Length)return;
        int end=Math.Min(count,matches.Length-1);
        if(j<end)matches[j..end].CopyTo(matches[(j+1)..]);
        matches[j]=(entity,score,distance);
        count=Math.Min(count+1,matches.Length);
    }
    internal static void PushRecent(Span<(EntityId Entity,long Seen)> recent,ref int count,EntityId entity,long seen)
    {
        int j=count;
        while(j>0&&recent[j-1].Seen<seen){recent[j]=recent[j-1];j--;}
        recent[j]=(entity,seen);
        count++;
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
        bool aimed = false)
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
        if (!creature.Exists || creature.Inspect() is not { Health: > 0, HealthMax: > 0, Dead: false } info)
            return settings.Targets.IncludeDestructibleSpawners ? ReadSpawner(player, entity, position, (float)distance, settings) : null;
        var kind = ClassifyTarget(info.Faction, info.Kind, info.HasAi, settings.Targets.IncludeWildlife,
            aimed && settings.Targets.AllowPassiveWildlifeInspection);
        if (kind == HudTargetKind.Excluded)
            return settings.Targets.IncludeDestructibleSpawners ? ReadSpawner(player, entity, position, (float)distance, settings) : null;

        var template = creature.Template;
        if (template?.Flags.HasFlag(CreatureFlags.Weakspot) == true)
            return null;

        float scale = float.IsFinite(info.Scale) && info.Scale > 0 ? Math.Clamp(info.Scale, 0.4f, 4f) : 1f;
        bool boss = template?.Flags.HasFlag(CreatureFlags.BossHealthBar) == true;
        double height = (boss ? 3.0 : 1.9) * scale;
        if (!CanSee(player, entity, height * 0.6, settings))
            return null;

        bool passive = kind == HudTargetKind.PassiveWildlife;
        float[] factors;
        try
        {
            factors = ReadDamageFactors(creature);
        }
        catch (Exception error) when (passive && (error is KeyNotFoundException or NotSupportedException))
        {
            factors = NoDamageReadings;
        }

        string name = string.IsNullOrWhiteSpace(template?.DisplayName)
            ? (passive ? "Wildlife" : "Enemy") : template.DisplayName;
        if (name.Length > 48)
            name = string.Concat(name.EnumerateRunes().Take(48));
        return new(entity, name, position with { Y = position.Y + height }, (float)distance,
            Math.Clamp((float)info.Health / info.HealthMax, 0f, 1f), passive ? float.NaN : ReadStun(entity),
            factors, Level: info.Level, CurrentHealth: info.Health, MaxHealth: info.HealthMax, IsPassiveWildlife: passive){Boss=boss||template?.IsBoss==true,TargetsViewer=info.HasAi&&info.Target==player};
    }

    private static bool IsPvpOpponent(EntityId viewer, EntityId target) =>
        viewer.IsPlayer && target.IsPlayer && viewer != target &&
        PlayerHostility.Available && PlayerHostility.IsHostile(viewer, target);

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
        public uint Session { get; set; }
        public bool Listening { get; set; }

        public void Withdraw()
        {
            Listening = false;
            DamageCombatUntil = NextAimScan = 0;
            AimCandidates = [];
            Recent.Clear();
        }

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
