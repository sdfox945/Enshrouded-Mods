using Kiln;

namespace EmbervaleReforged;

public sealed partial class EmbervaleReforgedMod
{
    private sealed record LocalForgeVisit(uint World, Guid Visit);

    private volatile LocalForgeVisit? _localForgeVisit;
    private ForgeRequest? _sendFailed;
    private volatile bool _forgeDispatchActive;
    private int _forgeWorld;

    private bool SameForgeWorld(int world) =>
        _forgeDispatchActive && Volatile.Read(ref _forgeWorld)==world;

    private void SendBenchRequest(ForgeRequest request, LocalForgeVisit? closing=null)
    {
        var visit=closing ?? _localForgeVisit;
        if (visit==null || visit.Visit!=request.Visit) return;
        int world=Volatile.Read(ref _forgeWorld);
        bool VisitCurrent() => SameForgeWorld(world) &&
            (closing!=null || ReferenceEquals(visit,_localForgeVisit));

        void SendFailed()
        {
            if (request.Action is not (ForgeAction.Refresh or ForgeAction.Close or ForgeAction.Recover))
                Interlocked.Exchange(ref _sendFailed,request);
        }

        try
        {
            Client.Post(() =>
            {
                try
                {
                    if (!VisitCurrent() || !Client.InGame || Client.ClientWorldSession!=visit.World) return;
                    if (!Client.IsHosting)
                    {
                        if (_channel?.SendToServer(request)!=true) SendFailed();
                        return;
                    }

                    // The host's client main thread owns input, not the authoritative world.
                    var player=Client.LocalPlayer;
                    if (player.IsNone) return;
                    Context.Scheduler.Post(() =>
                    {
                        try
                        {
                            if (VisitCurrent() && Client.InGame && Client.IsHosting &&
                                Client.ClientWorldSession==visit.World && Client.LocalPlayer==player)
                                _=RunForgeRequest(player,request);
                        }
                        catch (Exception error)
                        {
                            Log.Warn($"Could not validate hosted Gear Bench {request.Action} dispatch: {error}");
                        }
                    });
                }
                catch (Exception error)
                {
                    Log.Warn($"Could not dispatch Gear Bench {request.Action}: {error}");
                }
            });
        }
        catch (Exception error)
        {
            Log.Warn($"Could not queue Gear Bench {request.Action}: {error}");
        }
    }

    private void ReceiveForgeRequest(ForgeRequest request,NetContext context)
    {
        var player=context.Player;
        if (player.IsNone || !_forgeDispatchActive) return;
        if (Game.IsTickThread)
        {
            _=RunForgeRequest(player,request);
            return;
        }
        int world=Volatile.Read(ref _forgeWorld);
        Context.Scheduler.Post(() =>
        {
            if (SameForgeWorld(world)) _=RunForgeRequest(player,request);
        });
    }

    private async Task RunForgeRequest(EntityId player,ForgeRequest request)
    {
        int world=Volatile.Read(ref _forgeWorld);
        Session? session=null;
        try
        {
            Game.AssertTickThread();
            if (!_sessions.TryGetValue(player,out session) || request.Visit!=session.View.Visit) return;
            await ExecuteRequest(player,request,session);
        }
        catch (Exception error)
        {
            Log.Warn($"Gear Bench {request.Action} for {player}, visit {request.Visit:N}, failed: {error}");
            // Never replay a purchase. Leave newer visits and unrelated orders alone.
            try
            {
                if (!Game.IsTickThread) await Context.Scheduler.NextTick();
                if (SameForgeWorld(world) && session!=null && _sessions.TryGetValue(player,out var current) &&
                    ReferenceEquals(current,session))
                {
                    _sessions.Remove(player);
                    SendView(player,ForgeView.Closed(request.Token,
                        "Check your gear and materials before reopening the Crucible."));
                }
            }
            catch (Exception responseError)
            {
                Log.Warn($"Could not report Gear Bench failure for {player}: {responseError}");
            }
        }
    }
}
