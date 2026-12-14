using System.Diagnostics;
using Kiln;

namespace GroundingHookExpanded;

public sealed class GroundingHookExpandedMod : Mod
{
    // Grounding Hook in the Hotfix #8 SkillTreeResource.
    private const uint GroundingHookNode = 0xbf19d958;

    private readonly TargetSampler _authority = new(WorldKind.Server);
    private readonly TargetSampler _prediction = new(WorldKind.Client);
    private TargetSnapshot? _snapshot;
    private IDisposable? _subscription;
    private bool _clientTickSubscribed;

    public override void OnLoad()
    {
        if (!GrappleTargets.Available)
        {
            Log.Warn("GrappleTargets is unavailable. Kiln will use the game's targeting rules.");
            return;
        }

        try
        {
            _subscription = GrappleTargets.Subscribe("grounding-hook", "2", GrappleFacts.FlyingEnemy, Decide);
        }
        catch (KilnUnavailableException e)
        {
            Log.Warn($"GrappleTargets could not register the policy. {e.Message}");
            return;
        }
        Context.Tick.Pre += SampleAuthority;
        if (Client.IsClient)
        {
            Client.Tick += SamplePrediction;
            _clientTickSubscribed = true;
        }

        Log.Info("GrappleTargets policy registered. Extended pulls require Grounding Hook unlocked.");
    }

    private void SampleAuthority(in TickInfo _)
    {
        Volatile.Write(ref _snapshot, null);
        if (!Capabilities.Is("kiln.players"))
        {
            _authority.DiscardRequests();
            return;
        }

        var unlocked = new HashSet<EntityId>();
        foreach (var player in Players.All)
        {
            if (!player.Entity.IsNone && GameTree.Query(player.Entity, GroundingHookNode) is { Unlocked: true })
                unlocked.Add(player.Entity);
        }

        Publish(_authority, Client.ServerWorldSession, unlocked);
    }

    private void SamplePrediction(in TickInfo _)
    {
        // A listen host has the same entity IDs in both worlds. Use its authoritative snapshot.
        if (!Client.IsRemote)
            return;

        Volatile.Write(ref _snapshot, null);
        var player = Client.LocalPlayer;
        if (!player.IsNone && Capabilities.Is(ClientSkills.Capability) && ClientSkills.Points?.Player == player &&
            ClientSkills.Find(GroundingHookNode) is { Unlocked: true })
            Publish(_prediction, Client.ClientWorldSession, [player]);
        else
            _prediction.DiscardRequests();
    }

    private void Publish(TargetSampler sampler, uint session, HashSet<EntityId> unlocked)
    {
        if (unlocked.Count == 0)
        {
            sampler.DiscardRequests();
            return;
        }

        var targets = sampler.Sample(session);
        Volatile.Write(ref _snapshot, new(unlocked, targets, sampler.Requests, Stopwatch.GetTimestamp()));
    }

    private GrappleDecision Decide(GrappleCandidate candidate) => Decide(candidate, Volatile.Read(ref _snapshot));

    internal static GrappleDecision Decide(GrappleCandidate candidate, TargetSnapshot? snapshot)
    {
        // Workers use the completed snapshot and pass candidate IDs to the next tick without touching the world.
        if (candidate.Original || !candidate.HasPullAnchor || candidate.FlyingEnemy != false || snapshot is null ||
            Stopwatch.GetElapsedTime(snapshot.Timestamp) > TimeSpan.FromMilliseconds(250) ||
            !snapshot.Unlocked.Contains(candidate.Player))
            return GrappleDecision.Original;

        snapshot.Requests.Observe(candidate.Target);
        return snapshot.Targets.Contains(candidate.Target) ? GrappleDecision.Accept : GrappleDecision.Original;
    }

    [Subscribe]
    private void OnServerStarted(ServerStartedEvent _) => ResetAuthority();

    [Subscribe]
    private void OnServerStopping(ServerStoppingEvent _) => ResetAuthority();

    private void ResetAuthority()
    {
        Volatile.Write(ref _snapshot, null);
        _authority.Reset();
    }

    public override void OnUnload()
    {
        if (_clientTickSubscribed)
            Client.Tick -= SamplePrediction;
        Context.Tick.Pre -= SampleAuthority;
        _subscription?.Dispose();
        Volatile.Write(ref _snapshot, null);
    }

    // The sets belong to this snapshot. The tick callbacks never change them after publication.
    internal sealed record TargetSnapshot(HashSet<EntityId> Unlocked, HashSet<EntityId> Targets,
        TargetRequests Requests, long Timestamp);

    internal sealed class TargetRequests
    {
        private Request? _head;

        public void Observe(EntityId target)
        {
            if (target.IsNone)
                return;

            var request = new Request(target);
            // A producer that races the tick's drain retries against the new head.
            do
            {
                request.Next = Volatile.Read(ref _head);
            }
            while (Interlocked.CompareExchange(ref _head, request, request.Next) != request.Next);
        }

        public Request? Drain() => Interlocked.Exchange(ref _head, null);

        internal sealed class Request(EntityId target)
        {
            public EntityId Target { get; } = target;
            public Request? Next { get; set; }
        }
    }

    private sealed class TargetSampler(WorldKind world)
    {
        private readonly Dictionary<Guid, bool> _enemyTemplates = new();
        private readonly HashSet<EntityId> _seen = new();
        private uint _session;

        public TargetRequests Requests { get; private set; } = new();

        public void Reset()
        {
            _enemyTemplates.Clear();
            DiscardRequests();
        }

        public void DiscardRequests()
        {
            // Workers still finishing the previous snapshot can only append to the old mailbox.
            Requests = new();
        }

        public HashSet<EntityId> Sample(uint session)
        {
            if (_session != session)
            {
                _session = session;
                Reset();
            }

            var targets = new HashSet<EntityId>();
            var request = Requests.Drain();
            if (request is null || !WorldConcurrent.IsAvailable)
                return targets;

            _seen.Clear();
            Span<byte> factionData = stackalloc byte[1];
            for (; request is not null; request = request.Next)
            {
                if (!_seen.Add(request.Target))
                    continue;

                var opened = WorldConcurrent.Open(request.Target, world);
                if (!opened.IsOk)
                    continue;
                var entity = opened.Value;

                // Hotfix #8's Faction component is one byte at offset zero. Check its width on every read.
                var faction = WorldConcurrent.ReadBytes(entity, "Faction", factionData);
                if (faction.Status != ReadStatus.Ok || faction.Written != factionData.Length)
                    continue;

                var side = (Faction)factionData[0];
                if ((side == Faction.Wildlife || (HostileFaction(side) && HasEnemyBehavior(entity))) &&
                    WorldConcurrent.ReadBytes(entity, "IsTame", Span<byte>.Empty).Status == ReadStatus.Absent)
                    targets.Add(entity.Id);
            }

            return targets;
        }

        private static bool HostileFaction(Faction faction) => faction is Faction.HitAll or Faction.Fogger or Faction.Vukah
            or Faction.Scavenger or Faction.WildBeast or Faction.HitOthers or Faction.Skeleton or Faction.Cyclops
            or Faction.Drak or Faction.Ancients;

        private bool HasEnemyBehavior(ConcurrentEntity entity)
        {
            // FlyingEnemy combines two native flags. Its false value does not prove this actor has enemy behavior.
            var template = WorldConcurrent.Template(entity);
            if (!template.IsOk)
                return false;
            if (_enemyTemplates.TryGetValue(template.Value, out var isEnemy))
                return isEnemy;
            var resource = ReflectedResources.Get(template.Value, "keen::ecs::TemplateResource");
            if (resource is null)
                return false;

            try
            {
                var count = resource.Count("components");
                for (var i = 0; i < count && !isEnemy; i++)
                    isEnemy = resource.VariantType($"components[{i}]")?.QualifiedName == "keen::ecs::Enemy01BehaviorState";
            }
            catch (Exception e) when (e is ArgumentException or InvalidDataException or KeyNotFoundException)
            {
                // This template cannot qualify when its authored components cannot be read.
                isEnemy = false;
            }
            _enemyTemplates.Add(template.Value, isEnemy);
            return isEnemy;
        }
    }
}
