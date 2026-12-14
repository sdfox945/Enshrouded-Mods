using Kiln;

namespace VeinMining;

internal sealed class VeinWrite(CellBox box, Voxel[] before)
{
    internal CellBox Box { get; } = box;
    internal Voxel[] Before { get; } = before;
    internal Voxel[] After { get; } = new Voxel[before.Length];
    internal bool[] Mask { get; } = new bool[before.Length];
    internal int Count { get; private set; }
    internal int Fill { get; private set; }

    internal void Add(int index)
    {
        Mask[index] = true;
        After[index] = Voxel.Of(Before[index].Material, 0);
        Count++;
        Fill += Before[index].Fill;
    }
}

internal sealed class WholeVeinScan
{
    // This is the vertical extent of Kiln's loaded voxel read API.
    private const int GridHeight = 8192;
    private readonly VoxelGrid _grid;
    private readonly int _edge;
    private readonly CellBox _sampleBox;
    private readonly Voxel[] _sample;
    private readonly byte _material;
    private readonly int _limit;
    private readonly Queue<CellPos> _queue = new();
    private readonly HashSet<CellPos> _visited = new();
    private readonly Dictionary<CellBox, ScannedChunk> _chunks = new();
    private readonly List<VeinWrite> _selected = new();
    private ScannedChunk? _lastChunk;

    internal WholeVeinScan(VoxelGrid grid, CellPos seed, CellBox sampleBox, Voxel[] sample, byte material, int limit)
    {
        _grid = grid;
        _edge = grid.BlockEdge > 0 ? grid.BlockEdge : 8;
        _sampleBox = sampleBox;
        _sample = sample;
        _material = material;
        _limit = limit;
        Enqueue(seed);
    }

    internal IReadOnlyCollection<VeinWrite> Writes => _selected;
    internal int Count { get; private set; }
    internal bool ReachedLimit => Count >= _limit;
    internal bool ReachedUnloadedTerrain { get; private set; }

    internal bool Advance(Func<CellBox, Voxel[]?> read, int readsPerTick, int visitsPerTick)
    {
        while (visitsPerTick > 0 && !ReachedLimit && _queue.TryPeek(out var cell))
        {
            var chunk = _lastChunk;
            if (chunk is null || !chunk.Box.Contains(cell))
            {
                var box = ChunkOf(cell);
                if (!_chunks.TryGetValue(box, out chunk))
                {
                    if (readsPerTick == 0)
                        return false;
                    readsPerTick--;
                    chunk = new(box, read(box));
                    _chunks.Add(box, chunk);
                }
                _lastChunk = chunk;
            }

            _queue.Dequeue();
            visitsPerTick--;
            if (chunk.Voxels is not { } voxels)
            {
                ReachedUnloadedTerrain = true;
                continue;
            }

            int index = VeinSelection.Index(chunk.Box, cell);
            var voxel = voxels[index];
            if (VeinSelection.Matches(voxel, _material))
            {
                if (chunk.Write is null)
                {
                    chunk.Write = new VeinWrite(chunk.Box, voxels);
                    _selected.Add(chunk.Write);
                }
                chunk.Write.Add(index);
                Count++;
            }
            else if (!voxel.IsAir || voxel.IsBuilding || !_sampleBox.Contains(cell) ||
                     !VeinSelection.Matches(_sample[VeinSelection.Index(_sampleBox, cell)], _material))
            {
                continue;
            }

            foreach (var direction in VeinSelection.Neighbors)
                Enqueue(cell + direction);
        }

        return ReachedLimit || _queue.Count == 0;
    }

    private void Enqueue(CellPos cell)
    {
        if ((uint)cell.X < (uint)_grid.CellsX && (uint)cell.Y < GridHeight && (uint)cell.Z < (uint)_grid.CellsZ &&
            _visited.Add(cell))
            _queue.Enqueue(cell);
    }

    private CellBox ChunkOf(CellPos cell)
    {
        int x = cell.X / _edge * _edge;
        int y = cell.Y / _edge * _edge;
        int z = cell.Z / _edge * _edge;
        return new CellBox(x, y, z, Math.Min(_edge, _grid.CellsX - x), Math.Min(_edge, GridHeight - y),
            Math.Min(_edge, _grid.CellsZ - z));
    }

    private sealed record ScannedChunk(CellBox Box, Voxel[]? Voxels)
    {
        internal VeinWrite? Write { get; set; }
    }
}
