using Kiln;

namespace EmbervaleCultivation;

internal readonly record struct CropSite(WorldPosition? Root, WorldPosition? Stage = null);

internal readonly record struct SpringlandsDirt(byte Regular, byte Fertile)
{
    internal bool Matches(byte first, byte second) =>
        (first == Regular && second == Fertile) || (first == Fertile && second == Regular);
}

internal static class GridSoil
{
    internal static byte TerrainId(VoxelRayHit? hit)
    {
        if (hit is null)
            return 0;

        // The ray's 32-bit Material value is separate from the voxel palette ID used by the placement cursor.
        var voxel = new Voxel(hit.Voxel);
        return voxel.IsBuilding || voxel.IsAir ? (byte)0 : voxel.Material;
    }

    internal static byte ReferenceId(VoxelRayHit? anchor, byte cursorMaterial)
    {
        var soil = TerrainId(anchor);
        return soil != 0 ? soil : cursorMaterial < 128 ? cursorMaterial : (byte)0;
    }

    internal static CellState Classify(VoxelRayHit? surface, byte reference, SpringlandsDirt? mixedDirt = null)
    {
        var material = TerrainId(surface);
        if (material == 0 || reference == 0)
            return CellState.Unavailable;
        return material == reference || mixedDirt?.Matches(reference, material) == true
            ? CellState.MatchingGround : CellState.DifferentGround;
    }

    internal static bool ShouldRetry(string? reason) => reason is "BudgetExceeded" or "FrameBudget" or "WorldNotReady";

    internal static CellState? CropState(WorldPosition spot, ReadOnlySpan<CropSite> crops, double nearbyRadius)
    {
        bool nearby = false;
        foreach (var crop in crops)
        {
            if (Within(spot, crop.Root, 0.22))
                return CellState.Occupied;

            nearby |= Within(spot, crop.Root, nearbyRadius) || Within(spot, crop.Stage, nearbyRadius);
        }
        return nearby ? CellState.NearCrop : null;
    }

    private static bool Within(WorldPosition spot, WorldPosition? crop, double radius)
    {
        if (crop is not { } at || Math.Abs(spot.Y - at.Y) > 0.75)
            return false;

        double dx = spot.X - at.X, dz = spot.Z - at.Z;
        return dx * dx + dz * dz <= radius * radius;
    }

    internal static double NearbyCropRadius(GridSettings spacing, double clearance) =>
        Math.Min(Math.Min(spacing.PlantSpacing, spacing.RowSpacing) * GridSettings.SpacingUnit, clearance) * 0.5;
}
