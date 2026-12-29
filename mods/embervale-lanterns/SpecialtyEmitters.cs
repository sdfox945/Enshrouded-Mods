using System.Numerics;
using Kiln;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    // All offsets are in the original GLB's metres relative to the chamber.
    // Placed meshes use the baked scale. Worn emitters share the light's pelvis frame.
    private static WorldPosition SpecialtyPoint(WorldPosition chamber, Vector3 delta) => chamber with
    {
        X = chamber.X + delta.X * GroundModelScale,
        Y = chamber.Y + delta.Y * GroundModelScale,
        Z = chamber.Z + delta.Z * GroundModelScale,
    };

    private static readonly Quaternion LensAxis = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);

    // Follow the slope of the canopy's keystone. Its local +Z edge points down the face.
    private static Quaternion CrestRotation(int index) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, index * MathF.PI / 2) *
        Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.Atan2(1, .49f));

    private sealed partial class ArcaneEmitters
    {
        // The four Guardian inlays on the canopy are 47 mm above the chamber.
        private static readonly Quaternion[] CrestPoses =
            [CrestRotation(0), CrestRotation(1), CrestRotation(2), CrestRotation(3)];
        private static readonly Vector3[] Crests =
        [
            new(0, .047f, .049f), new(.049f, .047f, 0),
            new(0, .047f, -.049f), new(-.049f, .047f, 0),
        ];

        public void UpdateSpecialty(DisplayEntry entry, LanternTier tier, ArcaneConfig cfg, long now)
        {
            Prepare(entry, cfg);
            bool high = cfg.Quality == ArcaneQuality.High;
            bool worn = !entry.Ground.HasValue;
            // Persistent ground accents must never be left behind a moving belt.
            // Worn layers emit short-lived sprites only, with the lit material as the still fallback.
            if (worn && !cfg.Animate)
                return;

            var pose = PelvisCorrection * entry.Fit.Tilt * WornTilt;
            var belt = worn ? GlowOffset(tier, entry.Fit) : default;
            var chamber = entry.Ground is { } anchor ? GroundGlowPosition(anchor, tier, entry.Yaw) : default;
            float amount = Math.Clamp(cfg.IntensityPercent / 100f, 0, 1);
            float gain = amount * (worn ? .64f : 1);
            float density = amount * (high ? 1 : .5f) * (worn ? .55f : 1);
            // Offset neighbouring flames. Reduce time before converting to float on long-running PCs.
            double time = now * .001 + (entry.Player.Value % 97) * .37;
            float Wave(double frequency) => cfg.Animate ? (float)Math.Sin(time * frequency) : 0;

            switch (tier.GlowName)
            {
                case "camp-glow":
                    float heat = 1 + .13f * Wave(9.7) + .085f * Wave(15.3) + .055f * Wave(23.9);
                    if (worn)
                        At(0, "camp-coals", default, heat);
                    else
                    {
                        // Face the open panes between the six evergreen silhouettes.
                        for (int i = 0; i < 4; i++)
                            At(i, "camp-flame", new((i & 1) == 0 ? .027f : -.027f, 0,
                                i < 2 ? .047f : -.047f), heat);
                    }
                    if (cfg.Animate)
                    {
                        At(4, "camp-embers", new(0, .071f, 0), 1.45f, density);
                        if (!worn && high)
                            At(5, "camp-haze", new(0, .082f, 0), heat, amount);
                    }
                    break;

                case "shroud-glow":
                    float breath = 1 + .25f * Wave(1.45);
                    At(0, worn ? "shroud-veil" : "shroud-heart", default, breath);
                    if (cfg.Animate)
                    {
                        At(1, "shroud-wisp", new(0, .04f, 0), 1.4f * breath, density);
                        if (high)
                            At(2, "shroud-mist", new(0, -.009f, 0), breath, density);
                    }
                    break;

                case "guardian-glow":
                    float ward = 1 + .09f * Wave(1.9);
                    if (worn)
                        At(0, "guardian-crown", new(0, .047f, 0), ward);
                    else
                    {
                        for (int i = 0; i < Crests.Length; i++)
                            At(i, "guardian-crest", Crests[i], ward, rotation: CrestPoses[i]);
                        if (cfg.GroundSigil)
                            PlayLayer(entry, now, 4, "guardian-ward", ArcaneMotion.SigilCenter(entry.Ground!.Value),
                                gain * ward, 1, default);
                    }
                    if (cfg.Animate)
                        At(5, "guardian-sparks", new(0, .085f, 0), 1.55f, density);
                    break;

                case "wayfarer-glow":
                    // The glass faces model +Z. Narrow crossed ribbons suggest a shaft
                    // on the placed lens. Independent point lights carry the actual throw.
                    float focus = .94f + .06f * Wave(2.1) + .22f * MathF.Pow(Math.Max(0, Wave(1.2)), 12);
                    At(0, worn ? "wayfarer-glint" : "wayfarer-optic", new(0, 0, .005f), focus);
                    if (cfg.Animate)
                        At(1, "wayfarer-dust", new(0, 0, .012f), focus * 1.6f, density, LensAxis);
                    if (!worn && high && entry.Reach>=1)
                    {
                        // A 0.92 m square quad starts 6 mm beyond the glass.
                        At(2, "wayfarer-shaft", new(0, 0, .310f), focus);
                        At(3, "wayfarer-shaft", new(0, 0, .310f), focus,
                            rotation: Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2));
                    }
                    break;
            }

            void At(int index, string block, Vector3 delta, float intensity, float count = 1, Quaternion? rotation = null)
            {
                var offset = worn ? new Offset(belt + Vector3.Transform(delta, pose),
                    Rotation: pose * (rotation ?? Quaternion.Identity)) : default;
                if (!worn && entry.Yaw!=0)
                {
                    var heading=Heading(entry.Yaw);
                    delta=Vector3.Transform(delta,heading);
                    rotation=heading*(rotation??Quaternion.Identity);
                }
                PlayLayer(entry, now, index, block, worn ? null : SpecialtyPoint(chamber, delta),
                    intensity * gain, count, offset, rotation);
            }
        }
    }
}
