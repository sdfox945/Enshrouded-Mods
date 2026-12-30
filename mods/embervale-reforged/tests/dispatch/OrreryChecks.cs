using System.Numerics;
using Kiln;

namespace EmbervaleReforged;

internal static class Crucibles
{
    internal const int LastTier=11;
    internal static Guid PropId(int tier) => new(tier,0,0,new byte[8]);
    internal static uint Icon(int tier) => (uint)tier;
}

// This harness runs Orrery.cs itself. The stubs model Kiln's tick affinity, transient
// world lifetime and mod-owned wraps. They cannot establish in-game rendering.
public sealed partial class EmbervaleReforgedMod
{
    private const string ModId="embervale-reforged";

    internal static void CheckOrrery(Action<bool,string> check)
    {
        var mod=new EmbervaleReforgedMod(hosting:false);
        mod.StartOrrery();
        var first=new NetPeer(server:true);
        var second=new NetPeer(server:true);
        Atlas sample=new([new(1000,10,0,0,0,0,0,0)],Revision:1);
        Network.Server=first;
        Client.InGame=false;
        Client.ClientWorldSession=0;
        Systems.WithholdTeleport=true;
        mod.AcceptOrrery(sample,first);
        mod.OrreryTick();
        check(mod.CurrentAtlas()==null && mod._orreryChannel?.Sent==0,
            "early network welcome and atlas cannot seed a world that has not started");
        Client.InGame=true;
        Client.ClientWorldSession=1;
        Client.StepClient();
        check(mod._orreryChannel?.LastSent is AtlasRequest,"first client-world step schedules an initial atlas request");
        var request=(AtlasRequest)mod._orreryChannel!.LastSent!;
        mod._remoteAtlas!.RetryAt=0;
        Client.StepClient();
        check(mod._orreryChannel.Sent==2 && Equals(request,mod._orreryChannel.LastSent),
            "first actual client step requests the atlas and retries a lost response");
        mod.AcceptOrrery(sample with {Sync=request.Sync},first);
        mod.OrreryTick();
        mod.OrreryTick();
        check(Systems.Registrations==1,"one successfully bound wrap with the second registration delayed");
        var entity=new EntityView { Entity=new(1000) };
        entity.SetPosition(0);
        Systems.Callback!(ref entity);
        var firstRotation=entity.Rotation;
        Thread.Sleep(20);
        entity.SetPosition(0);
        Systems.Callback!(ref entity);
        check(mod._samples==2 && !firstRotation.Equals(entity.Rotation),
            "the registered worker callback writes changing orientation for the mapped crystal");
        Network.Disconnect(first);
        Network.Disconnect(first);
        check(mod.CurrentAtlas()==null && Systems.Removals==0 && mod.Scheduler.Pending==0,
            "non-tick disconnect clears poses without disposal or a future step");
        Client.ClientWorldSession++;
        Network.Server=second;
        Systems.WithholdTeleport=false;
        Client.StepClient();
        var next=(AtlasRequest)mod._orreryChannel.LastSent!;
        mod.AcceptOrrery(sample with {Sync=request.Sync,Revision=20},second);
        check(mod.CurrentAtlas()==null,"a stale response from the same peer cannot seed the newer client world");
        mod.AcceptOrrery(sample with {Sync=next.Sync,Revision=2},second);
        mod.AcceptOrrery(new([],next.Sync,1),second);
        mod.OrreryTick();
        mod.OrreryTick();
        mod.AcceptOrrery(sample,first);
        Network.Disconnect(first);
        check(mod.CurrentAtlas()?.Peer==second && mod.CurrentAtlas()?.Poses.Count==1 && Systems.Registrations==2,
            "reconnect binds once and rejects the old peer and out-of-order update");
        Client.ClientWorldSession++;
        check(mod.CurrentAtlas()==null,"a world stamp invalidates poses before the next atlas");
        Network.Disconnect(second);
        Network.Available=false;
        mod.Scheduler.Tick(mod.StopOrrery);
        check(Network.Subscriptions==0 && Client.TickSubscriptions==0 && mod.Context.Tick.Subscriptions==0 && Systems.Removals==0,
            "unload detaches handlers and leaves wrap retirement to Kiln ownership");
        Network.Available=true;

        mod=new EmbervaleReforgedMod();
        mod.StartOrrery();
        Client.ServerWorldSession=10;
        Client.ClientWorldSession=10;
        mod.OrreryTick();
        mod.LoadStation(1,1);
        mod.LoadStation(2,11);
        mod.OrreryTick();
        mod.OrreryTick();
        check(mod._orreries.Count==2 && Spawn.Children.Count>2,"lower-tier and advanced-tier transients were created");
        var guestRequest=new AtlasRequest(Guid.NewGuid());
        var guest=new NetPeer(server:false);
        mod.Scheduler.Tick(()=>mod.SendOrrery(guestRequest,new(default,guest)));
        check(mod._atlasSubscribers.TryGetValue(guest,out var key) && key==guestRequest.Sync &&
            mod._orreryChannel?.Sends==1,"the host replies to a ready co-op or dedicated guest with the current atlas");
        mod.UnloadStation(1,1);
        mod.OrreryTick();
        check(mod._orreries.Count==1 && Spawn.Destroys>0,"loaded-world station removal reaps the exact children");
        mod.LoadStation(3,6);
        mod.UnloadStation(2,11);
        mod.LoadStation(4,9);
        check(mod._pendingOrreries.Count==2 && mod._retiredOrreryParts.Count>0,
            "pending and retired components are both present before shutdown");
        Spawn.IdentityAvailable=Spawn.Available=Network.Available=false;
        Events.FailNextDispose=true;
        int reads=Spawn.IdentityReads, destroys=Spawn.Destroys;
        mod.Scheduler.Tick(mod.EndOrreryWorld);
        mod.Scheduler.Tick(mod.EndOrreryWorld);
        check(Spawn.IdentityReads==reads && Spawn.Destroys==destroys && mod._atlas.Actors.Length==0 &&
            mod._pendingOrreries.Count==0 && mod._retiredOrreryParts.Count==0 && Events.Active==0,
            "terminal reset avoids world services and retires all watchers after one cleanup failure");
        Spawn.IdentityAvailable=Spawn.Available=Network.Available=true;
        mod.DestroyFixtureWorld();
        mod.OrreryTick();
        check(mod._orreryWorld==null,"late ticks cannot reopen a stopped server session");
        mod.Scheduler.Tick(mod.StopOrrery);
        check(mod.Context.Tick.Subscriptions==0,"stop followed by unload is idempotent");

        mod=new EmbervaleReforgedMod();
        mod.StartOrrery();
        int stableWraps=Systems.Registrations+2;
        for (uint index=0;index<120;index++)
        {
            bool dedicated=index%3==2, hosting=!dedicated;
            Client.IsDedicatedServer=dedicated;
            Client.IsHosting=hosting;
            Client.InGame=hosting;
            Client.ClientWorldSession=Client.ServerWorldSession=20+index;
            Spawn.Next=1000; // Exercise deliberate entity ID reuse between worlds.
            mod.OrreryTick();
            mod.LoadStation(1,1+(int)(index%11));
            mod.OrreryTick();
            mod.OrreryTick();
            if (mod._orreries.Count!=1 || Spawn.Children.Count==0)
                throw new InvalidOperationException("Visual components did not rebind.");
            mod.Open();
            mod.Now+=4000;
            var refresh=mod.Quote(ForgeAction.Refresh);
            if (hosting)
            {
                mod.Send(refresh);
                DrainClient();
                mod.Scheduler.Drain();
            }
            else mod.Deliver(refresh);
            mod.Close();
            DrainClient();
            mod.Scheduler.Drain();
            Network.Disconnect(new NetPeer(server:false));
            if (hosting && mod.CurrentAtlas()==null) throw new InvalidOperationException("Guest exit cleared host poses.");
            if (index%2==0) Spawn.IdentityAvailable=false;
            if (index%5==0) Network.Available=false;
            int before=Spawn.IdentityReads;
            mod.EndWorld();
            mod.Scheduler.Tick(mod.EndOrreryWorld);
            mod.DestroyFixtureWorld();
            if (Spawn.IdentityReads!=before || mod._orreries.Count!=0 || Events.Active!=0 ||
                mod._retiredOrreryParts.Count!=0 || mod.CurrentAtlas()!=null)
                throw new InvalidOperationException("World shutdown touched stale state.");
            Spawn.IdentityAvailable=Network.Available=true;
        }
        check(mod.Refreshes==120 && mod.Charges==0 && Systems.Registrations==stableWraps,
            "120 solo, hosted and dedicated transitions keep at most two wraps per mod and never replay payment");
        Client.IsDedicatedServer=false;
        Client.IsHosting=Client.InGame=true;
        Client.ServerWorldSession++;
        Client.ClientWorldSession++;
        mod.OrreryTick();
        mod.LoadStation(1,4);
        mod.OrreryTick();
        mod.Scheduler.Tick(mod.StopOrrery);
        check(Spawn.Children.Count==0 && Events.Active==0 && Network.Subscriptions==0,
            "active-world unload removes visitors, watches and transient parts");
        mod.DestroyFixtureWorld();
    }

    private void OrreryTick()
    {
        _pollAt=0;
        if (Client.InGame) Client.ClientWorldSteps++;
        foreach (var id in _pendingOrreries.Keys.ToArray()) _pendingOrreries[id]=0;
        Scheduler.Tick(Context.Tick.Step);
    }

    private void LoadStation(uint id,int tier)
    {
        EntityId entity=new(id);
        var prop=new PlacedProp(entity,Crucibles.PropId(tier),Crucibles.Icon(tier),new(1,2,3),Quaternion.Identity);
        Build.Props.Add(entity,prop);
        OnCrucibleLoaded(new(entity,prop.Template));
    }

    private void UnloadStation(uint id,int tier)
    {
        Build.Props.Remove(new(id));
        OnCrucibleUnloaded(new(new(id),Crucibles.PropId(tier)));
    }

    private void DestroyFixtureWorld()
    {
        Build.Props.Clear();
        Spawn.Children.Clear(); // The fixture models Kiln/game removal of transient world entities.
    }
}
