using Kiln;

namespace EmbervaleLanterns;

public enum LanternStartup : byte
{
    Lit,
    Extinguished,
    RememberLastState,
}

public enum LanternRange : byte
{
    Standard,
    Shorter,
    Shortest,
    Longer,
    Longest,
}

public sealed class LanternLightingConfig
{
    [Comment("Scrap lantern light radius. Standard is 5 m. Other choices are 3, 1, 7 and 9 m.")]
    [Synced]
    public LanternRange ScrapRange { get; set; }
    [Comment("Scrap lantern brightness relative to its normal output.")]
    [Range(0.25, 3, 0.05)]
    [Synced]
    public double ScrapBrightness { get; set; } = 1;

    [Comment("Copper lantern light radius. Standard is 8 m. Other choices are 6, 4, 10 and 12 m.")]
    [Synced]
    public LanternRange CopperRange { get; set; }
    [Comment("Copper lantern brightness relative to its normal output.")]
    [Range(0.25, 3, 0.05)]
    [Synced]
    public double CopperBrightness { get; set; } = 1;

    [Comment("Globe lantern light radius. Standard is 11 m. Other choices are 9, 7, 13 and 15 m.")]
    [Synced]
    public LanternRange GlobeRange { get; set; }
    [Comment("Globe lantern brightness relative to its normal output.")]
    [Range(0.25, 3, 0.05)]
    [Synced]
    public double GlobeBrightness { get; set; } = 1;

    [Comment("Camp Lantern radius when placed. Standard is 14 m. Worn radius is 2 m shorter.")]
    [Synced]
    public LanternRange CampRange { get; set; }
    [Comment("Camp Lantern brightness relative to its normal output.")]
    [Range(0.25, 3, 0.05)]
    [Synced]
    public double CampBrightness { get; set; } = 1;

    [Comment("Shroud Lantern light radius. Standard is 9 m. Other choices are 7, 5, 11 and 13 m.")]
    [Synced]
    public LanternRange ShroudRange { get; set; }
    [Comment("Shroud Lantern brightness relative to its normal output.")]
    [Range(0.25, 3, 0.05)]
    [Synced]
    public double ShroudBrightness { get; set; } = 1;

    [Comment("Guardian Lantern light radius. Standard is 10 m. Other choices are 8, 6, 12 and 14 m.")]
    [Synced]
    public LanternRange GuardianRange { get; set; }
    [Comment("Guardian Lantern brightness relative to its normal output.")]
    [Range(0.25, 3, 0.05)]
    [Synced]
    public double GuardianBrightness { get; set; } = 1;

    [Comment("Wayfarer's Lantern light radius. Standard is 15 m. Other choices are 13, 11, 17 and 19 m.")]
    [Synced]
    public LanternRange WayfarerRange { get; set; }
    [Comment("Wayfarer's Lantern brightness relative to its normal output.")]
    [Range(0.25, 3, 0.05)]
    [Synced]
    public double WayfarerBrightness { get; set; } = 1;

    [Comment("Arcanist's Lantern light radius. Standard is 11 m. Other choices are 9, 7, 13 and 15 m.")]
    [Synced]
    public LanternRange ArcanistRange { get; set; }
    [Comment("Arcanist's Lantern brightness relative to its normal output.")]
    [Range(0.25, 3, 0.05)]
    [Synced]
    public double ArcanistBrightness { get; set; } = 1;

    internal LightTuning ForLantern(string glowName) => glowName switch
    {
        "scrap-glow" => LightTuning.Normalize(ScrapRange, ScrapBrightness),
        "copper-glow" => LightTuning.Normalize(CopperRange, CopperBrightness),
        "globe-glow" => LightTuning.Normalize(GlobeRange, GlobeBrightness),
        "camp-glow" => LightTuning.Normalize(CampRange, CampBrightness),
        "shroud-glow" => LightTuning.Normalize(ShroudRange, ShroudBrightness),
        "guardian-glow" => LightTuning.Normalize(GuardianRange, GuardianBrightness),
        "wayfarer-glow" => LightTuning.Normalize(WayfarerRange, WayfarerBrightness),
        "arcanist-glow" => LightTuning.Normalize(ArcanistRange, ArcanistBrightness),
        _ => LightTuning.Default,
    };
}

internal readonly record struct LightTuning(LanternRange Range, float Brightness)
{
    internal static readonly LightTuning Default = new(LanternRange.Standard, 1);

    internal static LightTuning Normalize(LanternRange range, double brightness) =>
        new(Enum.IsDefined(range) ? range : LanternRange.Standard,
            double.IsFinite(brightness) ? (float)Math.Clamp(brightness, 0.25, 3) : 1);

    internal VfxId Effect(VfxId standard, string name) => Range == LanternRange.Standard ? standard :
        VfxId.Named("embervale-lanterns", $"{name}-{Range.ToString().ToLowerInvariant()}");
}

internal sealed class LanternLightState(bool initialLit)
{
    private bool _manualLit = initialLit;
    private bool? _overrideAtNight;
    internal bool? SavedLit { get; set; }

    internal static bool Initial(LanternStartup startup, bool? remembered) => startup switch
    {
        LanternStartup.Extinguished => false,
        LanternStartup.RememberLastState => remembered ?? true,
        _ => true,
    };

    internal bool IsLit(bool? night)
    {
        if (night != _overrideAtNight)
            _overrideAtNight = null;
        return night is null || _overrideAtNight.HasValue ? _manualLit : night.Value;
    }

    internal void SetManual(bool lit, bool? night)
    {
        _manualLit = lit;
        _overrideAtNight = night;
    }

    internal void ClearOverride() => _overrideAtNight = null;
}

public sealed record LanternSavedLight(bool Lit);
