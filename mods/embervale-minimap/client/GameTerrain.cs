// SPDX-License-Identifier: MIT
namespace EmbervaleMinimap;

internal sealed record GameTerrain(byte[] Pixels, string Catalog, string Source)
{
    public static GameTerrain? Load(string modDirectory)
    {
        foreach (string cache in MapCaches(modDirectory))
        {
            string catalog = Path.Combine(cache, "game", "markers.json");
            string gpu = Path.Combine(cache, "gpu");
            if (WorldMapTerrain.ReadBase(Path.Combine(gpu, "base.bin")) is { } heights)
            {
                string detailTiles = Path.Combine(gpu, "d");
                var detail = HasTiles(detailTiles) ? ClientDetails.ReadMapTiles(detailTiles, heights: true) : null;
                return new(WorldMapTerrain.Render(heights, detail), catalog,
                    detail is null ? "Kiln's local base height texture" : "Kiln's local base and detail height textures");
            }
            string tiles = Path.Combine(cache, "tiles", "3");
            if (HasTiles(tiles) && ClientDetails.ReadMapTiles(tiles) is { } pixels)
                return new(pixels, catalog, "Kiln's shaded map tiles (height texture unavailable)");
        }
        return null;
    }

    public static string LegacyHallsPath(string modDirectory) => MapCaches(modDirectory)
        .Select(cache => Path.GetFullPath(Path.Combine(cache, "..", "embervale-minimap", "halls.bin")))
        .FirstOrDefault(File.Exists) ?? "";

    private static bool HasTiles(string directory) => Enumerable.Range(0, 100)
        .All(i => File.Exists(Path.Combine(directory, $"{i / 10}_{i % 10}.webp")));

    internal static IEnumerable<string> MapCaches(string modDirectory)
    {
        if (Environment.GetEnvironmentVariable("KILN_DATA_DIR") is { Length: > 0 } selected)
            yield return Path.Combine(selected, "admin-assets", "map");

        // A Kiln profile resolves the package to <data>/library/kiln/<id>/<version>.
        for (var directory = new DirectoryInfo(modDirectory); directory?.Parent is not null; directory = directory.Parent)
        {
            if (string.Equals(directory.Name, "library", StringComparison.OrdinalIgnoreCase))
            {
                yield return Path.Combine(directory.Parent.FullName, "admin-assets", "map");
                break;
            }
        }

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (local.Length != 0) yield return Path.Combine(local, "Kiln", "admin-assets", "map");
    }
}
