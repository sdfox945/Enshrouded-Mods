// SPDX-License-Identifier: MIT
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace EmbervaleMinimap;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct LoreProgressKey(uint Id, uint PlayerOnly);

internal readonly record struct LoreScopeCounts(int Requested, int Collected, int Added, int Removed);

internal sealed class LoreProgressTrace
{
    private HashSet<LoreProgressKey>? _previous;

    public (LoreScopeCounts Explicit, LoreScopeCounts Default, bool Initial)? Observe(
        LoreProgressKey[] requested, HashSet<LoreProgressKey> collected)
    {
        var previous = _previous;
        if (previous is not null && previous.SetEquals(collected)) return null;

        var result = (Count(1), Count(0), previous is null);
        _previous ??= [];
        _previous.Clear();
        _previous.UnionWith(collected);
        return result;

        LoreScopeCounts Count(uint scope) => new(
            requested.Count(key => key.PlayerOnly == scope),
            collected.Count(key => key.PlayerOnly == scope),
            previous is null ? 0 : collected.Count(key => key.PlayerOnly == scope && !previous.Contains(key)),
            previous is null ? 0 : previous.Count(key => key.PlayerOnly == scope && !collected.Contains(key)));
    }

    public void Reset() => _previous = null;
}

internal sealed class LoreCatalog
{
    private readonly Dictionary<(int X, int Z, int Height), LoreProgressKey> _placements = [];
    public LoreProgressKey[] Keys { get; private set; } = [];

    public static LoreCatalog Load(JsonElement catalog, Func<string, Stream>? open)
    {
        var result = new LoreCatalog();
        if (open is null || !catalog.TryGetProperty("build", out var build) ||
            !int.TryParse(build.ToString(), out int version) || version is not (1321983 or 1326332)) return result;
        try
        {
            // Extraction from each active archive produced the same 506 placements and journal IDs.
            using var stream = open("art/lore-flags-1321983.tsv");
            if (stream.CanSeek && stream.Length > 64_000) return result;
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                if (result._placements.Count >= 640) return new();
                string[] fields = line.Split('\t');
                if (fields.Length != 5 ||
                    !int.TryParse(fields[0], CultureInfo.InvariantCulture, out int x) ||
                    !int.TryParse(fields[1], CultureInfo.InvariantCulture, out int z) ||
                    !int.TryParse(fields[2], CultureInfo.InvariantCulture, out int height) ||
                    !uint.TryParse(fields[3], CultureInfo.InvariantCulture, out uint id) || id == 0 ||
                    !uint.TryParse(fields[4], CultureInfo.InvariantCulture, out uint playerOnly) || playerOnly > 1 ||
                    !result._placements.TryAdd((x, z, height), new(id, playerOnly))) return new();
            }
            result.Keys = result._placements.Values.Distinct().ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return new();
        }
        return result;
    }

    public LoreProgressKey At(float x, float z, float height) =>
        float.IsFinite(height) && MathF.Abs(height) < 100_000
            ? _placements.GetValueOrDefault(((int)MathF.Round(x * 10), (int)MathF.Round(z * 10),
                (int)MathF.Round(height * 10)))
            : default;
}
