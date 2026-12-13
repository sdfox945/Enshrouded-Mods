using System.Text.Json.Nodes;

namespace EmbervaleCultivation;

internal static class PlantFootprint
{
    internal static double ColliderClearance(JsonArray? colliders)
    {
        double outerRadius = 0;
        if (colliders is null)
            return outerRadius;

        foreach (var row in colliders)
        {
            if (row is not JsonObject entry || entry["value"] is not JsonObject collider)
                continue;

            // Kiln serializes a sphere's one-field shape as its radius. Capsules and boxes are objects.
            var shape = collider["shape"];
            double radius = Number(shape);
            if (shape is JsonObject shapeObject)
            {
                var half = shapeObject["halfSize"] as JsonObject;
                double x = Number(half?["x"]), z = Number(half?["z"]);
                radius = Math.Max(Math.Sqrt(x * x + z * z), Number(shapeObject["radius"]));
            }
            if (radius <= 0)
                continue;

            var offset = collider["offset"] as JsonObject;
            double ox = Number(offset?["x"]), oz = Number(offset?["z"]);
            outerRadius = Math.Max(outerRadius, radius + Math.Sqrt(ox * ox + oz * oz));
        }
        return outerRadius > 0 ? 2 * outerRadius + 0.125 : 0;
    }

    private static double Number(JsonNode? value) =>
        value is JsonValue scalar && scalar.TryGetValue<double>(out double number) && double.IsFinite(number) ? number : 0;

    internal static double EstimatedClearance(string plantName)
    {
        if (plantName.Contains("tree", StringComparison.OrdinalIgnoreCase) ||
            plantName.Contains("sapling", StringComparison.OrdinalIgnoreCase) ||
            plantName.Contains("palm", StringComparison.OrdinalIgnoreCase))
            return 3;
        return plantName.Contains("bush", StringComparison.OrdinalIgnoreCase) ? 1.5 : 1.25;
    }
}
