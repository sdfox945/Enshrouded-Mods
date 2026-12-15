using System.Diagnostics;
using Kiln;

namespace FoodBuffDuration;

public sealed partial class FoodBuffDurationMod
{
    private const int MaxPauseBuffs = 24;
    private NetChannel? _buffChannel;
    private PauseBuffsScreen? _pauseBuffs;
    private HostedBuffView? _hostedBuffView;
    private HostedBuffRequest? _hostedBuffRequest;
    private long _nextHostedRead;

    private void RegisterPauseBuffs()
    {
        RegisterBuffChannel();
        if (Client.IsClient && Ui.Available)
        {
            _pauseBuffs = new PauseBuffsScreen(RequestBuffs);
            Context.Tick.Post += OnHostedBuffTick;
        }
    }

    private void RegisterBuffChannel()
    {
        if (_buffChannel is null && Network.Available)
            _buffChannel = Network.Channel("food-buff-duration:buffs", "1", required: false, maxMessageBytes: 8192)
                .Register<BuffRequest>(1, OnBuffRequest, NetDirection.ToServer)
                .Register<BuffReply>(2, OnBuffReply, NetDirection.ToClient);
    }

    private void DisposePauseBuffs()
    {
        Context.Tick.Post -= OnHostedBuffTick;
        _pauseBuffs?.Dispose();
        _pauseBuffs = null;
        _buffChannel?.Dispose();
        _buffChannel = null;
    }

    private bool RequestBuffs(BuffRequest request)
    {
        if (!Client.IsHosting)
            return _buffChannel is { ReachesServer: true } channel && channel.SendToServer(request);

        EntityId localPlayer = Client.LocalPlayer;
        uint session = Client.ServerWorldSession;
        if (localPlayer.IsNone || session == 0)
            return false;

        if (request.BuffId == 0)
        {
            // An offline world stops stepping while paused. Read its most recent authoritative snapshot.
            var cached = Volatile.Read(ref _hostedBuffView);
            var reply = cached is not null && cached.Player == localPlayer && cached.Session == session
                ? cached.Reply with { Sequence = request.Sequence }
                : new BuffReply(request.Sequence, "Return to Game briefly, then reopen Buffs.", []);
            _pauseBuffs?.Receive(reply);
            return true;
        }

        var queued = new HostedBuffRequest(session, localPlayer, request);
        if (Interlocked.CompareExchange(ref _hostedBuffRequest, queued, null) is not null)
            _pauseBuffs?.Receive(new(request.Sequence, "A dismissal is already queued. Return to Game to apply it.", []));
        return true;
    }

    private void OnHostedBuffTick(in TickInfo tick)
    {
        if (!_serverWorld || !Client.IsHosting || Client.LocalPlayer is { IsNone: true })
            return;

        var player = Client.LocalPlayer;
        uint session = Client.ServerWorldSession;
        if (session == 0)
            return;
        var pending = Interlocked.Exchange(ref _hostedBuffRequest, null);
        if (pending is not null && pending.Session == session && pending.Player == player)
            _ = AnswerBuffRequest(player, pending.Request, reply => _pauseBuffs?.Receive(reply));

        long now = Environment.TickCount64;
        if (now < _nextHostedRead)
            return;
        _nextHostedRead = now + 250;
        Volatile.Write(ref _hostedBuffView, new(session, player, ReadBuffReply(player, 0)));
    }

    private void ClearHostedBuffs()
    {
        Volatile.Write(ref _hostedBuffView, null);
        Interlocked.Exchange(ref _hostedBuffRequest, null);
        _nextHostedRead = 0;
    }

    private void OnBuffRequest(BuffRequest request, NetContext context)
    {
        if (!context.Player.IsNone)
            _ = AnswerBuffRequest(context.Player, request, reply => context.Reply(reply));
    }

    private void OnBuffReply(BuffReply reply, NetContext context)
    {
        if (context.Sender.IsServer)
            _pauseBuffs?.Receive(reply);
    }

    private async Task AnswerBuffRequest(EntityId player, BuffRequest request, Action<BuffReply> send)
    {
        try
        {
            var reply = ReadBuffReply(player, request.Sequence);
            if (request.BuffId != 0 && reply.Buffs.Any(buff => buff.Id == request.BuffId))
            {
                string message = (await DismissBuff(player, request.BuffId)).Message ?? "";
                reply = ReadBuffReply(player, request.Sequence) with { Message = message };
            }
            else if (request.BuffId != 0 && reply.Message.Length == 0)
                reply = reply with { Message = "That buff is no longer available to dismiss." };
            send(reply);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or KilnUnavailableException)
        {
            Log.Warn($"Buffs page request failed: {error.Message}");
        }
    }

    private BuffReply ReadBuffReply(EntityId player, long sequence)
    {
        if (!CanDismissBuffs(player))
            return new(sequence, "Buff dismissal is off. Enable it in Mods → Server → Food Buff Duration.", []);
        if (!Capabilities.Is(BuffListCapability) || !BuffRemovalReady())
            return new(sequence, "Buff dismissal is unavailable in this world.", []);

        var buffs = DismissibleBuffs(Abilities.BuffsOf(player)).Take(MaxPauseBuffs).Select(buff => new BuffChoice(
            buff.Id, BuffLabel(buff), buff.Remaining is TimeSpan time ? FormatBuffTime(time) : "")).ToArray();
        return new(sequence, "", buffs);
    }

    private sealed record HostedBuffView(uint Session, EntityId Player, BuffReply Reply);
    private sealed record HostedBuffRequest(uint Session, EntityId Player, BuffRequest Request);

    private sealed record BuffRequest(long Sequence, uint BuffId) : INetMessage<BuffRequest>
    {
        public void Encode(NetWriter writer) => writer.Int64(Sequence).UInt32(BuffId);
        public static BuffRequest Decode(ref NetReader reader) => new(reader.Int64(), reader.UInt32());
    }

    private sealed record BuffChoice(uint Id, string Name, string Remaining);

    private sealed record BuffReply(long Sequence, string Message, BuffChoice[] Buffs) : INetMessage<BuffReply>
    {
        public void Encode(NetWriter writer)
        {
            writer.Int64(Sequence).String(Message).Int32(Buffs.Length);
            foreach (var buff in Buffs)
                writer.UInt32(buff.Id).String(buff.Name).String(buff.Remaining);
        }

        public static BuffReply Decode(ref NetReader reader)
        {
            long sequence = reader.Int64();
            string message = reader.String(512);
            int count = reader.Int32();
            if (count is < 0 or > MaxPauseBuffs)
                throw new InvalidDataException("Invalid Buffs page row count.");
            var buffs = new BuffChoice[count];
            for (int i = 0; i < buffs.Length; i++)
                buffs[i] = new(reader.UInt32(), reader.String(160), reader.String(32));
            return new(sequence, message, buffs);
        }
    }

    private sealed class PauseBuffsScreen : IDisposable
    {
        private readonly Func<BuffRequest, bool> _send;
        private readonly UiScreen _screen;
        private readonly MenuEntry? _entry;
        private BuffReply? _received;
        private BuffChoice[] _buffs = [];
        private BuffChoice? _selected;
        private string _notice = "";
        private long _sequence;
        private long _requestedAt;

        internal PauseBuffsScreen(Func<BuffRequest, bool> send)
        {
            _send = send;
#pragma warning disable KILN150 // Use the player's chosen Kiln screen look.
            _screen = Ui.Screen("Buffs", Draw, new UiScreenOptions { Width = 680, Height = 550 });
#pragma warning restore KILN150
            _entry = Ui.Menus.Add(MenuLocation.PauseMenu, "Buffs", Open);
        }

        internal void Receive(BuffReply reply) => Volatile.Write(ref _received, reply);

        private void Open()
        {
            _buffs = [];
            Request(0);
            _screen.Open();
        }

        private void Request(uint id)
        {
            _selected = null;
            var request = new BuffRequest(++_sequence, id);
            Volatile.Write(ref _received, null);
            if (_send(request))
            {
                _requestedAt = Stopwatch.GetTimestamp();
                _notice = id == 0 ? "Loading buffs…" : Client.IsHosting
                    ? "Dismissal queued. Return to Game to apply it."
                    : "Dismissing buff…";
            }
            else
            {
                _requestedAt = 0;
                _buffs = [];
                _notice = "This world is not connected to Food Buff Duration 0.4.1 or newer.";
            }
        }

        private void Draw(UiDraw ui)
        {
            if (Interlocked.Exchange(ref _received, null) is { } reply && reply.Sequence == _sequence)
            {
                _requestedAt = 0;
                _buffs = reply.Buffs;
                _notice = reply.Message;
            }
            if (_requestedAt != 0 && !Client.IsHosting && Stopwatch.GetElapsedTime(_requestedAt) > TimeSpan.FromSeconds(5))
            {
                _requestedAt = 0;
                _buffs = [];
                _notice = "The world did not answer. Refresh buffs to try again.";
            }

            if (_selected is { } selected)
            {
                ui.TextWrapped($"Dismiss {selected.Name}? Its remaining time will be lost.");
                if (ui.Button("Keep buff"))
                    _selected = null;
                if (ui.Button("Dismiss buff"))
                    Request(selected.Id);
                return;
            }

            ui.TextWrapped(_notice.Length > 0 ? _notice : _buffs.Length == 0
                ? "You have no buffs you can dismiss." : "Choose one buff to end it early.");
            if (_requestedAt == 0 && _buffs.Length > 0)
            {
                var area = ui.Cursor;
                if (ui.BeginChild("active-buffs", height: Math.Max(96, area.AvailHeight - 4 * area.LineHeight)))
                {
                    foreach (var buff in _buffs)
                    {
                        string label = buff.Remaining.Length == 0 ? buff.Name : $"{buff.Name} · {buff.Remaining}";
                        if (ui.Button($"{label}##{buff.Id:x8}"))
                            _selected = buff;
                    }
                }
                ui.EndChild();
            }
            if (_requestedAt == 0 && ui.Button("Refresh buffs"))
                Request(0);
            if (ui.Button("Close"))
                ui.CloseScreen();
        }

        public void Dispose()
        {
            _entry?.Dispose();
            _screen.Dispose();
        }
    }
}
