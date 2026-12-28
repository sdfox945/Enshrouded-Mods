// SPDX-License-Identifier: MIT
using System.Numerics;
using System.Text.Json;
using Kiln;

namespace EmbervaleMinimap;

internal readonly record struct MapSymbol(int Sprite, string Name, string Category);
internal readonly record struct Annotation(float X, float Z, MapSymbol Symbol, string Label, Color? Tint,
    WorldLootChest? Chest = null, QuestMarkerKind Quest = QuestMarkerKind.None,
    MapGameMarkerVisibility? NativeVisibility = null, LoreProgressKey Lore = default, bool LoreCollected = false,
    float? PlacementHeight = null, uint NativeType = 0, bool IsPersonalPin = false, MapFeature Feature = MapFeature.None,
    bool DungeonPickupCollected = false, AnimalSpecies Species = AnimalSpecies.Unknown)
{
    public bool IsQuest => Symbol.Sprite == MapAnnotations.QuestSprite;
    public bool IsCompletedShroudSite => Symbol.Sprite == MapAnnotations.ShroudSiteSprite &&
        NativeVisibility == MapGameMarkerVisibility.Completed;

    public double? ElevationFrom(double? playerHeight) =>
        playerHeight is { } origin && double.IsFinite(origin) && (Chest?.Height ?? PlacementHeight) is { } height
            ? height - origin : null;

    public static int ElevationDirection(double difference) => difference switch
    {
        >= 3 => 1,
        <= -3 => -1,
        _ => 0
    };

    public static string ElevationLabel(double difference)
    {
        double metres = Math.Round(Math.Abs(difference), MidpointRounding.AwayFromZero);
        return metres == 0 ? "Same height" : $"{metres:0} m {(difference > 0 ? "above" : "below")}";
    }

    public bool ShowWithFog(FogWindow fog, bool showQuestObjectives) =>
        Feature != MapFeature.None || Symbol.Sprite == MapAnnotations.LoreSprite ? FogMapRaster.Explored(fog, X, Z) :
        IsQuest && showQuestObjectives || Symbol.Sprite is 16 or >= 20 and <= 29 ||
        NativeVisibility is MapGameMarkerVisibility.Visible or MapGameMarkerVisibility.Completed ||
        FogMapRaster.Explored(fog, X, Z);
}
internal readonly record struct SurvivorMarker(float X, float Z, uint DialogueName, Guid LocationName);

internal sealed class MapAnnotations
{
    internal const int ShroudSiteSprite = 10;
    internal const int QuestSprite = 33;
    internal const int SurvivorSprite = 34;
    internal const int LoreSprite = 38;
    internal const int BeaconSprite = 39;
    internal const int BarrierRuneSprite = 40;
    internal const int ArtifactSprite = 41;
    internal const int PetSprite = 42;
    internal const int TameableAnimalSprite = 43;
    internal const uint ShroudSiteType = 0xffe5e444;
    // The root inside the first Elixir Well is a label-only marker with its own text ID.
    private const uint ElixirWellRootLoca = 0x1e73cf6b;
    private static readonly MapSymbol SurvivorSymbol = new(SurvivorSprite, "Survivor", "");
    private static readonly MapSymbol LoreSymbol = new(LoreSprite, "Lore", "lore");
    private static readonly Color SurvivorColor = new(165, 207, 235);
    private static readonly Color[] PinColors = [Color.White, new(245, 175, 177), new(148, 192, 136),
        new(175, 179, 230), new(215, 172, 76), new(181, 128, 201), new(109, 191, 184), new(162, 162, 166)];
    private readonly Dictionary<(int, int), List<(float X, float Z, string Category, string Name)>> _names = [];
    private readonly Dictionary<(int, int), List<WorldLootChest>> _chests = [];
    private readonly List<Annotation> _lore = [];
    private readonly Dictionary<(int, int), List<Annotation>> _features = [];
    public LoreProgressKey[] LoreKeys { get; } = [];
    private const int ChestCellSize = 64;
    private const int FeatureCellSize = 128;

    public MapAnnotations(string path, Func<string, Stream>? open = null)
    {
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length > 4_000_000) return;
            using var doc = JsonDocument.Parse(file);
            LoreCatalog lore = LoreCatalog.Load(doc.RootElement, open);
            LoreKeys = lore.Keys;
            var categories = doc.RootElement.GetProperty("cats").EnumerateArray()
                .Select(v => v.ValueKind switch
                {
                    JsonValueKind.String => v.GetString(),
                    JsonValueKind.Object when v.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String => id.GetString(),
                    _ => null
                }).ToArray();
            foreach (var p in doc.RootElement.GetProperty("points").EnumerateArray())
            {
                if (p.ValueKind != JsonValueKind.Array || p.GetArrayLength() < 5 ||
                    p[0].ValueKind != JsonValueKind.Number || !p[0].TryGetInt32(out int index) ||
                    (uint)index >= categories.Length || categories[index] is not { } category ||
                    p[1].ValueKind != JsonValueKind.Number || !p[1].TryGetSingle(out float x) ||
                    p[2].ValueKind != JsonValueKind.Number || !p[2].TryGetSingle(out float z)) continue;
                var point = new MapPoint(x, z);
                if (!point.Valid) continue;
                var feature = MapFeatures.FromCategory(category);
                if (feature != MapFeature.None)
                {
                    var definition = MapFeatures.Of(feature);
                    var symbol = new MapSymbol(definition.Sprite, definition.Label, category);
                    string? title = p[4].ValueKind == JsonValueKind.String ? p[4].GetString() : null;
                    var cell = ((int)(x / FeatureCellSize), (int)(z / FeatureCellSize));
                    if (!_features.TryGetValue(cell, out var features)) _features[cell] = features = [];
                    features.Add(new(x, z, symbol, string.IsNullOrWhiteSpace(title) ? symbol.Name : Normalize(title),
                        null, PlacementHeight: definition.ShowElevation ? ReadPlacementHeight(p[3]) : null, Feature: feature));
                    continue;
                }
                if (category == "lore")
                {
                    string? title = p[4].ValueKind == JsonValueKind.String ? p[4].GetString() : null;
                    float? loreHeight = ReadPlacementHeight(p[3]);
                    LoreProgressKey progressKey = loreHeight is { } placedHeight ? lore.At(x, z, placedHeight) : default;
                    _lore.Add(new(x, z, LoreSymbol, string.IsNullOrWhiteSpace(title) ? "Lore" : title,
                        new Color(249, 226, 170), Lore: progressKey, PlacementHeight: loreHeight));
                    continue;
                }
                var kind = WorldLootChest.FromCategory(category);
                if (kind != 0 && p[3].ValueKind == JsonValueKind.Number && p[3].TryGetSingle(out float height))
                {
                    var chest = new WorldLootChest(point, height, kind);
                    if (chest.Valid)
                    {
                        var cell = ((int)x / ChestCellSize, (int)z / ChestCellSize);
                        if (!_chests.TryGetValue(cell, out var chests)) _chests[cell] = chests = [];
                        chests.Add(chest);
                    }
                }
                if (p[4].ValueKind != JsonValueKind.String || p[4].GetString() is not { } name ||
                    string.IsNullOrWhiteSpace(name)) continue;
                var key = ((int)(x / 8), (int)(z / 8));
                if (!_names.TryGetValue(key, out var rows)) _names[key] = rows = [];
                rows.Add((x, z, category, name));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException
                                   or KeyNotFoundException or FormatException or IndexOutOfRangeException) { }
    }

    private static float? ReadPlacementHeight(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetSingle(out float height) && float.IsFinite(height) ? height : null;

    public IEnumerable<Annotation> NearbyLore(Vector2 center, float range, FogWindow? fog,
        IReadOnlySet<LoreProgressKey> collected, HollowHallView? hall = null)
    {
        float rangeSquared = range * range;
        return _lore.Select(marker => (Marker: marker, Distance: Vector2.DistanceSquared(center, new(marker.X, marker.Z))))
            .Where(row => row.Distance <= rangeSquared &&
                (hall is { } interior ? interior.ShowsLore(row.Marker) :
                    fog is not null && row.Marker.ShowWithFog(fog, false)))
            .OrderBy(row => row.Distance)
            .Select(row => row.Marker with { LoreCollected = row.Marker.Lore.Id != 0 && collected.Contains(row.Marker.Lore) });
    }

    public IEnumerable<Annotation> NearbyChests(Vector2 center, float range)
    {
        int left = (int)((center.X - range) / ChestCellSize), right = (int)((center.X + range) / ChestCellSize);
        int bottom = (int)((center.Y - range) / ChestCellSize), top = (int)((center.Y + range) / ChestCellSize);
        float squaredRange = range * range;
        var nearby = new List<WorldLootChest>();
        for (int x = left; x <= right; x++)
        for (int z = bottom; z <= top; z++)
        {
            if (!_chests.TryGetValue((x, z), out var rows)) continue;
            foreach (var chest in rows)
                if (chest.DistanceSquared(center.X, center.Y) <= squaredRange) nearby.Add(chest);
        }
        foreach (var chest in nearby.OrderBy(chest => chest.DistanceSquared(center.X, center.Y)))
        {
            var (name, tint) = chest.Kind switch
            {
                ChestKind.Gold => ("Gold Chest", new Color(255, 224, 115)),
                ChestKind.Silver => ("Silver Chest", new Color(199, 229, 251)),
                _ => ("Wooden Chest", new Color(243, 177, 119))
            };
            yield return new(chest.Point.X, chest.Point.Z, new(21, name, ""), name, tint, chest);
        }
    }

    public IEnumerable<Annotation> NearbyFeatures(Vector2 center, float range, FogWindow fog, MinimapSettings settings)
    {
        if (_features.Count == 0) yield break;
        int left = (int)((center.X - range) / FeatureCellSize), right = (int)((center.X + range) / FeatureCellSize);
        int bottom = (int)((center.Y - range) / FeatureCellSize), top = (int)((center.Y + range) / FeatureCellSize);
        float traversalRange = Math.Min(range, MapFeatures.TraversalRange + 24);
        var nearby = new List<(Annotation Marker, float Distance)>();
        for (int x = left; x <= right; x++)
        for (int z = bottom; z <= top; z++)
        {
            if (!_features.TryGetValue((x, z), out var rows)) continue;
            foreach (var marker in rows)
            {
                if (!settings.ShowsFeature(marker.Feature)) continue;
                float limit = MapFeatures.Of(marker.Feature).NearbyOnly ? traversalRange : range;
                float distance = Vector2.DistanceSquared(center, new(marker.X, marker.Z));
                if (distance <= limit * limit && marker.ShowWithFog(fog, false)) nearby.Add((marker, distance));
            }
        }
        foreach (var row in nearby.OrderBy(row => row.Distance)) yield return row.Marker;
    }

    internal static Annotation? TrackedMarker(MapPoint waypoint, ReadOnlySpan<Annotation> markers)
    {
        const float matchRadiusSquared = 4;
        if (!waypoint.Valid) return null;
        Annotation? found = null;
        foreach (var marker in markers)
        {
            if (!marker.IsPersonalPin && (marker.NativeType == 0 ||
                marker.NativeVisibility is not (MapGameMarkerVisibility.Visible or MapGameMarkerVisibility.Completed))) continue;
            float dx = marker.X - waypoint.X, dz = marker.Z - waypoint.Z;
            if (dx * dx + dz * dz > matchRadiusSquared) continue;
            if (found.HasValue) return null;
            found = marker;
        }
        return found;
    }

    internal static bool ShowChest(WorldLootChest chest, Vector2 player, int range, FogWindow fog) =>
        ChestInRange(chest, player, range) && FogMapRaster.Explored(fog, chest.Point.X, chest.Point.Z);

    internal static bool ChestInRange(WorldLootChest chest, Vector2 player, int range) =>
        range > 0 && chest.DistanceSquared(player.X, player.Y) <= range * range;

    internal static bool IsLooted(WorldLootChest placement, WorldLootChest[] looted)
    {
        foreach (var chest in looted)
            if (placement.SamePlacement(chest)) return true;
        return false;
    }

    public Annotation[] Read(IReadOnlyList<SurvivorMarker> survivors, QuestMarkers? quests, uint world)
    {
        var output = new List<Annotation>();
        var seen = new HashSet<(uint Type, int X, int Z)>();
        foreach (var pin in Markers.Pins.Snapshot())
        {
            float x = (float)pin.Position.X, z = (float)pin.Position.Z;
            if (!seen.Add((pin.Type, (int)MathF.Round(x), (int)MathF.Round(z)))) continue;
            var symbol = For(pin.Type, custom: true);
            int color = (int)pin.Colour;
            output.Add(new(x, z, symbol, Normalize(string.IsNullOrWhiteSpace(pin.Name) ? symbol.Name : pin.Name),
                (uint)color < PinColors.Length ? PinColors[color] : null, NativeType: pin.Type, IsPersonalPin: true));
        }
        if (MapGameMarkers.Available)
        {
            foreach (var mark in MapGameMarkers.Current)
            {
                if (mark.Removed || mark.Visibility == MapGameMarkerVisibility.Hidden) continue;
                var symbol = ForGameMarker(mark.Type.Id, mark.LocaId);
                var quest = symbol.Sprite == QuestSprite
                    ? quests?.Kind(world, mark.LocaId) ?? QuestMarkerKind.None
                    : QuestMarkerKind.None;
                var presentation = QuestPresentation(symbol, mark.Visibility, quest);
                if (presentation is null) continue;
                float x = (float)mark.Position.X, z = (float)mark.Position.Z;
                if (!seen.Add((mark.Type.Id, (int)MathF.Round(x), (int)MathF.Round(z)))) continue;
                if (FindSurvivor(mark.Type.Id, x, z, survivors) is { } survivor)
                {
                    string? label = survivor.DialogueName == 0 ? null : Content.Text(survivor.DialogueName);
                    if (string.IsNullOrWhiteSpace(label)) label = Content.Text(survivor.LocationName);
                    output.Add(new(x, z, SurvivorSymbol,
                        Normalize(string.IsNullOrWhiteSpace(label) ? SurvivorSymbol.Name : label), SurvivorColor));
                    continue;
                }
                string name = mark.DisplayName;
                string typeName = mark.TypeDisplayName;
                if (string.IsNullOrWhiteSpace(name) || name == typeName)
                    name = FindName(x, z, symbol) ?? UnknownMarkerLabel(mark.Type.Id, symbol, typeName);
                output.Add(new(x, z, symbol, Normalize(name), null, Quest: presentation.Value,
                    NativeVisibility: mark.Visibility, NativeType: mark.Type.Id));
            }
        }
        return output.ToArray();
    }

    internal static QuestMarkerKind? QuestPresentation(MapSymbol symbol, MapGameMarkerVisibility visibility, QuestMarkerKind active)
    {
        // Journal steps can refer to ordinary landmarks. A match can color a native objective but cannot create one.
        if (symbol.Sprite != QuestSprite) return QuestMarkerKind.None;
        return visibility == MapGameMarkerVisibility.Completed ? null : active;
    }

    internal static SurvivorMarker? FindSurvivor(uint type, float x, float z, IReadOnlyList<SurvivorMarker> survivors)
    {
        if (type != 0) return null;
        // The native row carries neither a marker type nor a name for these NPCs.
        // Match a nearby replicated survivor to an existing visible row.
        float nearest = 1.5f * 1.5f;
        SurvivorMarker? match = null;
        foreach (var survivor in survivors)
        {
            float dx = survivor.X - x, dz = survivor.Z - z;
            float distance = dx * dx + dz * dz;
            if (!float.IsFinite(distance) || distance > nearest) continue;
            if (distance == nearest && match.HasValue)
            {
                match = new(x, z, 0, Guid.Empty);
                continue;
            }
            nearest = distance;
            match = survivor;
        }
        return match;
    }

    internal static string UnknownMarkerLabel(uint type, MapSymbol symbol, string typeName) =>
        symbol.Sprite == 11 && !string.IsNullOrWhiteSpace(typeName) &&
        !string.Equals(typeName, $"Marker {type:x8}", StringComparison.OrdinalIgnoreCase)
            ? typeName : symbol.Name;

    private string? FindName(float x, float z, MapSymbol symbol)
    {
        if (symbol.Category.Length == 0) return null;
        string? match = null;
        int cx = (int)(x / 8), cz = (int)(z / 8);
        for (int i = cx - 1; i <= cx + 1; i++)
        for (int j = cz - 1; j <= cz + 1; j++)
        {
            if (!_names.TryGetValue((i, j), out var rows)) continue;
            foreach (var row in rows)
            {
                if (row.Category != symbol.Category || (row.X - x) * (row.X - x) + (row.Z - z) * (row.Z - z) > 2.25f) continue;
                if (match is not null && !string.Equals(match, row.Name, StringComparison.Ordinal)) return null;
                match = row.Name;
            }
        }
        return match;
    }

    private static string Normalize(string value)
    {
        var text = string.Concat(value.Where(c => !char.IsControl(c))).Trim();
        return text.Length <= 44 ? text : string.Concat(text.AsSpan(0, char.IsHighSurrogate(text[43]) ? 43 : 44), "…");
    }

    internal static MapSymbol ForGameMarker(uint type, uint locaId) =>
        type == 0 && locaId == ElixirWellRootLoca
            ? new(ShroudSiteSprite, "Shroud Root", "shroud-root")
            : For(type, custom: false);

    internal static MapSymbol For(uint type, bool custom) => custom ? type switch
    {
        0x3a761350 => new(21, "Chest", ""),
        0x7103269e => new(22, "Glider", ""),
        0xa1c4ece9 => new(23, "Loot", ""),
        0xd9b19aec => new(24, "Plants", ""),
        0x28a5fb2c => new(25, "Wildlife", ""),
        0x1db9432d => new(26, "Water", ""),
        0xfe2fd02d => new(27, "Fish", ""),
        0xeeb09abe => new(28, "Ore", ""),
        0x0e6558ff => new(29, "Combat", ""),
        0x5eba3084 => new(20, "Flag", ""),
        _ => new(20, "Custom marker", "")
    } : type switch
    {
        0xa447cba3 or 0x813080bc or 0x6a56c5b3 or 0xcdaabf52 => new(0, "Flame Altar", ""),
        0x7b4c9e16 => new(1, "Flame Shrine", "flame-shrine"),
        0xa17072be or 0x98b2d65d => new(2, "Ancient Spire", "ancient-spire"),
        0x549e3dba => new(3, "Ancient Vault", "ancient-vault"),
        0xb5d01766 => new(4, "Village", "village"),
        0x6aaf002c => new(5, "Survivor Camp", "camp"),
        0xdb17bf33 => new(6, "Cave", "cave"),
        0x689e3a29 => new(7, "Mine", "mine"),
        0xb824ea45 or 0x5af11f69 or 0x4ece72cc => new(8, "Dungeon", "dungeon"),
        ShroudSiteType => new(ShroudSiteSprite, "Elixir Well", "elixir-well"),
        0x1095684e => new(19, "Fast Travel", "fast-travel"),
        0x83405288 => new(16, "Ping", ""),
        0xc52e92e5 or 0xa7cadc08 => new(QuestSprite, "Quest objective", ""),
        0xafce0c5f or 0x8ba7c122 => new(QuestSprite, "Quest search area", "investigation"),
        0x5104e8d1 => new(4, "Farm", "farm"),
        0xad6a9d9f => new(2, "Ancient Obelisk", "ancient-obelisk"),
        0x6df85109 => new(3, "Night Sanctum", "night-sanctum"),
        0x9f3c320e => new(1, "Balefire", "balefire"),
        0x2756cf65 => new(6, "Shroud Lair", "shroud-lair"),
        0xf455a765 => new(7, "Gem Forge", "gem-forge"),
        0xa13a918c => new(5, "Enemy Camp", "enemy-camp"),
        0x41a86870 => new(8, "Hidden Tomb", "tomb"),
        _ => new(11, "Point of interest", "")
    };

    public static bool OnMap(MapView view, float dx, float dz, out Vector2 position, bool clamp = false)
    {
        var (x, y) = view.Project(dx, dz);
        float distance = view.Shape == MinimapShape.Round ? MathF.Sqrt(x * x + y * y) : MathF.Max(MathF.Abs(x), MathF.Abs(y));
        bool inside = distance < 0.86f;
        position = new(x, y);
        if (!inside && clamp) position *= 0.86f / distance;
        return inside;
    }
}
