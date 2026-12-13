// SPDX-License-Identifier: MIT
using Kiln;

namespace EmbervaleMinimap;

internal sealed record ChestStatusRequest(ulong Sequence, ushort Range) : INetMessage<ChestStatusRequest>
{
    public void Encode(NetWriter w) => w.UInt64(Sequence).UInt16(Range);

    public static ChestStatusRequest Decode(ref NetReader r)
    {
        var request = new ChestStatusRequest(r.UInt64(), r.UInt16());
        if (request.Range is < WorldLootChest.MinimumRange or > WorldLootChest.MaximumRange)
            throw new FormatException("Invalid world loot chest range.");
        return request;
    }
}

internal sealed record ChestStatusReply(ulong Sequence, WorldLootChest[] Looted) : INetMessage<ChestStatusReply>
{
    public const int MaxRows = 128;

    public void Encode(NetWriter w)
    {
        w.UInt64(Sequence).Byte((byte)Looted.Length);
        foreach (var chest in Looted)
        {
            chest.Point.Encode(w);
            w.Single(chest.Height).Byte((byte)chest.Kind);
        }
    }

    public static ChestStatusReply Decode(ref NetReader r)
    {
        ulong sequence = r.UInt64();
        int count = r.Byte();
        if (count > MaxRows) throw new FormatException("Invalid world loot chest count.");
        var looted = new WorldLootChest[count];
        for (int i = 0; i < count; i++)
        {
            var chest = new WorldLootChest(MapPoint.Decode(ref r), r.Single(), (ChestKind)r.Byte());
            if (!chest.Valid) throw new FormatException("Invalid world loot chest placement.");
            looted[i] = chest;
        }
        return new(sequence, looted);
    }
}

internal sealed class WorldLootChestRelay : IDisposable
{
    private sealed record Received(uint Session, long At, WorldLootChest[] Looted);
    private const int PollMs = 2000;
    private const int ReplyLifetimeMs = 6500;
    private const int SnapshotMs = 1000;
    private readonly record struct InventoryEmptyState(byte ToggleVfx, byte IsEmpty);
    private readonly ModContext _context;
    private readonly Func<int>? _localRange;
    private readonly NetChannel? _net;
    private readonly Dictionary<int, long> _nextRequestBySlot = [];
    private uint _serverSession, _remoteSession, _hostSession;
    private ulong _sequence, _lastReply;
    private long _nextPoll, _nextHost;
    private int _remoteRange, _hostRange;
    private Received? _received;
    private WorldLootChest[] _loadedLooted = [];
    private uint _snapshotWorld;
    private long _nextSnapshot;

    public WorldLootChestRelay(ModContext context, Func<int>? localRange = null)
    {
        _context = context;
        _localRange = localRange;
        if (Network.Available)
            _net = Network.Channel("embervale-minimap:chest-status", "1", required: false, maxMessageBytes: 2048)
                .Register<ChestStatusRequest>(OnRequest, NetDirection.ToServer)
                .Register<ChestStatusReply>(OnReply, NetDirection.ToClient);
        if (_localRange is not null) _context.Tick.Post += HostTick;
    }

    public WorldLootChest[] Latest(uint session)
    {
        var current = Volatile.Read(ref _received);
        return current is not null && current.Session == session && Environment.TickCount64 - current.At < ReplyLifetimeMs
            ? current.Looted : [];
    }

    public void Poll(uint session)
    {
        if (_net is null || _localRange is null || !Client.IsRemote) return;
        int range = _localRange();
        if (session != _remoteSession || range != _remoteRange)
        {
            _remoteSession = session;
            _remoteRange = range;
            _lastReply = _sequence;
            _nextPoll = 0;
            Volatile.Write(ref _received, null);
        }
        long now = Environment.TickCount64;
        if (range == 0 || now < _nextPoll) return;
        _nextPoll = now + PollMs;
        _net.SendToServer(new ChestStatusRequest(++_sequence, (ushort)range));
    }

    private void OnReply(ChestStatusReply reply, NetContext context)
    {
        if (!context.Sender.IsServer || !Client.IsRemote || _remoteRange == 0 ||
            _remoteSession != Client.ClientWorldSession || reply.Sequence <= _lastReply ||
            reply.Sequence > _sequence || _sequence - reply.Sequence >= 3) return;
        _lastReply = reply.Sequence;
        Publish(_remoteSession, reply.Looted);
    }

    private void OnRequest(ChestStatusRequest request, NetContext context)
    {
        if (_serverSession != Client.ServerWorldSession)
        {
            _serverSession = Client.ServerWorldSession;
            _nextRequestBySlot.Clear();
        }
        if (context.Player.IsNone || !Players.Available) return;
        var player = Players.Connected.FirstOrDefault(p => p.Entity == context.Player && p.InGame);
        if (player?.Position is not { } position) return;
        long now = Environment.TickCount64;
        if (now < _nextRequestBySlot.GetValueOrDefault(player.Slot)) return;
        _nextRequestBySlot[player.Slot] = now + 1500;
        context.Reply(new ChestStatusReply(request.Sequence, ReadLooted(position, request.Range)));
    }

    private void HostTick(in TickInfo _)
    {
        if (!Client.IsHosting || Client.LocalPlayer.IsNone || !Players.Available) return;
        int range = _localRange!();
        uint session = Client.ClientWorldSession;
        if (_hostSession != session || _hostRange != range)
        {
            _hostSession = session;
            _hostRange = range;
            _nextHost = 0;
            Volatile.Write(ref _received, null);
        }
        long now = Environment.TickCount64;
        if (range == 0 || now < _nextHost) return;
        _nextHost = now + PollMs;
        var player = Players.Connected.FirstOrDefault(p => p.Entity == Client.LocalPlayer && p.InGame);
        if (player?.Position is { } position) Publish(session, ReadLooted(position, range));
    }

    private void Publish(uint session, WorldLootChest[] looted) =>
        Volatile.Write(ref _received, new(session, Environment.TickCount64, looted));

    private WorldLootChest[] ReadLooted(WorldPosition position, int range)
    {
        var now = Environment.TickCount64;
        uint world = Client.ServerWorldSession;
        if (_snapshotWorld != world || now >= _nextSnapshot)
        {
            _snapshotWorld = world;
            _nextSnapshot = now + SnapshotMs;
            _loadedLooted = ScanLoadedLooted();
        }
        return WithinRange(_loadedLooted, position, range);
    }

    internal static WorldLootChest[] WithinRange(WorldLootChest[] chests, WorldPosition position, int range)
    {
        float x = (float)position.X, z = (float)position.Z;
        return chests.Where(chest => chest.DistanceSquared(x, z) <= range * range)
            .OrderBy(chest => chest.DistanceSquared(x, z)).Take(ChestStatusReply.MaxRows).ToArray();
    }

    private static WorldLootChest[] ScanLoadedLooted()
    {
        if (!World.Available || !Spawn.Available) return [];
        try
        {
            var result = new List<WorldLootChest>();
            // One on-demand pass shared by all requesters. Read live ECS data only:
            // WorldProgress.Chests can open cold KFC chunks and locate entities per placement.
            foreach (var entity in World.Find("RandomLootContainer"))
            {
                if (!World.TryRead<uint>(entity, "RandomLootContainer", out var version) || version == 0 ||
                    !World.TryRead<InventoryEmptyState>(entity, "InventoryEmptyState", out var empty) || empty.IsEmpty == 0 ||
                    Spawn.Inspect(entity) is not { TemplateName: { } name } live) continue;
                var chest = new WorldLootChest(new((float)live.Position.X, (float)live.Position.Z),
                    (float)live.Position.Y, WorldLootChest.FromTemplate(name));
                if (!chest.Valid) continue;
                result.Add(chest);
            }
            return result.ToArray();
        }
        catch (KilnUnavailableException) { return []; }
    }

    public void Dispose()
    {
        if (_localRange is not null) _context.Tick.Post -= HostTick;
        _net?.Dispose();
    }
}
