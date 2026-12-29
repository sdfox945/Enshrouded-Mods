using System.Numerics;
using Kiln;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    // A single viewer owns at most six cosmetic handles per lantern, separate from its light.
    // A moving source leaves the short-lived particles it emitted behind.
    private sealed partial class ArcaneEmitters
    {
        private const int Capacity = 6;
        private readonly float[] _gain = new float[Capacity];
        private enum Layer { Dust, Pulse, Sigil, Blue, Violet }
        private readonly VfxHandle[] _handles = new VfxHandle[Capacity];
        public int PlayingCount => Vfx.Available ? _handles.Count(h => !h.IsNone && Vfx.IsPlaying(h)) : 0;
        private readonly long[] _retry = new long[Capacity];
        private (HipPose Fit, ArcaneQuality Quality, int Intensity, bool Animate, bool Sigil, float Yaw, float Reach) _settings;

        public void StopAll()
        {
            for (int i = 0; i < _handles.Length; i++)
            {
                var handle = _handles[i];
                _handles[i] = default;
                _retry[i] = 0;
                if (!handle.IsNone && Vfx.Available)
                    Vfx.Stop(handle, immediate: true);
            }
        }

        private void Prepare(DisplayEntry entry, ArcaneConfig cfg)
        {
            var settings = (entry.Fit, cfg.Quality, cfg.IntensityPercent, cfg.Animate, cfg.GroundSigil, entry.Yaw, entry.Reach);
            if (_settings != settings)
            {
                StopAll();
                _settings = settings;
            }
        }

        public void Update(DisplayEntry entry, ArcaneMotion motion, ArcaneConfig cfg, long now)
        {
            Prepare(entry, cfg);
            bool high = cfg.Quality == ArcaneQuality.High;
            float amount = Math.Clamp(cfg.IntensityPercent / 100f, 0, 1);
            float level = amount * motion.Fade;
            if (entry.Ground is { } anchor)
            {
                var baseLight = GroundGlowPosition(anchor, ArcaneTier);
                var center = baseLight with { Y = baseLight.Y + motion.Height };
                // Only additive sprites use these gains. The functional light
                // remains controlled by the server's per-lantern settings.
                Emit(Layer.Pulse, "arcanist-pulse", center, 1.25f * amount * motion.Glow, 1);
                if (cfg.Animate)
                    Emit(Layer.Dust, "arcanist-dust", center, 1.65f * level, amount * (high ? 1 : .55f));
                if (cfg.GroundSigil)
                {
                    // Particle spin rolls around Z, tipping a horizontal quad on edge.
                    // Use the cage's vertical axis and leave the footprint fixed.
                    var yaw = cfg.Animate ? motion.SigilRotation : Quaternion.Identity;
                    Emit(Layer.Sigil, cfg.Animate ? "arcanist-circle" : "arcanist-still-circle",
                        ArcaneMotion.SigilCenter(anchor), 1.35f * level, 1, yaw);
                }
                if (cfg.Animate && Vfx.MoveAvailable)
                {
                    Emit(Layer.Blue, "arcanist-orbit", motion.Orbit(center, 0), 1.6f * level, high ? 1 : .55f);
                    if (high)
                        Emit(Layer.Violet, "arcanist-violet", motion.Orbit(center, 1), 1.5f * level, .85f);
                }
            }
            else
            {
                Emit(Layer.Pulse, "arcanist-pulse", null, .7f * amount * motion.Glow, 1);
                if (cfg.Animate)
                    Emit(Layer.Dust, "arcanist-worn", null, 1.1f * level, amount * (high ? 1 : .5f));
            }

            void Emit(Layer layer, string block, WorldPosition? point, float brightness, float count,
                Quaternion? rotation = null)
            {
                PlayLayer(entry, now, (int)layer, block, point, brightness, count,
                    point.HasValue ? default : new Offset(GlowOffset(ArcaneTier, entry.Fit)),
                    rotation, moving: layer != Layer.Sigil || cfg.Animate);
            }
        }

        private void PlayLayer(DisplayEntry entry, long now, int index, string block, WorldPosition? point,
            float brightness, float count, Offset attachment, Quaternion? rotation = null, bool moving = false)
        {
            var handle = _handles[index];
            if (handle.IsNone || !Vfx.IsPlaying(handle))
            {
                if (!entry.Lit || now < _retry[index])
                    return;
                _retry[index] = now + 1500;
                var id = VfxId.Named(ModId, block);
                var args = new VfxParams().Set("brightness", brightness).Set("count", count);
                handle = point is { } at
                    ? Vfx.PlayAt(id, at, rotation: rotation, parameters: args, lifetime: Vfx.UntilStopped)
                    : Vfx.PlayOn(id, entry.Player, Slot.Pelvis, attachment,
                        parameters: args.Set("size", .72f), lifetime: Vfx.UntilStopped);
                if (handle.IsRemote)
                {
                    Vfx.Stop(handle, immediate: true);
                    return;
                }
                _handles[index] = handle;
                _gain[index] = brightness;
                return;
            }
            if (moving && point.HasValue && Vfx.MoveAvailable)
                Vfx.Move(handle, point.Value, rotation);
            if (_gain[index] != brightness)
            {
                Vfx.Set(handle, "brightness", brightness);
                _gain[index] = brightness;
            }
        }
    }
}
