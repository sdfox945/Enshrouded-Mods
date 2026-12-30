using Kiln;

namespace Embervale.RisingThreat;

public sealed partial class RisingThreatMod
{
    private const int TraceLimit = 12;
    private const int CorpseLimit = 128;
    private const int HealthSampleLimit = 256;
    private sealed class HealthSample(int level, Health before, long now, bool spawning)
    {
        public readonly int Level = level;
        public readonly Health Before = before;
        public readonly long Started = now;
        public bool VerifySpawnEnd = spawning;
        public bool SubsequentDamage;
        public bool ReportedHealth;
    }
    private enum LootGroup { Raised, Lowered, Stronger, Other }
    private sealed record CorpseSample(int Ceiling, LootGroup Group, EnemyRank? Rank, long Expiry);
    private readonly Dictionary<LifeKey, CorpseSample> _corpses = new();
    private readonly int[,,] _gearResults = new int[4, 4, 3];
    private readonly Dictionary<LifeKey, HealthSample> _healthSamples = [];
    private readonly Queue<LifeKey> _healthOrder = [];
    private IDisposable? _dropObserver;
    private IDisposable? _itemObserver;
    private int _players, _queries, _queryFailures, _nearbyHits, _unique, _lifecycle, _natural, _backfill;
    private int _nearbyWithoutIdentity, _nearbyReadFailures;
    private int _eligibleFromGameData;
    private int _early, _lost, _runtimeEligible, _readbackFailed;
    private int _eligible, _confirmed, _noSpawner, _attempted, _raised, _lowered, _stronger, _unready, _combat, _injured;
    private int _protected, _unsupported, _untracked, _conflicts, _failed, _ambiguous, _otherMod;
    private int _nonCreature, _distant, _awaitingClass, _readmitted, _liveFull, _queueFull, _decisionFull, _invalidEntity;
    private int _eligibleLost, _inactiveRetired;
    private int _duringSpawn, _nativeRatio, _nativeAbsolute, _nativeFull, _nativeUncertain, _levelDrift, _sampleDropped;
    private long _assignmentTotalMs, _assignmentMaxMs;
    private readonly CoverageWindow _coverage = new();
    private long _traceWindow;
    private long _nextSummary;
    private int _traceLines;
    private int _writeTraces;
    private long _nextConflictWarning;
    private long _nextUnsupportedTrace;
    private long _totalRaised, _totalLowered, _totalProtected, _totalFailed, _totalConflicts;
    private long _guardWrites, _summonWrites;

    private void ConfigureTelemetry()
    {
        if (!_policy.EnableDiagnostics)
        {
            if (_itemObserver is not null || _dropObserver is not null) StopTelemetry();
            return;
        }
        if (_dropObserver is null && Capabilities.Is("kiln.combat") && Capabilities.Is("events.death"))
        {
            try { _dropObserver = Events.On<EntityDropsEvent>(OnDrops, EventPriority.Low); }
            catch (Exception error) when (ApiRefused(error)) { }
        }
        if (_itemObserver is null && Items.ReceivedEventsAvailable && Capabilities.Is("items.gear.read"))
        {
            try { _itemObserver = Events.On<ItemsReceivedEvent>(OnReceived); }
            catch (Exception error) when (ApiRefused(error)) { }
        }
    }

    private void StopTelemetry()
    {
        _dropObserver?.Dispose();
        _itemObserver?.Dispose();
        _dropObserver = _itemObserver = null;
        _corpses.Clear();
        ResetDiagnosticCounts();
        _traceWindow = _nextSummary = _traceLines = 0;
    }

    private void Finish(Life life, Decision decision, string reason, CreatureInfo? info = null, string? spawner = null)
    {
        _tracker.Complete(life, decision);
        if (decision == Decision.Conflict) _totalConflicts++;
        if (decision is Decision.Failed or Decision.ReadbackFailed) _totalFailed++;
        if (decision is Decision.Conflict or Decision.Failed or Decision.ReadbackFailed && Environment.TickCount64 >= _nextConflictWarning)
        {
            _nextConflictWarning = Environment.TickCount64 + 30_000;
            Log.Warn($"Leaving creature #{life.Key.Id}/{life.Key.Serial} alone. {reason}.");
        }
        if (!_policy.EnableDiagnostics) return;
        _coverage.Refresh(life);
        switch (decision)
        {
            case Decision.Conflict: _conflicts++; break;
            case Decision.Failed: _failed++; break;
            case Decision.ReadbackFailed: _readbackFailed++; break;
        }
        if (CanTrace()) Log.Info($"{decision} · {Describe(life, info, spawner)} · {reason}.");
    }

    private void Defer(Life life, Decision reason, string detail, CreatureInfo? info = null, string? spawner = null)
    {
        if (life.LastNotice == reason) return;
        life.LastNotice = reason;
        if (!_policy.EnableDiagnostics) return;
        if (reason == Decision.Unready) _unready++;
        if (CanTrace()) Log.Info($"Deferred ({reason}) · {Describe(life, info, spawner)} · {detail}.");
    }

    private string Describe(Life life, CreatureInfo? info, string? spawner) =>
        $"{info?.TemplateName ?? "unavailable"} #{life.Key.Id}/{life.Key.Serial} · source {life.Sources} · " +
        $"rank {life.Definition.Rank}, dungeon {life.Definition.Dungeon}, triggered {life.Triggered}, " +
        $"summon {life.HostileSummon}, prior injury {life.WasInjured}, " +
        $"since discovery {Environment.TickCount64 - life.DiscoveredAt} ms · " +
        $"origin {life.Origin}, spawner {spawner ?? "unavailable"}, owner event {life.OwnerEvent}, player owner {life.PlayerOwned}, managed/replaced {life.Owned}, " +
        $"reported owner {life.EventOwner.Id}/{life.EventOwner.Serial}, verified owner {life.VerifiedOwner.Id}/{life.VerifiedOwner.Serial} " +
        $"({life.OwnerTemplate}{(life.OwnerMetadata is { } ownerMetadata ? $"; {ownerMetadata}" : "")}) · " +
        $"guard target {life.GuardId}/{life.GuardKey.Serial} {life.Guard.Role} " +
        $"{life.Guard.Template ?? "unavailable"} [{life.Guard.TemplateId}] faction {life.Guard.Faction?.ToString() ?? "unavailable"} " +
        $"({life.Guard.Reason ?? "not inspected"}{(life.Guard.StockMetadata is { } guardMetadata ? $"; {guardMetadata}" : "")}), " +
        $"combat target {info?.Target}, {life.Metadata ?? $"tracked template {life.Template}"} · " +
        $"{info?.Faction}/{info?.Kind} · observed {Show(info?.Level)}/{Show(info?.LevelMax)}, " +
        $"HP {Show(info?.Health)}/{Show(info?.HealthMax)}, AI {info?.State}, awareness {info?.AwarenessState} ({info?.Awareness:0.##}) · " +
        $"Flame {Show(_flame)}, target {Show(_target)}";

    private static string DescribeTemplate(TemplateInfo stock) =>
        $"Spawn.Template {stock.Id}, Shipped {stock.Shipped}, LoadedByGame {stock.LoadedByGame}, " +
        $"NeverSaved {stock.NeverSaved?.ToString() ?? "unknown"}, Expires {stock.Expires}, kind {stock.Kind}, family {stock.Family}";

    private void NoteAdmission(LifeKey key, Admission admission)
    {
        if (admission == Admission.Completed) return;
        _untracked++;
        switch (admission)
        {
            case Admission.LiveFull: _liveFull++; break;
            case Admission.QueueFull: _queueFull++; break;
            case Admission.DecisionFull: _decisionFull++; break;
            case Admission.InvalidEntity: _invalidEntity++; break;
            case Admission.MissingSerial: _nearbyWithoutIdentity++; break;
        }
    }

    private void FlagCompletedConflict(LifeKey key, string reason)
    {
        if (!_tracker.FlagCompletedConflict(key)) return;
        _totalConflicts++;
        if (!_policy.EnableDiagnostics) return;
        _conflicts++;
        if (CanTrace()) Log.Info($"Conflict · #{key.Id}/{key.Serial} · {reason}. Lifetime decision retained.");
    }

    private void RecordUnsupported(EntityId entity, LifeKey key, Guid template, string? name, long now)
    {
        if (!_coverage.NeedsClassification(key)) return;
        if (ThreatPolicy.IsGuardController(template) || name?.StartsWith("ProjectileSpawner", StringComparison.OrdinalIgnoreCase) == true)
        {
            _coverage.Reject(key, CoverageOutcome.Noncombat);
            return;
        }
        if (ThreatPolicy.TryGetExclusion(template, out var known))
        {
            var outcome = known.Kind switch
            {
                CatalogExclusion.Passive => CoverageOutcome.Passive,
                CatalogExclusion.Friendly => CoverageOutcome.Friendly,
                CatalogExclusion.Noncombat => CoverageOutcome.Noncombat,
                CatalogExclusion.Unsupported => CoverageOutcome.Unsupported,
                _ => CoverageOutcome.Unresolved,
            };
            _coverage.Reject(key, outcome);
            if (outcome is CoverageOutcome.Unsupported or CoverageOutcome.Unresolved)
                TraceCatalogDecision(entity, key, name, now, outcome, known.Reason);
            return;
        }
        CreatureInfo? info;
        try { info = Creatures.Of(entity).Inspect(); }
        catch (Exception error) when (ApiRefused(error))
        {
            _coverage.Reject(key, CoverageOutcome.Unresolved);
            return;
        }
        if (info is null)
        {
            _coverage.Reject(key, CoverageOutcome.Unresolved);
            return;
        }
        var observed = info switch
        {
            { Kind: CreatureKind.Wildlife or CreatureKind.Animal } => CoverageOutcome.Passive,
            { Kind: CreatureKind.Villager } => CoverageOutcome.Friendly,
            { Kind: CreatureKind.Enemy, HasAi: true } => CoverageOutcome.Unresolved,
            _ => CoverageOutcome.Noncombat,
        };
        _coverage.Reject(key, observed);
        if (observed == CoverageOutcome.Unresolved)
            TraceCatalogDecision(entity, key, name, now, observed, "no audited stock template disposition", info);
    }

    private void TraceCatalogDecision(EntityId entity, LifeKey key, string? name, long now, CoverageOutcome outcome,
        string reason, CreatureInfo? info = null)
    {
        if (now < _nextUnsupportedTrace || !CanTrace()) return;
        _nextUnsupportedTrace = now + 15_000;
        try { info ??= Creatures.Of(entity).Inspect(); }
        catch (Exception error) when (ApiRefused(error)) { }
        Log.Info($"{outcome} · {name ?? info?.TemplateName} #{key.Id}/{key.Serial} · source Nearby · " +
            $"{info?.Faction}/{info?.Kind} · observed {Show(info?.Level)}/{Show(info?.LevelMax)} · {reason}.");
    }

    private void TraceWrite(Life life, CreatureInfo before, Health health, Decision direction, int requested, string? spawner)
    {
        bool lower = direction == Decision.Lower;
        if (lower) _totalLowered++;
        else _totalRaised++;
        if (life.GuardId != 0) _guardWrites++;
        if (life.HostileSummon) _summonWrites++;
        long now = Environment.TickCount64;
        bool spawning = before.State is EnemyState.Start or EnemyState.Spawning;
        if ((spawning || _policy.EnableDiagnostics) && _healthOrder.Count < HealthSampleLimit)
        {
            _healthSamples.Add(life.Key, new(requested, health, now, spawning));
            _healthOrder.Enqueue(life.Key);
        }
        else if (_policy.EnableDiagnostics) _sampleDropped++;
        if (!_policy.EnableDiagnostics) return;
        _coverage.Refresh(life);
        if (lower) _lowered++;
        else _raised++;
        if (spawning) _duringSpawn++;
        if (before.State is EnemyState.Combat or EnemyState.ControlledByAttack or EnemyState.Hit or EnemyState.Circling
            or EnemyState.BlockProjectile or EnemyState.Stunned or EnemyState.Flee or EnemyState.FleeHome) _combat++;
        if (health.Current < health.Max || life.WasInjured) _injured++;
        long latency = now - life.DiscoveredAt;
        _assignmentTotalMs += latency;
        _assignmentMaxMs = Math.Max(_assignmentMaxMs, latency);
        ResetTraceWindow(now);
        if (_writeTraces >= 4) return;
        _writeTraces++;
        Log.Info($"{(lower ? "Lowered" : "Raised")} · {Describe(life, before, spawner)} · revision {life.Revision} · " +
            $"category target {life.Plan.CategoryTarget}, offset {life.Plan.Offset}, variation draw {life.Plan.Variation} · " +
            $"original {life.Original}/{life.Maximum}, requested {requested}, readback {life.Applied} · " +
            $"native health at assignment {health.Current}/{health.Max}.");
    }

    private void SampleHealth(long now)
    {
        int count = Math.Min(24, _healthOrder.Count);
        for (int i = 0; i < count; i++)
        {
            var key = _healthOrder.Dequeue();
            if (!_healthSamples.Remove(key, out var sample) || !IsLive(key)) continue;
            long age = now - sample.Started;
            bool keep = age < 125;
            try
            {
                if (!keep && Creatures.Of(IdOf(key)).Inspect() is { } info && !info.Dead)
                {
                    if (info.Level != sample.Level)
                    {
                        if (_policy.EnableDiagnostics) _levelDrift++;
                        FlagCompletedConflict(key, $"unexpected post-assignment level {info.Level}, readback was {sample.Level}");
                        continue;
                    }
                    if (!sample.ReportedHealth && TryReadHealth(IdOf(key), info, out var health) && !health.Dead &&
                        (health.Max != sample.Before.Max || age >= 1_000))
                    {
                        sample.ReportedHealth = true;
                        if (_policy.EnableDiagnostics) TraceNativeHealth(key, sample, health, info);
                    }
                    if (sample.VerifySpawnEnd && info.State is not (EnemyState.Start or EnemyState.Spawning)) sample.VerifySpawnEnd = false;
                    keep = !sample.ReportedHealth && age < 1_600 || sample.VerifySpawnEnd && age < 12_000;
                }
            }
            catch (Exception error) when (ApiRefused(error)) { keep = age < 1_600; }
            if (keep)
            {
                _healthSamples.Add(key, sample);
                _healthOrder.Enqueue(key);
            }
        }
    }

    private void TraceNativeHealth(LifeKey key, HealthSample sample, Health health, CreatureInfo info)
    {
        var result = ThreatPolicy.ObserveNativeHealth(sample.Before, health, sample.SubsequentDamage);
        switch (result)
        {
            case HealthOutcome.Percentage: _nativeRatio++; break;
            case HealthOutcome.Absolute: _nativeAbsolute++; break;
            case HealthOutcome.FullFallback: _nativeFull++; break;
            default: _nativeUncertain++; break;
        }
        if (CanTrace())
            Log.Info($"Post-write sample {info.TemplateName} #{key.Id}/{key.Serial} · level {info.Level}, " +
                $"HP {health.Current}/{health.Max} from {sample.Before.Current}/{sample.Before.Max}, AI {info.State} · native health {result}.");
    }

    private void OnDrops(EntityDropsEvent drop)
    {
        if (!_ready || !_policy.EnableDiagnostics || drop.Container.IsNone) return;
        var container = Capture(drop.Container);
        if (container.Serial == 0) return;
        // Kiln assigns separate bags to a nearby death heuristically. Only a corpse
        // that is itself the inventory supplies a reliable victim link in this build.
        bool exact = drop.Victim == drop.Container;
        var victim = exact ? _tracker.Completed(container) : null;
        var group = victim switch
        {
            { Outcome: Decision.Raise, Scaled: true } => LootGroup.Raised,
            { Outcome: Decision.Lower, Scaled: true } => LootGroup.Lowered,
            { Outcome: Decision.Preserve, Original: > 0 } keptLevel when keptLevel.Original > keptLevel.Plan.CategoryTarget => LootGroup.Stronger,
            _ => LootGroup.Other,
        };
        EnemyRank? rank = victim is { Eligible: true } v ? v.Rank : null;
        var flame = victim?.Flame ?? _flame;
        if (_corpses.Count < CorpseLimit && flame is { } strength)
            _corpses[container] = new(ThreatSettings.BaseCeiling(strength), group, rank, Environment.TickCount64 + 120_000);
        if (CanTrace())
        {
            string adjustment = victim is { Scaled: true } scaled
                ? $"offset {scaled.Plan.Offset}, variation draw {scaled.Plan.Variation} · " : "";
            Log.Info($"Death container #{container.Id}/{container.Serial} · {GroupName(group)} · rank {rank?.ToString() ?? "unknown"} · " +
                $"victim {(exact ? container.Id.ToString() : "ambiguous")} · original {Show(victim is { Original: > 0 } initial ? initial.Original : null)} " +
                $"· effective {Show(victim?.Applied ?? (victim is { Outcome: Decision.Preserve } kept ? kept.Original : null))} · " +
                $"{adjustment}seed {drop.LootLevel}, node {drop.LootNode}, filled {drop.Filled}" +
                $"{(exact ? $" · {DropAssessment(drop.Container, victim)}" : "")}.");
        }
    }

    private string DropAssessment(EntityId entity, CompletedLife? victim)
    {
        if (victim is { } done) return $"assessment {done.Coverage}, source {done.Sources}";
        if (_tracker.Find(Capture(entity)) is { } waiting)
            return $"assessment {CoverageWindow.Status(waiting)}, source {waiting.Sources}";
        try
        {
            if (Spawn.Inspect(entity) is { Template: { } template } actor)
                return $"untracked template {actor.TemplateName ?? template.ToString()}, catalogued {ThreatPolicy.TryGet(template, out _)}";
        }
        catch (Exception error) when (ApiRefused(error)) { }
        return "untracked, template unavailable";
    }

    private void OnReceived(ItemsReceivedEvent item)
    {
        if (!_policy.EnableDiagnostics || item.Ref.IsNone) return;
        if (item.SourceOrigin == SourceOrigin.Mod)
        {
            _otherMod++;
            return;
        }
        if (item.Kind != ReceivedKind.Inventory || item.Source.IsNone) return;
        var source = Capture(item.Source);
        if (!_corpses.TryGetValue(source, out var context) || context.Expiry <= Environment.TickCount64) return;
        try
        {
            if (!Capabilities.Is("items.gear.read") ||
                Items.GearOf(item.Ref) is not { TypeLevelMin: > 0, BaseLevel: > 0 } gear) return;
            int result = gear.BaseLevel.CompareTo(context.Ceiling) + 1;
            int rank = context.Rank is { } knownRank ? (int)knownRank : 3;
            _gearResults[(int)context.Group, rank, result]++;
            if (context.Rank is null) _ambiguous++;
            int headroom = Math.Max(0, Math.Min(context.Ceiling, gear.TypeLevelMax) - gear.BaseLevel);
            if (CanTrace())
                Log.Info($"Gear {item.DisplayName} [{gear.Type}] · container #{source.Id}/{source.Serial} · {GroupName(context.Group)} · " +
                    $"rank {context.Rank?.ToString() ?? "unknown"} · " +
                    $"base {gear.BaseLevel}, displayed {gear.ShownLevel}, unlocked {gear.Unlocked}/{gear.Enhancements}, " +
                    $"fully enhanced {gear.MaxLevel}, {gear.Rarity}, type range {gear.TypeLevelMin}–{gear.TypeLevelMax}, " +
                    $"default Flame-equivalent base ceiling {context.Ceiling}, potential base headroom {headroom}.");
        }
        catch (Exception error) when (ApiRefused(error)) { }
    }

    private bool CanTrace()
    {
        ResetTraceWindow(Environment.TickCount64);
        if (_traceLines >= TraceLimit) return false;
        _traceLines++;
        return true;
    }

    private void ResetTraceWindow(long now)
    {
        if (now < _traceWindow) return;
        _traceWindow = now + 15_000;
        _traceLines = _writeTraces = 0;
    }

    private void Summarize(long now)
    {
        if (!_policy.EnableDiagnostics || now < _nextSummary) return;
        _nextSummary = now + 30_000;
        foreach (var pair in _corpses)
            if (pair.Value.Expiry <= now) _corpses.Remove(pair.Key);
        if ((_queries | _queryFailures | _unique | _attempted | _unready | _conflicts | _failed | _lost | _readbackFailed) != 0)
            Log.Info($"Last interval · active players {_players}, proximity queries {_queries} ({_queryFailures} errors), " +
                $"nearby hits {_nearbyHits} ({_nearbyWithoutIdentity} missing serial, {_invalidEntity} invalid entity, {_nearbyReadFailures} actor read errors), " +
                $"unique tracked {_unique}, lifecycle {_lifecycle}, natural {_natural}, early proximity {_early}, " +
                $"first seen nearby {_backfill} · eligible {_eligible}, runtime-qualified {_runtimeEligible}, " +
                $"eligible with Shipped false {_eligibleFromGameData}, " +
                $"confirmed origin {_confirmed}, accepted without live spawner {_noSpawner}, " +
                $"writes attempted {_attempted}, raised {_raised}, lowered {_lowered}, naturally stronger {_stronger} · unready {_unready}, " +
                $"initial writes spawning {_duringSpawn}, combat states {_combat}, after injury {_injured}, protected {_protected}, unsupported {_unsupported}, " +
                $"untracked {_untracked}, retired before adjustment {_lost} (eligible {_eligibleLost}), conflicts {_conflicts}, " +
                $"failed writes {_failed}, readback failures {_readbackFailed}.");
        if ((_queries | _liveFull | _queueFull | _decisionFull | _nonCreature | _distant | _untracked | _unique) != 0)
            Log.Info($"Tracking · full {_tracker.Count} (peak {_tracker.PeakLive}), pending {_tracker.Pending} (peak {_tracker.PeakPending}), " +
                $"lightweight evidence {_tracker.EvidenceCount} (peak {_tracker.PeakEvidence}), completed {_tracker.CompletedCount} · " +
                $"live full {_liveFull}, queue full {_queueFull}, decision store full {_decisionFull}, readmitted {_readmitted}, " +
                $"non-creature ignored {_nonCreature}, distant ignored {_distant}, awaiting classification {_awaitingClass}, " +
                $"inactive retired {_inactiveRetired}, diagnostic coverage saturated {_coverage.Saturated}.");
        if ((_raised | _lowered | _nativeRatio | _nativeAbsolute | _nativeFull | _nativeUncertain | _levelDrift | _sampleDropped) != 0)
            Log.Info($"Initial verification · assignment latency mean {_assignmentTotalMs / Math.Max(1, _raised + _lowered)} ms, " +
                $"max {_assignmentMaxMs} ms · native health percentage {_nativeRatio}, absolute {_nativeAbsolute}, full fallback {_nativeFull}, " +
                $"unchanged/intervening/other {_nativeUncertain}, unexpected level drift {_levelDrift}, verification slots unavailable {_sampleDropped}.");
        if (_coverage.Count > 0)
        {
            var entries = _coverage.Entries.ToArray();
            bool Adjusted(CoverageWindow.Entry e) => e.Outcome is CoverageOutcome.Raised or CoverageOutcome.Lowered;
            string outcomes = string.Join(", ", entries.GroupBy(e => e.Outcome).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"));
            string vetoes = string.Join(", ", entries.Where(e => e.Reason != Protection.None)
                .GroupBy(e => e.Reason).OrderByDescending(g => g.Count()).Take(8).Select(g => $"[{g.Key}] {g.Count()}"));
            Log.Info($"Nearby coverage · unique {_coverage.Count}{(_coverage.Saturated ? " (capped)" : "")}, " +
                $"classified hostile {entries.Count(e => e.Supported || e.Outcome == CoverageOutcome.Unsupported)}, " +
                $"supported {entries.Count(e => e.Supported)}, eligible {entries.Count(e => e.Qualified)}, " +
                $"eligible below assigned target awaiting safe adjustment {entries.Count(e => e.BelowAssigned)}, " +
                $"guards accepted/adjusted {entries.Count(e => e.Guard)}/{entries.Count(e => e.Guard && Adjusted(e))}, " +
                $"summons accepted/adjusted {entries.Count(e => e.Summon)}/{entries.Count(e => e.Summon && Adjusted(e))} · " +
                $"{outcomes}{(vetoes.Length == 0 ? "" : $" · veto combinations {vetoes}")}.");
        }
        if (_otherMod != 0 || _gearResults.Cast<int>().Any(count => count != 0))
        {
            var counts = new List<string>();
            foreach (var group in Enum.GetValues<LootGroup>())
                for (int rank = 0; rank < 4; rank++)
                {
                    int below = _gearResults[(int)group, rank, 0], at = _gearResults[(int)group, rank, 1],
                        above = _gearResults[(int)group, rank, 2];
                    if ((below | at | above) != 0)
                        counts.Add($"{GroupName(group)}/{(rank == 3 ? "unknown" : ((EnemyRank)rank).ToString())} {below}/{at}/{above}");
                }
            Log.Info($"Last interval · gear below/at/above default base ceiling · {string.Join(", ", counts)} " +
                $"({_ambiguous} unknown rank or victim links) · mod-origin item receipts {_otherMod}.");
        }
        ResetDiagnosticCounts();
    }

    private void ResetDiagnosticCounts()
    {
        _queries = _queryFailures = _nearbyHits = _unique = _lifecycle = _natural = _backfill = 0;
        _nearbyWithoutIdentity = _nearbyReadFailures = 0;
        _eligibleFromGameData = 0;
        _early = _lost = _runtimeEligible = _readbackFailed = 0;
        _nonCreature = _distant = _awaitingClass = _readmitted = _liveFull = _queueFull = _decisionFull = _invalidEntity = 0;
        _eligibleLost = _inactiveRetired = _duringSpawn = _nativeRatio = _nativeAbsolute = _nativeFull = _nativeUncertain = _levelDrift = _sampleDropped = 0;
        _assignmentTotalMs = _assignmentMaxMs = 0;
        _eligible = _confirmed = _noSpawner = _attempted = _raised = _lowered = _stronger = _unready = _combat = _injured = 0;
        _protected = _unsupported = _untracked = _conflicts = _failed = _ambiguous = _otherMod = 0;
        _coverage.Clear();
        Array.Clear(_gearResults);
    }

    private static string GroupName(LootGroup group) => group switch
    {
        LootGroup.Raised => "raised",
        LootGroup.Lowered => "lowered",
        LootGroup.Stronger => "naturally-stronger",
        _ => "other-or-unknown",
    };
}
