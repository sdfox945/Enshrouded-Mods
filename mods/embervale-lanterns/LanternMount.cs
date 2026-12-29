using Kiln;

namespace EmbervaleLanterns;

public enum GarmentMode { Automatic, Visible, Hidden }

public sealed class LanternAppearanceConfig
{
    [Comment("Shift+L opens Adjust outfit and quick settings. Off uses fixed trim. Check Torso and Leg appearance if the fit seems wrong.")]
    public bool AutomaticFitting { get; set; }=true;
    [Comment("Use saved corrections for this character and outfit while automatic fitting is enabled.")]
    public bool RememberOutfits { get; set; }=true;
    [Comment("Fitting only. Automatic uses equipped clothing and Kiln overrides. Visible keeps the equipped shape. Hidden ignores the torso for all outfits. This does not change armor visibility.")]
    public GarmentMode TorsoAppearance { get; set; }
    [Comment("Fitting only. Automatic uses equipped clothing and Kiln overrides. Visible keeps the equipped shape. Hidden ignores the legs for all outfits. This does not change armor visibility.")]
    public GarmentMode LegAppearance { get; set; }
    [Range(-8,8,1), Comment("Default forward correction in cm. Negative moves back.")]
    public int ForwardCm { get; set; }
    [Range(-15,15,1), Comment("Default rotation relative to the outward resting tilt in degrees.")]
    public int RotationDegrees { get; set; }

    [Comment("Default horizontal correction in cm. Negative moves inward. Use Adjust outfit for a saved fit.")]
    [Range(LanternMount.MinTrimCm, LanternMount.MaxTrimCm, 1)]
    public int BeltOffsetCm { get; set; }

    [Comment("Default height correction in cm. Negative lowers the clip. Use Adjust outfit for a saved fit.")]
    [Range(-10, 10, 1)]
    public int BeltHeightCm { get; set; }

}

public sealed class PersonalPreferences
{
    [Comment("What the lantern does when equipped or when you enter a world.")]
    public LanternStartup StartMode { get; set; }

    [Comment("Light at night and extinguish at dawn. A manual toggle lasts until the next day/night transition.")]
    public bool AutoAtNight { get; set; }

    [Comment("Leave my deployed lantern for teammates even when I walk beyond the server's automatic recall distance.")]
    public bool LeaveDeployed { get; set; }

}

public sealed class PlayerSettings
{
    public LanternAppearanceConfig LanternPosition { get; set; }=new();
    public PersonalPreferences PersonalPreferences { get; set; }=new();
    public WarmthVisualSettings WarmthDomeAndParticles { get; set; }=new();
    public ArcaneConfig LanternVisualEffects { get; set; }=new();

    internal GearPreferences Preferences
    {
        get
        {
            var a=LanternPosition;
            var p=PersonalPreferences;
            return GearPreferences.Normalize(a.BeltOffsetCm,a.BeltHeightCm,p.StartMode,p.AutoAtNight,p.LeaveDeployed) with
            {
                Manual=!a.AutomaticFitting, HiddenTorso=a.TorsoAppearance==GarmentMode.Hidden,
                HiddenLegs=a.LegAppearance==GarmentMode.Hidden,
                VisibleMask=(byte)((a.TorsoAppearance==GarmentMode.Visible?1:0) | (a.LegAppearance==GarmentMode.Visible?2:0)),
                Forward=(short)Math.Clamp(a.ForwardCm,-8,8),Roll=(short)Math.Clamp(a.RotationDegrees,-15,15)
            };
        }
    }
}

public sealed class DiagnosticOptions
{
    [Comment("Log one estimate with Capture fit. No automatic logging or player identifiers.")]
    public bool FittingDiagnostics { get; set; }
    [Comment("Log Wayfarer light sources when deployment or clearance changes.")]
    public bool WayfarerDiagnostics { get; set; }
}
public sealed class DiagnosticSettings
{
    public DiagnosticOptions AdvancedDiagnostics { get; set; }=new();
}

internal static class LanternMount
{
    internal const int MinTrimCm = -10;
    internal const int MaxTrimCm = 8;
    internal static short ClampTrim(int trimCm) => (short)Math.Clamp(trimCm, MinTrimCm, MaxTrimCm);
}
