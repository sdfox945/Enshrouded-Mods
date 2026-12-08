// SPDX-License-Identifier: MIT
using Kiln;

namespace EmbervaleMinimap;

[Flags]
internal enum QuestMarkerKind : byte
{
    None = 0,
    Main = 1,
    Side = 2,
    Shared = Main | Side
}

internal sealed record QuestMarkerRequest(ulong Sequence) : INetMessage<QuestMarkerRequest>
{
    public void Encode(NetWriter writer) => writer.UInt64(Sequence);
    public static QuestMarkerRequest Decode(ref NetReader reader) => new(reader.UInt64());
}

internal sealed record QuestMarkerReply(ulong Sequence, Dictionary<uint, QuestMarkerKind> Markers)
    : INetMessage<QuestMarkerReply>
{
    public const int MaxMarkers = 512;

    public void Encode(NetWriter writer)
    {
        writer.UInt64(Sequence).UInt16((ushort)Markers.Count);
        foreach (var (id, kind) in Markers) writer.UInt32(id).Byte((byte)kind);
    }

    public static QuestMarkerReply Decode(ref NetReader reader)
    {
        ulong sequence = reader.UInt64();
        int count = reader.UInt16();
        if (count > MaxMarkers) throw new FormatException("Too many minimap quest markers.");
        var markers = new Dictionary<uint, QuestMarkerKind>(count);
        for (int i = 0; i < count; i++)
        {
            uint id = reader.UInt32();
            var kind = (QuestMarkerKind)reader.Byte();
            if (id == 0 || kind is < QuestMarkerKind.Main or > QuestMarkerKind.Shared || !markers.TryAdd(id, kind))
                throw new FormatException("Invalid minimap quest marker.");
        }
        return new(sequence, markers);
    }
}

internal sealed class QuestMarkers : IDisposable
{
    private const int PollMs = 3000;
    private sealed record Received(uint World, long Until, Dictionary<uint, QuestMarkerKind> Markers);
    private readonly ModContext _context;
    private readonly Func<bool>? _show;
    private readonly NetChannel? _channel;
    private readonly Dictionary<int, long> _requestTimes = [];
    private uint _serverWorld, _remoteWorld;
    private long _nextPoll, _nextHost;
    private ulong _sequence, _lastReply;
    private Received? _received;

    public QuestMarkers(ModContext context, Func<bool>? show = null)
    {
        _context = context;
        _show = show;
        if (Network.Available)
            _channel = Network.Channel("embervale-minimap:quest-markers", "1", required: false, maxMessageBytes: 4096)
                .Register<QuestMarkerRequest>(OnRequest, NetDirection.ToServer)
                .Register<QuestMarkerReply>(OnReply, NetDirection.ToClient);
        if (show is not null) _context.Tick.Post += HostTick;
    }

    public QuestMarkerKind Kind(uint world, uint markerId)
    {
        var snapshot = Volatile.Read(ref _received);
        return snapshot is not null && snapshot.World == world && Environment.TickCount64 < snapshot.Until
            ? snapshot.Markers.GetValueOrDefault(markerId) : QuestMarkerKind.None;
    }

    public void Poll(uint world)
    {
        if (_channel is null || !Client.IsRemote || _show?.Invoke() != true) return;
        if (_remoteWorld != world)
        {
            _remoteWorld = world;
            _lastReply = _sequence;
            _nextPoll = 0;
        }
        long now = Environment.TickCount64;
        if (now < _nextPoll) return;
        _nextPoll = now + PollMs;
        _channel.SendToServer(new QuestMarkerRequest(++_sequence));
    }

    private void HostTick(in TickInfo _)
    {
        if (!Client.IsHosting || !Client.InGame || Client.LocalPlayer.IsNone || _show?.Invoke() != true) return;
        long now = Environment.TickCount64;
        var world = Client.ClientWorldSession;
        if (_received?.World == world && now < _nextHost) return;
        _nextHost = now + PollMs;
        Publish(world, Read(Client.LocalPlayer));
    }

    private void OnRequest(QuestMarkerRequest request, NetContext context)
    {
        if (_serverWorld != Client.ServerWorldSession)
        {
            _serverWorld = Client.ServerWorldSession;
            _requestTimes.Clear();
        }
        if (context.Player.IsNone || !Players.Available) return;
        var player = Players.Connected.FirstOrDefault(p => p.Entity == context.Player && p.InGame);
        if (player is null) return;
        long now = Environment.TickCount64;
        if (now < _requestTimes.GetValueOrDefault(player.Slot)) return;
        _requestTimes[player.Slot] = now + PollMs - 500;
        context.Reply(new QuestMarkerReply(request.Sequence, Read(player.Entity)));
    }

    private void OnReply(QuestMarkerReply reply, NetContext context)
    {
        if (!context.Sender.IsServer || !Client.IsRemote || _remoteWorld != Client.ClientWorldSession ||
            reply.Sequence <= _lastReply || reply.Sequence > _sequence || _sequence - reply.Sequence >= 2) return;
        _lastReply = reply.Sequence;
        Publish(_remoteWorld, reply.Markers);
    }

    private void Publish(uint world, Dictionary<uint, QuestMarkerKind> markers) =>
        Volatile.Write(ref _received, new(world, Environment.TickCount64 + 3 * PollMs, markers));

    private static Dictionary<uint, QuestMarkerKind> Read(EntityId player)
    {
        if (!Knowledge.Available || !Capabilities.Is("quests.journal")) return [];
        try
        {
            return Collect(Journal.Quests(), id => Knowledge.Get(player, id)?.IsSet == true,
                query => Knowledge.TryQuery(player, query));
        }
        catch (KilnUnavailableException) { return []; }
    }

    internal static Dictionary<uint, QuestMarkerKind> Collect(IEnumerable<JournalQuest> quests,
        Func<uint, bool> rewarded, Func<KnowledgeQuery, bool?> evaluate)
    {
        var active = new Dictionary<uint, QuestMarkerKind>();
        foreach (var quest in quests)
        {
            if (!quest.Steps.Any(step => step.MapMarkerTag != 0) || rewarded(quest.EntryId)) continue;
            var completion = quest.Steps[^1].Done;
            if (!completion.IsEmpty && evaluate(completion) == true) continue;

            var kind = quest.IsMain ? QuestMarkerKind.Main : QuestMarkerKind.Side;
            foreach (var step in quest.Steps)
            {
                if (step.MapMarkerTag == 0 || step.Visible.IsEmpty || step.Done.IsEmpty ||
                    evaluate(step.Visible) != true || evaluate(step.Done) != false)
                    continue;
                active[step.MapMarkerTag] = active.GetValueOrDefault(step.MapMarkerTag) | kind;
                if (active.Count >= QuestMarkerReply.MaxMarkers) return active;
            }
        }
        return active;
    }

    public void Dispose()
    {
        if (_show is not null) _context.Tick.Post -= HostTick;
        _channel?.Dispose();
    }
}
