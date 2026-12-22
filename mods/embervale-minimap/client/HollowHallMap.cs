// SPDX-License-Identifier: MIT
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Numerics;
using System.Security.Cryptography;

namespace EmbervaleMinimap;

internal readonly record struct HallCell(int X, int Z, int Height, byte Hall, byte Material);
internal readonly record struct HallMapPoint(float X, float Z, float Height);
internal readonly record struct HallRune(HallMapPoint Point, HallCell? Anchor);
internal readonly record struct HallArtifact(HallMapPoint Point, HallCell? Anchor, int Kind)
{
    // The order matches ARTIFACT_TEMPLATES in the local extractor.
    private static readonly (uint Loca, string English)[] Names =
    [
        (0x294f5f6c, "Large Dark Crystal"), (0xe8e1ed8d, "Dark Crystal Cluster"), (0x0daf0c7b, "Sparkling Dark Crystal"),
        (0xeacf903b, "Foreboding Golden Urn"), (0x18d56c13, "Bejeweled Golden Urn"), (0x4acb5212, "Inscribed Golden Urn"),
        (0x8633b7e5, "Mysterious Tome"), (0xd7911538, "Bound Tome"), (0x63a359c4, "Tome of Agony")
    ];
    public static int KindCount => Names.Length;
    public (uint Loca, string English) Title => Names[Kind];
}

internal sealed class HollowHallLayout
{
    private const int HallCount = 6;
    private const int HeaderSize = 24;
    private const int ColorTableSize = 256 * 4;
    private const int DungeonSize = 32;
    private const int BeaconSize = 12;
    private const int RunSize = 6;
    private const int MaximumFileSize = 16 * 1024 * 1024;

    private readonly record struct FloorRun(ushort Start, ushort Length, int Height, byte Hall, byte Material);
    private readonly FloorRun[][] _rows;
    private readonly int _firstRow;
    private readonly HallMapPoint[][] _beacons;
    private readonly HallRune[][]? _runes;
    private readonly HallArtifact[][]? _artifacts;

    private HollowHallLayout(FloorRun[][] rows, int firstRow, HallMapPoint[][] beacons, HallMapPoint[][]? runes,
        (HallMapPoint Point, int Kind)[][]? artifacts, string fingerprint)
    {
        (_rows, _firstRow, _beacons, Fingerprint) = (rows, firstRow, beacons, fingerprint);
        _runes = runes?.Select((points, hall) => points.Select(point =>
            new HallRune(point, FindMarkerFloor(point, hall, reach: 16, below: 32))).ToArray()).ToArray();
        _artifacts = artifacts?.Select((placements, hall) => placements.Select(artifact =>
            new HallArtifact(artifact.Point, FindMarkerFloor(artifact.Point, hall, reach: 4, below: 6), artifact.Kind))
            .ToArray()).ToArray();
    }

    public string Fingerprint { get; }
    public bool HasRuneData => _runes is not null;
    public bool HasArtifactData => _artifacts is not null;
    public IReadOnlyList<HallMapPoint> Beacons(byte hall) => _beacons[hall];
    public IReadOnlyList<HallRune> Runes(byte hall) => _runes?[hall] ?? [];
    public IReadOnlyList<HallArtifact> Artifacts(byte hall) => _artifacts?[hall] ?? [];

    public static HollowHallLayout? Load(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length is < HeaderSize or > MaximumFileSize) return null;
            var bytes = new byte[(int)file.Length];
            file.ReadExactly(bytes);
            return Parse(bytes);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    // HAL4 is the floor-run format documented by The Worst Map Mod. It also contains non-Hall sites,
    // beacon data, and its own palette. Embervale uses the first six site IDs and its own colors.
    internal static HollowHallLayout? Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length is < HeaderSize or > MaximumFileSize || !data[..4].SequenceEqual("HAL4"u8)) return null;
        int z0 = ReadInt(data, 4), rowCount = ReadInt(data, 8), runCount = ReadInt(data, 12);
        int dungeons = ReadInt(data, 16), beacons = ReadInt(data, 20);
        if (z0 < 0 || rowCount < 1 || (long)z0 + rowCount > FogMapRaster.WorldMetres ||
            runCount < 1 || dungeons is < HallCount or > 255 || beacons < 0) return null;

        long rowOffset = HeaderSize + ColorTableSize + (long)dungeons * DungeonSize + (long)beacons * BeaconSize;
        long runOffset = rowOffset + (rowCount + 1) * sizeof(int);
        long ownerOffset = runOffset + (long)runCount * RunSize;
        long floorEnd = ownerOffset + 2L * runCount;
        if (floorEnd > data.Length || ReadInt(data, (int)rowOffset) != 0 ||
            ReadInt(data, (int)rowOffset + rowCount * sizeof(int)) != runCount) return null;
        var trailer = data[(int)floorEnd..];
        HallMapPoint[][]? runes = null;
        (HallMapPoint Point, int Kind)[][]? artifacts = null;
        if (!trailer.IsEmpty)
        {
            if (!ReadMarkerTable(ref trailer, "RUN1"u8, 16, out var runeRecords) ||
                (runes = ReadRunes(runeRecords)) is null) return null;
            if (!trailer.IsEmpty &&
                (!ReadMarkerTable(ref trailer, "ART1"u8, 20, out var artifactRecords) || !trailer.IsEmpty ||
                 (artifacts = ReadArtifacts(artifactRecords)) is null)) return null;
        }

        var rows = new FloorRun[rowCount][];
        var floors = new List<FloorRun>();
        int start = 0;
        int halls = 0;
        for (int row = 0; row < rowCount; row++)
        {
            int end = ReadInt(data, (int)rowOffset + (row + 1) * sizeof(int));
            if (end < start || end > runCount) return null;
            for (int run = start; run < end; run++)
            {
                byte hall = data[(int)ownerOffset + run];
                if (hall >= HallCount) continue;
                int offset = (int)runOffset + run * RunSize;
                ushort x = BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
                ushort length = BinaryPrimitives.ReadUInt16LittleEndian(data[(offset + 2)..]);
                ushort surface = BinaryPrimitives.ReadUInt16LittleEndian(data[(offset + 4)..]);
                int kind = surface >> 12;
                if (length == 0 || x + length > FogMapRaster.WorldMetres || kind is < 1 or > 3) return null;
                floors.Add(new(x, length, surface & 0xfff, hall, (byte)kind));
                halls |= 1 << hall;
            }
            rows[row] = floors.ToArray();
            floors.Clear();
            start = end;
        }
        if (halls != (1 << HallCount) - 1) return null;

        var hallBeacons = new HallMapPoint[HallCount][];
        int dungeonOffset = HeaderSize + ColorTableSize;
        int beaconOffset = dungeonOffset + dungeons * DungeonSize;
        for (int hall = 0; hall < HallCount; hall++)
        {
            int record = dungeonOffset + hall * DungeonSize;
            int first = ReadInt(data, record + 24), count = ReadInt(data, record + 28) & 255;
            if (first < 0 || (long)first + count > beacons) return null;
            var list = new HallMapPoint[count];
            for (int i = 0; i < count; i++)
            {
                int at = beaconOffset + (first + i) * BeaconSize;
                if (ReadPoint(data[at..]) is not { } point) return null;
                list[i] = point;
            }
            hallBeacons[hall] = list;
        }
        return new(rows, z0, hallBeacons, runes, artifacts, Convert.ToHexString(SHA256.HashData(data[..(int)floorEnd])));
    }

    private static bool ReadMarkerTable(ref ReadOnlySpan<byte> trailer, ReadOnlySpan<byte> magic, int recordSize,
        out ReadOnlySpan<byte> records)
    {
        const int header = 8;
        records = default;
        if (trailer.Length < header || !trailer[..4].SequenceEqual(magic)) return false;
        int count = ReadInt(trailer, 4);
        long end = header + (long)count * recordSize;
        if (count < 0 || end > trailer.Length) return false;
        records = trailer[header..(int)end];
        trailer = trailer[(int)end..];
        return true;
    }

    private static HallMapPoint[][]? ReadRunes(ReadOnlySpan<byte> records)
    {
        var runes = new List<HallMapPoint>[HallCount];
        for (int hall = 0; hall < HallCount; hall++) runes[hall] = [];
        for (int at = 0; at < records.Length; at += 16)
        {
            int hall = ReadInt(records, at);
            if ((uint)hall >= HallCount || ReadPoint(records[(at + 4)..]) is not { } point) return null;
            runes[hall].Add(point);
        }
        return runes.Select(group => group.ToArray()).ToArray();
    }

    private static (HallMapPoint, int)[][]? ReadArtifacts(ReadOnlySpan<byte> records)
    {
        var artifacts = new List<(HallMapPoint, int)>[HallCount];
        for (int hall = 0; hall < HallCount; hall++) artifacts[hall] = [];
        for (int at = 0; at < records.Length; at += 20)
        {
            int hall = ReadInt(records, at), kind = ReadInt(records, at + 4);
            if ((uint)hall >= HallCount || (uint)kind >= HallArtifact.KindCount ||
                ReadPoint(records[(at + 8)..]) is not { } point) return null;
            artifacts[hall].Add((point, kind));
        }
        return artifacts.Select(group => group.ToArray()).ToArray();
    }

    private static HallMapPoint? ReadPoint(ReadOnlySpan<byte> data)
    {
        float x = BitConverter.Int32BitsToSingle(ReadInt(data, 0));
        float height = BitConverter.Int32BitsToSingle(ReadInt(data, 4));
        float z = BitConverter.Int32BitsToSingle(ReadInt(data, 8));
        return new MapPoint(x, z).Valid && float.IsFinite(height) && height is >= 0 and <= 4096
            ? new(x, z, height) : null;
    }

    private HallCell? FindMarkerFloor(HallMapPoint point, int hall, int reach, int below)
    {
        // Anchor markers to nearby terrain once when loading, including runes suspended over gaps.
        int x0 = (int)point.X, z0 = (int)point.Z;
        HallCell? best = null;
        float bestDistance = float.PositiveInfinity;
        for (int z = z0 - reach; z <= z0 + reach; z++)
        for (int x = x0 - reach; x <= x0 + reach; x++)
        {
            float dx = x + 0.5f - point.X, dz = z + 0.5f - point.Z;
            float horizontal = dx * dx + dz * dz;
            if (horizontal > reach * reach || horizontal >= bestDistance ||
                FindFloor(x, z, point.Height, below, 1, hall) is not { } floor) continue;
            float dy = floor.Height - point.Height;
            float distance = horizontal + dy * dy;
            if (distance < bestDistance) (best, bestDistance) = (floor, distance);
        }
        return best;
    }

    public HallCell? FindPlayerFloor(Vector2 position, double height)
    {
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !double.IsFinite(height) ||
            position.X is < 0 or >= FogMapRaster.WorldMetres ||
            position.Y is < 0 or >= FogMapRaster.WorldMetres || height is < 0 or >= 4096)
            return null;

        int x = (int)position.X, z = (int)position.Y;
        var floor = FindFloor(x, z, height, 6, 2);
        if (floor is not null) return floor;
        // Use nearby cells at ledges and stairs. Start on the player's cell whenever it has a floor.
        foreach (var (dx, dz) in HollowHallExploration.Cardinal)
        {
            floor = FindFloor(x + dx, z + dz, height, 4, 1);
            if (floor is not null) return floor;
        }
        return null;
    }

    public HallCell? FindFloor(int x, int z, double height, double below, double above, int hall = -1)
    {
        int index = z - _firstRow;
        if ((uint)index >= (uint)_rows.Length) return null;
        HallCell? floor = null;
        double best = double.PositiveInfinity;
        foreach (var run in _rows[index])
        {
            if (hall >= 0 && run.Hall != hall || x < run.Start || x >= run.Start + run.Length) continue;
            double delta = run.Height - height;
            if (delta < -below || delta > above) continue;
            double distance = Math.Abs(delta);
            if (distance >= best) continue;
            (best, floor) = (distance, new HallCell(x, z, run.Height, run.Hall, run.Material));
        }
        return floor;
    }

    public byte? HallOf(MapPoint point, float? height)
    {
        if (height is { } elevation && FindPlayerFloor(new(point.X, point.Z), elevation) is { } mapped)
            return mapped.Hall;
        // Floor samples can be absent over walkable grates. Only accept an unambiguous nearby match.
        // Old relays lack height, so overlapping halls remain ambiguous.
        byte? hall = null;
        int x = (int)point.X, z = (int)point.Z - _firstRow;
        const int reach = 5;
        for (int row = Math.Max(0, z - reach); row <= Math.Min(_rows.Length - 1, z + reach); row++)
        foreach (var run in _rows[row])
        {
            if (x + reach < run.Start || x - reach >= run.Start + run.Length ||
                height is { } y && Math.Abs(y - run.Height) > 12) continue;
            if (hall is { } previous && previous != run.Hall) return null;
            hall = run.Hall;
        }
        return hall;
    }

    private static int ReadInt(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
}

internal sealed class HollowHallExploration
{
    internal static readonly (int X, int Z)[] Cardinal = [(0, 1), (1, 0), (0, -1), (-1, 0)];
    private const float FloorGapDistance = 24;
    private const double FloorGapHeight = 12;

    private HallCell? _lastMappedFloor;
    private Vector2 _lastMappedPosition;
    private double _lastMappedHeight;
    private HallCell? _surveyedFloor;
    private int _surveyedRange;
    private Task<HollowHallView>? _survey;
    private ImmutableHashSet<HallCell> _visited = ImmutableHashSet<HallCell>.Empty;
    public ImmutableHashSet<HallCell> Visited => _visited;

    public void Merge(ImmutableHashSet<HallCell> saved)
    {
        if (saved.Count == 0) return;
        _visited = _visited.Union(saved);
        _survey = null;
        _surveyedFloor = null;
    }

    public HollowHallView? Track(HollowHallLayout layout, Vector2 position, double height,
        int reveal = MinimapSettings.DefaultDungeonReveal)
    {
        var mapped = layout.FindPlayerFloor(position, height);
        // Grates, props and jumps can leave the player without a floor in the static map.
        // Keep the previous level during a short crossing without surveying from an inferred position.
        if (_lastMappedFloor is { } previous &&
            Vector2.DistanceSquared(position, _lastMappedPosition) <= FloorGapDistance * FloorGapDistance &&
            Math.Abs(height - _lastMappedHeight) <= FloorGapHeight &&
            (mapped is not { } candidate ||
                height - candidate.Height > 3 && Math.Abs(candidate.Height - previous.Height) > 2))
            return Observe(layout, previous, reveal, survey: false);

        _lastMappedFloor = mapped;
        if (mapped is not { } floor) return null;
        _lastMappedPosition = position;
        _lastMappedHeight = height;
        return Observe(layout, floor, reveal);
    }

    private HollowHallView Observe(HollowHallLayout layout, HallCell floor, int reveal, bool survey = true)
    {
        if (_survey is { IsCompleted: true } completed)
        {
            _survey = null;
            if (completed.IsCompletedSuccessfully)
            {
                _surveyedFloor = completed.Result.Floor;
                _surveyedRange = completed.Result.RevealMetres;
                _visited = completed.Result.Visited;
            }
            else _ = completed.Exception;
        }
        var view = new HollowHallView(layout, floor, _visited, reveal);
        if (survey && _survey is null && (_surveyedFloor != floor || _surveyedRange != reveal))
            _survey = Task.Run(view.Explore);
        return view with { Visited = _visited.Add(floor) };
    }

    public void Reset()
    {
        _lastMappedFloor = null;
        _survey = null;
        _surveyedFloor = null;
        _visited = ImmutableHashSet<HallCell>.Empty;
    }
}

internal readonly record struct HollowHallView(HollowHallLayout Layout, HallCell Floor, ImmutableHashSet<HallCell> Visited,
    int RevealMetres = MinimapSettings.DefaultDungeonReveal)
{
    private const int VisibleHeightDifference = 8;

    // Sight is approximated by contiguous walkable floor cells. Following straight lines exposes
    // the local room or corridor without turning corners or revealing the floor above it.
    public HollowHallView Explore()
    {
        var visible = Visited.ToBuilder();
        visible.Add(Floor);
        int radius = Math.Clamp(RevealMetres, MinimapSettings.MinimumDungeonReveal, MinimapSettings.MaximumDungeonReveal);
        for (int offset = -radius; offset <= radius; offset++)
        {
            RevealAlong(visible, offset, -radius, radius);
            RevealAlong(visible, offset, radius, radius);
            if (Math.Abs(offset) != radius)
            {
                RevealAlong(visible, -radius, offset, radius);
                RevealAlong(visible, radius, offset, radius);
            }
        }
        return this with { Visited = visible.ToImmutable() };
    }

    private void RevealAlong(ImmutableHashSet<HallCell>.Builder visible, int targetX, int targetZ, int radius)
    {
        var cell = Floor;
        int width = Math.Abs(targetX), height = Math.Abs(targetZ), error = width - height;
        int stepX = Math.Sign(targetX), stepZ = Math.Sign(targetZ);
        int x = 0, z = 0;
        while (x != targetX || z != targetZ)
        {
            int previousX = x, previousZ = z;
            int twiceError = 2 * error;
            if (twiceError > -height) { error -= height; x += stepX; }
            if (twiceError < width) { error += width; z += stepZ; }
            if (x * x + z * z > radius * radius ||
                AdjacentFloor(Floor.X + x, Floor.Z + z, cell.Height) is not { } next) return;

            if (x != previousX && z != previousZ &&
                !CanStepThrough(next.X, cell.Z, cell.Height, next.Height) &&
                !CanStepThrough(cell.X, next.Z, cell.Height, next.Height)) return;
            visible.Add(next);
            cell = next;
        }
    }

    private HallCell? AdjacentFloor(int x, int z, int elevation) =>
        Layout.FindFloor(x, z, elevation, 1, 1, Floor.Hall);

    private bool CanStepThrough(int x, int z, int startHeight, int endHeight) =>
        AdjacentFloor(x, z, startHeight) is { } floor && Math.Abs(floor.Height - endHeight) <= 1;

    public bool ShowsChest(WorldLootChest chest, Vector2 player = default, double playerHeight = 0, int proximity = 0,
        float exploredRange = float.PositiveInfinity)
    {
        double dy = chest.Height - playerHeight;
        float horizontal = chest.DistanceSquared(player.X, player.Y);
        bool near = proximity > 0 && horizontal + dy * dy <= proximity * proximity;
        return (near || horizontal <= exploredRange * exploredRange) &&
            HasFloorNear(chest.Point.X, chest.Point.Z, chest.Height, near);
    }

    public bool ShowsBeacon(HallMapPoint beacon) => HasFloorNear(beacon.X, beacon.Z, beacon.Height, acceptUnexplored: false);

    private bool HasFloorNear(float east, float north, float height, bool acceptUnexplored)
    {
        int x0 = (int)east, z0 = (int)north;
        for (int z = z0 - 1; z <= z0 + 1; z++)
        for (int x = x0 - 1; x <= x0 + 1; x++)
            if (Layout.FindFloor(x, z, height, 2, 1, Floor.Hall) is { } cell &&
                (acceptUnexplored || Visited.Contains(cell)))
                return true;
        return false;
    }

    public bool ShowsRune(HallRune rune) => ShowsMarkerFloor(rune.Anchor);
    public bool ShowsArtifact(HallArtifact artifact) => ShowsMarkerFloor(artifact.Anchor);

    private bool ShowsMarkerFloor(HallCell? floor) => floor is { } anchor && anchor.Hall == Floor.Hall &&
        Math.Abs(anchor.Height - Floor.Height) <= VisibleHeightDifference && Visited.Contains(anchor);

    public bool ShowsLore(Annotation marker)
    {
        if (marker.PlacementHeight is not { } height) return false;
        int x0 = (int)marker.X, z0 = (int)marker.Z;
        HallCell? nearest = null;
        float best = float.PositiveInfinity;
        // Plaques and scrolls can sit against a wall or above the floor.
        for (int z = z0 - 2; z <= z0 + 2; z++)
        for (int x = x0 - 2; x <= x0 + 2; x++)
        {
            if (Layout.FindFloor(x, z, height, 4, 1, Floor.Hall) is not { } cell) continue;
            float dx = x + 0.5f - marker.X, dz = z + 0.5f - marker.Z, dy = cell.Height - height;
            float distance = dx * dx + dz * dz + dy * dy;
            // A ledge just above a wall plaque can tie with the walkable floor beside it.
            bool preferFloorBelow = distance == best && nearest is { } tied && tied.Height > height && dy <= 0;
            if (distance >= best && !preferFloorBelow) continue;
            (nearest, best) = (cell, distance);
        }
        return nearest is { } anchor && Math.Abs(anchor.Height - Floor.Height) <= VisibleHeightDifference &&
            Visited.Contains(anchor);
    }

    // Alternate source texture for the existing HUD projection and rotation. Process explored floor squares
    // off the game thread and prefer the player's elevation where rendered squares overlap.
    public void Draw(Vector2 center, float radius, Span<byte> pixels)
    {
        const int side = FogMapRaster.SourceSide;
        float scale = FogMapRaster.TextureSide / (2 * radius);
        pixels.Fill(22);
        for (int offset = 3; offset < pixels.Length; offset += 4) pixels[offset] = 255;

        byte[] rented = ArrayPool<byte>.Shared.Rent(side * side);
        var depths = rented.AsSpan(0, side * side);
        depths.Fill(byte.MaxValue);
        try
        {
            foreach (var cell in Visited)
            {
                int depth = Math.Abs(cell.Height - Floor.Height);
                if (cell.Hall != Floor.Hall || depth > VisibleHeightDifference) continue;
                float left = side / 2f + (cell.X - center.X) * scale;
                float top = side / 2f + (center.Y - cell.Z - 1) * scale;
                int x0 = Math.Max(0, (int)MathF.Floor(left)), x1 = Math.Min(side, (int)MathF.Ceiling(left + scale));
                int y0 = Math.Max(0, (int)MathF.Floor(top)), y1 = Math.Min(side, (int)MathF.Ceiling(top + scale));
                var (red, green, blue) = cell.Material switch
                {
                    2 => (163, 147, 116),
                    3 => (78, 112, 75),
                    _ => (104, 99, 85),
                };
                for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int index = y * side + x;
                    if (depth >= depths[index]) continue;
                    depths[index] = (byte)depth;
                    pixels[index * 4] = (byte)(red - 3 * depth);
                    pixels[index * 4 + 1] = (byte)(green - 3 * depth);
                    pixels[index * 4 + 2] = (byte)(blue - 3 * depth);
                }
            }
        }
        finally { ArrayPool<byte>.Shared.Return(rented); }
    }
}
