// SPDX-License-Identifier: MIT
using Kiln;

namespace EmbervaleMinimap;

internal readonly record struct DungeonPickup(float X, float Y, float Z, bool Artifact)
{
    internal static DungeonPickup At(WorldPosition p, bool artifact) => new((float)p.X, (float)p.Y, (float)p.Z, artifact);
    internal bool InHallArea => X is >= 26 and < 1961 && Z is >= 7938 and < 10240 && Y is >= 47 and < 882;
    internal bool Matches(DungeonPickup other) => Artifact == other.Artifact &&
        Math.Abs(Y - other.Y) <= 1 && Square(X - other.X) + Square(Z - other.Z) <= 1;
    internal double DistanceSquared(WorldPosition p) => Square(X - p.X) + Square(Y - p.Y) + Square(Z - p.Z);
    private static double Square(double v) => v * v;
}

internal sealed record DungeonPickupRequest(ulong Sequence) : INetMessage<DungeonPickupRequest>
{
    public void Encode(NetWriter w) => w.UInt64(Sequence);
    public static DungeonPickupRequest Decode(ref NetReader r) => new(r.UInt64());
}

internal sealed record DungeonPickupReply(ulong Sequence, DungeonPickup[] Pickups) : INetMessage<DungeonPickupReply>
{
    internal const int MaxRows = 80;

    public void Encode(NetWriter w)
    {
        w.UInt64(Sequence).Byte((byte)Pickups.Length);
        foreach (var pickup in Pickups)
            w.Single(pickup.X).Single(pickup.Y).Single(pickup.Z).Byte(pickup.Artifact ? (byte)1 : (byte)0);
    }

    public static DungeonPickupReply Decode(ref NetReader r)
    {
        ulong sequence = r.UInt64();
        int count = r.Byte();
        if (count > MaxRows) throw new FormatException("Invalid dungeon pickup count.");
        var pickups = new DungeonPickup[count];
        for (int i = 0; i < count; i++)
        {
            float x = r.Single(), y = r.Single(), z = r.Single();
            byte kind = r.Byte();
            var pickup = new DungeonPickup(x, y, z, kind == 1);
            if (kind > 1 || !pickup.InHallArea) throw new FormatException("Invalid dungeon pickup placement.");
            pickups[i] = pickup;
        }
        return new(sequence, pickups);
    }
}

internal sealed class DungeonPickupRelay : IDisposable
{
    internal sealed class Collection(long at)
    {
        private long _lastOccupied = at;

        internal bool Update(long now, bool occupied)
        {
            if (occupied) _lastOccupied = now;
            return now - _lastOccupied >= ResetDelayMs;
        }
    }
    private sealed record Snapshot(uint Session, long At, DungeonPickup[] Pickups);
    private const int PollMs = 1000;
    // Keen's world reset requires players to be away. This radius approximates that vicinity.
    private const double ResetVicinity = 200;
    internal const long ResetDelayMs = 30 * 60 * 1000;
    private static readonly HashSet<Guid> Runes =
    [
        new("8a5999ac-18e2-4306-9d50-361f4efbfd62"), new("fd9c7afe-a358-41d6-8a75-fa59a473c62c")
    ];
    private static readonly HashSet<Guid> Artifacts =
    [
        new("3a6bfafd-96d5-4062-9bf9-0e60692f6c53"), new("cb29db1c-781b-43a0-a763-b48e1dcf6ab4"),
        new("e160e316-d8ca-4310-be1d-5cd44c2a55de"), new("2f295af9-0341-4f3b-b07e-4bbb527429fa"),
        new("8913b4df-3fc5-413d-bf20-b6e230755db0"), new("a1ca08e3-0ec5-4033-8794-684d0e243de1"),
        new("3b5a0392-b2ef-42d2-ba1d-ceaa92035d55"), new("bd3751cc-abdc-44a0-9f37-a2effbd195a1"),
        new("2680dcd5-1576-40d2-9ddc-4456484b566c")
    ];
    private readonly ModContext _context;
    private readonly bool _hasLocalClient;
    private readonly NetChannel? _net;
    private readonly Dictionary<DungeonPickup, Collection> _collected = [];
    private readonly Dictionary<int, long> _nextRequest = [];
    private readonly List<DungeonPickup> _expired = [];
    private IDisposable? _watch;
    private EventSubscription? _created, _destroyed;
    private uint _serverSession, _clientSession;
    private long _nextServer, _nextPoll, _retryWatch;
    private ulong _sequence, _accepted;
    private bool _localEnabled;
    private Snapshot? _snapshot;

    internal DungeonPickupRelay(ModContext context, bool hasLocalClient = false)
    {
        _context = context;
        _hasLocalClient = hasLocalClient;
        if (Network.Available)
            _net = Network.Channel("embervale-minimap:dungeon-pickups", "1", required: false, maxMessageBytes: 1100)
                .Register<DungeonPickupRequest>(OnRequest, NetDirection.ToServer)
                .Register<DungeonPickupReply>(OnReply, NetDirection.ToClient);
        _context.Tick.Post += OnTick;
    }

    internal void Poll(uint session, bool enabled, long now)
    {
        if (_clientSession != session || enabled != _localEnabled)
        {
            _clientSession = session;
            _localEnabled = enabled;
            _accepted = _sequence;
            _nextPoll = 0;
            Volatile.Write(ref _snapshot, null);
        }
        if (enabled && Client.IsRemote && _net is not null && now >= _nextPoll)
        {
            _nextPoll = now + PollMs;
            _net.SendToServer(new DungeonPickupRequest(++_sequence));
        }
    }

    internal DungeonPickup[] Latest(uint session, long now) =>
        Volatile.Read(ref _snapshot) is { } view && view.Session == session && now - view.At < 4 * PollMs
            ? view.Pickups : [];

    private void OnReply(DungeonPickupReply reply, NetContext context)
    {
        if (!context.Sender.IsServer || !Client.IsRemote || !_localEnabled ||
            Client.ClientWorldSession != _clientSession || reply.Sequence <= _accepted ||
            reply.Sequence > _sequence || _sequence - reply.Sequence >= 3) return;
        _accepted = reply.Sequence;
        Volatile.Write(ref _snapshot, new(_clientSession, Environment.TickCount64, reply.Pickups));
    }

    private void OnRequest(DungeonPickupRequest request, NetContext context)
    {
        if (context.Player.IsNone || !Players.Available) return;
        var player = Players.Connected.FirstOrDefault(p => p.InGame && p.Entity == context.Player);
        if (player?.Position is not { } position || !DungeonPickup.At(position, false).InHallArea) return;
        SyncServerSession();
        long now = Environment.TickCount64;
        int slot = player.Slot;
        if (_nextRequest.TryGetValue(slot, out long next) && now < next) return;
        _nextRequest[slot] = now + PollMs / 2;
        context.Reply(new DungeonPickupReply(request.Sequence, Near(position)));
    }

    private void OnTick(in TickInfo _)
    {
        long now = Environment.TickCount64;
        if (now < _nextServer || !Players.Available) return;
        _nextServer = now + PollMs;
        SyncServerSession();
        var players = Players.Connected.Where(p => p.InGame).ToArray();
        var positions = players.Select(p => p.Position).OfType<WorldPosition>().ToArray();
        if (positions.Any(p => DungeonPickup.At(p, false).InHallArea)) StartWatching(now);
        else StopWatching();

        // Refresh the fallback deadline while the area is occupied. Positive entity creation can clear it sooner.
        _expired.Clear();
        foreach (var (pickup, collection) in _collected)
        {
            bool occupied = players.Length != positions.Length ||
                positions.Any(p => pickup.DistanceSquared(p) <= ResetVicinity * ResetVicinity);
            if (collection.Update(now, occupied)) _expired.Add(pickup);
        }
        foreach (var pickup in _expired) _collected.Remove(pickup);

        if (_hasLocalClient && !Client.IsRemote && !Client.LocalPlayer.IsNone &&
            players.FirstOrDefault(p => p.Entity == Client.LocalPlayer)?.Position is { } local &&
            DungeonPickup.At(local, false).InHallArea)
            Volatile.Write(ref _snapshot, new(Client.ClientWorldSession, now, Near(local)));
    }

    private void SyncServerSession()
    {
        uint session = Client.ServerWorldSession;
        if (_serverSession == session) return;
        _serverSession = session;
        _collected.Clear();
        _nextRequest.Clear();
        _retryWatch = 0;
    }

    private void StartWatching(long now)
    {
        if (_watch is not null || now < _retryWatch) return;
        _retryWatch = now + 5000;
        try
        {
            // Kiln classifies the fixed rune templates as Other. Keep the lifecycle watch scoped to Hall occupancy.
            _watch = Gameplay.WatchEntities(EntityCategories.All);
            _created = Events.On<EntityJoinLevelEvent>(entry => OnLifecycle(entry, collected: false));
            _destroyed = Events.On<EntityLeaveLevelEvent>(entry => OnLifecycle(entry, collected: true));
        }
        catch (KilnUnavailableException) { StopWatching(); }
    }

    private void StopWatching()
    {
        _created?.Dispose();
        _destroyed?.Dispose();
        _watch?.Dispose();
        _created = _destroyed = null;
        _watch = null;
    }

    private void OnLifecycle(IEntityLifecycleEvent entry, bool collected)
    {
        if (entry.ByKiln || entry.Template is not { } template || entry.Position is not { } position) return;
        bool artifact = Artifacts.Contains(template);
        if (!artifact && !Runes.Contains(template)) return;
        var pickup = DungeonPickup.At(position, artifact);
        if (!pickup.InHallArea) return;
        SyncServerSession();
        if (!collected)
        {
            foreach (var previous in _collected.Keys.Where(pickup.Matches).ToArray())
                _collected.Remove(previous);
            return;
        }
        double reach = artifact ? 4 : 7;
        if (Players.Available && Players.Connected.Any(p => p.InGame && p.Position is { } at &&
            pickup.DistanceSquared(at) <= reach * reach))
            _collected[pickup] = new(Environment.TickCount64);
    }

    private DungeonPickup[] Near(WorldPosition position) => _collected.Keys
        .Where(p => p.DistanceSquared(position) <= 280 * 280)
        .OrderBy(p => p.DistanceSquared(position)).Take(DungeonPickupReply.MaxRows).ToArray();

    public void Dispose()
    {
        _context.Tick.Post -= OnTick;
        StopWatching();
        _net?.Dispose();
    }
}
