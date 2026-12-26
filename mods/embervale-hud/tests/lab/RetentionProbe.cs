using Kiln;
using Kiln.Testing;
using System.Text.Json;
using System.Diagnostics;
using System.Reflection;

namespace EmbervaleHud;

public static class RetentionProbe
{
    private static InspectRequest Decode(byte[] encoded)
    {
        var reader = new NetReader(encoded);
        return InspectRequest.Decode(ref reader);
    }

    // Only calls this mod's event handler. No gameplay damage or artificial network traffic.
    [KilnTest]
    public static async Task TimedCombatEventGaps()
    {
        var settings = Config.All.OfType<ModConfig<ServerSettings>>().Single();
        var server = new EnemyServer(settings);
        var origin = new WorldPosition(3805.8, 833.0, 1433.8);
        var p = await Spawn.Entity("1_Player", origin);
        var other = await Spawn.Entity("1_Player", origin with { X = origin.X - 4 });
        var a = await Spawn.Entity("Enemy_Vukah_Melee",origin with { X = origin.X + 4 });
        var next = await Spawn.Entity("Enemy_Vukah_Melee",origin with { X = origin.X + 8 });
        await Task.Delay(250);
        var remember = typeof(EnemyServer).GetMethod("Remember",BindingFlags.NonPublic|BindingFlags.Instance)!;
        var sight = settings.Value.Targets.RequireVoxelVisibility;
        var result = new List<object>();
        uint sequence = 0;
        var sessions=(System.Collections.IDictionary)typeof(EnemyServer).GetField("_players",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(server)!;
        bool Remembered(EntityId viewer,EntityId target)
        {
            var data = sessions[viewer]!;
            return ((Dictionary<EntityId,long>)data.GetType().GetProperty("Recent")!.GetValue(data)!).ContainsKey(target);
        }
        InspectRequest Query(EntityId aim) => new(11,++sequence,aim,true,true,true,true,true);
        void Record(EntityId player, EntityId e, bool damage) => remember.Invoke(server,[player,e,damage]);
        try
        {
            if(!settings.TrySet("targets.requireClearVoxelLineOfSight",false,out var err)) throw new Exception(err);
            foreach(var gap in new[]{150,700,950,1800,3200})
            {
                server.Clear();
                if(!server.TryRequest(p,Query(next),out var first) ||
                   !server.TryRequest(other,Query(a),out _))throw new Exception("Initial target missing");
                var start=Stopwatch.GetTimestamp();
                Record(p,next,false);
                await Task.Delay(gap);
                var elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                Record(p,a,true);
                Record(other,next,false);
                bool keptHit=Remembered(p,a), keptAggro=Remembered(other,next);
                if(!server.TryRequest(p,Query(next),out var after) ||
                   !server.TryRequest(other,Query(a),out var guest))throw new Exception("No response");
                bool hit=after.Overhead.Any(v=>v.Entity==a);
                bool aggro=guest.Overhead.Any(v=>v.Entity==next);
                bool aimed=after.Crosshair?.Entity==next && guest.Crosshair?.Entity==a;
                await Task.Delay(150);
                if(!server.TryRequest(p,Query(a),out var swapped)) throw new Exception("No response on retarget");
                if (!keptHit || !keptAggro) throw new Exception("Dropped combat events during idle gap");
                result.Add(new{gap,elapsed,keptHit,keptAggro,aimed,hit,aggro,combat=after.InCombat,retainedPrevious=swapped.Overhead.Any(v=>v.Entity==next),swapped=swapped.Crosshair?.Entity==a});
            }
            // Suspending a view is different from explicitly switching it off.
            // Stop only this viewer and retain the existing throttle.
            if (server.TryRequest(p, InspectionProvider.Withdrawal(999), out _))
                throw new Exception("Unexpected acknowledgement");
            Record(p,a,true);
            if (!Remembered(p,a)) throw new Exception("Wrong session cleared interest");
            var w = new NetWriter();
            InspectionProvider.Withdrawal(11).Encode(w);
            var stop = Decode(w.ToArray());
            if (w.ToArray().Length != 14 || server.TryRequest(p, stop, out _) || server.TryRequest(p,stop,out _))
                throw new Exception("Invalid end-of-interest frame");
            Record(p,a,true);
            Record(other,next,true);
            if (Remembered(p,a) || !Remembered(other,next)) throw new Exception("Viewer isolation failed");
            if (server.TryRequest(p,Query(a),out _)) throw new Exception("Withdrawal bypassed rate limit");
            await Task.Delay(150);
            if (!server.TryRequest(p,Query(next),out _)) throw new Exception("Could not resume");
            Record(p,a,true);
            if(!Remembered(p,a)) throw new Exception("Could not restore event delivery");
            server.Forget(p);
            Record(p,a,true);
            if (!server.TryRequest(p,Query(next),out var clean) || clean.Overhead.Any(v=>v.Entity==a))
                throw new Exception("Retained data after departure");
            var path=Path.Combine(Config.Directory,"m1b-gap-probe.json");
            File.WriteAllText(path,JsonSerializer.Serialize(result));
        }
        finally
        {
            if(!settings.TrySet("targets.requireClearVoxelLineOfSight",sight,out var why))throw new Exception(why);
        }
    }
}
