// SPDX-License-Identifier: MIT
using Kiln;

namespace EmbervaleMinimap;

[Flags]
internal enum AnimalMarkerKind : byte
{
    None = 0,
    Pet = 1,
    Tameable = 2
}

// Values are also the one-based tile indices in animal-species.rgba.
internal enum AnimalSpecies : byte
{
    Unknown = 0, Cat = 1, Dog = 2, Goat = 3, Bunny = 4, Catdeer = 5,
    Yak = 6, Turkey = 7, Capybara = 8, SandDigger = 9, Panda = 10
}

internal readonly record struct AnimalMarker(MapPoint Point, string Name, AnimalMarkerKind Kind,
    AnimalSpecies Species = AnimalSpecies.Unknown)
{
    internal static AnimalSpecies Identify(string? template)
    {
        if (string.IsNullOrEmpty(template)) return AnimalSpecies.Unknown;
        if (template.Contains("_Bird_Desert_", StringComparison.OrdinalIgnoreCase)) return AnimalSpecies.Turkey;
        foreach (string token in template.Split('_'))
            if (char.IsAsciiLetter(token.FirstOrDefault()) && Enum.TryParse<AnimalSpecies>(token, true, out var species)
                && species != AnimalSpecies.Unknown) return species;
        return AnimalSpecies.Unknown;
    }

    internal static bool Enabled(ushort mask, AnimalSpecies species) =>
        species == AnimalSpecies.Unknown || (mask & (1 << (int)species)) != 0;
}

internal sealed record SpeciesRequest(AnimalMarkerRequest Request, ushort Mask) : INetMessage<SpeciesRequest>
{
    public void Encode(NetWriter w)
    {
        Request.Encode(w);
        w.UInt16(Mask);
    }

    public static SpeciesRequest Decode(ref NetReader r) => new(AnimalMarkerRequest.Decode(ref r), r.UInt16());
}

internal sealed record SpeciesReply(AnimalMarkerReply Reply) : INetMessage<SpeciesReply>
{
    public void Encode(NetWriter w)
    {
        Reply.Encode(w);
        foreach (var marker in Reply.Markers) w.Byte((byte)marker.Species);
    }

    public static SpeciesReply Decode(ref NetReader r)
    {
        var reply = AnimalMarkerReply.Decode(ref r);
        for (int i = 0; i < reply.Markers.Length; i++)
        {
            var species = (AnimalSpecies)r.Byte();
            reply.Markers[i] = reply.Markers[i] with
            {
                Species = Enum.IsDefined(species) ? species : AnimalSpecies.Unknown
            };
        }
        return new(reply);
    }
}

internal sealed record AnimalMarkerRequest(ulong Sequence, AnimalMarkerKind Kinds) : INetMessage<AnimalMarkerRequest>
{
    public void Encode(NetWriter w) => w.UInt64(Sequence).Byte((byte)Kinds);

    public static AnimalMarkerRequest Decode(ref NetReader r)
    {
        ulong sequence = r.UInt64();
        var kinds = (AnimalMarkerKind)r.Byte();
        if (kinds == AnimalMarkerKind.None || (kinds & ~(AnimalMarkerKind.Pet | AnimalMarkerKind.Tameable)) != 0)
            throw new FormatException("Invalid minimap animal categories.");
        return new(sequence, kinds);
    }
}

internal sealed record AnimalMarkerReply(ulong Sequence, AnimalMarker[] Markers) : INetMessage<AnimalMarkerReply>
{
    internal const int MaxPerKind = 10;

    public void Encode(NetWriter w)
    {
        w.UInt64(Sequence).Byte((byte)Markers.Length);
        foreach (var marker in Markers)
        {
            marker.Point.Encode(w);
            w.Byte((byte)marker.Kind).String(marker.Name);
        }
    }

    public static AnimalMarkerReply Decode(ref NetReader r)
    {
        ulong sequence = r.UInt64();
        int count = r.Byte();
        if (count > 2 * MaxPerKind) throw new FormatException("Too many minimap animal markers.");
        var markers = new AnimalMarker[count];
        for (int i = 0; i < count; i++)
        {
            var point = MapPoint.Decode(ref r);
            var kind = (AnimalMarkerKind)r.Byte();
            if (kind is not (AnimalMarkerKind.Pet or AnimalMarkerKind.Tameable))
                throw new FormatException("Invalid minimap animal marker.");
            markers[i] = new(point, MinimapRoster.SafeName(r.String(128)), kind);
        }
        return new(sequence, markers);
    }
}

internal sealed class AnimalMarkerRelay : IDisposable
{
    private sealed record Pending(ulong Sequence, AnimalMarkerKind Kinds, NetContext? Reply, long At, ushort? Mask);
    private sealed record Snapshot(uint Session, long At, AnimalMarker[] Markers);
    private readonly record struct Scan(ReadStatus Status, ConcurrentEntity[] Entities);

    private sealed class CandidateCache(string component)
    {
        private const int RefreshMs = 3000;
        private IReadOnlyList<EntityId> _fallback = [];
        private long _nextRefresh;
        private long _nextLog;

        internal string Component => component;

        internal void Reset()
        {
            _fallback = [];
            _nextRefresh = _nextLog = 0;
        }

        internal EntityId[] Resolve(Scan scan, WorldPosition origin, long now, out bool fallback)
        {
            var live = scan.Entities.Where(entity => WorldConcurrent.Validate(entity) == ReadStatus.Ok)
                .Select(entity => entity.Id).ToArray();
            fallback = live.Length == 0;
            if (!fallback) return live;

            // Share one authoritative component lookup across requesters when the concurrent view is empty or unstable.
            // The cached IDs are filtered again against the recipient's live position and re-read before display.
            if (now >= _nextRefresh)
            {
                _nextRefresh = now + RefreshMs;
                _fallback = World.Find(component);
            }
            return Nearby.Within(_fallback, origin, Range).Take(40).ToArray();
        }

        internal void Report(AnimalMarkerKind kind, Scan scan, int nearby, int accepted, bool fallback, long now, Action<string> log)
        {
            if (now < _nextLog) return;
            _nextLog = now + 15_000;
            log($"Minimap animal scan {kind}: {scan.Status}, {scan.Entities.Length} concurrent, " +
                $"{nearby} nearby{(fallback ? " (authoritative fallback)" : "")}, {accepted} eligible.");
        }
    }
    private const int PollMs = 1250;
    private const int LifetimeMs = 5000;
    internal const int Range = 85;
    private readonly ModContext _context;
    private readonly Action<string> _log;
    private readonly bool _hasLocalClient;
    private readonly NetChannel? _net;
    private readonly NetChannel? _speciesNet;
    private ushort _requestedMask;
    private int _localMask;
    private readonly Dictionary<EntityId, Pending> _pending = [];
    private readonly Dictionary<int, long> _nextRequest = [];
    private readonly CandidateCache _pets = new("DynamicAnimal"), _wildlife = new("DynamicWildlife");
    private uint _world;
    private long _nextScan, _nextLocal, _nextPoll;
    private long _nextClientReport;
    private int _running, _localKinds;
    private AnimalMarkerKind _loggedAvailable, _loggedUnavailable;
    private AnimalMarkerKind _requested;
    private uint _session;
    private ulong _sequence, _accepted;
    private Snapshot? _snapshot;

    internal AnimalMarkerRelay(ModContext context, Action<string> log, bool hasLocalClient = false)
    {
        _context = context;
        _log = log;
        _hasLocalClient = hasLocalClient;
        if (Network.Available)
        {
            _net = Network.Channel("embervale-minimap:animals", "1", required: false, maxMessageBytes: 3072)
                .Register<AnimalMarkerRequest>((request, ctx) => OnRequest(request, ctx, null), NetDirection.ToServer)
                .Register<AnimalMarkerReply>(OnReply, NetDirection.ToClient);
            _speciesNet = Network.Channel("embervale-minimap:animal-species", "1", required: false, maxMessageBytes: 3072)
                .Register<SpeciesRequest>((request, ctx) => OnRequest(request.Request, ctx, request.Mask), NetDirection.ToServer)
                .Register<SpeciesReply>((reply, ctx) => OnReply(reply.Reply, ctx), NetDirection.ToClient);
        }
        _context.Tick.Post += OnTick;
    }

    internal void Poll(uint session, AnimalMarkerKind kinds, ushort mask, long now)
    {
        Volatile.Write(ref _localMask, mask);
        Volatile.Write(ref _localKinds, (int)kinds);
        if (session != _session || kinds != _requested || mask != _requestedMask)
        {
            _requestedMask = mask;
            _session = session;
            _requested = kinds;
            _accepted = _sequence;
            _nextPoll = 0;
            _nextClientReport = 0;
            Volatile.Write(ref _snapshot, null);
        }
        if (kinds == AnimalMarkerKind.None || !Client.IsRemote || _net is null || now < _nextPoll) return;
        _nextPoll = now + PollMs;
        var request = new AnimalMarkerRequest(++_sequence, kinds);
        if (_speciesNet is { ReachesServer: true } && _speciesNet.SendToServer(new SpeciesRequest(request, mask))) return;
        _net.SendToServer(request);
    }

    internal AnimalMarker[] Visible(uint session, long now, Func<AnimalMarker, bool> hasExploredTerrain)
    {
        var snapshot = Volatile.Read(ref _snapshot);
        bool fresh = snapshot is not null && snapshot.Session == session && now - snapshot.At < LifetimeMs;
        var received = fresh ? snapshot!.Markers : [];
        var visible = received.Where(hasExploredTerrain).ToArray();
        if (now >= _nextClientReport)
        {
            _nextClientReport = now + 15_000;
            if (fresh)
                _log($"Minimap animal markers: {received.Count(m => m.Kind == AnimalMarkerKind.Pet)} pets, " +
                    $"{received.Count(m => m.Kind == AnimalMarkerKind.Tameable)} tameable; {visible.Length} on explored terrain.");
            else
                _log("Minimap animal markers: waiting for an animal snapshot.");
        }
        return visible;
    }

    private void OnReply(AnimalMarkerReply reply, NetContext context)
    {
        if (!context.Sender.IsServer || !Client.IsRemote || Client.ClientWorldSession != _session ||
            _requested == AnimalMarkerKind.None || reply.Sequence <= _accepted || reply.Sequence > _sequence ||
            _sequence - reply.Sequence >= 3) return;
        _accepted = reply.Sequence;
        Volatile.Write(ref _snapshot, new(_session, Environment.TickCount64, reply.Markers));
    }

    private void OnRequest(AnimalMarkerRequest request, NetContext context, ushort? mask)
    {
        if (context.Player.IsNone || !Players.Available) return;
        var player = Players.Connected.FirstOrDefault(p => p.InGame && p.Entity == context.Player);
        if (player?.Position is null) return;
        ResetServerSession();
        long now = Environment.TickCount64;
        if (now < _nextRequest.GetValueOrDefault(player.Slot)) return;
        _nextRequest[player.Slot] = now + PollMs / 2;
        _pending[player.Entity] = new(request.Sequence, request.Kinds, context, now, mask);
    }

    private void OnTick(in TickInfo _)
    {
        var localKinds = (AnimalMarkerKind)Volatile.Read(ref _localKinds);
        bool host = _hasLocalClient && localKinds != AnimalMarkerKind.None && !Client.IsRemote;
        if (!host && _pending.Count == 0) return;
        long now = Environment.TickCount64;
        if (!Players.Available) return;
        ResetServerSession();
        EntityId local = host ? Client.LocalPlayer : default;
        if (!local.IsNone && now >= _nextLocal)
        {
            _nextLocal = now + PollMs;
            _pending[local] = new(0, localKinds, null, now, (ushort)Volatile.Read(ref _localMask));
        }
        if (_pending.Count == 0 || now < _nextScan || Volatile.Read(ref _running) != 0 ||
            !Capabilities.Is("tasks.pool")) return;
        var (entity, request) = _pending.First();
        _pending.Remove(entity);
        if (now - request.At >= LifetimeMs || request.Reply is null && entity != local) return;
        var player = Players.Connected.FirstOrDefault(p => p.InGame && p.Entity == entity);
        if (player?.Position is not { } origin || !WorldConcurrent.IsPresent(WorldKind.Server)) return;
        _nextScan = now + 150;
        uint session = _world, clientSession = request.Reply is null ? Client.ClientWorldSession : 0;
        var handle = player.Handle;
        AnimalMarkerKind available = AnimalMarkerKind.None;
        if ((request.Kinds & AnimalMarkerKind.Pet) != 0 && Animals.CanRead) available |= AnimalMarkerKind.Pet;
        if ((request.Kinds & AnimalMarkerKind.Tameable) != 0 && NativeTaming.Available) available |= AnimalMarkerKind.Tameable;
        ReportCapabilities(request.Kinds, available);
        Volatile.Write(ref _running, 1);
        try
        {
            _context.Tasks.Run("Find nearby minimap animals", async task =>
            {
                try
                {
                    // The spatial walks run outside the server tick. Only nearby candidates reach gameplay API reads.
                    var pets = (available & AnimalMarkerKind.Pet) != 0 ? Find(origin, _pets.Component) : default;
                    var wildlife = (available & AnimalMarkerKind.Tameable) != 0 ? Find(origin, _wildlife.Component) : default;
                    await task.OnTick(WorldKind.Server, () =>
                    {
                        if (Client.ServerWorldSession != session || !Players.Available ||
                            !Players.Connected.Any(p => p.Entity == entity && p.Handle == handle && p.InGame))
                            return false;
                        if (request.Reply is null && (Client.ClientWorldSession != clientSession ||
                            request.Kinds != (AnimalMarkerKind)Volatile.Read(ref _localKinds) ||
                            request.Mask != Volatile.Read(ref _localMask))) return false;
                        long sampledAt = Environment.TickCount64;
                        ushort mask = request.Mask ?? ushort.MaxValue;
                        var placed = (available & AnimalMarkerKind.Pet) != 0
                            ? Read(_pets, pets, origin, AnimalMarkerKind.Pet, sampledAt, mask) : [];
                        var wild = (available & AnimalMarkerKind.Tameable) != 0
                            ? Read(_wildlife, wildlife, origin, AnimalMarkerKind.Tameable, sampledAt, mask) : [];
                        AnimalMarker[] markers = [.. placed, .. wild];
                        if (request.Reply is { } reply)
                        {
                            var message = new AnimalMarkerReply(request.Sequence, markers);
                            return request.Mask.HasValue ? reply.Reply(new SpeciesReply(message)) : reply.Reply(message);
                        }
                        Volatile.Write(ref _snapshot, new(clientSession, Environment.TickCount64, markers));
                        return true;
                    });
                }
                catch (KilnUnavailableException) { }
                finally { Volatile.Write(ref _running, 0); }
            });
        }
        catch (KilnUnavailableException) { Volatile.Write(ref _running, 0); }
    }

    private void ResetServerSession()
    {
        uint world = Client.ServerWorldSession;
        if (world == _world) return;
        _world = world;
        _pending.Clear();
        _nextRequest.Clear();
        _nextLocal = _nextScan = 0;
        _loggedAvailable = _loggedUnavailable = AnimalMarkerKind.None;
        _pets.Reset();
        _wildlife.Reset();
    }

    private void ReportCapabilities(AnimalMarkerKind requested, AnimalMarkerKind available)
    {
        AnimalMarkerKind missing = requested & ~available;
        if ((available & ~_loggedAvailable) != 0) _log($"Minimap animal reads available: {available}.");
        if ((missing & ~_loggedUnavailable) != 0) _log($"Minimap animal reads unavailable: {missing}.");
        _loggedAvailable |= available;
        _loggedUnavailable |= missing;
    }

    private static Scan Find(WorldPosition origin, string component)
    {
        var query = new EntityQuery(WorldKind.Server, component) { Center = origin, Radius = Range };
        var buffer = new ConcurrentEntity[64];
        var read = WorldConcurrent.Query(query, buffer);
        if (read.Status == ReadStatus.TooSmall && read.Required <= 256)
        {
            buffer = new ConcurrentEntity[read.Required];
            read = WorldConcurrent.Query(query, buffer);
        }
        return new(read.Status, read.Status == ReadStatus.Ok ? buffer[..read.Count] : []);
    }

    private AnimalMarker[] Read(CandidateCache cache, Scan scan, WorldPosition origin, AnimalMarkerKind kind, long now, ushort mask)
    {
        try
        {
            var ids = cache.Resolve(scan, origin, now, out bool fallback);
            var markers = ReadNearby(ids, origin, kind).Where(m => AnimalMarker.Enabled(mask, m.Species))
                .Take(AnimalMarkerReply.MaxPerKind).ToArray();
            cache.Report(kind, scan, ids.Length, markers.Length, fallback, now, _log);
            return markers;
        }
        catch (KilnUnavailableException)
        {
            cache.Report(kind, scan, 0, 0, false, now, _log);
            return [];
        }
    }

    private static IEnumerable<AnimalMarker> ReadNearby(EntityId[] animals, WorldPosition origin, AnimalMarkerKind kind)
    {
        var nearby = animals
            .Select(animal => (Id: animal, Position: World.Position(animal)))
            .Where(animal => animal.Position.HasValue)
            .Select(animal => (animal.Id, Position: animal.Position!.Value))
            .Select(animal => (animal.Id, animal.Position, Distance: DistanceSquared(animal.Position, origin)))
            .Where(animal => animal.Distance <= Range * Range)
            .OrderBy(animal => animal.Distance).Take(40);
        foreach (var (id, position, _) in nearby)
        {
            var point = new MapPoint((float)position.X, (float)position.Z);
            if (!point.Valid) continue;
            string label;
            AnimalSpecies species;
            if (kind == AnimalMarkerKind.Pet)
            {
                if (Animals.Find(id) is not { IsPet: true } pet) continue;
                label = pet.DisplayName;
                species = AnimalMarker.Identify(pet.KindName);
                if (species == AnimalSpecies.Unknown) species = AnimalMarker.Identify(pet.TemplateName);
            }
            else
            {
                if (NativeTaming.Read(id) is not { Tameable: true, Phase: NativeTamingPhase.Wild or
                    NativeTamingPhase.PursuingBait or NativeTamingPhase.EatingBait }) continue;
                var live = Spawn.Available ? Spawn.Inspect(id) : null;
                species = AnimalMarker.Identify(live?.TemplateName);
                label = live?.Template is { } template
                    ? Spawn.Template(template)?.DisplayName ?? "Tameable Animal" : "Tameable Animal";
            }
            string safe = MinimapRoster.SafeName(label);
            yield return new(point, safe.Length != 0 ? safe : kind == AnimalMarkerKind.Pet ? "Pet" : "Tameable Animal", kind, species);
        }
    }

    private static double DistanceSquared(WorldPosition a, WorldPosition b)
    {
        double x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z;
        return x * x + y * y + z * z;
    }

    public void Dispose()
    {
        _context.Tick.Post -= OnTick;
        _net?.Dispose();
        _speciesNet?.Dispose();
    }
}
