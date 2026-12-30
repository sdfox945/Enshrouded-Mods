using Kiln;

namespace EmbervaleReforged;

internal enum ForgeAction { Refresh, Close, Recover, Reforge }
internal sealed record ForgeRequest(Guid Token,int Row,ForgeAction Action,int Target,Guid Visit);
internal sealed record ForgeView(Guid Token,Guid Visit)
{
    public static ForgeView Closed(Guid token,string _) => new(token,Guid.Empty);
}

// Only the game boundary is faked. ForgeDispatch.cs and ForgeLease.cs are linked from src.
public sealed partial class EmbervaleReforgedMod
{
    private sealed record Session(ForgeView View, ForgeLease Lease);
    private readonly Dictionary<EntityId,Session> _sessions=[];
    private readonly NetChannel _channel=new();
    private readonly HashSet<EntityId> _busy=[];
    private readonly List<string> _log=[];
    private TestContext Context { get; }=new();
    private sealed class FixtureLog(List<string> messages)
    {
        public void Warn(string message) => messages.Add(message);
        public void Info(string _) { }
        public void Debug(string _) { }
    }
    private FixtureLog Log => new(_log);

    internal TestScheduler Scheduler => Context.Scheduler;
    internal EntityId Player { get; }=new(17);
    internal IReadOnlyList<string> Errors => _log;
    internal int Refreshes { get; private set; }
    internal int Charges { get; private set; }
    internal int Executions { get; private set; }
    internal int Recoveries { get; private set; }
    internal int Sent => _channel.Sent;
    internal long Now { get; set; }
    internal bool AtStation { get; set; }=true;
    internal bool FailValidation { get; set; }
    internal bool FailAfterAwait { get; set; }
    internal bool Busy => _busy.Contains(Player);
    internal Guid ClosedQuote { get; private set; }
    internal bool VisitOpen => _sessions.ContainsKey(Player);
    internal bool TransportAccepts { set => _channel.Accept=value; }
    internal ForgeRequest? RefusedRequest => _sendFailed;
    internal TaskCompletionSource? Payment { get; set; }

    internal EmbervaleReforgedMod(bool hosting=true)
    {
        Client.Main.Clear();
        Client.IsHosting=hosting;
        Client.InGame=true;
        Client.ClientWorldSession=1;
        Client.LocalPlayer=Player;
        _forgeDispatchActive=true;
        Open();
    }

    internal void Open()
    {
        var view=new ForgeView(Guid.NewGuid(),Guid.NewGuid());
        _sessions[Player]=new(view,new(Now));
        _localForgeVisit=new(Client.ClientWorldSession,view.Visit);
    }

    internal ForgeRequest Quote(ForgeAction action)
    {
        var view=_sessions[Player].View;
        return new(view.Token,0,action,1,view.Visit);
    }

    internal void Send(ForgeRequest request) => SendBenchRequest(request);
    internal void Deliver(ForgeRequest request) =>
        Scheduler.Tick(() => ReceiveForgeRequest(request,new(Player)));
    internal void Close()
    {
        var close=Quote(ForgeAction.Close);
        SendBenchRequest(close,Interlocked.Exchange(ref _localForgeVisit,null));
    }
    internal void EndWorld()
    {
        Interlocked.Increment(ref _forgeWorld);
        _sessions.Clear();
        _busy.Clear();
    }
    internal void Unload() => _forgeDispatchActive=false;
    internal static void DrainClient()
    {
        while (Client.Main.TryDequeue(out var callback)) callback();
    }

    private void SendView(EntityId _,ForgeView view)
    {
        Game.AssertTickThread();
        ClosedQuote=view.Token;
    }

    private async Task ExecuteRequest(EntityId player,ForgeRequest request,Session session)
    {
        Game.AssertTickThread();
        Executions++;
        if (FailValidation) throw new InvalidOperationException("fixture validation failed");
        if (request.Action==ForgeAction.Close)
        {
            _sessions.Remove(player);
            return;
        }
        if (_busy.Contains(player) || request.Token!=session.View.Token ||
            !session.Lease.Live(Now,true,true,AtStation)) return;
        if (request.Action==ForgeAction.Refresh)
        {
            if (session.Lease.Renew(Now)) Refreshes++;
            return;
        }
        if (request.Action==ForgeAction.Recover)
        {
            Recoveries++;
            return;
        }
        _busy.Add(player);
        try
        {
            Charges++;
            if (Payment!=null) await Payment.Task;
            Game.AssertTickThread();
            if (FailAfterAwait) throw new InvalidOperationException("fixture continuation failed");
            if (_sessions.TryGetValue(player,out var open) && ReferenceEquals(open,session)) Open();
        }
        finally { _busy.Remove(player); }
    }
}
