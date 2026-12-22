// SPDX-License-Identifier: MIT
namespace EmbervaleMinimap;

internal enum MapFeature : byte
{
    None, Updraft, JumpPad, Grapple, Fossil, PearlClam, FishingSpot, DragonBrazier, Puzzle, SecretDoor
}

internal static class MapFeatures
{
    internal const float TraversalRange = 80;
    internal const int Count = (int)MapFeature.SecretDoor;

    internal readonly record struct Definition(string Category, string Label, int Sprite, string Icon,
        bool NearbyOnly = false, bool ShowElevation = false);

    private static readonly Definition[] Definitions =
    [
        default,
        new("updraft", "Updraft", 22, "updraft_unlocked", NearbyOnly: true),
        new("jump-pad", "Jump Pad", 22, "double_jump_unlocked", NearbyOnly: true),
        new("grapple", "Grapple Point", 22, "spatial_hookshotTargetIcons_base", NearbyOnly: true),
        new("fossil", "Fossil", 28, "collectionslot_smallFossils", ShowElevation: true),
        new("pearl-clam", "Pearl Clam", 23, "icon_loot", ShowElevation: true),
        new("fishing", "Fishing Spot", 27, "icon_fish"),
        new("dragon-brazier", "Dragon Brazier", 29, "icon_combat"),
        new("puzzle", "Puzzle", 20, "icon_goal"),
        new("secret-door", "Secret Door", 11, "logicGraph_entityCategories_icons_door")
    ];

    private static readonly Dictionary<string, MapFeature> Categories = Definitions.Skip(1)
        .Select((definition, index) => (definition.Category, Kind: (MapFeature)(index + 1)))
        .ToDictionary(row => row.Category, row => row.Kind, StringComparer.Ordinal);

    internal static Definition Of(MapFeature feature) => Definitions[(int)feature];
    internal static MapFeature FromCategory(string category) => Categories.GetValueOrDefault(category);
    internal static IEnumerable<string> Icons => Definitions.Skip(1).Select(definition => definition.Icon);
}
