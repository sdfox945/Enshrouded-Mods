using Kiln;

namespace EmbervaleCultivation;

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

    internal static CellState Classify(VoxelRayHit? surface, byte reference)
    {
        var material = TerrainId(surface);
        if (material == 0 || reference == 0)
            return CellState.Unavailable;
        return material == reference ? CellState.MatchingGround : CellState.DifferentGround;
    }

    internal static bool ShouldRetry(string? reason) => reason is "BudgetExceeded" or "FrameBudget" or "WorldNotReady";

    internal static bool HasCrop(WorldPosition spot, ReadOnlySpan<WorldPosition> crops)
    {
        foreach (var crop in crops)
        {
            double dx = spot.X - crop.X, dz = spot.Z - crop.Z;
            if (dx * dx + dz * dz <= 0.22 * 0.22 && Math.Abs(spot.Y - crop.Y) <= 0.75)
                return true;
        }
        return false;
    }
}
