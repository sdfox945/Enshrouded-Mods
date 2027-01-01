using Kiln;
using Kiln.Registry;

namespace EmbervaleReforged;

public sealed partial class EmbervaleReforgedMod
{
    private readonly Dictionary<ForgeAction,(string Reason,long When)> _lastRejection=[];

    private void Reject(EntityId player,Session session,ForgeRequest request,string reason)
    {
        long now=Environment.TickCount64;
        if (!_lastRejection.TryGetValue(request.Action,out var last) || last.Reason!=reason || now-last.When>30_000)
        {
            _lastRejection[request.Action]=(reason,now);
            Log.Info($"Gear Bench {request.Action} declined before purchase or by the transaction service. {reason}");
        }
        Publish(player,session.Station.Id,session.Token,reason);
    }

    private void SendRefreshing(EntityId player,Session session)
    {
        var phase=new ForgeRefreshing(session.View.Visit,session.Token);
        if (Client.Available && Client.IsClient && Client.IsHosting && Client.LocalPlayer==player)
            ReceiveBench(_incomingRefreshing,phase,null);
        else
            _channel?.SendTo(player,phase);
    }

    private async Task SettlePurchase(EntityId player,Session session,ForgeRequest request,(bool Ok,string Text) outcome)
    {
        bool Open() => _sessions.TryGetValue(player,out var current) && ReferenceEquals(current,session);
        if (!Open()) return;
        SendRefreshing(player,session);
        long expires=Environment.TickCount64+2500;
        do
        {
            await Context.Scheduler.NextTick();
            if (!Open()) return;
            if (!ValidVisit(player,session,Environment.TickCount64))
            {
                _sessions.Remove(player);
                SendView(player,ForgeView.Closed(session.Token,outcome.Text));
                return;
            }
            if (!outcome.Ok)
            {
                Reject(player,session,request,outcome.Text);
                return;
            }
            if (PurchaseVisible(player,session,request))
            {
                Publish(player,session.Station.Id,session.Token,outcome.Text,success:request.Action);
                return;
            }
        } while (Environment.TickCount64<expires);

        // A confirmed receipt can precede a readable inventory. Never publish a stale
        // ready price or replay it. A new visit can start with a fresh authoritative read.
        Log.Warn($"Gear Bench {request.Action} completed but inventory readback did not converge within the refresh window.");
        if (Open())
        {
            _sessions.Remove(player);
            SendView(player,ForgeView.Closed(session.Token,outcome.Text+" Reopen the Crucible after your inventory updates."));
        }
    }

    private static bool PurchaseVisible(EntityId player,Session session,ForgeRequest request)
    {
        if (!Items.GearReadAvailable || Items.Read(player) is not { Initialized:true } bag ||
            (uint)request.Row>=session.View.Gear.Length) return false;
        var before=session.View.Gear[request.Row];
        int target=request.Target==0 && request.Action==ForgeAction.Improve ? before.GemLevel+1 : request.Target;
        if (before.Loose)
        {
            if (session.Workshop is not { } workshop) return false;
            var gem=workshop.Loose[request.Row-session.Rows.Length];
            if (!gem.Holder.IsAlive || Items.Read(gem.Holder.Id) is not { Initialized:true } contents) return false;
            var slot=contents.Slots.FirstOrDefault(s=>!s.IsEmpty && s.Ref==gem.Item);
            return PurchaseReadback.Matches(before,request.Action,target,slot is { IsEmpty:false } && slot.Ref==gem.Item
                ? before with { GemLevel=slot.Level } : null);
        }
        var row=session.Rows[request.Row];
        if (row.State is not { } expected || !bag.Slots.Any(s=>!s.IsEmpty && s.Ref==expected.Item) ||
            Items.GearOf(expected.Item) is not { } live) return false;
        if (WorkshopQuote.IsGem(request.Action) && !Capabilities.Is("gems.read")) return false;
        var gemNow=Socket(live);
        var after=before with { Level=live.Level,Unlocked=live.Unlocked,Rarity=live.Rarity,Slots=live.Enhancements,
            Gem=gemNow?.Gem.Value??0,GemLevel=gemNow?.Level??0 };
        var chosen=request.Action==ForgeAction.Socket ? session.Workshop?.Quote.Gems.ElementAtOrDefault(request.Target) : null;
        return PurchaseReadback.Matches(before,request.Action,target,after,chosen);
    }

#pragma warning disable KILNX031
    private static float? ReadGemCreep()
    {
        if (!RegistryViews.Available) return null;
        try
        {
            var table=RegistryViews.Find("balance");
            if (table!=null && table[RegistryId.Game("balance")].TryGet<double>("gear.creep",out var value,out _) &&
                double.IsFinite(value) && value is >=0 and <=100) return (float)value;
        }
        catch (Exception error) when (PriceReadFailed(error)) { }
        return null;
    }
#pragma warning restore KILNX031
}
