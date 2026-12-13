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

    private static bool IsStockPlant(string name)
    {
        var key = name.AsSpan().TrimStart('_');
        if (key.Length < 4 || (key[0] is not ('T' or 't')) || !char.IsAsciiDigit(key[1]) || key[2] != '_')
            return false;

        return key[3..].StartsWith("Seedling_", StringComparison.OrdinalIgnoreCase) ||
               key[3..].StartsWith("Sapling_", StringComparison.OrdinalIgnoreCase);
    }
}
