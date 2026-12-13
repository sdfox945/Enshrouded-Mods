// SPDX-License-Identifier: MIT
using Kiln;

namespace EmbervaleMinimap;

internal readonly record struct ExplorationDisc(ushort Column, ushort Row, ushort Radius)
{
    public const int Side = 1280;
    public const int TexelMetres = 8;
    public const int WorldMetres = Side * TexelMetres;
    public const int MaxRadius = 512;

    public WorldPosition Center => new((Column + 0.5) * TexelMetres, 0, WorldMetres - (Row + 0.5) * TexelMetres);
    public bool Valid => Column < Side && Row < Side && Radius is > 0 and <= MaxRadius;

    public bool Near(WorldPosition player)
    {
        const int maxOffset = 96; // Allow for position replication and normal movement.
        var center = Center;
        double x = center.X - player.X, z = center.Z - player.Z;
        return Valid && x * x + z * z <= maxOffset * maxOffset;
    }

    public void Encode(NetWriter writer)
    {
        writer.UInt16(Column);
        writer.UInt16(Row);
        writer.UInt16(Radius);
    }

    public static ExplorationDisc Decode(ref NetReader reader)
    {
        var area = new ExplorationDisc(reader.UInt16(), reader.UInt16(), reader.UInt16());
        return area.Valid ? area : throw new FormatException("Invalid shared exploration area.");
    }
}

internal sealed record ExplorationOffer(uint Token, bool Enabled, ExplorationDisc? Area = null)
    : INetMessage<ExplorationOffer>
{
    public void Encode(NetWriter writer)
    {
        writer.UInt32(Token);
        writer.Bool(Enabled);
        writer.Bool(Area.HasValue);
        if (Area is { } area) area.Encode(writer);
    }

    public static ExplorationOffer Decode(ref NetReader reader)
    {
        uint token = reader.UInt32();
        bool enabled = reader.Bool(), hasArea = reader.Bool();
        if (token == 0 || hasArea && !enabled) throw new FormatException("Invalid exploration sharing opt-in.");
        return new(token, enabled, hasArea ? ExplorationDisc.Decode(ref reader) : null);
    }
}

internal sealed record ExplorationUpdate(uint Token, ExplorationDisc Area) : INetMessage<ExplorationUpdate>
{
    public void Encode(NetWriter writer)
    {
        writer.UInt32(Token);
        Area.Encode(writer);
    }

    public static ExplorationUpdate Decode(ref NetReader reader)
    {
        uint token = reader.UInt32();
        if (token == 0) throw new FormatException("Invalid shared exploration recipient.");
        return new(token, ExplorationDisc.Decode(ref reader));
    }
}

internal sealed class ExplorationRelay : IDisposable
{
    private sealed record Subscription(NetPeer? Peer, uint Token, long Expires, long NextArea);
    private sealed record HostOffer(uint World, ExplorationOffer Offer);
    private const string Channel = "embervale-minimap:exploration";
    private const int LeaseMs = 3000;
    private const int MinAreaIntervalMs = 500;
    private readonly ModContext _context;
    private readonly NetChannel _network;
    private readonly Action<ExplorationUpdate>? _receive;
    private readonly Dictionary<EntityId, Subscription> _subscriptions = [];
    private HostOffer? _localOffer;
    private uint _world;
    private long _nextPrune;

    public ExplorationRelay(ModContext context, Action<ExplorationUpdate>? receive = null)
    {
        _context = context;
        _receive = receive;
        _network = Network.Channel(Channel, "1", required: false, maxMessageBytes: 32)
            .Register<ExplorationOffer>(OnOffer, NetDirection.ToServer)
            .Register<ExplorationUpdate>(OnUpdate, NetDirection.ToClient);
        _context.Tick.Post += OnServerTick;
    }

    public bool Available => Client.IsHosting || Client.IsRemote && _network.ReachesServer;

    public bool Submit(ExplorationOffer offer)
    {
        if (Client.IsRemote) return _network.ReachesServer && _network.SendToServer(offer);
        if (!Client.IsHosting || Client.ServerWorldSession == 0) return false;
        Volatile.Write(ref _localOffer, new HostOffer(Client.ServerWorldSession, offer));
        return true;
    }

    private void OnUpdate(ExplorationUpdate update, NetContext context)
    {
        if (Client.IsRemote && context.Sender.IsServer) _receive?.Invoke(update);
    }

    private void OnServerTick(in TickInfo _)
    {
        if (_subscriptions.Count == 0 && Volatile.Read(ref _localOffer) is null) return;
        ResetIfWorldChanged();
        if (Interlocked.Exchange(ref _localOffer, null) is { } local && local.World == _world && Client.IsHosting)
            HandleOffer(Client.LocalPlayer, null, local.Offer);

        if (_subscriptions.Count == 0) return;
        long now = Environment.TickCount64;
        if (now < _nextPrune) return;
        _nextPrune = now + 500;
        foreach (var (entity, entry) in _subscriptions)
            if (!CanReceive(entity, entry, now)) _subscriptions.Remove(entity);
    }

    private void OnOffer(ExplorationOffer offer, NetContext context)
    {
        ResetIfWorldChanged();
        if (!context.Sender.IsServer && context.Sender.Player == context.Player)
            HandleOffer(context.Player, context.Sender, offer);
    }

    private void ResetIfWorldChanged()
    {
        uint current = Client.ServerWorldSession;
        if (_world == current) return;
        _world = current;
        _nextPrune = 0;
        _subscriptions.Clear();
    }

    private void HandleOffer(EntityId entity, NetPeer? peer, ExplorationOffer offer)
    {
        if (_world == 0 || entity.IsNone || !Players.Available ||
            (peer is not null && !SameConnection(peer, Network.PeerOf(entity)))) return;
        long now = Environment.TickCount64;
        var previous = _subscriptions.GetValueOrDefault(entity);
        if (!offer.Enabled)
        {
            if (previous?.Token == offer.Token && SameConnection(previous.Peer, peer))
                _subscriptions.Remove(entity);
            return;
        }
        var player = Players.Connected.FirstOrDefault(p => p.Entity == entity && p.InGame);
        if (player is null) return;
        long next = previous?.NextArea ?? 0;
        ExplorationDisc? area = now >= next && offer.Area is { } offered && player.Position is { } position &&
            offered.Near(position) ? offered : null;
        _subscriptions[entity] = new(peer, offer.Token, now + LeaseMs, area.HasValue ? now + MinAreaIntervalMs : next);
        if (area is not { } accepted) return;
        foreach (var (recipient, subscription) in _subscriptions)
        {
            if (recipient == entity || !CanReceive(recipient, subscription, now)) continue;
            var update = new ExplorationUpdate(subscription.Token, accepted);
            if (subscription.Peer is { } target) _network.SendTo(target, update);
            else _receive?.Invoke(update);
        }
    }

    private static bool CanReceive(EntityId entity, Subscription entry, long now) =>
        now < entry.Expires && (entry.Peer is { } peer ? SameConnection(peer, Network.PeerOf(entity)) :
            Client.IsHosting && entity == Client.LocalPlayer);

    private static bool SameConnection(NetPeer? peer, NetPeer? current) =>
        peer is null ? current is null : current is { State: NetPeerState.Ready } &&
            current.Id == peer.Id && current.ConnectedAt == peer.ConnectedAt;

    public void Dispose()
    {
        _context.Tick.Post -= OnServerTick;
        _network.Dispose();
    }
}
