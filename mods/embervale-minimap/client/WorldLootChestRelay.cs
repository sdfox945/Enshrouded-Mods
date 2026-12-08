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
    private readonly ModContext _context;
    private readonly Func<int>? _localRange;
    private readonly NetChannel? _net;
    private readonly Dictionary<int, long> _nextRequestBySlot = [];
    private uint _serverSession, _remoteSession, _hostSession;
    private ulong _sequence, _lastReply;
    private long _nextPoll, _nextHost;
    private int _remoteRange, _hostRange;
    private Received? _received;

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

    private static WorldLootChest[] ReadLooted(WorldPosition position, int range)
    {
        // PlacesReady starts the index without blocking the world tick on its initial build.
        if (!World.Available || !Spawn.Available || !WorldProgress.PlacesReady) return [];
        try
        {
            var result = new List<WorldLootChest>();
            foreach (var row in WorldProgress.Chests(position, range))
            {
                if (row.Looted != true) continue;
                var chest = new WorldLootChest(new((float)row.Position.X, (float)row.Position.Z),
                    (float)row.Position.Y, WorldLootChest.FromTemplate(row.Template));
                if (!chest.Valid) continue;
                result.Add(chest);
                if (result.Count == ChestStatusReply.MaxRows) break;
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
