using Kiln;

namespace Embervale.RisingThreat;

internal readonly record struct LifeKey(uint Id, ulong Serial);
internal readonly record struct Reading(int Level, int Maximum, bool StatsReady, int Health, int HealthMax, uint Phase = 0,
    EnemyState State = EnemyState.Invalid)
{
    public bool CanWrite => StatsReady && State != EnemyState.Dead &&
        Level > 0 && Maximum >= Level && Health > 0 && HealthMax >= Health;
}
[Flags]
internal enum Discovery { None = 0, Lifecycle = 1, Natural = 2, Nearby = 4, Ownership = 8, Early = 16 }
internal enum Decision { Wait, Disabled, Unready, Preserve, Raise, Lower, Conflict, Exclude, Failed, ReadbackFailed }
internal enum Admission { Accepted, Completed, InvalidEntity, MissingSerial, Distant, LiveFull, QueueFull, DecisionFull }

internal struct SpawnEvidence
{
    public Discovery Sources;
    public LifeKey Parent;
    public LifeKey EventOwner;
    public bool Owned;
    public bool PlayerOwned;
    public bool Natural;
    public bool ExternalLevel;

    public void Merge(SpawnEvidence incoming)
    {
        Sources |= incoming.Sources;
        if (incoming.Parent != default) Parent = incoming.Parent;
        if (EventOwner == default) EventOwner = incoming.EventOwner;
        Owned |= incoming.Owned;
        PlayerOwned |= incoming.PlayerOwned;
        Natural |= incoming.Natural;
        ExternalLevel |= incoming.ExternalLevel;
    }

    public readonly void Apply(Life life)
    {
        life.Sources |= Sources;
        if (life.Parent == default) life.Parent = Parent;
        if (life.EventOwner == default) life.EventOwner = EventOwner;
        life.Owned |= Owned;
        life.PlayerOwned |= PlayerOwned;
        life.ExternalLevel |= ExternalLevel;
        life.OwnerEvent |= (Sources & Discovery.Ownership) != 0;
        if (Natural) life.Origin = ThreatPolicy.Combine(life.Origin, EncounterOrigin.Natural);
    }
}

internal sealed class Life(LifeKey key, Guid template, long now, Discovery discovery, LifeKey parent)
{
    public readonly LifeKey Key = key;
    public readonly Guid Template = template;
    public readonly long DiscoveredAt = now;
    public Discovery Sources = discovery;
    public LifeKey Parent = parent;
    public EncounterOrigin Origin { get; set; }
    public bool DungeonOrigin { get; set; }
    public EnemyDefinition Definition { get; set; }
    public bool Owned { get; set; }
    public bool OwnerEvent { get; set; }
    public bool PlayerOwned { get; set; }
    public bool ExternalLevel { get; set; }
    public LifeKey EventOwner { get; set; }
    public LifeKey VerifiedOwner { get; set; }
    public Guid OwnerTemplate { get; set; }
    public bool Triggered { get; set; }
    public bool RuntimeClassified { get; set; }
    public int? PendingAssignedLevel { get; set; }
    public string? OwnerMetadata { get; set; }
    public GuardObservation Guard { get; set; }
    public LifeKey GuardKey { get; set; }
    public uint GuardId { get; set; }
    public bool HostileSummon { get; set; }
    public string? Metadata { get; set; }
    public bool WasInjured { get; set; }
    public long NearbyUntil { get; set; }
    public long NextCheck = now + 150;
    public bool Queued;
    public int Original { get; private set; }
    public int Maximum { get; private set; }
    private int _sampleLevel;
    private int _sampleMaximum;
    private uint _samplePhase;
    private long _sampleAt;
    public int? Applied;
    public int? EvaluatedFlame { get; set; }
    public int? EvaluatedTarget { get; set; }
    public Adjustment Plan { get; private set; }
    public ulong Revision { get; set; }
    public bool Eligible { get; set; }
    public Decision Outcome;
    public Decision LastNotice { get; set; }
    public Protection Veto { get; set; }

    public bool Scaled => Applied.HasValue && Outcome is Decision.Raise or Decision.Lower;

    public (Decision Result, int Level) Evaluate(Reading reading, long now, int? target, ThreatSettings settings, bool enabled)
    {
        if (Outcome != Decision.Wait) return (Outcome, reading.Level);
        if (!enabled || !ThreatPolicy.CategoryEnabled(settings, Definition)) return (Decision.Disabled, reading.Level);
        if (!reading.CanWrite)
        {
            _sampleLevel = 0;
            NextCheck = now + (now - DiscoveredAt < 8_000 ? 125 : 500);
            return (Decision.Unready, reading.Level);
        }
        if (now < NextCheck) return (Decision.Wait, reading.Level);
        long settle = Definition.HasPhases ? 250 : 100;
        if (_sampleLevel != reading.Level || _sampleMaximum != reading.Maximum || _samplePhase != reading.Phase)
        {
            _sampleLevel = reading.Level;
            _sampleMaximum = reading.Maximum;
            _samplePhase = reading.Phase;
            _sampleAt = now;
            NextCheck = now + settle;
            return (Decision.Wait, reading.Level);
        }
        if (now < _sampleAt + settle) return (Decision.Wait, reading.Level);
        if (target is null)
        {
            NextCheck = now + 750;
            return (Decision.Unready, reading.Level);
        }
        Original = reading.Level;
        Maximum = reading.Maximum;
        Plan = ThreatPolicy.Plan(settings, Definition, target.Value, Original, Maximum, Key);
        return (Plan.Level > Original ? Decision.Raise : Plan.Level < Original ? Decision.Lower : Decision.Preserve, Plan.Level);
    }

}

internal enum CoverageOutcome
{
    Unassessed, Pending, Ready, Deferred, AtTarget, Stronger, Preserved, Unresolved,
    Raised, Lowered, Protected, Unsupported, Passive, Friendly, Noncombat, Conflict, Failed, Disabled,
    LiveCapacity, QueueCapacity, DecisionCapacity, Lost,
    WaitingForOwner, ReadbackFailed
}

internal sealed class CoverageWindow(int capacity = 4096)
{
    private readonly Dictionary<LifeKey, Entry> _entries = [];
    internal readonly record struct Entry(bool Supported, bool Qualified, bool Guard, bool Summon,
        CoverageOutcome Outcome, Protection Reason, bool BelowAssigned = false);
    public IEnumerable<Entry> Entries => _entries.Values;
    public int Count => _entries.Count;
    public bool Saturated { get; private set; }

    public bool See(LifeKey key)
    {
        if (_entries.ContainsKey(key)) return false;
        if (_entries.Count >= capacity) { Saturated = true; return false; }
        _entries.Add(key, default);
        return true;
    }

    public void Support(LifeKey key)
    {
        if (_entries.TryGetValue(key, out var entry)) _entries[key] = entry with { Supported = true };
    }

    public static CoverageOutcome Status(Life life) => life.Outcome switch
    {
        Decision.Raise => CoverageOutcome.Raised,
        Decision.Lower => CoverageOutcome.Lowered,
        Decision.Preserve when life.Original > life.Plan.CategoryTarget => CoverageOutcome.Stronger,
        Decision.Preserve when life.Original == life.Plan.CategoryTarget => CoverageOutcome.AtTarget,
        Decision.Preserve => CoverageOutcome.Preserved,
        Decision.Conflict => CoverageOutcome.Conflict,
        Decision.Failed => CoverageOutcome.Failed,
        Decision.ReadbackFailed => CoverageOutcome.ReadbackFailed,
        Decision.Exclude when (life.Veto & ~Protection.NativeAiOrFaction) != Protection.None => CoverageOutcome.Protected,
        Decision.Exclude => CoverageOutcome.Unsupported,
        _ => life.LastNotice switch
        {
            Decision.Unready when life.Veto == Protection.UnverifiedOwner => CoverageOutcome.WaitingForOwner,
            Decision.Unready => CoverageOutcome.Deferred,
            Decision.Disabled => CoverageOutcome.Disabled,
            _ => life.Eligible ? CoverageOutcome.Ready : CoverageOutcome.Pending,
        },
    };

    public void Refresh(Life life)
    {
        if (_entries.ContainsKey(life.Key))
            _entries[life.Key] = new(true, life.Eligible, life.Eligible && life.GuardId != 0,
                life.Eligible && life.HostileSummon, Status(life), life.Veto, life.Eligible && life.PendingAssignedLevel.HasValue);
    }

    public void Refresh(CompletedLife life)
    {
        if (_entries.ContainsKey(life.Key))
            _entries[life.Key] = new(true, life.Eligible, life.Guard, life.Summon, life.Coverage, life.Veto);
    }

    public bool NeedsClassification(LifeKey key) => _entries.TryGetValue(key, out var entry) &&
        entry.Outcome is CoverageOutcome.Unassessed or CoverageOutcome.Unresolved;

    public bool AdmissionDeferred(LifeKey key) => _entries.TryGetValue(key, out var entry) &&
        entry.Outcome is CoverageOutcome.LiveCapacity or CoverageOutcome.QueueCapacity or CoverageOutcome.DecisionCapacity;
    public void Reject(LifeKey key, CoverageOutcome outcome, Protection protection = Protection.None)
    {
        if (_entries.TryGetValue(key, out var entry)) _entries[key] = entry with { Outcome = outcome, Reason = protection };
    }

    public void Clear() { _entries.Clear(); Saturated = false; }
}

internal readonly record struct CompletedLife(LifeKey Key, Decision Outcome, CoverageOutcome Coverage, Protection Veto,
    bool Eligible, bool Guard, bool Summon, EnemyRank Rank, int Original, int? Applied, int? Flame, Adjustment Plan, Discovery Sources)
{
    public bool Scaled => Applied.HasValue && Outcome is Decision.Raise or Decision.Lower;
}

internal sealed class ThreatTracker
{
    public const int Capacity = 4096;
    public const int PendingCapacity = 512;
    public const int CompletedCapacity = 8192;
    private const int EvidenceCapacity = 1024;
    private const int NearbyFreshness = 2_000;
    private const int DeferredRetryGrace = 3_500;
    private readonly Dictionary<uint, LinkedListNode<Life>> _lives = new(Capacity);
    private readonly LinkedList<Life> _audit = [];
    private readonly PriorityQueue<LifeKey, long> _pending = new(PendingCapacity);
    private readonly Dictionary<uint, LinkedListNode<CompletedLife>> _completed = [];
    private readonly LinkedList<CompletedLife> _completedAudit = [];
    private readonly Dictionary<LifeKey, (SpawnEvidence Evidence, long Expires)> _evidence = [];
    private readonly Queue<(LifeKey Key, long Expires)> _evidenceOrder = [];
    public int Count => _lives.Count;
    public int CompletedCount => _completed.Count;
    public int EvidenceCount => _evidence.Count;
    public int PeakLive { get; private set; }
    public int PeakPending { get; private set; }
    public int PeakEvidence { get; private set; }
    public int Eligible { get; private set; }
    public int Scaled { get; private set; }
    public int Pending => _pending.Count;
    public int Deferred => _lives.Values.Count(node => node.Value.Outcome == Decision.Wait &&
        node.Value.LastNotice == Decision.Unready);

    public Life? Find(LifeKey key) =>
        _lives.TryGetValue(key.Id, out var node) && node.Value.Key == key ? node.Value : null;

    public CompletedLife? Completed(LifeKey key) =>
        _completed.TryGetValue(key.Id, out var node) && node.Value.Key == key ? node.Value : null;

    public bool FlagCompletedConflict(LifeKey key)
    {
        if (!_completed.TryGetValue(key.Id, out var node) || node.Value.Key != key || node.Value.Outcome == Decision.Conflict)
            return false;
        var entry = node.Value;
        if (entry.Scaled) Scaled--;
        if (entry.Eligible) Eligible--;
        node.Value = entry with { Outcome = Decision.Conflict, Coverage = CoverageOutcome.Conflict, Eligible = false };
        return true;
    }

    public void Observe(LifeKey key, SpawnEvidence evidence, long now)
    {
        if (key.Id == 0 || key.Serial == 0 || Completed(key).HasValue) return;
        if (Find(key) is { } life) { evidence.Apply(life); return; }
        if ((evidence.Owned || evidence.PlayerOwned) && Count + CompletedCount < CompletedCapacity)
        {
            if (_completed.TryGetValue(key.Id, out var previous)) RemoveCompleted(previous);
            var veto = evidence.PlayerOwned ? Protection.PlayerOwned : Protection.ModOwned;
            _completed.Add(key.Id, _completedAudit.AddLast(new CompletedLife(key, Decision.Exclude,
                CoverageOutcome.Protected, veto, false, false, false, EnemyRank.Ordinary, 0, null, null, default, evidence.Sources)));
            _evidence.Remove(key);
            return;
        }
        ExpireEvidence(now);
        if (_evidence.TryGetValue(key, out var current))
        {
            current.Evidence.Merge(evidence);
            _evidence[key] = current;
            return;
        }
        if (_evidenceOrder.Count >= EvidenceCapacity) DropOldestEvidence();
        long expires = now + 30_000;
        _evidence.Add(key, (evidence, expires));
        _evidenceOrder.Enqueue((key, expires));
        PeakEvidence = Math.Max(PeakEvidence, _evidence.Count);
    }

    public void ExpireEvidence(long now)
    {
        while (_evidenceOrder.TryPeek(out var entry) && entry.Expires <= now) DropOldestEvidence();
    }

    private void DropOldestEvidence()
    {
        var oldest = _evidenceOrder.Dequeue();
        if (_evidence.TryGetValue(oldest.Key, out var current) && current.Expires == oldest.Expires)
            _evidence.Remove(oldest.Key);
    }

    public Life? Discover(LifeKey key, Guid template, long now, Discovery source, LifeKey parent, out bool added) =>
        Discover(key, template, now, source, parent, out added, out _);

    public Life? Discover(LifeKey key, Guid template, long now, Discovery source, LifeKey parent,
        out bool added, out Admission admission)
    {
        added = false;
        admission = Admission.Accepted;
        if (key.Id == 0) { admission = Admission.InvalidEntity; return null; }
        if (key.Serial == 0) { admission = Admission.MissingSerial; return null; }
        if ((source & Discovery.Nearby) == 0) { admission = Admission.Distant; return null; }
        if (_completed.TryGetValue(key.Id, out var finished))
        {
            if (finished.Value.Key == key) { admission = Admission.Completed; return null; }
            RemoveCompleted(finished);
        }
        if (_lives.TryGetValue(key.Id, out var previous))
        {
            if (previous.Value.Key == key)
            {
                previous.Value.Sources |= source;
                if (parent != default) previous.Value.Parent = parent;
                if ((source & Discovery.Nearby) != 0) previous.Value.NearbyUntil = now + NearbyFreshness;
                return previous.Value;
            }
            Remove(previous.Value.Key);
        }
        if (Pending >= PendingCapacity) { admission = Admission.QueueFull; return null; }
        if (Count >= Capacity) { admission = Admission.LiveFull; return null; }
        // Reserve room for any of the current in-flight decisions to complete.
        if (Count + CompletedCount >= CompletedCapacity) { admission = Admission.DecisionFull; return null; }
        var life = new Life(key, template, now, source, parent);
        if (ThreatPolicy.TryGet(template, out var definition)) life.Definition = definition;
        if (_evidence.Remove(key, out var evidence) && evidence.Expires > now) evidence.Evidence.Apply(life);
        _lives.Add(key.Id, _audit.AddLast(life));
        PeakLive = Math.Max(PeakLive, Count);
        added = true;
        if ((source & Discovery.Nearby) != 0)
        {
            life.NearbyUntil = now + NearbyFreshness;
            life.NextCheck = now + 75;
            Schedule(life);
        }
        return life;
    }

    public bool Schedule(Life life)
    {
        if (life.Outcome != Decision.Wait || !CanRetryAt(life, life.NextCheck) ||
            life.Queued || Pending >= PendingCapacity) return false;
        _pending.Enqueue(life.Key, life.NextCheck);
        PeakPending = Math.Max(PeakPending, Pending);
        life.Queued = true;
        return true;
    }

    public bool NextPending(long now, out Life? life)
    {
        life = null;
        if (!_pending.TryPeek(out _, out var due) || due > now) return false;
        life = Find(_pending.Dequeue());
        if (life is not null)
        {
            life.Queued = false;
            if (!CanRetryAt(life, now)) life = null;
        }
        return true;
    }

    private static bool CanRetryAt(Life life, long now) => life.NearbyUntil != 0 &&
        (now <= life.NearbyUntil || life.LastNotice == Decision.Unready &&
            now <= life.NearbyUntil + DeferredRetryGrace);

    public void MarkEligible(Life life)
    {
        if (life.Eligible) return;
        life.Eligible = true;
        Eligible++;
    }

    public void UnmarkEligible(Life life)
    {
        if (!life.Eligible) return;
        life.Eligible = false;
        Eligible--;
    }

    public bool Resume(Life life, long now) => life.Queued || now <= life.NearbyUntil && Schedule(life);

    public Life? NextAudit()
    {
        if (_audit.First is not { } node) return null;
        _audit.RemoveFirst();
        _audit.AddLast(node);
        return node.Value;
    }

    public void Complete(Life life, Decision result, int? applied = null)
    {
        CancelPending(life);
        if (Completed(life.Key).HasValue) return;
        life.Outcome = result;
        life.PendingAssignedLevel = null;
        life.Applied = applied;
        if (result is Decision.Exclude or Decision.Conflict) UnmarkEligible(life);
        var entry = new CompletedLife(life.Key, result, CoverageWindow.Status(life), life.Veto,
            life.Eligible, life.Eligible && life.GuardId != 0, life.Eligible && life.HostileSummon,
            life.Definition.Rank, life.Original, life.Applied, life.EvaluatedFlame, life.Plan, life.Sources);
        Remove(life.Key);
        _completed.Add(life.Key.Id, _completedAudit.AddLast(entry));
        if (entry.Eligible) Eligible++;
        if (entry.Scaled) Scaled++;
    }

    public void Remove(LifeKey key)
    {
        if (!_lives.TryGetValue(key.Id, out var node) || node.Value.Key != key) return;
        CancelPending(node.Value);
        if (node.Value.Eligible) Eligible--;
        _audit.Remove(node);
        _lives.Remove(key.Id);
    }

    private void CancelPending(Life life)
    {
        if (!life.Queued) return;
        _pending.Remove(life.Key, out _, out _);
        life.Queued = false;
    }

    public Life? RemoveRetired(uint id, Func<LifeKey, bool> isLive)
    {
        if (_completed.TryGetValue(id, out var finished) && !isLive(finished.Value.Key)) RemoveCompleted(finished);
        if (!_lives.TryGetValue(id, out var node) || isLive(node.Value.Key)) return null;
        Remove(node.Value.Key);
        return node.Value;
    }

    public void AuditCompleted(Func<LifeKey, bool> isLive, int budget)
    {
        int count = Math.Min(budget, CompletedCount);
        for (int i = 0; i < count && _completedAudit.First is { } node; i++)
        {
            if (!isLive(node.Value.Key)) RemoveCompleted(node);
            else
            {
                _completedAudit.RemoveFirst();
                _completedAudit.AddLast(node);
            }
        }
    }

    public static bool IsExpired(Life life, long now) => !CanRetryAt(life, now);

    private void RemoveCompleted(LinkedListNode<CompletedLife> node)
    {
        if (node.Value.Eligible) Eligible--;
        if (node.Value.Scaled) Scaled--;
        _completed.Remove(node.Value.Key.Id);
        _completedAudit.Remove(node);
    }

    public void Clear()
    {
        _lives.Clear();
        _pending.Clear();
        _audit.Clear();
        _completed.Clear();
        _completedAudit.Clear();
        _evidence.Clear();
        _evidenceOrder.Clear();
        Eligible = Scaled = PeakLive = PeakPending = PeakEvidence = 0;
    }
}

// Drain the whole snapshot before advancing to another player. This visits
// farther enemies even if the native query keeps returning the same nearest ones.
internal sealed class ProximityScan<T>
{
    private IReadOnlyList<T> _results = [];
    private int _next;
    public bool Active => _next < _results.Count;
    public void Start(IReadOnlyList<T> results) { _results = results; _next = 0; }
    public bool Take(out T value)
    {
        if (!Active) { value = default!; return false; }
        value = _results[_next++];
        if (!Active) Clear();
        return true;
    }
    public void Clear() { _results = []; _next = 0; }
}
