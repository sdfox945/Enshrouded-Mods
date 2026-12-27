using Kiln;

namespace EnemyWeaknessHud;

internal static class DamageIcons
{
    internal static readonly string[] Names = ["Cutting", "Piercing", "Blunt", "Poison", "Fire", "Ice", "Shroud", "Shock"];
    private static readonly string[] GamePaths =
    [
        "icons.damageTypes.cutting.icon", "icons.damageTypes.piercing.icon", "icons.damageTypes.blunt.icon",
        "icons.damageTypes.poison.icon", "icons.damageTypes.fire.icon", "icons.damageTypes.ice.icon",
        "icons.damageTypes.shroud.icon", "icons.damageTypes.shock.icon",
    ];

    internal static string GamePath(int type) => GamePaths[type];

#pragma warning disable KILNX033 // Game-art lookups are optional and use the current game's own UI bundle.
    internal static UiImage? GameImage(int type) =>
        UiGameLook.Available ? UiGameLook.ArtAt(GamePath(type))?.Image : null;
#pragma warning restore KILNX033

    // Medium gray keeps Piercing distinct from Cutting and visible on a dark badge.
    internal static Color TypeColor(int type) => type switch
    {
        0 => new(205, 207, 214),
        1 => new(137, 142, 155),
        2 => new(187, 139, 95),
        3 => new(174, 231, 113),
        4 => new(255, 148, 91),
        5 => new(255, 255, 255),
        6 => new(208, 161, 246),
        7 => new(113, 178, 255),
        _ => new(245, 241, 231),
    };
}
