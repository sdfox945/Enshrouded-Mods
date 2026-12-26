using System.Diagnostics;
using System.Text.Json;
using Kiln;
using Kiln.Testing;

namespace EmbervaleHud;

public static class PerformanceChecks
{
    [KilnTest]
    public static void BoundedSelection()
    {
        var random=new Random(369117);
        var candidates=new List<(EntityId Entity,double Score,double Distance)>();
        var recent=new Dictionary<EntityId,long>();
        for(uint i=1;i<=24;i++)recent[new(i+100)]=random.Next(9);
        for(uint i=1;i<=192;i++)candidates.Add((new(i+100),random.Next(12),random.Next(6)));
        Span<(EntityId Entity,double Score,double Distance)> top=stackalloc (EntityId,double,double)[4];
        Span<(EntityId Entity,long Seen)> prior=stackalloc (EntityId,long)[24];
        for(int k=0;k<=candidates.Count;k++)
        {
            int count=0;
            foreach(var item in candidates.Take(k))EnemyServer.PushMatch(top,ref count,item.Entity,item.Score,item.Distance);
            if(!candidates.Take(k).OrderBy(m=>m.Score).ThenBy(m=>m.Distance).Take(4).SequenceEqual(top[..count].ToArray()))
                throw new InvalidOperationException("Rank drift");
        }
        int n=0;
        foreach(var pair in recent)EnemyServer.PushRecent(prior,ref n,pair.Key,pair.Value);
        if(!recent.OrderByDescending(p=>p.Value).Select(p=>(p.Key,p.Value)).SequenceEqual(prior[..n].ToArray()))throw new InvalidOperationException("Retention order drift");
        uint Before()
        {
            uint sum=0;
            var list=new List<(EntityId Entity,double Score,double Distance)>();
            foreach(var m in candidates)list.Add(m);
            foreach(var t in list.OrderBy(m=>m.Score).ThenBy(m=>m.Distance).Take(4))sum+=t.Entity.Value;
            foreach(var t in recent.OrderByDescending(p=>p.Value).ToArray())sum+=t.Key.Value;
            return sum;
        }
        uint After()
        {
            uint sum=0;
            Span<(EntityId Entity,double Score,double Distance)> best=stackalloc (EntityId,double,double)[4];
            Span<(EntityId Entity,long Seen)> ordered=stackalloc (EntityId,long)[24];
            int c=0,k=0;
            foreach(var m in candidates)EnemyServer.PushMatch(best,ref c,m.Entity,m.Score,m.Distance);
            foreach(var t in best[..c])sum+=t.Entity.Value;
            foreach(var item in recent)EnemyServer.PushRecent(ordered,ref k,item.Key,item.Value);
            foreach(var t in ordered[..k])sum+=t.Entity.Value;
            return sum;
        }
        if(Before()!=After())throw new Exception("Selection mismatch");
        var output=new List<object>();
        const int iterations=128;
        for(int i=0;i<12;i++)
        {
            bool fast=i%4==1||i%4==2;
            Func<uint> work=fast?After:Before;
            long allocated=GC.GetAllocatedBytesForCurrentThread();
            long started=Stopwatch.GetTimestamp();
            uint checksum=0;
            for(int pass=0;pass<iterations;pass++)checksum+=work();
            double us=Stopwatch.GetElapsedTime(started).TotalMicroseconds/iterations;
            long bytes=(GC.GetAllocatedBytesForCurrentThread()-allocated)/iterations;
            output.Add(new {i,fast,us,bytes,checksum});
        }
        File.WriteAllText(Path.Combine(Config.Directory,"bounded-order.json"),JsonSerializer.Serialize(output));
    }

    [KilnTest]
    public static void LateOrUntrustedData()
    {
        if(!PlayerFeed.PauseForDeath(true,false)||!PlayerFeed.PauseForDeath(null,true)||PlayerFeed.PauseForDeath(false,true))
            throw new Exception("Death and respawn policy");
        var maximum=new OwnReply(9,55,Demand.Personal,[],[]);
        if(PlayerFeed.Accept(maximum,9,55,0,1)||PlayerFeed.Accept(maximum,9,54,Demand.Personal,1)||
           PlayerFeed.Accept(maximum,9,55,Demand.Personal,2000)||
           PlayerFeed.Accept(maximum,9,55,Demand.Personal,-1))throw new Exception("Unexpected response accepted");
        var bits=Demand.Expand(Demand.Bit(Slot.Resources));
        if((bits&Demand.Personal)!=0)throw new Exception("Local resource dependency drift");
        var players=Presets.All.Single(p=>p.Name=="Multiplayer").Design;
        var prefs=new AdditionalAccess();
        if(PersonalAuthority.Filter(Demand.Visible(players),prefs)!=0)throw new Exception("Preset elevated rights");
        if(!PanelEditor.InvalidContext(2,3,ScreenKind.InGame,ScreenKind.InGame))throw new Exception("World boundary");
    }
}
