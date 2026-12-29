using System.Numerics;
using Kiln;

namespace EmbervaleLanterns;

internal readonly record struct SwayPose(float Outward, float Forward)
{
    // The original lateral arc is outward-only. Smoothly narrow pitch near
    // the garment without sacrificing the clearance of the outward swing.
    internal SwayPose Constrain(byte percent)
    {
        float t=Math.Clamp(percent*.01f,.25f,1);
        float scale=t*t*(3-2*t);
        return new(Outward,Forward*(.25f+.75f*scale));
    }
    public Quaternion Rotation =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitX, Forward) *
        Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Outward);
}

internal sealed class LanternSway
{
    private const double SampleInterval = 0.12;
    private const double ResetInterval = 0.45;
    internal const float MaxOutward = 10 * MathF.PI / 180;
    private WorldPosition? _sample;
    private double _sampleAt;
    private double? _lastFrame;
    private float _target;
    private float _amplitude;
    private float _phase;

    public SwayPose Advance(WorldPosition? position, double now)
    {
        var elapsed = now - (_lastFrame ?? now);
        _lastFrame = now;
        if (_sample is null || position is null || elapsed > ResetInterval)
        {
            _sample = position;
            _sampleAt = now;
            _target = 0;
            if (elapsed > ResetInterval)
                _amplitude = _phase = 0;
        }
        else if (now - _sampleAt >= SampleInterval)
        {
            var dx = position.Value.X - _sample.Value.X;
            var dz = position.Value.Z - _sample.Value.Z;
            var speed = Math.Sqrt(dx * dx + dz * dz) / (now - _sampleAt);
            _target = speed < 9 && now - _sampleAt <= ResetInterval
                ? Math.Clamp((float)((speed - 0.45) / 4), 0, 1)
                : 0;
            _sample = position;
            _sampleAt = now;
        }

        var seconds = (float)Math.Clamp(elapsed, 0, 0.1);
        _amplitude += (_target - _amplitude) * (1 - MathF.Exp(-8 * seconds));
        if (_target == 0 && _amplitude < 0.005f)
        {
            _amplitude = _phase = 0;
            return default;
        }

        _phase = (_phase + seconds * (1.45f + 0.9f * _amplitude) * MathF.Tau) % MathF.Tau;
        // The worn lantern starts at 20° outward. This motion can only add clearance in X.
        // Pitch rotates about X after the outward rotation, so it preserves that clearance.
        var outward = MaxOutward * _amplitude * (1 - MathF.Cos(_phase)) * 0.5f;
        return new SwayPose(outward, outward * 0.6f * MathF.Sin(_phase));
    }
}
