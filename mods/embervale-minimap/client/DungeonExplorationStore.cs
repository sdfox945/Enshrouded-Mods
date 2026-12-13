// SPDX-License-Identifier: MIT
using System.Collections.Immutable;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace EmbervaleMinimap;

internal sealed class DungeonExplorationStore(string directory)
{
    private const int Signature = 0x31564845; // EHV1
    private const int CellLimit = 4_000_000;
    private const long SaveIntervalMilliseconds = 2000;

    private string? _activeFile;
    private string? _character, _layout;
    private Task<ImmutableHashSet<HallCell>>? _load;
    private Task _writes = Task.CompletedTask;
    private ImmutableHashSet<HallCell>? _queued;
    private long _nextWrite;

    public void Poll(string? character, HollowHallLayout layout, HollowHallExploration exploration, long now)
    {
        if (character is null) return;
        if (character != _character || layout.Fingerprint != _layout)
        {
            Leave(exploration);
            _character = character;
            _layout = layout.Fingerprint;
            string identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(character + "|" + layout.Fingerprint)));
            string file = Path.Combine(directory, identity + ".gz");
            _activeFile = file;
            var pending = _writes;
            _load = Task.Run(async () =>
            {
                await pending.ConfigureAwait(false);
                return Read(file);
            });
        }
        if (_load is { IsCompletedSuccessfully: true } completed)
        {
            _load = null;
            exploration.Merge(completed.Result);
            if (ReferenceEquals(exploration.Visited, completed.Result)) _queued = exploration.Visited;
        }
        if (_load is not null || now < _nextWrite) return;
        _nextWrite = now + SaveIntervalMilliseconds;
        Queue(exploration.Visited);
    }

    public void Leave(HollowHallExploration exploration, bool save = true)
    {
        if (save && _load is { IsCompletedSuccessfully: true } completed)
        {
            exploration.Merge(completed.Result);
            _load = null;
        }
        if (save && _load is null) Queue(exploration.Visited, flush: true);
        _activeFile = null;
        _character = null;
        _layout = null;
        _load = null;
        _queued = null;
        _nextWrite = 0;
    }

    private void Queue(ImmutableHashSet<HallCell> cells, bool flush = false)
    {
        if (_activeFile is not { } path || cells.Count == 0 || ReferenceEquals(cells, _queued)) return;
        // Preserve ordering across a relog. Nothing on the update path opens the file or waits on the worker.
        if (!_writes.IsCompleted && !flush) return;
        var pending = _writes;
        _queued = cells;
        _writes = Task.Run(async () =>
        {
            await pending.ConfigureAwait(false);
            Write(path, cells);
        });
    }

    internal static ImmutableHashSet<HallCell> Read(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            using var reader = new BinaryReader(gzip);
            if (reader.ReadInt32() != Signature) return [];
            int count = reader.ReadInt32();
            if (count < 0 || count > CellLimit) return [];
            var cells = ImmutableHashSet.CreateBuilder<HallCell>();
            for (int i = 0; i < count; i++)
            {
                var cell = new HallCell(reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16(),
                    reader.ReadByte(), reader.ReadByte());
                if (cell.X >= FogMapRaster.WorldMetres || cell.Z >= FogMapRaster.WorldMetres ||
                    cell.Height > 4096 || cell.Hall >= 6 || cell.Material is < 1 or > 3) return [];
                cells.Add(cell);
            }
            return gzip.ReadByte() == -1 ? cells.ToImmutable() : [];
        }
        catch (IOException) { return []; }
        catch (InvalidDataException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    internal static void Write(string path, ImmutableHashSet<HallCell> cells)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (cells.Count > CellLimit) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
            using (var writer = new BinaryWriter(gzip))
            {
                writer.Write(Signature);
                writer.Write(cells.Count);
                foreach (var cell in cells)
                {
                    writer.Write((ushort)cell.X);
                    writer.Write((ushort)cell.Z);
                    writer.Write((ushort)cell.Height);
                    writer.Write(cell.Hall);
                    writer.Write(cell.Material);
                }
            }
            File.Move(temporary, path, overwrite: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
