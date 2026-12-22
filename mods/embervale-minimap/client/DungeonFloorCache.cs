// SPDX-License-Identifier: MIT
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;

namespace EmbervaleMinimap;

internal sealed record DungeonFloorResult(HollowHallLayout? Layout, string Status);

internal static class DungeonFloorCache
{
    private const string Revision = "20261218-2";
    private static readonly string[] PreviousRevisions = ["20261218-1", "20261212-1"];
    private const string PythonArchive = "python-3.14.11-embed-amd64.zip";
    private const string PythonHash = "52B9775FE08EB7344068FB2EA161482CD78FDCCBBE921603271CD60AAAEC5964";
    private static readonly string[] ReaderFiles =
        ["__init__.py", "archive.py", "blob.py", "mapmarkers.py", "pe.py", "refl.py", "util.py", "voxeltile.py", "voxelworld.py"];

    public static async Task<DungeonFloorResult> Load(string dataDirectory, string gameDirectory, string existing,
        Func<string, Stream> open, CancellationToken cancellation)
    {
        HollowHallLayout? previous = null;
        try
        {
            if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
                throw new IOException("Automatic dungeon extraction requires the Windows x64 client.");

            string root = Path.Combine(dataDirectory, "dungeon-floor-cache");
            Directory.CreateDirectory(root);
            // The active archive matches the running game. A loader backup can survive a game update.
            string archive = Path.Combine(gameDirectory, "enshrouded.kfc");
            string key;
            using (var index = File.OpenRead(archive))
                key = Convert.ToHexString(SHA256.HashData(index));

            string cache = Path.Combine(root, Revision + "-" + key + ".hal4");
            if (HollowHallLayout.Load(cache) is { HasArtifactData: true } cached)
                return new(cached, "Dungeon floors loaded from the local game-data cache.");

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromMinutes(8));
            using var lease = await Lock(root, timeout.Token).ConfigureAwait(false);
            if (HollowHallLayout.Load(cache) is { HasArtifactData: true } concurrent)
                return new(concurrent, "Dungeon floors loaded from the local game-data cache.");

            string? previousPath = null;
            foreach (string revision in PreviousRevisions)
            {
                string candidate = Path.Combine(root, revision + "-" + key + ".hal4");
                if (HollowHallLayout.Load(candidate) is not { } layout) continue;
                previous = layout;
                previousPath = candidate;
                break;
            }
            string tools = PrepareTools(root, open);
            string temporary = cache + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var start = new ProcessStartInfo(Path.Combine(tools, "python.exe"))
                {
                    WorkingDirectory = tools,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                foreach (var argument in new[] { "-I", "-B", Path.Combine(tools, "Generate-DungeonFloors.py"),
                             "--game", gameDirectory, "--out", temporary })
                    start.ArgumentList.Add(argument);
                if (previousPath is not null)
                {
                    start.ArgumentList.Add("--existing-floors");
                    start.ArgumentList.Add(previousPath);
                }
                using var process = Process.Start(start) ?? throw new IOException("Could not start the dungeon floor extractor.");
                try { process.PriorityClass = ProcessPriorityClass.BelowNormal; }
                catch (System.ComponentModel.Win32Exception) { }
                catch (InvalidOperationException) { }

                var output = process.StandardOutput.ReadToEndAsync();
                var errors = process.StandardError.ReadToEndAsync();
                try { await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false); }
                catch (OperationCanceledException)
                {
                    try { if (!process.HasExited) process.Kill(); }
                    catch (System.ComponentModel.Win32Exception) { }
                    catch (InvalidOperationException) { }
                    throw;
                }
                string error = await errors.ConfigureAwait(false);
                string summary = (await output.ConfigureAwait(false)).Trim().ReplaceLineEndings(" ");
                var generated = process.ExitCode == 0 ? HollowHallLayout.Load(temporary) : null;
                if (generated is not { HasArtifactData: true })
                {
                    string detail = error.Trim().Split('\n').LastOrDefault()?.Trim() ?? "";
                    throw new IOException(detail.Length == 0 ? "The dungeon floor extractor produced no usable map." : detail);
                }
                File.Move(temporary, cache, overwrite: true);
                return new(generated, summary);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return new(null, "Dungeon floor generation stopped.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or
                                  OperationCanceledException or System.ComponentModel.Win32Exception)
        {
            if (previous is not null)
                return new(previous, $"Using the existing dungeon cache. Marker extraction could not finish. {e.Message}");
            if (HollowHallLayout.Load(existing) is { } manual)
                return new(manual, $"Using the manually installed floor data. Automatic extraction could not finish. {e.Message}");
            return new(null, $"Dungeon floor data could not be prepared. {e.Message}");
        }
    }

    private static async Task<FileStream> Lock(string root, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            try { return new FileStream(Path.Combine(root, "generate.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None); }
            catch (IOException) { await Task.Delay(500, token).ConfigureAwait(false); }
        }
    }

    private static string PrepareTools(string root, Func<string, Stream> open)
    {
        string tools = Path.Combine(root, "tools-" + Revision);
        if (File.Exists(Path.Combine(tools, "python.exe"))) return tools;

        string temporary = tools + "." + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(temporary);
        using (var source = open("dungeon-tool/" + PythonArchive))
        using (var bytes = new MemoryStream())
        {
            source.CopyTo(bytes);
            bytes.Position = 0;
            if (Convert.ToHexString(SHA256.HashData(bytes)) != PythonHash)
                throw new IOException("Bundled Python could not be verified.");
            bytes.Position = 0;
            using var zip = new ZipArchive(bytes, ZipArchiveMode.Read);
            zip.ExtractToDirectory(temporary);
        }
        Copy("Generate-DungeonFloors.py");
        Directory.CreateDirectory(Path.Combine(temporary, "kfc"));
        foreach (string file in ReaderFiles) Copy("kfc/" + file);
        Directory.Move(temporary, tools);
        return tools;

        void Copy(string path)
        {
            using var source = open("dungeon-tool/" + path);
            using var destination = File.Create(Path.Combine(temporary, path));
            source.CopyTo(destination);
        }
    }
}
