using System.Numerics;
using Kiln;

namespace EmbervaleLanterns;

public enum ArcaneQuality { Off, Low, High }

public sealed class ArcaneConfig
{
    [Comment("Local Tier IV visuals. Low reduces particles and layers. Off keeps each lantern and its light.")]
    public ArcaneQuality Quality { get; set; } = ArcaneQuality.High;

    [Comment("Animate Tier IV effects and the Arcanist crystal. Disable for still accents only.")]
    public bool Animate { get; set; } = true;

    [Comment("Lift a lit, deployed Arcanist lantern about 25 cm. Requires animation.")]
    public bool Levitate { get; set; } = true;

    [Comment("Show the Arcanist circle and Guardian ward on the ground when deployed.")]
    public bool GroundSigil { get; set; } = true;

    [Comment("Local particle, glow and sigil intensity in percent. Does not change the server light.")]
    [Range(0, 100, 5)]
    public int IntensityPercent { get; set; } = 75;

    [Comment("Maximum distance from your camera for Tier IV effects, in metres.")]
    [Range(5, 40, 1)]
    public int DistanceMetres { get; set; } = 18;
}

// One timeline per viewer and placement. Light swaps change the two visual ids,
// never the ground anchor, so a quick reversal continues from the current height.
internal sealed class ArcaneMotion
{
    private float _rise, _phase, _fade;
    public float Height { get; private set; }
    public float Yaw { get; private set; }
    public float Spin { get; private set; }
    public float Bob { get; private set; }
    public float Glow { get; private set; }
    public float Fade => _fade;
    public float Phase => _phase;

    public Quaternion SigilRotation => Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw);
    public static WorldPosition SigilCenter(WorldPosition anchor) => anchor with { Y = anchor.Y + .014 };

    internal static bool VisibleToViewer(WorldPosition? viewer, WorldPosition? lamp, int metres, bool visible, bool owner) =>
        viewer is { } eye && lamp is { } at ? InRange(eye, at, metres, visible) : owner;

    internal static bool InRange(WorldPosition eye, WorldPosition at, int metres, bool visible)
    {
        var limit = Math.Clamp(metres, 5, 40) - (visible ? 0 : 0.5);
        double x = at.X - eye.X, y = at.Y - eye.Y, z = at.Z - eye.Z;
        return x*x + y*y + z*z <= limit*limit;
    }

    public void Advance(float dt, bool lit, bool placed, bool animate, bool levitate)
    {
        dt = Math.Clamp(dt, 0, 0.1f);
        _fade = Math.Clamp(_fade + (lit ? dt : -dt) / .75f, 0, 1);
        _rise = animate && levitate && placed ? Math.Clamp(_rise + (lit ? dt : -dt) / 2, 0, 1) : 0;
        var eased = _rise * _rise * (3 - 2 * _rise);
        if (animate && (lit || _rise > 0 || _fade > 0))
            _phase = (_phase + dt) % 16;
        float angle = MathF.Tau * _phase / 16;
        Height = eased * (.25f + .02f * MathF.Sin(4 * angle));
        // Integrate angular velocity so an interrupted rise never winds backwards.
        Yaw = animate && levitate && placed
            ? (Yaw + dt * (MathF.Tau / 16) * eased) % MathF.Tau : 0;
        Spin = animate && lit ? (placed ? -2 : 1) * angle : 0;
        Bob = animate && lit ? (placed ? .003f : .002f) * MathF.Sin(6 * angle) * _fade : 0;
        Glow = _fade * (animate ? 1 + .15f * MathF.Sin(6 * angle) : 1);
        if (!animate || (!lit && _rise == 0 && _fade == 0))
            _phase = 0;
    }

    public WorldPosition Orbit(WorldPosition center, int index)
    {
        var a = _phase * (MathF.Tau * 3 / 16) + index * MathF.PI;
        return center with { X = center.X + .098 * Math.Cos(a), Z = center.Z + .098 * Math.Sin(a),
            Y = center.Y + .039 * Math.Sin(a * 2 + index * MathF.PI) };
    }
}
