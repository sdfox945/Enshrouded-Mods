using System.Globalization;
using Kiln;

namespace EmbervaleCultivation;

internal static class HarvestMaturity
{
    internal static bool IsMature(string? stage, bool lastStage)
    {
        // Aloe's full harvest stage has a later dried-out stage. Its earlier small harvest is still growing.
        if (stage is not null &&
            (stage.EndsWith("_harvest_small", StringComparison.OrdinalIgnoreCase) ||
             stage.EndsWith("_driedUp", StringComparison.OrdinalIgnoreCase)))
            return false;
        return lastStage || stage?.EndsWith("_harvest", StringComparison.OrdinalIgnoreCase) == true;
    }
}

internal enum HarvestSweepTier : byte { I = 1, II, III }

internal readonly record struct HarvestSweepDimensions(int Reach, double Width)
{
    internal const int MinReach = 4;
    internal const int MaxReach = 64;
    internal const double MinWidth = 1;
    internal const double MaxWidth = 15;
    internal const double WidthStep = 0.5;

    internal const int DefaultReachI = 16;
    internal const int DefaultReachII = 24;
    internal const int DefaultReachIII = 32;
    internal const double DefaultWidthI = 1.5;
    internal const double DefaultWidthII = 4;
    internal const double DefaultWidthIII = 7;

    internal static HarvestSweepDimensions Default(HarvestSweepTier tier) => tier switch
    {
        HarvestSweepTier.I => new(DefaultReachI, DefaultWidthI),
        HarvestSweepTier.II => new(DefaultReachII, DefaultWidthII),
        _ => new(DefaultReachIII, DefaultWidthIII)
    };

    internal bool Valid => Reach is >= MinReach and <= MaxReach && Width is >= MinWidth and <= MaxWidth &&
        double.IsInteger(Width / WidthStep);

    internal HarvestSweepDimensions Bounded(HarvestSweepTier tier)
    {
        var width = double.IsFinite(Width) ? Width : Default(tier).Width;
        width = Math.Clamp(width, MinWidth, MaxWidth);
        return new(Math.Clamp(Reach, MinReach, MaxReach), Math.Round(width / WidthStep) * WidthStep);
    }

    internal static HarvestSweepDimensions? Parse(string? reach, string? width)
    {
        if (!int.TryParse(reach, NumberStyles.Integer, CultureInfo.InvariantCulture, out int metres) ||
            !double.TryParse(width, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite |
                NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double totalWidth))
            return null;

        var dimensions = new HarvestSweepDimensions(metres, totalWidth);
        return dimensions.Valid ? dimensions : null;
    }
}

internal readonly record struct HarvestVisual(WorldPosition Origin, double X, double Z, HarvestSweepTier Tier,
    HarvestSweepDimensions Dimensions)
    : INetMessage<HarvestVisual>
{
    internal const double PickupMargin = 0.75;
    private const double MaximumHeightDifference = 2.5;
    internal int Length => Dimensions.Reach;
    internal double Width => Dimensions.Width;
    internal double HalfWidth => Width / 2;
    internal double Duration => Math.Max(0.85, Length / 28.0);
    internal int SwirlArcs => (int)Tier + 1;

    internal WorldPosition At(double progress) =>
        Origin with { X = Origin.X + X * Length * progress, Z = Origin.Z + Z * Length * progress };

    internal WorldPosition EdgeAt(double progress, int side)
    {
        var center = At(progress);
        double across = side * HalfWidth;
        return center with { X = center.X - Z * across, Z = center.Z + X * across };
    }

    internal bool Valid => double.IsFinite(Origin.X) && double.IsFinite(Origin.Y) && double.IsFinite(Origin.Z) &&
        Enum.IsDefined(Tier) && X * X + Z * Z is > 0.99 and < 1.01 && Dimensions.Valid;

    internal bool Contains(WorldPosition target) => Contains(target, 0);

    internal bool ContainsPickup(WorldPosition target) => Contains(target, PickupMargin);

    internal double SearchRadius(double margin = 0)
    {
        var (end, edge) = Extent(margin);
        return Math.Sqrt(end * end + edge * edge + MaximumHeightDifference * MaximumHeightDifference);
    }

    private (double End, double Edge) Extent(double margin) =>
        (Math.Min(Length + margin, HarvestSweepDimensions.MaxReach),
            Math.Min(HalfWidth + margin, HarvestSweepDimensions.MaxWidth / 2));

    private bool Contains(WorldPosition target, double margin)
    {
        double dx = target.X - Origin.X, dz = target.Z - Origin.Z;
        double along = dx * X + dz * Z;
        var (end, edge) = Extent(margin);
        return along >= -margin && along <= end &&
            Math.Abs(dx * Z - dz * X) <= edge &&
            Math.Abs(target.Y - Origin.Y) <= MaximumHeightDifference;
    }

    public void Encode(NetWriter writer) =>
        writer.Double(Origin.X).Double(Origin.Y).Double(Origin.Z).Double(X).Double(Z)
            .Byte((byte)Tier).Int32(Length).Double(Width);

    public static HarvestVisual Decode(ref NetReader reader) =>
        new(new WorldPosition(reader.Double(), reader.Double(), reader.Double()),
            reader.Double(), reader.Double(), (HarvestSweepTier)reader.Byte(),
            new HarvestSweepDimensions(reader.Int32(), reader.Double()));
}

