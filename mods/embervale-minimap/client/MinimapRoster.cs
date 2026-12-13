// SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using System.Text;
using Kiln;

namespace EmbervaleMinimap;

internal readonly record struct MapPoint(float X, float Z)
{
    public bool Valid => float.IsFinite(X) && float.IsFinite(Z) && X is >= 0 and <= 10304 && Z is >= 0 and <= 10304;
    public void Encode(NetWriter w) => w.Single(X).Single(Z);
    public static MapPoint Decode(ref NetReader r)
    {
        var point = new MapPoint(r.Single(), r.Single());
        if (!point.Valid) throw new FormatException("A minimap position is out of range.");
        return point;
    }
}

internal sealed record RosterPlayer(MapPoint Position, string Name, MapPoint? Waypoint, float? Height = null);
internal sealed record RosterRequest(ulong Sequence, string Character, bool ShareWaypoint) : INetMessage<RosterRequest>
{
    public void Encode(NetWriter w) => w.UInt64(Sequence).String(Character).Bool(ShareWaypoint);
    public static RosterRequest Decode(ref NetReader r) => new(r.UInt64(), r.String(128), r.Bool());
}

internal sealed record RosterReply(ulong Sequence, RosterPlayer[] Players, MapPoint? LocalWaypoint, short Minute, byte Weather) :
    INetMessage<RosterReply>
{
    public Guid SelfCharacterId { get; init; }

    public void Encode(NetWriter w)
    {
        w.UInt64(Sequence).Int16(Minute).Byte(Weather).Bool(LocalWaypoint.HasValue);
        LocalWaypoint?.Encode(w);
        w.Byte((byte)Players.Length);
        foreach (var player in Players)
        {
            player.Position.Encode(w);
            w.String(player.Name).Bool(player.Waypoint.HasValue);
            player.Waypoint?.Encode(w);
        }
    }

    public static RosterReply Decode(ref NetReader r)
    {
        ulong sequence = r.UInt64();
        short minute = r.Int16();
        byte weather = r.Byte();
        if (minute is < -1 or >= 1440 || weather > 5) throw new FormatException("Invalid minimap environment.");
        MapPoint? local = r.Bool() ? MapPoint.Decode(ref r) : null;
        int count = r.Byte();
        if (count > 16) throw new FormatException("Invalid minimap player count.");
        var players = new RosterPlayer[count];
        for (int i = 0; i < count; i++)
        {
            var position = MapPoint.Decode(ref r);
            var label = MinimapRoster.SafeName(r.String(128));
            MapPoint? waypoint = r.Bool() ? MapPoint.Decode(ref r) : null;
            players[i] = new(position, label, waypoint);
        }
        return new(sequence, players, local, minute, weather);
    }
}

internal sealed record DungeonRosterReply(RosterReply Roster) : INetMessage<DungeonRosterReply>
{
    public void Encode(NetWriter w)
    {
        Roster.Encode(w);
        w.Guid(Roster.SelfCharacterId);
        foreach (var player in Roster.Players)
        {
            w.Bool(player.Height.HasValue);
            if (player.Height is { } height) w.Single(height);
        }
    }

    public static DungeonRosterReply Decode(ref NetReader r)
    {
        var roster = RosterReply.Decode(ref r) with { SelfCharacterId = r.Guid() };
        for (int i = 0; i < roster.Players.Length; i++)
        {
            if (!r.Bool()) continue;
            float height = r.Single();
            if (!float.IsFinite(height) || height is < -256 or > 4096)
                throw new FormatException("Invalid minimap player height.");
            roster.Players[i] = roster.Players[i] with { Height = height };
        }
        return new(roster);
    }
}

internal sealed class MinimapRoster : IDisposable
{
    private sealed record Profile(uint Handle, long NextRequest, string Character, bool ShareWaypoint);
    private sealed record Received(uint Session, long At, RosterReply Reply);
    private const string Channel = "kiln-fog-minimap:roster";
    // These two fields arrived in dev.32.17. Bind the public getters once so older Kiln
    // runtimes can keep using their login state without a new assembly requirement.
    private static readonly Func<Player, bool>? GameplayKnown = BindGameplayFlag("IsInGameplayKnown");
    private static readonly Func<Player, bool>? InGameplay = BindGameplayFlag("IsInGameplay");
    private readonly Dictionary<uint, Profile> _profiles = [];
    private readonly NetChannel _net;
#if EMBERVALE_KILN_PACKAGE
    private readonly NetChannel _dungeonNet;
#endif
    private readonly ModContext _context;
    private readonly Func<string> _character;
    private readonly Func<bool> _shareWaypoint;
    private Received? _received;
    private uint _serverSession, _clientSession;
    private ulong _sequence, _lastReply;
    private uint _loggedNonEmptySession;
    private long _nextSend, _nextHost;

    public MinimapRoster(ModContext context, Func<string>? character = null, Func<bool>? shareWaypoint = null)
    {
        _context = context;
        _character = character ?? (() => "");
        _shareWaypoint = shareWaypoint ?? (() => false);
        _net = Network.Channel(Channel, "1", required: false, maxMessageBytes: 4096)
            .Register<RosterRequest>((request, context) => OnRequest(request, context, extended: false), NetDirection.ToServer)
            .Register<RosterReply>(OnReply, NetDirection.ToClient);
#if EMBERVALE_KILN_PACKAGE
        _dungeonNet = Network.Channel("embervale-minimap:dungeon-roster", "1", required: false, maxMessageBytes: 4096)
            .Register<RosterRequest>((request, context) => OnRequest(request, context, extended: true), NetDirection.ToServer)
            .Register<DungeonRosterReply>((reply, context) => OnReply(reply.Roster, context), NetDirection.ToClient);
#endif
        _context.Tick.Post += HostTick;
    }

    public RosterReply? Latest(uint session)
    {
        var current = Volatile.Read(ref _received);
        return current is not null && current.Session == session && Environment.TickCount64 - current.At < 6000
            ? current.Reply : null;
    }

    public void Poll(uint session)
    {
        if (_clientSession != session)
        {
            _clientSession = session;
            _lastReply = 0;
            _nextSend = 0;
        }
        long now = Environment.TickCount64;
        if (!Client.IsRemote || now < _nextSend) return;
        _nextSend = now + 500;
        var request = new RosterRequest(++_sequence, SafeName(_character()), _shareWaypoint());
#if EMBERVALE_KILN_PACKAGE
        if (_dungeonNet.ReachesServer && _dungeonNet.SendToServer(request)) return;
#endif
        _net.SendToServer(request);
    }

    private void OnReply(RosterReply reply, NetContext context)
    {
        if (!context.Sender.IsServer || !Client.IsRemote || _clientSession != Client.ClientWorldSession ||
            reply.Sequence <= _lastReply || reply.Sequence > _sequence || _sequence - reply.Sequence >= 8) return;
        _lastReply = reply.Sequence;
        Volatile.Write(ref _received, new(_clientSession, Environment.TickCount64, reply));
        if (reply.Players.Length != 0 && _loggedNonEmptySession != _clientSession)
        {
            _loggedNonEmptySession = _clientSession;
            _context.Log.Info($"Minimap roster received {reply.Players.Length} other player(s) from the host.");
        }
    }

    private void HostTick(in TickInfo _)
    {
        CheckServerWorld();
        var now = Environment.TickCount64;
        if (!Client.IsHosting || now < _nextHost || Client.LocalPlayer.IsNone || !Players.Available) return;
        _nextHost = now + 500;
        var session = Client.ClientWorldSession;
        var roster = Snapshot(Client.LocalPlayer, 0);
        Volatile.Write(ref _received, new(session, now, roster));
    }

    private void CheckServerWorld()
    {
        if (_serverSession == Client.ServerWorldSession) return;
        _serverSession = Client.ServerWorldSession;
        _profiles.Clear();
        _nextHost = 0;
    }

    private void OnRequest(RosterRequest request, NetContext context, bool extended)
    {
        CheckServerWorld();
        if (context.Player.IsNone || !Players.Available) return;
        var player = Players.Connected.FirstOrDefault(p => p.Entity == context.Player && p.InGame);
        if (player is null || player.Handle == 0) return;
        long now = Environment.TickCount64;
        if (_profiles.TryGetValue(player.Entity.Value, out var profile) && profile.Handle == player.Handle && now < profile.NextRequest) return;
        var name = SafeName(request.Character);
        if (name.Length == 0 && profile?.Handle == player.Handle) name = profile.Character;
        _profiles[player.Entity.Value] = new(player.Handle, now + 300, name, request.ShareWaypoint);
        var roster = Snapshot(player.Entity, request.Sequence);
        if (extended) context.Reply(new DungeonRosterReply(roster));
        else context.Reply(roster);
    }

    private RosterReply Snapshot(EntityId self, ulong sequence)
    {
        var peers = new List<RosterPlayer>(16);
        MapPoint? local = Waypoint(self);
        EntityId localPlayer = Client.LocalPlayer;
        Guid character = Guid.Empty;
        foreach (var p in Players.Connected)
        {
            bool host = p.Entity == localPlayer;
            if (p.Entity == self)
            {
#if EMBERVALE_KILN_PACKAGE
                character = p.CharacterId;
#endif
                continue;
            }
            if (p.Position is not { } position || peers.Count == 16 || !ReadyForMarker(p, host)) continue;
            var point = new MapPoint((float)position.X, (float)position.Z);
            if (!point.Valid) continue;
            var profile = _profiles.GetValueOrDefault(p.Entity.Value);
            bool hasProfile = profile?.Handle == p.Handle;
            string name = host ? SafeName(_character()) : hasProfile ? profile!.Character : "";
#if EMBERVALE_KILN_PACKAGE
            name = SelectCharacterName(GameCharacterName(p.Entity), name);
#endif
            bool share = host ? _shareWaypoint() : hasProfile && profile!.ShareWaypoint;
            float? elevation = double.IsFinite(position.Y) && position.Y is >= -256 and <= 4096 ? (float)position.Y : null;
            peers.Add(new(point, name.Length == 0 ? $"Player {p.Slot + 1}" : name, share ? Waypoint(p.Entity) : null, elevation));
        }
        short minute = Kiln.Time.TryGetState(out var state) && double.IsFinite(state.Hours)
            ? (short)Math.Clamp((int)(state.Hours * 60), 0, 1439) : (short)-1;
        byte weather = 0;
        if (Kiln.Time.WeatherChoiceAvailable)
        {
            try
            {
                weather = 1;
                foreach (var layer in Kiln.Time.Weather)
                {
                    if (layer.Current is not { IsNothing: false } current) continue;
                    byte kind = current.Effect == WeatherEffect.Blizzard ? (byte)5
                        : current.Name.Contains("snow", StringComparison.Ordinal) ? (byte)4
                        : current.Effect == WeatherEffect.Rain ? (byte)3 : (byte)2;
                    weather = Math.Max(weather, kind);
                }
            }
            catch (KilnUnavailableException) { weather = 0; }
        }
        return new(sequence, peers.ToArray(), local, minute, weather) { SelfCharacterId = character };
    }

    internal static bool ReadyForMarker(Player player, bool localHost) =>
        player.InGame && (localHost || GameplayKnown?.Invoke(player) != true || InGameplay?.Invoke(player) != false);

    private static Func<Player, bool>? BindGameplayFlag(string property) =>
        typeof(Player).GetProperty(property)?.GetMethod?.CreateDelegate<Func<Player, bool>>();

#if EMBERVALE_KILN_PACKAGE
    private static string? GameCharacterName(EntityId player)
    {
        if (!Capabilities.Is("players.character_name")) return null;
        try { return Players.CharacterName(player); }
        catch (KilnUnavailableException) { return null; }
    }

    internal static string SelectCharacterName(string? gameName, string fallback)
    {
        string name = gameName is null ? "" : SafeName(gameName);
        return name.Length != 0 ? name : fallback;
    }
#endif

    private static MapPoint? Waypoint(EntityId player)
    {
        try
        {
            if (player.IsNone || World.ReadBytes(player, "PlayerWaypoint") is not { Length: 32 } component || component[0] != 1) return null;
            const double scale = 4294967296;
            MapPoint point = new((float)(BinaryPrimitives.ReadInt64LittleEndian(component.AsSpan(8)) / scale),
                (float)(BinaryPrimitives.ReadInt64LittleEndian(component.AsSpan(24)) / scale));
            return point.Valid ? point : null;
        }
        catch (KilnUnavailableException) { return null; }
    }

    internal static string SafeName(string value)
    {
        var clean = string.Concat(value.Where(c => !char.IsControl(c))).Trim();
        int bytes = 0, chars = 0;
        foreach (var rune in clean.EnumerateRunes())
        {
            if (bytes + rune.Utf8SequenceLength > 128 || chars + rune.Utf16SequenceLength > 40) break;
            bytes += rune.Utf8SequenceLength;
            chars += rune.Utf16SequenceLength;
        }
        return clean[..chars];
    }

    public void Dispose()
    {
        _context.Tick.Post -= HostTick;
#if EMBERVALE_KILN_PACKAGE
        _dungeonNet.Dispose();
#endif
        _net.Dispose();
    }
}
