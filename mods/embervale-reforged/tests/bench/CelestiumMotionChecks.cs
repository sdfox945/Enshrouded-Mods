using System.Diagnostics;
using System.Numerics;
using EmbervaleReforged;

internal static class CelestiumMotionChecks
{
    public static void Run()
    {
        var lineup=Enumerable.Range(1,11).SelectMany(tier=>CelestiumMotion.ForTier(tier)).ToArray();
        Require(lineup.Length==32);
        for (int tier=1;tier<=11;tier++)
        {
            var row=CelestiumMotion.ForTier(tier);
            Require(row.Length==(tier<8?1:tier==8?3:tier==9?5:tier==10?7:10));
            Require(row.All(p=>p.Height-p.Lift-(p.X==0?.22:.051)>.975));
            Require(row.Count(p=>p.Mesh is 3 or 4 or 17 or 18 or 19)==(tier==10?2:tier==11?3:0));
        }
        foreach (var part in lineup)
        {
            Quaternion previous = default;
            double lastHeight = 0;
            double low = 0, high = 0;
            for (int i = 0; i < 60 * 240; i++)
            {
                double time = 123456 + i / 60d;
                CelestiumMotion.At(part, time, .81f, out var rotation, out double lift);
                Require(Math.Abs(rotation.LengthSquared() - 1) < .00001);
                if (i > 0)
                    Require(Math.Abs(Quaternion.Dot(rotation, previous)) > .9999 && Math.Abs(lift - lastHeight) < .0007);
                if (part.Mesh is not (3 or 4 or 17 or 18 or 19) && i > 0)
                {
                    var delta = rotation * Quaternion.Inverse(previous);
                    Require(Math.Sign(delta.Y * delta.W) == Math.Sign(part.Period));
                }
                if (part.Mesh is 3 or 4 or 17 or 18 or 19)
                {
                    var rest = CelestiumMotion.Yaw(part.Axis * CelestiumMotion.Rad) *
                        CelestiumMotion.Pitch(part.Tilt * CelestiumMotion.Rad);
                    var normal = Vector3.Transform(Vector3.UnitY, rotation * rest);
                    var tilt = Math.Acos(normal.Y) / CelestiumMotion.Rad;
                    Require(Math.Abs(tilt - Math.Abs(part.Tilt)) <= Math.Abs(part.Wave) + .001);
                }
                low = Math.Min(lift, low);
                high = Math.Max(lift, high);
                previous = rotation;
                lastHeight = lift;
            }
            Require(Math.Abs(low + part.Lift) < .00001 && Math.Abs(high - part.Lift) < .00001);
        }

        const int frames = 50000;
        var asc=CelestiumMotion.ForTier(11);
        for (int frame=0;frame<=1440;frame++)
        {
            double time=frame/60d;
            for (int i=0;i<asc.Length;i++)
            {
                var part=asc[i];
                CelestiumMotion.At(part,time,.73f,out var rotation,out var lift);
                CelestiumMotion.At(part,time+24,.73f,out var next,out var after);
                Require(Math.Abs(Quaternion.Dot(rotation,next))>.99999 && Math.Abs(lift-after)<1e-6);
                var delta=CelestiumMotion.Orbit(part,time,.73f);
                Require(Vector3.Distance(delta,CelestiumMotion.Orbit(part,time+24,.73f))<.00001);
                if (i is >=4 and <=7)
                {
                    var centre=Vector3.Transform(new Vector3(part.X,0,0),CelestiumMotion.Yaw(.73f))+delta;
                    Require(centre.Length()>.24 && centre.Length()<.29);
                }
            }
        }
        float checksum = 0;
        var timer = Stopwatch.StartNew();
        long allocations = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 0; frame < frames; frame++)
            foreach (var part in lineup)
                {
                    CelestiumMotion.At(part, frame / 60d, .13f, out var rotation, out var lift);
                    checksum += rotation.W + (float)lift;
                }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - allocations;
        timer.Stop();
        Require(bytes == 0 && float.IsFinite(checksum));
        Console.WriteLine($"PASS 460800 motion samples. 32 poses in {timer.Elapsed.TotalMicroseconds / frames:F3} µs, {bytes} B allocated per measured loop.");
    }

    public static void Export(string output)
    {
        foreach(int tier in new[]{1,8,9,10,11})
        {
            var frames=Enumerable.Range(0,tier==11?288:96).Select(frame=>CelestiumMotion.ForTier(tier).Select(part=>{
                CelestiumMotion.At(part,frame/12d,0,out var q,out double lift);
                var shift=CelestiumMotion.Orbit(part,frame/12d,0);
                return new { part.Mesh,X=part.X+shift.X,Z=shift.Z, Height=part.Height+lift,Rotation=new[]{q.W,q.X,-q.Z,q.Y} };
            }).ToArray()).ToArray();
            File.WriteAllText(Path.Combine(output,$"motion-{tier}.json"),System.Text.Json.JsonSerializer.Serialize(frames));
        }
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Celestium motion regression.");
    }
}
