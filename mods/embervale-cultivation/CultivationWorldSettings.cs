using Kiln;

namespace EmbervaleCultivation;

public sealed class CultivationWorldSettings
{
    internal const double MinMultiplier = 0.25;
    internal const double MaxMultiplier = 100;

    [Range(0, MaxMultiplier)]
    [Comment("Absolute plant growth rate for this world (0.25 to 100). Use 0 for the world's own rate.")]
    public double GrowthMultiplier { get; set; }

    [Comment("Remove the native placement-distance check from verified stock seedlings. Terrain, collisions and base permissions still apply.")]
    public bool UnrestrictedPlantingReach { get; set; }

    [Range(HarvestSweepDimensions.MinReach, HarvestSweepDimensions.MaxReach, 1)]
    [Comment("Harvest Sweep I forward reach in metres.")]
    public int HarvestSweepReachI { get; set; } = HarvestSweepDimensions.DefaultReachI;

    [Range(HarvestSweepDimensions.MinWidth, HarvestSweepDimensions.MaxWidth, HarvestSweepDimensions.WidthStep)]
    [Comment("Harvest Sweep I total width in metres.")]
    public double HarvestSweepWidthI { get; set; } = HarvestSweepDimensions.DefaultWidthI;

    [Range(HarvestSweepDimensions.MinReach, HarvestSweepDimensions.MaxReach, 1)]
    [Comment("Harvest Sweep II forward reach in metres.")]
    public int HarvestSweepReachII { get; set; } = HarvestSweepDimensions.DefaultReachII;

    [Range(HarvestSweepDimensions.MinWidth, HarvestSweepDimensions.MaxWidth, HarvestSweepDimensions.WidthStep)]
    [Comment("Harvest Sweep II total width in metres.")]
    public double HarvestSweepWidthII { get; set; } = HarvestSweepDimensions.DefaultWidthII;

    [Range(HarvestSweepDimensions.MinReach, HarvestSweepDimensions.MaxReach, 1)]
    [Comment("Harvest Sweep III forward reach in metres.")]
    public int HarvestSweepReachIII { get; set; } = HarvestSweepDimensions.DefaultReachIII;

    [Range(HarvestSweepDimensions.MinWidth, HarvestSweepDimensions.MaxWidth, HarvestSweepDimensions.WidthStep)]
    [Comment("Harvest Sweep III total width in metres.")]
    public double HarvestSweepWidthIII { get; set; } = HarvestSweepDimensions.DefaultWidthIII;

    internal static bool IsValid(double multiplier) =>
        multiplier == 0 || multiplier is >= MinMultiplier and <= MaxMultiplier;

    internal HarvestSweepDimensions ReadSweep(HarvestSweepTier tier) => tier switch
    {
        HarvestSweepTier.I => new(HarvestSweepReachI, HarvestSweepWidthI),
        HarvestSweepTier.II => new(HarvestSweepReachII, HarvestSweepWidthII),
        _ => new(HarvestSweepReachIII, HarvestSweepWidthIII)
    };

    internal void SetSweep(HarvestSweepTier tier, HarvestSweepDimensions dimensions)
    {
        switch (tier)
        {
            case HarvestSweepTier.I:
                (HarvestSweepReachI, HarvestSweepWidthI) = dimensions;
                break;
            case HarvestSweepTier.II:
                (HarvestSweepReachII, HarvestSweepWidthII) = dimensions;
                break;
            case HarvestSweepTier.III:
                (HarvestSweepReachIII, HarvestSweepWidthIII) = dimensions;
                break;
        }
    }
}
