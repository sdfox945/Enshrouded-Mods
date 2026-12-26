using Kiln;
using Kiln.Testing;
using System.Diagnostics;
using System.Text.Json;

namespace EmbervaleHud;

public static class InspectionLoad
{
    [KilnTest]
    public static async Task TwoViewerInspection()
    {
        var config=Config.All.OfType<ModConfig<ServerSettings>>().Single();
        var service=new EnemyServer(config);
        var origin=new WorldPosition(3805.8,833.0,1433.8);
        var p = await Spawn.Entity("1_Player",origin);
        var q = await Spawn.Entity("1_Player",origin with { X=origin.X-4 });
        var a = await Spawn.Entity("Enemy_Vukah_Melee", origin with { X=origin.X+6 });
        var b = await Spawn.Entity("Enemy_Vukah_Melee", origin with { X=origin.X+8 });
        var data=new List<object>();
        await Task.Delay(250);
        var start=Stopwatch.GetTimestamp();
        for(int i=0;i<72;i++)
        {
            foreach (var player in new[] {p,q})
            {
                var req=new InspectRequest(7,(uint)(i+1),i%2==0?a:b,true,true,true,i%3==0,true);
                var w=new NetWriter();
                req.Encode(w);
                int input=w.ToArray().Length;
                var at=Stopwatch.GetTimestamp();
                bool ok=service.TryRequest(player,req,out var result);
                var micros=Stopwatch.GetElapsedTime(at).TotalMicroseconds;
                if(!ok) throw new Exception("Rejected inspection");
                var response=new NetWriter();
                result.Encode(response);
                data.Add(new {i,elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds,micros,input,
                    output=response.ToArray().Length,matched=result.Crosshair?.Entity==req.Aim,labels=result.Overhead.Length});
            }
            await Task.Delay(150);
        }
        File.WriteAllText(Path.Combine(Config.Directory,"m1b-load.json"),
            JsonSerializer.Serialize(new {durationMs=Stopwatch.GetElapsedTime(start).TotalMilliseconds,data}));
    }
}
