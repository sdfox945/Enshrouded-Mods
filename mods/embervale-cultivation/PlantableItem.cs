using Kiln;

namespace EmbervaleCultivation;

internal static class PlantableItem
{
    internal static bool IsSeedling(ItemId item)
    {
        if (item.IsNone)
            return false;

        if (Items.Get(item) is { } entry && Matches(entry.Name, entry.Category))
            return true;

#pragma warning disable KILNX033 // The shipped catalog is also available when the live item registry has no entry.
        return GameItemCatalog.Get(item) is { DebugName: { } name } && IsStockPlant(name);
#pragma warning restore KILNX033
    }

    internal static bool Matches(string name, ItemCategory category) => IsStockPlant(name) ||
        (category == ItemCategory.BuildTools &&
         (name.Contains("seedling", StringComparison.OrdinalIgnoreCase) ||
          name.Contains("sapling", StringComparison.OrdinalIgnoreCase) ||
          name.Contains("cutting", StringComparison.OrdinalIgnoreCase)));

    internal static bool IsTreeSeedling(ItemId item)
    {
#pragma warning disable KILNX033 // Prefer stable stock names over translated display labels.
        string? name = GameItemCatalog.Get(item)?.DebugName ?? Items.Get(item)?.Name;
#pragma warning restore KILNX033
        return name is not null && IsTreeName(name);
    }

    internal static bool IsTreeName(string name)
    {
        var key = name.AsSpan().TrimStart('_');
        return key.Contains("sapling", StringComparison.OrdinalIgnoreCase) ||
            (IsStockPlant(name) && !key.EndsWith("_Papyrus", StringComparison.OrdinalIgnoreCase) &&
             (key.Contains("_Tree_", StringComparison.OrdinalIgnoreCase) ||
              key.EndsWith("_Palm", StringComparison.OrdinalIgnoreCase) ||
              key.Contains("_Yucca_", StringComparison.OrdinalIgnoreCase) ||
              key.Equals("T5_Seedling_Pine", StringComparison.OrdinalIgnoreCase)));
    }

    // The ordinary planting check also accepts recognized modded seedlings. A reach edit needs
    // stronger evidence because it applies to the whole definition, including native single placement.
    internal static bool MatchesStockReachSeedling(string? catalogName, string liveName, ItemCategory category, bool isClone) =>
        !isClone && category == ItemCategory.BuildTools && catalogName is not null && IsStockPlant(catalogName) &&
        catalogName.AsSpan().TrimStart('_').Equals(liveName.AsSpan().TrimStart('_'), StringComparison.OrdinalIgnoreCase);

    internal static bool IsStockPlant(string name)
    {
        var key = name.AsSpan().TrimStart('_');
        if (key.Length < 4 || (key[0] is not ('T' or 't')) || !char.IsAsciiDigit(key[1]) || key[2] != '_')
            return false;

        return key[3..].StartsWith("Seedling_", StringComparison.OrdinalIgnoreCase) ||
               key[3..].StartsWith("Sapling_", StringComparison.OrdinalIgnoreCase);
    }
}
