// SPDX-License-Identifier: MIT
namespace EmbervaleMinimap;

internal static class VanillaMapIcons
{
    internal const string Waypoint = "mapmarker_waypoint";
    internal const string Player = "player_position";
    internal const string Completed = "mapmarker_completed";
    private const string Lore = "journal_lorePageFound";
    private const string ShroudSite = "mapmarker_well_plant";
    private const string Gold = "icon_chest-gold", Silver = "icon_chest-silver", Wood = "icon_chest-wood";
    internal const int TileSide = 64, Columns = 8;
    private const int Width = TileSide * Columns;

    internal readonly record struct Tile(int Original, int ColorMask);
    internal sealed record Atlas(byte[] Png, IReadOnlyDictionary<string, Tile> Tiles, int Height);

    // These are marker type IDs and texture names from the Hotfix 9 map marker registry.
    // A type with no known matching texture continues to use the bundled symbol.
    private static readonly Dictionary<uint, string> MarkerTextures = new()
    {
        [0x5eba3084] = "icon_goal",
        [0xb824ea45] = "mapmarker_dungeon",
        [0x83405288] = "mapmarker_playerPing",
        [0xa7cadc08] = "mapmarker_questImportant",
        [0x6df85109] = "mapmarker_nighttemple",
        [0x4ece72cc] = "mapmarker_bigDungeon",
        [0xa13a918c] = "mapmarker_special_enemy_camp",
        [0x9f3c320e] = "mapmarker_balefire",
        [0x1095684e] = "mapmarker_fastTravel",
        [0x3a761350] = "icon_chest",
        [0x5104e8d1] = "mapmarker_farm",
        [0xcdaabf52] = "marker_home_base",
        [0x7b4c9e16] = "mapmarker_flame_essence",
        [0x98b2d65d] = "mapmarker_tower_locked",
        [0x7103269e] = "icon_glider",
        [0xafce0c5f] = "mapmarker_investigation",
        [0xad6a9d9f] = "mapmarker_obelisk",
        [0x8ba7c122] = "mapmarker_investigation",
        [0xa447cba3] = "mapmarker_flame_altar",
        [0xc52e92e5] = "mapmarker_quest",
        [0x4293eae5] = "mapmarker_playerWaterSource",
        [0x2756cf65] = "mapmarker_fognest",
        [0xf455a765] = "mapmarker_shroudforge",
        [0xb5d01766] = "mapmarker_village",
        [0xa1c4ece9] = "icon_loot",
        [0x689e3a29] = "mapmarker_mine",
        [0x5af11f69] = "marker_dungeon",
        [0xd9b19aec] = "icon_plants",
        [0x28a5fb2c] = "icon_wildlife",
        [0x6aaf002c] = "mapmarker_survivorcamp",
        [0x1db9432d] = "icon_water",
        [0xfe2fd02d] = "icon_fish",
        [0x1ad8f96e] = "mapmarker_player_corpse",
        [0x41a86870] = "mapmarker_tomb",
        [0xdb17bf33] = "mapmarker_cave",
        [0x6a56c5b3] = "mapmarker_spawn_flame_altar",
        [0x549e3dba] = "mapmarker_challenge_chamber",
        [0x813080bc] = "mapmarker_flame_altar",
        [0xeeb09abe] = "icon_ore",
        [0xa17072be] = "mapmarker_tower",
        [0x0e6558ff] = "icon_combat"
    };
    private static readonly HashSet<string> ColorMasks = new(StringComparer.Ordinal)
    {
        Waypoint, "mapmarker_quest", "mapmarker_questImportant", "mapmarker_investigation",
        "icon_goal", "icon_chest", "icon_glider", "icon_loot", "icon_plants", "icon_wildlife", "icon_water",
        "icon_fish", "icon_ore", "icon_combat"
    };
    private static readonly string[] Textures = MarkerTextures.Values
        .Concat([Waypoint, Player, Completed, Lore, Gold, Silver, Wood, ShroudSite]).Concat(MapFeatures.Icons)
        .Distinct(StringComparer.Ordinal).ToArray();

    public static string? For(Annotation marker)
    {
        if (marker.Feature != MapFeature.None) return MapFeatures.Of(marker.Feature).Icon;
        if (marker.Symbol.Sprite == MapAnnotations.ShroudSiteSprite) return ShroudSite;
        if (marker.Chest is { } chest)
            return chest.Kind switch { ChestKind.Gold => Gold, ChestKind.Silver => Silver, ChestKind.Wood => Wood, _ => null };
        return marker.Symbol.Sprite == MapAnnotations.LoreSprite ? Lore : MarkerTextures.GetValueOrDefault(marker.NativeType);
    }

    public static Atlas? Load(string modDirectory)
    {
        foreach (string cache in GameTerrain.MapCaches(modDirectory).Distinct(StringComparer.OrdinalIgnoreCase))
            if (LoadDirectory(Path.Combine(cache, "i")) is { } atlas) return atlas;
        return null;
    }

    internal static Atlas? LoadDirectory(string directory)
    {
        if (!Directory.Exists(directory)) return null;
        int maxRows = (Textures.Length + ColorMasks.Count + Columns - 1) / Columns;
        var pixels = new byte[Width * maxRows * TileSide * 4];
        var icon = new byte[TileSide * TileSide * 4];
        var tiles = new Dictionary<string, Tile>(StringComparer.Ordinal);
        int count = 0;
        foreach (string name in Textures)
        {
            string file = Path.Combine(directory, $"g-{name}.webp");
            if (!File.Exists(file) || !ClientDetails.ReadMapIcon(file, icon) || !HasVisiblePixels(icon)) continue;
            int original = count++;
            CopyTile(pixels, icon, original);
            int mask = original;
            if (ColorMasks.Contains(name))
            {
                // Preserve the dark outlines when applying the player's quest, pin or waypoint colour.
                for (int i = 0; i < icon.Length; i += 4)
                    icon[i] = icon[i + 1] = icon[i + 2] = Math.Max(icon[i], Math.Max(icon[i + 1], icon[i + 2]));
                mask = count++;
                CopyTile(pixels, icon, mask);
            }
            tiles.Add(name, new(original, mask));
        }
        if (count == 0) return null;
        int height = (count + Columns - 1) / Columns * TileSide;
        return new(PngImage.Encode(pixels.AsSpan(0, Width * height * 4), Width, height), tiles, height);
    }

    private static bool HasVisiblePixels(byte[] icon)
    {
        for (int i = 3; i < icon.Length; i += 4)
            if (icon[i] != 0) return true;
        return false;
    }

    private static void CopyTile(byte[] pixels, byte[] icon, int index)
    {
        int x = index % Columns * TileSide;
        int y = index / Columns * TileSide;
        for (int row = 0; row < TileSide; row++)
            icon.AsSpan(row * TileSide * 4, TileSide * 4).CopyTo(pixels.AsSpan(((y + row) * Width + x) * 4));
    }
}
