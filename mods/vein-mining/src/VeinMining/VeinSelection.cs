using Kiln;

namespace VeinMining;

internal sealed record VeinSelection(List<int> Indices, bool[] Mask, int Fill)
{
    internal static readonly CellPos[] Neighbors =
    [
        new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0),
        new(0, -1, 0), new(0, 0, 1), new(0, 0, -1),
    ];

    internal static CellPos? FindSurfaceCell(CellBox box, Voxel[] cells, byte material, double maxDistance,
        Func<CellPos, double> distanceToHit)
    {
        CellPos? closest = null;
        double bestDistance = maxDistance;
        var end = box.End;
        for (int z = box.Z; z < end.Z; z++)
        for (int y = box.Y; y < end.Y; y++)
        for (int x = box.X; x < end.X; x++)
        {
            var cell = new CellPos(x, y, z);
            if (!Matches(cells[Index(box, cell)], material))
                continue;

            double distance = distanceToHit(cell);
            if (distance <= bestDistance)
            {
                closest = cell;
                bestDistance = distance;
            }
        }
        return closest;
    }

    internal static CellPos? FindStruckCell(CellBox box, Voxel[] before, Voxel[] after, CellPos aimCell,
        byte material, double maxDistance, Func<CellPos, double> distanceToImpact)
    {
        if (!box.Contains(aimCell))
            return null;

        var queue = new Queue<CellPos>();
        var visited = new bool[before.Length];
        queue.Enqueue(aimCell);
        visited[Index(box, aimCell)] = true;
        CellPos? closest = null;
        double bestDistance = maxDistance;
        while (queue.TryDequeue(out var cell))
        {
            int index = Index(box, cell);
            if (!Matches(before[index], material))
                continue;

            var current = after[index];
            if (!current.IsBuilding && (current.IsAir || current.Material == material) &&
                current.Fill < before[index].Fill)
            {
                double distance = distanceToImpact(cell);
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
                queue.Enqueue(neighbor);
            }
        }

        return closest;
    }

    internal static VeinSelection Find(CellBox box, Voxel[] cells, CellPos seed, CellBox sampleBox,
        Voxel[] sample, byte material, int limit, double radiusCells)
    {
        var indices = new List<int>();
        var mask = new bool[cells.Length];
        int fill = 0;
        if (!box.Contains(seed) || !sampleBox.Contains(seed))
            return new VeinSelection(indices, mask, fill);

        var seedBefore = sample[Index(sampleBox, seed)];
        var seedAfter = cells[Index(box, seed)];
        if (!Matches(seedBefore, material) || seedAfter.IsBuilding ||
            (!seedAfter.IsAir && seedAfter.Material != material) || seedAfter.Fill >= seedBefore.Fill)
            return new VeinSelection(indices, mask, fill);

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
                mask[index] = true;
                fill += voxel.Fill;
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

        return new VeinSelection(indices, mask, fill);
    }

    internal static int Index(CellBox box, CellPos cell) => box.Index(cell.X - box.X, cell.Y - box.Y, cell.Z - box.Z);

    internal static bool Matches(Voxel voxel, byte material) => voxel.Material == material && !voxel.IsAir;
}
