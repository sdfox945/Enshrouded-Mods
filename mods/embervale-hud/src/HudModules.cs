using Kiln;

namespace EmbervaleHud;

internal interface IHudModule : IDisposable
{
    string Id { get; }
    void Tick(in TickInfo tick);
    void Draw(RenderFrameEvent frame);
    void Suspend();
}

// The one shared frame boundary owns menu/capture visibility. World reads
// and task cancellation run on the client tick, never on the render thread.
internal sealed class HudModules : IDisposable
{
    private readonly List<IHudModule> _modules = [];
    private bool _running;
    private bool _visible;
    private volatile bool _suspended = true;
    private bool _disposed;

    internal void Register(IHudModule module)
    {
        if (_disposed || _running || _modules.Exists(m => m.Id == module.Id))
            throw new InvalidOperationException("Duplicate or late HUD registration.");
        _modules.Add(module);
    }

    internal bool SetEnabled(bool enabled)
    {
        if (_disposed || _running == enabled) return false;
        Volatile.Write(ref _running, enabled);
        if (!enabled)
        {
            Volatile.Write(ref _visible, false);
            Suspend();
        }
        return true;
    }

    private void Suspend()
    {
        if (_suspended) return;
        _suspended = true;
        foreach (var module in _modules) module.Suspend();
    }

    internal void Tick(in TickInfo tick)
    {
        if (!Volatile.Read(ref _running) || !Volatile.Read(ref _visible))
        {
            Suspend();
            return;
        }
        _suspended = false;
        foreach (var module in _modules) module.Tick(in tick);
    }

    internal void SetVisibility(bool visible) => Volatile.Write(ref _visible, visible);

    internal void Draw(RenderFrameEvent frame)
    {
        if (!Volatile.Read(ref _running)) return;
        bool visible = frame.Camera.Valid && !frame.MenuOpen && !frame.Capturing && frame.Screen.Kind == ScreenKind.InGame;
        SetVisibility(visible);
        if (visible && !_suspended)
            foreach (var module in _modules) module.Draw(frame);
    }

    public void Dispose()
    {
        if (_disposed) return;
        SetEnabled(false);
        _disposed = true;
        foreach (var module in _modules) module.Dispose();
        // Keep the list immutable for any draw callback already in flight.
    }
}

// No new wire messages. The generation distinguishes a cancelled local host
// request from a later one, even when both belong to the same world.
internal sealed class InspectionProvider(NetChannel? channel)
{
    private sealed record Pending(EntityId Player, InspectRequest Request, int Generation);
    private Pending? _pending;
    private EnemySnapshot? _response;
    private int _generation;
    private uint? _listeningSession;

    // Ordinary v2 request frames always have a positive sequence. The
    // zero-sequence no-op is safe with legacy servers (any reply is ignored).
    internal static InspectRequest Withdrawal(uint session) => new(session, 0, EntityId.None, false, false);

    internal void Withdraw(Action<EntityId, InspectRequest> local)
    {
        Cancel();
        if (_listeningSession is not { } session) return;
        _listeningSession = null;
        if (session != Client.ClientWorldSession || Client.LocalPlayer.IsNone) return;
        var stop = Withdrawal(session);
        if (Client.IsHosting)
            local(Client.LocalPlayer, stop);
        else if (!SendRemote(stop))
            HudDiagnostics.SendFailed();
    }

    private bool SendRemote(InspectRequest request) =>
        Network.Available && Network.Server?.HasChannel(EmbervaleHudMod.ChannelName) == true &&
        channel?.SendToServer(request) == true;
    internal bool Waiting => Volatile.Read(ref _pending) != null;
    internal EnemySnapshot? Response => Volatile.Read(ref _response);

    internal bool Send(EntityId local, InspectRequest request)
    {
        if (Client.IsHosting)
            QueueLocal(local, request);
        else if (!SendRemote(request))
            return false;
        _listeningSession = request.Session;
        return true;
    }

    internal void QueueLocal(EntityId player, InspectRequest request) =>
        Volatile.Write(ref _pending, new(player, request, Volatile.Read(ref _generation)));

    internal void Pump(EnemyServer server)
    {
        if (Interlocked.Exchange(ref _pending, null) is not { } pending ||
            pending.Generation != Volatile.Read(ref _generation)) return;
        if (server.TryRequest(pending.Player, pending.Request, out var snapshot) &&
            pending.Generation == Volatile.Read(ref _generation))
            Volatile.Write(ref _response, snapshot);
    }

    internal void Cancel()
    {
        Interlocked.Increment(ref _generation);
        Volatile.Write(ref _pending, null);
        Volatile.Write(ref _response, null);
    }
}
