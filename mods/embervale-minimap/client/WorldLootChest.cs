// SPDX-License-Identifier: MIT
namespace EmbervaleMinimap;

internal enum ChestKind : byte { Gold = 1, Silver, Wood }

internal readonly record struct WorldLootChest(MapPoint Point, float Height, ChestKind Kind)
{
    public const int MinimumRange = 25;
    public const int MaximumRange = 300;

    public bool Valid => Point.Valid && float.IsFinite(Height) && Kind is >= ChestKind.Gold and <= ChestKind.Wood;

    public float DistanceSquared(float x, float z)
    {
        float dx = Point.X - x, dz = Point.Z - z;
        return dx * dx + dz * dz;
    }

    // The game-art exporter rounds scene placements to one decimal place.
    public bool SamePlacement(WorldLootChest other) => Kind == other.Kind &&
        MathF.Abs(Point.X - other.Point.X) <= 0.11f && MathF.Abs(Point.Z - other.Point.Z) <= 0.11f &&
        MathF.Abs(Height - other.Height) <= 0.11f;

    public static ChestKind FromCategory(string? category) => category switch
    {
        "chest-gold" => ChestKind.Gold,
        "chest-silver" => ChestKind.Silver,
        "chest-wood" => ChestKind.Wood,
        _ => 0
    };

    public static ChestKind FromTemplate(string template)
    {
        if (!template.StartsWith("LootChest_Random_", StringComparison.OrdinalIgnoreCase)) return 0;
        if (template.Contains("gold", StringComparison.OrdinalIgnoreCase)) return ChestKind.Gold;
        if (template.Contains("silver", StringComparison.OrdinalIgnoreCase)) return ChestKind.Silver;
        if (template.Contains("wood", StringComparison.OrdinalIgnoreCase)) return ChestKind.Wood;
        return 0;
    }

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
}
