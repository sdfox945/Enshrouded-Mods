using Kiln;

namespace VeinMining;

internal enum VeinMaterialGroup
{
    Unsupported,
    Ore,
    Crafting,
    Common,
    Gems,
    Quarry,
    Underwater,
    OptIn,
}

internal static class VeinEligibility
{
    // Stable loot item IDs from Kiln's game catalog. Different voxel materials can yield the same item.
    private const uint Aquamarine = 1476017101;
    private const uint MiningSieve = 2261499623;

    public static bool IsMiningSieve(ItemId item) => item.Value == MiningSieve;

    public static bool HasTerrainLoot(VoxelMaterial material) =>
        material is { CellId: > 0 and < 128, ExchangeRate: > 0 } && !material.LootItem.IsNone;

    public static VeinMaterialGroup GroupOf(VoxelMaterial material, bool sieve)
    {
        if (!HasTerrainLoot(material))
            return VeinMaterialGroup.Unsupported;

        var group = GroupOf(material.LootItem, sieve);
        if (group == VeinMaterialGroup.Unsupported && !sieve &&
            material is { HealthPoints: > 0, Hardness: not "Unbreakable" })
            return VeinMaterialGroup.OptIn;

        return group;
    }

    public static bool IsBreakableTerrain(VoxelMaterial material) =>
        material is { CellId: > 0 and < 128, HealthPoints: > 0, Hardness: not "Unbreakable" };

    public static bool IsExcavatable(VoxelMaterial material)
    {
        if (!IsBreakableTerrain(material))
            return false;

        var group = GroupOf(material.LootItem, sieve: false);
        if (group == VeinMaterialGroup.Quarry)
            return true;
        if (group != VeinMaterialGroup.Unsupported)
            return false;

        return material.Name.StartsWith("TerrainDirt", StringComparison.Ordinal) ||
            material.Name.StartsWith("TerrainStone", StringComparison.Ordinal) ||
            material.Name.Contains("Rubble", StringComparison.Ordinal) ||
            Items.DisplayNameIn(material.LootItem, "en-us") == "Stone";
    }

    public static VeinMaterialGroup GroupOf(ItemId item, bool sieve)
    {
        if (sieve)
            return item.Value is Aquamarine or 1068232992 || IsOre(item)
                ? VeinMaterialGroup.Underwater
                : VeinMaterialGroup.Unsupported;

        return item.Value switch
        {
            1862351329 or 1925006089 or 3152907053 or 2179075323 => VeinMaterialGroup.Crafting, // Amber, Clay, Luminous Growth, Active Mycelium
            1782638906 or 1323406480 or 3928746815 or 3561488499 or 3844432901 or 417655603 or 2135602472
                => VeinMaterialGroup.Crafting, // Archaic Essence I–VII
            1564406835 or 1586398842 or 2348656032 or 2819734894 => VeinMaterialGroup.Common, // Salt, Flintstone, Coal, Sulfur
            3044860358 or 1997243371 or 3376734441 or Aquamarine => VeinMaterialGroup.Gems, // Lapislazuli, Amethyst, Obsidian, Aquamarine
            1068232992 => VeinMaterialGroup.Underwater,
            2530601241 or 3865976041 or 3445636557 or 1401630464 => VeinMaterialGroup.Quarry, // Red Marble, Granite, Limestone, Sandstone
            _ => IsOre(item) ? VeinMaterialGroup.Ore : VeinMaterialGroup.Unsupported,
        };
    }

    public static bool IsPickaxe(ItemId item, string? debugName, out string? name)
    {
        name = debugName;
        if (debugName is not null && debugName.StartsWith("Tool_", StringComparison.OrdinalIgnoreCase) &&
            debugName.Contains("Pickaxe", StringComparison.OrdinalIgnoreCase) &&
            !debugName.Contains("Sieve", StringComparison.OrdinalIgnoreCase))
            return true;

        name = Items.DisplayNameIn(item, "en-us") ?? debugName;
        return name is not null &&
            (name.Equals("Pickaxe", StringComparison.OrdinalIgnoreCase) ||
             name.EndsWith(" Pickaxe", StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsOre(ItemId item)
    {
        var debugName = Items.Get(item)?.Name;
        if (debugName is not null && debugName.StartsWith("Material_", StringComparison.OrdinalIgnoreCase) &&
            (debugName.EndsWith("_Ore", StringComparison.OrdinalIgnoreCase) ||
             debugName.Contains("_Ore_", StringComparison.OrdinalIgnoreCase)))
            return true;

        // English names from Kiln's shipped metadata remain available without a populated item table.
        return Items.DisplayNameIn(item, "en-us")?.EndsWith(" Ore", StringComparison.OrdinalIgnoreCase) == true;
    }
}
