namespace Embervale.LootMultipliers;

internal enum MiningGroup { Terrain, Stone, Metals, Minerals, Gems, Crafting, Essence }

internal sealed record MiningMaterial(int Cell, string Loot, string Name, int BaseRate, MiningGroup Group);

internal static class MiningCatalog
{
    // Build 1326332, stock terrain conversion plus matching item catalog. Each included cell lacks a stock placing item.
    internal static readonly MiningMaterial[] Materials =
    [
        new(15, "game:build_terrainmaterial_t1_dirt_grassland", "Springlands Dirt", 16, MiningGroup.Terrain),
        new(23, "game:build_terrainmaterial_t1_rubble", "Rubble", 8, MiningGroup.Terrain),
        new(36, "game:build_terrainmaterial_t4_desert_rubble", "Kindlewastes Rubble", 8, MiningGroup.Terrain),
        new(37, "game:build_terrainmaterial_t1_dirt_grassland", "Springlands Dirt", 40, MiningGroup.Terrain),
        new(43, "game:build_terrainmaterial_t1_rubble", "Rubble", 8, MiningGroup.Terrain),
        new(44, "game:build_terrainmaterial_t7_ancientland_rubble", "Cinder's Cradle Rubble", 8, MiningGroup.Terrain),
        new(61, "game:build_terrainmaterial_t1_rubble", "Rubble", 8, MiningGroup.Terrain),
        new(62, "game:build_terrainmaterial_t5_road_granite_rubble", "Granite Rubble Road Block", 16, MiningGroup.Terrain),
        new(73, "game:build_terrainmaterial_t1_dirt_grassland", "Springlands Dirt", 40, MiningGroup.Terrain),
        new(92, "game:build_terrainmaterial_t6_wetlands_rubble", "Veilwater Basin Rubble", 8, MiningGroup.Terrain),
        new(3, "game:build_terrainmaterial_t1_stone", "Stone", 16, MiningGroup.Stone),
        new(4, "game:build_terrainmaterial_t1_stone", "Stone", 8, MiningGroup.Stone),
        new(60, "game:material_t1_red_marble_fragment", "Red Marble Fragment", 16, MiningGroup.Stone),
        new(26, "game:material_t2_ore_copper", "Copper Ore", 8, MiningGroup.Metals),
        new(27, "game:material_t3_ore_tin", "Tin Ore", 10, MiningGroup.Metals),
        new(29, "game:material_t4_ore_iron", "Iron Ore", 12, MiningGroup.Metals),
        new(63, "game:material_t5_silver_ore", "Silver Ore", 10, MiningGroup.Metals),
        new(89, "game:material_t6_gold_ore", "Gold Ore", 10, MiningGroup.Metals),
        new(115, "game:material_t7_celesthium_ore", "Celestium Ore", 10, MiningGroup.Metals),
        new(6, "game:material_t5_coal", "Coal", 8, MiningGroup.Minerals),
        new(17, "game:material_t1_salt", "Salt", 3, MiningGroup.Minerals),
        new(19, "game:material_t1_stone_flint", "Flintstone", 6, MiningGroup.Minerals),
        new(30, "game:material_t4_sulfur", "Sulfur", 12, MiningGroup.Minerals),
        new(7, "game:material_t5_obsidian", "Obsidian", 10, MiningGroup.Gems),
        new(24, "game:material_t5_amethyst", "Amethyst", 10, MiningGroup.Gems),
        new(31, "game:material_t4_lapislazuli", "Lapislazuli", 20, MiningGroup.Gems),
        new(96, "game:material_t6_aquamarine", "Aquamarine", 15, MiningGroup.Gems),
        new(113, "game:material_t7_diamond", "Diamond", 10, MiningGroup.Gems),
        new(14, "game:material_t1_fogterrain_mycelium", "Mycelium", 16, MiningGroup.Crafting),
        new(18, "game:material_t2_amber", "Amber", 20, MiningGroup.Crafting),
        new(25, "game:material_t2_clay", "Lump of Clay", 6, MiningGroup.Crafting),
        new(33, "game:material_t1_fogterrain_activemycelium", "Active Mycelium", 16, MiningGroup.Crafting),
        new(38, "game:material_t3_fossilized_bone", "Fossilized Bone", 16, MiningGroup.Crafting),
        new(65, "game:material_t1_fogterrain_mycelium", "Mycelium", 16, MiningGroup.Crafting),
        new(71, "game:material_t3_fogterrain_acidicshroud", "Acidic Mycelium", 16, MiningGroup.Crafting),
        new(72, "game:material_t1_fogterrain_mycelium", "Mycelium", 16, MiningGroup.Crafting),
        new(76, "game:material_t4_fogterrain_shroudsand", "Shroud Sand", 16, MiningGroup.Crafting),
        new(94, "game:material_t6_fogterrain_shroudslime", "Shroud Slime", 16, MiningGroup.Crafting),
        new(97, "game:material_t6_motherofpearl", "Mother-Of-Pearl", 10, MiningGroup.Crafting),
        new(68, "game:material_t1_fognest_ressource", "Archaic Essence I", 5, MiningGroup.Essence),
        new(82, "game:material_t2_fognest_ressource", "Archaic Essence II", 5, MiningGroup.Essence),
        new(83, "game:material_t3_fognest_ressource", "Archaic Essence III", 5, MiningGroup.Essence),
        new(84, "game:material_t4_fognest_ressource", "Archaic Essence IV", 5, MiningGroup.Essence),
        new(85, "game:material_t5_fognest_ressource", "Archaic Essence V", 5, MiningGroup.Essence),
        new(98, "game:material_t6_fognest_ressource", "Archaic Essence VI", 5, MiningGroup.Essence),
        new(116, "game:material_t7_fognest_ressource", "Archaic Essence VII", 5, MiningGroup.Essence),
    ];

    internal static readonly IReadOnlyDictionary<string, MiningMaterial> ByRegistryId =
        Materials.ToDictionary(material => $"game:terrain_{material.Cell:x8}", StringComparer.Ordinal);
}
