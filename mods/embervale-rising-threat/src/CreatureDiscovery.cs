using Kiln;

namespace Embervale.RisingThreat;

public sealed partial class RisingThreatMod
{
    private const int AssessmentsPerStep = 12;
    private const int DiscoveryPerStep = 32;
    private readonly ProximityScan<EntityId> _nearby = new();
    private readonly List<WorldPosition> _nearbyPlayers = [];
    private readonly Dictionary<Guid, EnemyDefinition> _runtimeDefinitions = new();
    private long _nextPositionRefresh;
    private int _nextPlayer;
    private int _nearbyDetected;
    private bool Observing => _policy.AdjustsEnemies && _settings.Usable && !_competition || _policy.EnableDiagnostics;

    private void OnJoin(EntityJoinLevelEvent change)
    {
        if (!_ready || !Observing || change.IsPlayer) return;
        RefreshPlayerPositions();
        bool nearby = _nearbyPlayers.Count != 0 && change.Position is { } position && PlayerInRange(position);
        if (!nearby)
        {
            if (_policy.EnableDiagnostics) _distant++;
            if (change.ByKiln && change.Template is { } distant && ThreatPolicy.TryGet(distant, out _))
                _tracker.Observe(Capture(change.Entity), new() { Sources = Discovery.Lifecycle, Owned = true }, Environment.TickCount64);
            return;
        }
        if (change.Template is not { } template) return;
        if (!ThreatPolicy.MayDiscover(template)) return;
        bool indexed = ThreatPolicy.TryGet(template, out _);
        if (!indexed && (change.Category & EntityCategories.Creature) == 0)
        {
            if (_policy.EnableDiagnostics) _nonCreature++;
            return;
        }
        if (!indexed && !EarlyRuntimeCandidate(template))
        {
            if (_policy.EnableDiagnostics) _awaitingClass++;
            return;
        }
        var key = Capture(change.Entity);
        if (key == default)
        {
            if (_policy.EnableDiagnostics) NoteAdmission(key, change.Entity.IsNone ? Admission.InvalidEntity : Admission.MissingSerial);
            return;
        }
        var parent = Capture(change.Parent);
        if (change.ByKiln)
            _tracker.Observe(key, new() { Sources = Discovery.Lifecycle, Owned = true, Parent = parent }, Environment.TickCount64);
        if (Admit(key, template, Discovery.Lifecycle | Discovery.Nearby | Discovery.Early, parent, out _) is not null &&
            _policy.EnableDiagnostics) _lifecycle++;
    }

    private static bool EarlyRuntimeCandidate(Guid template)
    {
        try { return Creatures.Template(template) is { Kind: CreatureKind.Enemy, IsVillager: false, IsRuntime: false }; }
        catch (Exception error) when (ApiRefused(error)) { return false; }
    }

    private bool PlayerInRange(WorldPosition position)
    {
        RefreshPlayerPositions();
        foreach (var playerPosition in _nearbyPlayers)
            if (playerPosition.DistanceTo(position) <= _policy.DetectionRadius) return true;
        return false;
    }

    private void RefreshPlayerPositions()
    {
        long now = Environment.TickCount64;
        if (now >= _nextPositionRefresh)
        {
            _nextPositionRefresh = now + 250;
            _nearbyPlayers.Clear();
            try
            {
                foreach (var player in Players.All)
                    if (player.Position is { } playerPosition) _nearbyPlayers.Add(playerPosition);
            }
            catch (Exception error) when (ApiRefused(error)) { _nearbyPlayers.Clear(); }
        }
    }

    private bool TryRuntime(TemplateInfo spawn, CreatureTemplate template, CreatureInfo live, out EnemyDefinition result,
        out bool awaitingEvidence)
    {
        result = default;
        awaitingEvidence = false;
        if (live is not { Kind: CreatureKind.Enemy, HasAi: true } ||
            (live.TemplateFeatures & EnemyFeatures.Combat) == 0) return false;
        if (_runtimeDefinitions.TryGetValue(template.Id, out result)) return true;
        bool native = ThreatPolicy.MatchesTransientTemplate(template.Id, spawn) && template.IsLoaded && spawn.LoadedByGame &&
            (template.Flags & CreatureFlags.Catalog) != 0 && !template.IsRuntime && !template.IsVillager;
        var arsenal = native && template.Arsenal != Guid.Empty && Arsenals.Available ? Arsenals.Info(template.Arsenal) : null;
        awaitingEvidence = native && template.Arsenal != Guid.Empty && arsenal is null;
        bool armed = arsenal is { IsKiln: false } && arsenal.Attacks.Any(a => a.Sequence != Guid.Empty);
        var facts = new RuntimeTraits(template.Id, template.Faction, template.Kind, template.Flags, live.TemplateFeatures,
            native, armed, template.IsBoss || (template.Flags & CreatureFlags.BossHealthBar) != 0,
            template.IsElite, ThreatPolicy.IsDungeonName(template.Name));
        if (!ThreatPolicy.TryClassifyRuntime(facts, out result)) return false;
        if (_runtimeDefinitions.Count < 1024) _runtimeDefinitions.Add(template.Id, result);
        return true;
    }

    private void OnNaturalSpawn(NaturalSpawnEvent change)
    {
        if (!_ready || !Observing || !ThreatPolicy.TryGet(change.Template, out _)) return;
        var key = Capture(change.Entity);
        var life = _tracker.Find(key);
        if (_policy.EnableDiagnostics) _natural++;
        _tracker.Observe(key, new() { Sources = Discovery.Natural,
            Owned = change.Replaced || life is not null && change.Template != life.Template, Natural = !change.Replaced },
            Environment.TickCount64);
    }

    private void OnOwnedSpawn(EntitySpawnedByOwnerEvent change)
    {
        if (!_ready || !Observing || !ThreatPolicy.TryGet(change.Template, out _)) return;
        var key = Capture(change.Spawned);
        if (!change.OwnerPlayer.IsNone && _tracker.Completed(key).HasValue)
            FlagCompletedConflict(key, "player ownership reported after assignment");
        _tracker.Observe(key, new() { Sources = Discovery.Ownership, PlayerOwned = !change.OwnerPlayer.IsNone,
            EventOwner = Capture(change.Spawner) }, Environment.TickCount64);
    }

    private void OnLeave(EntityLeaveLevelEvent change)
    {
        if (_tracker.RemoveRetired(change.Entity.Value, IsLive) is { } life) NoteLost(life);
    }

    private void OnDeath(EntityDeathEvent change)
    {
        // Retire pending work quickly. Compact decisions remain available for
        // death loot and duplicate discovery until the incarnation leaves.
        if (_tracker.Count != 0 && !change.IsPlayer && _tracker.Find(Capture(change.Victim)) is { } life)
            Retire(life);
    }

    private void OnDamaged(EntityDamagedEvent change)
    {
        if (!_ready || change.HealthAfter >= change.HealthBefore ||
            _healthSamples.Count == 0 && (!_policy.EnableDiagnostics || _tracker.Count == 0)) return;
        var key = Capture(change.RootTarget);
        if (_policy.EnableDiagnostics && _tracker.Find(key) is { } victim) victim.WasInjured = true;
        if (_healthSamples.TryGetValue(key, out var sample)) sample.SubsequentDamage = true;
    }

    private void OnCreatureChanged(CreatureChangedEvent change)
    {
        if (!_ready || change.Origin == Id || change.What is not ("Level" or "Reset")) return;
        var key = Capture(change.Entity);
        if (_tracker.Completed(key).HasValue) FlagCompletedConflict(key, "external level/reset event after the lifetime decision");
        else _tracker.Observe(key, new() { ExternalLevel = true }, Environment.TickCount64);
    }

    private Life? Admit(LifeKey key, Guid template, Discovery source, LifeKey parent, out Admission admission)
    {
        long now = Environment.TickCount64;
        var life = _tracker.Discover(key, template, now, source, parent, out bool added, out admission);
        if (life is null)
        {
            if (_policy.EnableDiagnostics) NoteAdmission(key, admission);
            return null;
        }
        if (added && _policy.EnableDiagnostics)
        {
            _unique++;
            if (_coverage.AdmissionDeferred(key)) _readmitted++;
            if (source == Discovery.Nearby) _backfill++;
            if ((source & Discovery.Early) != 0) _early++;
        }
        if (life.Template != template)
        {
            if (life.Outcome != Decision.Conflict) Finish(life, Decision.Conflict, "creature template changed");
            return null;
        }
        if (!added && !_tracker.Resume(life, now) && _policy.EnableDiagnostics &&
            _tracker.Pending >= ThreatTracker.PendingCapacity)
            _queueFull++;
        return life;
    }

    private void DiscoverNearby(long now)
    {
        try
        {
            if (!_nearby.Active && now >= _nextDiscovery)
            {
                var players = Players.All;
                _players = players.Count;
                if (players.Count == 0) _nearbyDetected = 0;
                _nextDiscovery = now + (players.Count == 0 ? 1_000 : Math.Max(65, 1_000 / players.Count));
                for (int i = 0; i < players.Count; i++)
                {
                    _nextPlayer %= players.Count;
                    if (players[_nextPlayer++].Position is not { } center) continue;
                    var nearby = Creatures.Near(center, _policy.DetectionRadius, CreatureKind.Enemy);
                    _nearby.Start(nearby);
                    _nearbyDetected = nearby.Count;
                    if (_policy.EnableDiagnostics)
                    {
                        _queries++;
                        _nearbyHits += nearby.Count;
                    }
                    break;
                }
            }

        }
        catch (Exception error) when (ApiRefused(error))
        {
            if (_policy.EnableDiagnostics) _queryFailures++;
        }

        for (int i = 0; i < DiscoveryPerStep && _nearby.Take(out var entity); i++)
        {
            LifeKey key = default;
            try
            {
                key = Capture(entity);
                if (key == default)
                {
                    if (_policy.EnableDiagnostics)
                    {
                        if (entity.IsNone) _invalidEntity++;
                        else _nearbyWithoutIdentity++;
                    }
                    continue;
                }
                if (_policy.EnableDiagnostics) _coverage.See(key);
                if (_tracker.Completed(key) is { } completed)
                {
                    if (_policy.EnableDiagnostics) _coverage.Refresh(completed);
                    continue;
                }
                if (_tracker.Find(key) is { } seen)
                {
                    Admit(key, seen.Template, Discovery.Nearby, default, out _);
                    if (_policy.EnableDiagnostics) _coverage.Refresh(seen);
                    continue;
                }

                // The native query already checked range. A waking creature can
                // expose its creature template before Spawn exposes its metadata.
                var actor = Spawn.Inspect(entity);
                var creature = actor?.Template is null ? Creatures.Of(entity).Inspect() : null;
                if ((actor?.Template ?? creature?.Template) is not { } template)
                {
                    if (_policy.EnableDiagnostics) _coverage.Reject(key, CoverageOutcome.Unresolved);
                    continue;
                }
                if (!ThreatPolicy.MayDiscover(template))
                {
                    if (_policy.EnableDiagnostics) RecordUnsupported(entity, key, template, actor?.TemplateName ?? creature?.TemplateName, now);
                    continue;
                }
                var life = Admit(key, template, Discovery.Nearby, actor is not null ? Capture(actor.Parent) : default, out var admission);
                if (!_policy.EnableDiagnostics) continue;
                if (life is not null) _coverage.Refresh(life);
                else
                {
                    if (ThreatPolicy.TryGet(template, out _) || _runtimeDefinitions.ContainsKey(template)) _coverage.Support(key);
                    _coverage.Reject(key, admission switch
                    {
                        Admission.LiveFull => CoverageOutcome.LiveCapacity,
                        Admission.QueueFull => CoverageOutcome.QueueCapacity,
                        Admission.DecisionFull => CoverageOutcome.DecisionCapacity,
                        _ => CoverageOutcome.Unresolved,
                    });
                }
            }
            catch (Exception error) when (ApiRefused(error))
            {
                if (!_policy.EnableDiagnostics) continue;
                _nearbyReadFailures++;
                _coverage.Reject(key, CoverageOutcome.Unresolved);
            }
        }
    }

    private void ProcessPending(long now)
    {
        for (int i = 0; i < AssessmentsPerStep && _tracker.NextPending(now, out var life); i++)
        {
            if (life is not { Outcome: Decision.Wait }) continue;
            if (!IsLive(life.Key)) { Retire(life); continue; }
            if (!Observing) continue;
            try { Assess(life, now); }
            catch (Exception error) when (ApiRefused(error))
            {
                life.NextCheck = now + 1_000;
                Defer(life, Decision.Unready, $"creature read refused ({error.GetType().Name})");
            }
            _tracker.Schedule(life);
            if (_policy.EnableDiagnostics) _coverage.Refresh(life);
        }
    }

    private void NoteLost(Life life)
    {
        if (_policy.EnableDiagnostics && life.Outcome == Decision.Wait && life.NearbyUntil != 0)
        {
            _lost++;
            if (life.Eligible) _eligibleLost++;
            _coverage.Reject(life.Key, CoverageOutcome.Lost);
        }
    }

    private void Retire(Life life)
    {
        NoteLost(life);
        _tracker.Remove(life.Key);
    }

    private void Assess(Life life, long now)
    {
        if (now > life.NearbyUntil)
        {
            var position = Spawn.Inspect(IdOf(life.Key))?.Position;
            if (position is null || !PlayerInRange(position.Value)) return;
            _tracker.Discover(life.Key, life.Template, now, Discovery.Nearby, default, out _);
        }
        var creature = Creatures.Of(IdOf(life.Key));
        var info = creature.Inspect();
        if (info is not null && (info.State == EnemyState.Dead ||
            info.Ready && (info.Dead || info.HealthMax > 0 && info.Health < info.HealthMax)))
            life.WasInjured = true;
        if (info is null || Spawn.Inspect(IdOf(life.Key)) is not { Template: { } liveTemplate } actor ||
            Creatures.Template(info.Template) is not { } template || Spawn.Template(info.Template) is not { } stock)
        {
            life.NextCheck = now + 125;
            Defer(life, Decision.Unready, "waiting for the actor and template");
            return;
        }

        bool catalogMatch = ThreatPolicy.TryGet(info.Template, out var definition);
        bool waking = !info.Ready || info.ForcedReady || info.State is EnemyState.Start or EnemyState.Spawning or EnemyState.Invalid;
        EnemyDefinition runtime = default;
        bool awaitingEvidence = false;
        life.RuntimeClassified = !catalogMatch && TryRuntime(stock, template, info, out runtime, out awaitingEvidence);
        if (life.RuntimeClassified) definition = runtime;
        if (_policy.EnableDiagnostics)
            life.Metadata = $"observed template {info.Template}, tracked template {life.Template}, " +
                $"actor template {liveTemplate}, creature definition {template.Id}, game-data catalog match {catalogMatch}, " +
                $"classification {(catalogMatch ? "catalog" : life.RuntimeClassified ? "runtime stock combatant" : "unresolved")} · " +
                DescribeTemplate(stock);
        if (!catalogMatch && !life.RuntimeClassified)
        {
            if (waking || awaitingEvidence || stock.NeverSaved is null || !template.IsLoaded)
            {
                life.NextCheck = now + (now - life.DiscoveredAt < 2_000 ? 150 : 750);
                Defer(life, Decision.Unready, "waiting for complete runtime template and combat metadata", info);
                return;
            }
            life.Veto = Protection.UnverifiedTemplate;
            if (_policy.EnableDiagnostics) _unsupported++;
            Finish(life, Decision.Exclude, "insufficient runtime evidence of an independent stock hostile", info);
            return;
        }
        var parent = actor.Parent.IsNone ? life.Parent : Capture(actor.Parent);
        bool summonTemplate = ThreatPolicy.RequiresHostileOwner(info.Template);
        life.Triggered = ThreatPolicy.IsTriggered(info.Template);
        life.PlayerOwned |= actor.Parent.IsPlayer || IsPermanentlyPlayerOwned(IdOf(life.Key));
        if (_policy.EnableDiagnostics)
            life.Guard = InspectGuard(life, info.Guard, ThreatPolicy.AllowsTemporaryAllegiance(definition));
        life.GuardId = info.Guard.Value;
        string? spawnerName = null;
        var source = parent != default ? parent : life.EventOwner;
        if (source != default)
            RememberOrigin(life, InspectSpawner(source, definition.Rank, out spawnerName, info.Template));
        bool resolveOwner = summonTemplate || life.OwnerEvent && !life.Triggered;
        var ownership = resolveOwner ? VerifyHostileOwner(life, parent, definition) : OwnerStatus.Unknown;
        life.HostileSummon = resolveOwner && ThreatPolicy.AcceptsHostileSummon(info.Template, ownership,
            IsLive(life.EventOwner) || IsLive(parent));
        if (!life.HostileSummon) life.OwnerMetadata = null;
        if (life.HostileSummon && life.OwnerTemplate != Guid.Empty) spawnerName = Spawn.Template(life.OwnerTemplate)?.Name;
        definition = definition with { Dungeon = definition.Dungeon || life.DungeonOrigin };
        life.Definition = definition;

        bool nativeBoss = template.IsBoss || (template.Flags & CreatureFlags.BossHealthBar) != 0;
        Protection protection = ThreatPolicy.CombatTemplateProtection(life.Template, liveTemplate, info.Template, template.Id,
            stock, template.IsRuntime, template.IsSaved, life.RuntimeClassified);
        if (nativeBoss != (definition.Rank == EnemyRank.Boss)) protection |= Protection.BossMismatch;
        if (template.IsElite && definition.Rank == EnemyRank.Ordinary && !life.HostileSummon) protection |= Protection.EliteMismatch;
        if ((template.Flags & CreatureFlags.Ally) != 0) protection |= Protection.Ally;
        if ((template.Flags & CreatureFlags.Weakspot) != 0) protection |= Protection.WeakPoint;
        if ((template.Flags & CreatureFlags.Phases) != 0 && !definition.HasPhases) protection |= Protection.UnsupportedPhase;
        protection |= ThreatPolicy.OwnershipProtection(actor.IsTracked || life.Owned, life.PlayerOwned,
            resolveOwner, life.HostileSummon);
        if (life.Origin == EncounterOrigin.Protected) protection |= Protection.Encounter;
        if (_policy.EnableDiagnostics)
            life.Metadata += $", catalog faction {definition.Faction}, native boss {nativeBoss}, native elite {template.IsElite}, " +
                $"flags {template.Flags}, parent {parent.Id}/{parent.Serial}, " +
                $"temporary allegiance {ThreatPolicy.AllowsTemporaryAllegiance(definition) && (info.Faction != template.Faction || life.Guard.Role == GuardTarget.TemporaryPlayer)}";
        // A waking actor can have incomplete live AI/faction state. Positive
        // template and ownership vetoes apply immediately; live classification can wait.
        if (protection == Protection.UnverifiedOwner && ownership == OwnerStatus.Unknown)
        {
            life.Veto = Protection.UnverifiedOwner;
            life.NextCheck = now + 350;
            Defer(life, Decision.Unready, "waiting for sufficient hostile ownership evidence", info, spawnerName);
            return;
        }
        if (!ThreatPolicy.MatchesNaturalIdentity(definition, template.Faction, info.Faction,
            info is { Kind: CreatureKind.Enemy, HasAi: true }))
        {
            if (waking && protection == Protection.None)
            {
                life.NextCheck = now + 125;
                Defer(life, Decision.Unready, "waiting for complete live enemy identity", info, spawnerName);
                return;
            }
            protection |= Protection.NativeAiOrFaction;
        }
        if (protection != Protection.None)
        {
            life.Veto = protection;
            bool protect = (protection & ~Protection.NativeAiOrFaction) != Protection.None;
            if (protect) _totalProtected++;
            if (_policy.EnableDiagnostics)
            {
                if (protect) _protected++;
                else _unsupported++;
            }
            Finish(life, Decision.Exclude, $"eligibility veto [{protection}]", info, spawnerName);
            return;
        }
        life.Veto = Protection.None;
        if (stock.NeverSaved is null)
        {
            life.NextCheck = now + 125;
            Defer(life, Decision.Unready, "persistence metadata is unavailable", info, spawnerName);
            return;
        }
        if (!ThreatPolicy.CategoryEnabled(_policy, definition) || !ThreatPolicy.AllowsSummon(_policy, life.HostileSummon))
        {
            _tracker.UnmarkEligible(life);
            life.NextCheck = now + 750;
            Defer(life, Decision.Disabled, life.HostileSummon && !_policy.ScaleHostileSummons
                ? "hostile summon scaling disabled" : "enemy category disabled", info, spawnerName);
            return;
        }
        if (!ThreatPolicy.LevelFieldIsUncontested(info.Layers, info.PrivateCopies, life.ExternalLevel))
        {
            Finish(life, Decision.Conflict, life.ExternalLevel ? "external level or reset event before assignment"
                : $"managed override ownership unresolved (layers {info.Layers}, private copies {info.PrivateCopies})", info, spawnerName);
            return;
        }
        if (_policy.EnableDiagnostics && info.PrivateCopies > 0)
            life.Metadata += $", coexistence private template copies {info.PrivateCopies}, no direct field layers";
        if (info.Dead || info.State == EnemyState.Dead)
        {
            Retire(life);
            return;
        }
        bool hasHealth = TryReadHealth(IdOf(life.Key), info, out var health);
        if (hasHealth && health.Dead && health.Max > 0 && (info.Ready || info.HealthMax > 0 && info.Health <= 0))
        {
            Retire(life);
            return;
        }
        if (!life.Eligible)
        {
            _tracker.MarkEligible(life);
            if (_policy.EnableDiagnostics)
            {
                _eligible++;
                if (life.RuntimeClassified) _runtimeEligible++;
                if (!stock.Shipped) _eligibleFromGameData++;
                if (spawnerName is null) _noSpawner++;
                if (life.Origin is EncounterOrigin.Natural or EncounterOrigin.StockSpawner) _confirmed++;
            }
        }
        bool enabled = _settings.Usable && _policy.AdjustsEnemies && !_competition;
        if (_policy.EnableDiagnostics && enabled && _target is { } target && info.Level > 0 && info.LevelMax >= info.Level)
        {
            int planned = ThreatPolicy.Plan(_policy, definition, target, info.Level, info.LevelMax, life.Key).Level;
            life.PendingAssignedLevel = planned > info.Level ? planned : null;
        }
        bool statsReady = hasHealth && health.HasActor && !health.Dead;
        uint phase = definition.HasPhases && statsReady ? creature.Phase : 0;
        var result = life.Evaluate(new(info.Level, info.LevelMax, statsReady, health.Current, health.Max, phase, info.State),
            now, _target, _policy, enabled);
        switch (result.Result)
        {
            case Decision.Wait:
                life.LastNotice = Decision.Wait;
                break;
            case Decision.Disabled:
                life.NextCheck = now + 750;
                Defer(life, Decision.Disabled, "scaling disabled", info, spawnerName);
                break;
            case Decision.Unready:
                Defer(life, Decision.Unready, "waiting for a valid Flame or initialized native level, health and phase", info, spawnerName);
                break;
            case Decision.Preserve:
                RecordEvaluation(life);
                if (_policy.EnableDiagnostics && info.Level > life.Plan.CategoryTarget) _stronger++;
                Finish(life, Decision.Preserve, info.Level > life.Plan.CategoryTarget ? "naturally stronger enemy preserved" :
                    info.Level == life.Plan.CategoryTarget ? "already at category target" :
                    info.Level >= info.LevelMax ? "native maximum reached" : "native level retained by variation or direction settings", info, spawnerName);
                break;
            case Decision.Raise:
            case Decision.Lower:
                ApplyLevel(life, creature, info, result.Result, result.Level, spawnerName);
                break;
            case Decision.Conflict:
                Finish(life, Decision.Conflict, "resolved level or maximum changed after baseline capture", info, spawnerName);
                break;
        }
    }

    private static void RememberOrigin(Life life, OriginEvidence hint)
    {
        life.Origin = ThreatPolicy.Combine(life.Origin, hint.Origin);
        life.DungeonOrigin |= hint.Dungeon;
    }

    private OriginEvidence InspectSpawner(LifeKey parent, EnemyRank rank, out string? name, Guid child)
    {
        name = null;
        if (!IsLive(parent) || Spawn.Inspect(IdOf(parent)) is not { Template: { } guid } owner) return default;
        var definition = Spawn.Template(guid);
        name = owner.TemplateName ?? definition?.Name;
        if (ThreatPolicy.IsLinkedBody(child, guid)) return new(EncounterOrigin.Protected);
        if (owner.IsTracked || owner.Entity.IsPlayer || _tracker.Find(parent) is { Owned: true } or { PlayerOwned: true } ||
            IsPermanentlyPlayerOwned(owner.Entity))
            return new(EncounterOrigin.Protected);
        if (definition?.Id == guid && ThreatPolicy.IsTriggerSource(child, guid))
            return new(EncounterOrigin.StockSpawner, ThreatPolicy.IsDungeonName(name));
        var origin = ThreatPolicy.LiveSpawnerOrigin(name, owner.Parent.IsNone, rank, guid, child, definition);
        if (_policy.EnableDiagnostics && definition is { Shipped: false })
            name = $"{name ?? "unnamed"} [{guid}; {DescribeTemplate(definition)}]";
        return origin.Origin is EncounterOrigin.Protected or EncounterOrigin.Contradictory
            ? origin with { Origin = EncounterOrigin.Missing } : origin;
    }

    private static bool IsPermanentlyPlayerOwned(EntityId entity) =>
        !Spawn.OwnerPlayerOf(entity).IsNone ||
        Capabilities.Is("animals.read") && Animals.Find(entity) is not null ||
        NativeTaming.Available && NativeTaming.Read(entity) is { Phase: NativeTamingPhase.Tamed };

    private GuardObservation InspectGuard(Life life, EntityId guard, bool temporaryPlayerEligible)
    {
        if (guard.IsNone)
        {
            life.GuardKey = default;
            return new(GuardTarget.None, "no guard assignment");
        }
        if (guard.IsPlayer)
        {
            life.GuardKey = default;
            return ThreatPolicy.ClassifyGuard(GuardFacts.Player, temporaryPlayerEligible) with { Faction = Faction.Player };
        }
        var key = Capture(guard);
        if (!IsLive(key)) return new(GuardTarget.Missing, "guard identity is unavailable or retired");
        if (life.GuardKey.Id == key.Id && life.GuardKey != key)
            return new(GuardTarget.Unverified, "guard entity ID was reused");
        life.GuardKey = key;
        if (Spawn.Inspect(guard) is not { Template: { } id } target)
            return new(GuardTarget.Unverified, "guard template is unavailable");
        var stock = Spawn.Template(id);
        var template = Creatures.Template(id);
        var live = template is null ? null : Creatures.Of(guard).Inspect();
        GuardFacts facts = ThreatPolicy.GuardTemplateFacts(id, stock, template is { IsSaved: true });
        if (_tracker.Find(key) is { PlayerOwned: true } || IsPermanentlyPlayerOwned(guard)) facts |= GuardFacts.Owned;
        if (target.IsTracked || _tracker.Find(key) is { Owned: true } || template is { IsRuntime: true })
            facts |= GuardFacts.Managed;
        if (template is { IsVillager: true } or { Kind: CreatureKind.Wildlife or CreatureKind.Animal } ||
            template?.Faction is Faction.Player or Faction.PlayerAlly or Faction.FarmAnimal or Faction.Wildlife ||
            template is not null && (template.Flags & CreatureFlags.Ally) != 0)
            facts |= GuardFacts.Friendly;
        if (template?.Id == id && live is { Kind: CreatureKind.Enemy, HasAi: true } && live.Template == id &&
            ThreatPolicy.TryGet(id, out var enemy) && ThreatPolicy.MatchesNaturalIdentity(enemy, template.Faction, live.Faction, true))
            facts |= GuardFacts.NativeHostile;
        return ThreatPolicy.ClassifyGuard(facts, temporaryPlayerEligible) with
        {
            Template = target.TemplateName ?? template?.Name ?? stock?.Name,
            TemplateId = id,
            Faction = live?.Faction ?? template?.Faction,
            StockMetadata = _policy.EnableDiagnostics && stock is { Shipped: false } ? DescribeTemplate(stock) : null,
        };
    }

    private OwnerStatus VerifyHostileOwner(Life life, LifeKey parent, EnemyDefinition child)
    {
        if (life.PlayerOwned || life.Owned) return OwnerStatus.Rejected;
        LifeKey key = life.EventOwner != default ? life.EventOwner : parent;
        if (key == default) key = Capture(Spawn.SpawnerOf(IdOf(life.Key)));
        // A projectile can report the spawn. Resolve a bounded chain of
        // matching entity incarnations, never follow a recycled owner ID.
        for (int hop = 0; hop < 3 && key != default; hop++)
        {
            if (key.Id == life.Key.Id || life.VerifiedOwner.Id == key.Id && life.VerifiedOwner != key)
                return OwnerStatus.Rejected;
            if (!IsLive(key) || Spawn.Inspect(IdOf(key)) is not { Template: { } template } owner) break;
            if (owner.Entity.IsPlayer || owner.IsTracked || _tracker.Find(key) is { Owned: true } or { PlayerOwned: true } ||
                IsPermanentlyPlayerOwned(owner.Entity)) return OwnerStatus.Rejected;

            if (Creatures.Template(template) is { Kind: CreatureKind.Enemy } stock)
            {
                if (stock.Id != template || (stock.Flags & ProtectedFlags) != 0)
                    return OwnerStatus.Rejected;
                var spawnMetadata = Spawn.Template(template);
                if (!ThreatPolicy.MatchesTransientTemplate(template, spawnMetadata))
                    return OwnerStatus.Unknown;
                bool explicitOwner = ThreatPolicy.IsSummonSource(life.Template, template);
                if (!explicitOwner)
                {
                    if (!ThreatPolicy.TryGet(template, out var natural)) return OwnerStatus.Unknown;
                    // A hostile owner may command an authored different faction.
                    // An otherwise uncatalogued ownership edge needs same-faction proof.
                    if (natural.Faction != child.Faction) return OwnerStatus.Unknown;
                }
                life.VerifiedOwner = key;
                life.OwnerTemplate = template;
                life.OwnerMetadata = _policy.EnableDiagnostics && spawnMetadata is { Shipped: false }
                    ? DescribeTemplate(spawnMetadata) : null;
                return OwnerStatus.Hostile;
            }
            var next = Capture(Spawn.SpawnerOf(owner.Entity));
            if (next == key) return OwnerStatus.Rejected;
            key = next;
        }
        return life.VerifiedOwner != default ? OwnerStatus.Hostile : OwnerStatus.Unknown;
    }

    private static bool TryReadHealth(EntityId entity, CreatureInfo? inspected, out Health health)
    {
        try
        {
            if (Combat.TryGetHealth(entity, out health)) return true;
        }
        catch (Exception error) when (ApiRefused(error)) { }
        // Creature inspection reads the native health attributes too. Take a
        // fresh creature snapshot when checking immediately before a write.
        var info = inspected ?? Creatures.Of(entity).Inspect();
        if (info is { HealthMax: > 0 })
        {
            health = new(info.Health, info.HealthMax, info.Dead || info.State == EnemyState.Dead, info.HasAi, false);
            return true;
        }
        health = default;
        return false;
    }

    private void ApplyLevel(Life life, CreatureRef creature, CreatureInfo before, Decision direction, int requested, string? spawnerName)
    {
        if (!IsLive(life.Key)) { Retire(life); return; }
        var entity = IdOf(life.Key);
        // Still on the tick thread. Re-read authoritative Health immediately
        // before the native level setter, never write a saved HP snapshot back.
        if (!TryReadHealth(entity, null, out var health) || !health.HasActor || health.Max <= 0 || health.Current > health.Max)
        {
            life.NextCheck = Environment.TickCount64 + 125;
            Defer(life, Decision.Unready, "health temporarily unavailable before assignment", before, spawnerName);
            return;
        }
        if (health.Dead || health.Current <= 0) { Retire(life); return; }
        if (!IsLive(life.Key)) { Retire(life); return; }
        if (creature.Level != life.Original)
        {
            Finish(life, Decision.Conflict, "effective level changed before the write", before, spawnerName);
            return;
        }
        RecordEvaluation(life);
        bool wrote = false;
        try
        {
            if (_policy.EnableDiagnostics) _attempted++;
            creature.Level = requested;
            wrote = true;
            int readback = creature.Level;
            if (life.Outcome == Decision.Conflict) return;
            if (readback == requested)
            {
                _tracker.Complete(life, direction, readback);
                TraceWrite(life, before, health, direction, requested, spawnerName);
            }
            else Finish(life, Decision.ReadbackFailed, $"requested {requested}, read back {readback}", before, spawnerName);
        }
        catch (Exception error) when (ApiRefused(error))
        {
            Finish(life, wrote ? Decision.ReadbackFailed : Decision.Failed,
                $"level {(wrote ? "readback" : "write")} refused ({error.GetType().Name})", before, spawnerName);
        }
    }

    private void RecordEvaluation(Life life)
    {
        life.Revision = _targetRevision;
        life.EvaluatedFlame = _flame;
        life.EvaluatedTarget = _target;
    }

    private void Audit()
    {
        long now = Environment.TickCount64;
        _tracker.ExpireEvidence(now);
        _tracker.AuditCompleted(IsLive, 64);
        int count = Math.Min(_tracker.Count, 32);
        for (int i = 0; i < count; i++)
        {
            if (_tracker.NextAudit() is not { } life) break;
            if (!IsLive(life.Key)) Retire(life);
            else if (ThreatTracker.IsExpired(life, now))
            {
                if (_policy.EnableDiagnostics) _inactiveRetired++;
                _tracker.Remove(life.Key);
            }
        }
    }

    private static bool ApiRefused(Exception error) =>
        error is KilnUnavailableException or NotSupportedException or KeyNotFoundException or InvalidOperationException or ArgumentException;
}
