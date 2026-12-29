using System.Numerics;

namespace EmbervaleReforged;

internal static class CelestiumMotion
{
    internal readonly record struct Part(int Mesh, float X, float Height, double Period, double Lift,
        double Cycle, double Offset, float Axis = 0, float Tilt = 0, float Wave = 0);

    internal static readonly Part[] Parts =
    [
        new(0, 0, 1.338f, -15, .025, 4.25, 0),
        new(1, .255f, 1.207f, 11.4, .013, 3.65, 1.2), new(1, -.255f, 1.207f, 12.1, .013, 3.77, 3.9),
        new(2, .313f, 1.417f, -9.4, .011, 3.23, 2.2), new(2, -.313f, 1.417f, -9.9, .011, 3.48, 5.2),
        new(3, 0, 1.338f, -10, 0, 5, 0, 55, 15, 6), new(4, 0, 1.338f, 16, 0, 8, 0, 43, -40, -10)
    ];

    // A 24-second common period makes the offline review loop continuous.
    private static readonly Part[] Ascendant =
    [
        new(16,0,1.265f,12,.011,4,0),
        new(17,0,1.265f,-8,0,6,0,55,21,5),
        new(18,0,1.265f,12,0,8,.8,43,-32,5),
        new(19,0,1.265f,-24,0,12,1.6,55,37,5),
        new(20,-.251f,1.409f,6,.011,3,0),
        new(21,.251f,1.409f,-8,.011,4,1.2),
        new(22,-.277f,1.143f,-6,.013,4,2.3),
        new(23,.277f,1.143f,8,.013,3,3.7),
        new(24,0,1.516f,24,0,6,0),
        new(25,0,1.265f,8,.012,2,1.57)
    ];

    private static readonly Part[][] Tiers = Enumerable.Range(1,11).Select(Build).ToArray();
    internal static Part[] ForTier(int tier) => Tiers[tier-1];

    private static Part[] Build(int tier)
    {
        if (tier == 11) return Ascendant;
        if (tier == 10) return Parts;
        var parts = new List<Part> {new(4+tier,0,1.29f+.004f*tier,18-.55*tier,.021+.0004*tier,4.85-.115*tier,tier*.39)};
        if (tier >= 8)
        {
            int mesh = tier == 8 ? 14 : 15;
            parts.Add(new(mesh,.204f,1.235f,-11.4,.012,3.67,1.2));
            parts.Add(new(mesh,-.204f,1.235f,-12.2,.012,3.8,3.9));
            if (tier == 9)
            {
                parts.Add(new(mesh,.243f,1.423f,9.5,.011,3.29,2.1));
                parts.Add(new(mesh,-.243f,1.423f,10.1,.011,3.48,5.2));
            }
        }
        return parts.ToArray();
    }

    internal const float Rad = MathF.PI / 180;
    internal static Quaternion Yaw(float radians) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, radians);
    internal static Quaternion Pitch(float radians) => Quaternion.CreateFromAxisAngle(Vector3.UnitX, radians);

    internal static Vector3 Orbit(in Part part,double time,float heading)
    {
        if (part.Mesh is <20 or >23) return Vector3.Zero;
        double theta=Math.Tau*(time%24)/24*(part.Mesh<=21 ? 1 : -1);
        var offset=new Vector3(part.X*((float)Math.Cos(theta)-1),0,part.X*(float)Math.Sin(theta));
        return Vector3.Transform(offset,Yaw(heading));
    }

    internal static void At(in Part part, double time, float heading, out Quaternion rotation, out double lift)
    {
        double wave = Math.Sin(Math.Tau * (time % part.Cycle) / part.Cycle + part.Offset);
        lift = part.Lift * wave;
        float turn = (float)(Math.Tau * (time % part.Period) / part.Period);
        if (part.Mesh is not (3 or 4 or 17 or 18 or 19))
        {
            rotation = Yaw(heading + turn);
            return;
        }

        double driftRate = part.Mesh>=17 ? Math.Tau/12 : .45;
        float drift = Rad * 8 * (float)Math.Sin(time * driftRate + part.Mesh);
        // Undo the model's rest tilt, spin it in its own plane and apply its current inclination.
        rotation = Yaw(heading + part.Axis * Rad + drift) * Pitch((part.Tilt + part.Wave * (float)wave) * Rad) *
            Yaw(turn) * Pitch(-part.Tilt * Rad) * Yaw(-part.Axis * Rad);
    }
}
