using Kiln;

namespace VeinMining;

internal static class VeinSelection
{
    internal static readonly CellPos[] Neighbors =
    [
        new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0),
        new(0, -1, 0), new(0, 0, 1), new(0, 0, -1),
    ];

    internal static CellPos? FindSurfaceCell(CellBox box, ReadOnlySpan<Voxel> cells, byte material, double maxDistance,
        VoxelGrid grid, WorldPosition hit)
    {
        CellPos? closest = null;
        double bestDistance = maxDistance;
        var end = box.End;
        int index = 0;
        for (int z = box.Z; z < end.Z; z++)
        for (int y = box.Y; y < end.Y; y++)
        for (int x = box.X; x < end.X; x++, index++)
        {
            if (!Matches(cells[index], material))
                continue;

            var cell = new CellPos(x, y, z);
            double distance = CellCenter(grid, cell).DistanceTo(hit);
            if (distance <= bestDistance)
            {
                closest = cell;
                bestDistance = distance;
            }
        }
        return closest;
    }

    internal static CellPos? FindStruckCell(CellBox box, ReadOnlySpan<Voxel> before, ReadOnlySpan<Voxel> after, CellPos aimCell,
        byte material, double maxDistance, VoxelGrid grid, WorldPosition impact)
    {
        if (!box.Contains(aimCell))
            return null;

        const int stackCellLimit = 125;
        int count = checked((int)box.Count);
        Span<CellPos> queue = count <= stackCellLimit ? stackalloc CellPos[count] : new CellPos[count];
        Span<bool> visited = count <= stackCellLimit ? stackalloc bool[count] : new bool[count];
        visited.Clear();
        int head = 0, tail = 0;
        queue[tail++] = aimCell;
        visited[Index(box, aimCell)] = true;
        CellPos? closest = null;
        double bestDistance = maxDistance;
        while (head < tail)
        {
            var cell = queue[head++];
            int index = Index(box, cell);
            if (!Matches(before[index], material))
                continue;

            var current = after[index];
            if (!current.IsBuilding && (current.IsAir || current.Material == material) &&
                current.Fill < before[index].Fill)
            {
                double distance = CellCenter(grid, cell).DistanceTo(impact);
                if (distance <= bestDistance)
                {
                    closest = cell;
                    bestDistance = distance;
                }
            }

            foreach (var offset in Neighbors)
            {
                var neighbor = cell + offset;
                if (!box.Contains(neighbor))
                    continue;

                int neighborIndex = Index(box, neighbor);
                if (visited[neighborIndex])
                    continue;

                visited[neighborIndex] = true;
                queue[tail++] = neighbor;
            }
        }

        return closest;
    }

    internal static List<int> Find(CellBox box, Voxel[] cells, CellPos seed, CellBox sampleBox,
        Voxel[] sample, byte material, int limit, double radiusCells)
    {
        var indices = new List<int>();
        if (!box.Contains(seed) || !sampleBox.Contains(seed))
            return indices;

        var seedBefore = sample[Index(sampleBox, seed)];
        var seedAfter = cells[Index(box, seed)];
        if (!Matches(seedBefore, material) || seedAfter.IsBuilding ||
            (!seedAfter.IsAir && seedAfter.Material != material) || seedAfter.Fill >= seedBefore.Fill)
            return indices;

        var queue = new Queue<CellPos>();
        var visited = new bool[cells.Length];
        double radiusSquared = radiusCells * radiusCells;
        queue.Enqueue(seed);
        visited[Index(box, seed)] = true;
        while (queue.TryDequeue(out var cell) && indices.Count < limit)
        {
            int index = Index(box, cell);
            var voxel = cells[index];
            if (Matches(voxel, material))
            {
                indices.Add(index);
            }
            else if (!voxel.IsAir || voxel.IsBuilding || !sampleBox.Contains(cell) ||
                     !Matches(sample[Index(sampleBox, cell)], material))
            {
                continue;
            }

            foreach (var offset in Neighbors)
            {
                var neighbor = cell + offset;
                if (!box.Contains(neighbor))
                    continue;

                var delta = neighbor - seed;
                if (delta.X * delta.X + delta.Y * delta.Y + delta.Z * delta.Z > radiusSquared)
                    continue;

                int neighborIndex = Index(box, neighbor);
                if (visited[neighborIndex])
                    continue;

                visited[neighborIndex] = true;
                queue.Enqueue(neighbor);
            }
        }

        return indices;
    }

    private static WorldPosition CellCenter(VoxelGrid grid, CellPos cell) =>
        new(grid.Origin.X + (cell.X + 0.5) * grid.CellSize, grid.Origin.Y + (cell.Y + 0.5) * grid.CellSize,
            grid.Origin.Z + (cell.Z + 0.5) * grid.CellSize);

    internal static int Index(CellBox box, CellPos cell) => box.Index(cell.X - box.X, cell.Y - box.Y, cell.Z - box.Z);

    internal static bool Matches(Voxel voxel, byte material) => voxel.Material == material && !voxel.IsAir;
}
