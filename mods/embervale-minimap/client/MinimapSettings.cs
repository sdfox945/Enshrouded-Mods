// SPDX-License-Identifier: MIT
using System.Numerics;
using System.Globalization;
using Kiln;

namespace EmbervaleMinimap;

public enum MinimapShape { Round, Square }
public enum MinimapCorner { TopRight, TopLeft, BottomRight, BottomLeft }
public enum MinimapOrientation { NorthUp, CameraUp }
public enum ArrowFacing { Character, Camera }

public sealed class MinimapSettings
{
    internal const int DefaultDiscoveryRangePercent = 100;
    internal const int MinimumDiscoveryRangePercent = 50;
    internal const int MaximumDiscoveryRangePercent = 200;
    internal const int DefaultDungeonReveal = 18;
    internal const int MinimumDungeonReveal = 8;
    internal const int MaximumDungeonReveal = 36;
    internal const int MinimumDungeonZoom = 12;
    internal const int MaximumDungeonZoom = 240;

    public MinimapShape Shape { get; set; } = MinimapShape.Round;
    public MinimapCorner Corner { get; set; } = MinimapCorner.TopRight;
    public MinimapOrientation Orientation { get; set; } = MinimapOrientation.NorthUp;
    [Comment("Use Kiln's terrain and exploration fog on a north-up overworld minimap.")]
    public bool UseKilnCanvas { get; set; }
    [Comment("Choose which way the center arrow points. This works independently of map orientation.")]
    public ArrowFacing PlayerArrowFacing { get; set; } = ArrowFacing.Character;
    [Comment("Follow Kiln's HUD size. Display scaling still applies when this is off.")]
    public bool FollowKilnHudScale { get; set; } = true;
    [Range(96, 480, 4)] public int Size { get; set; } = 220;
    [Comment("Size of landmarks, pins and player pointers as a percentage."), Range(50, 200, 5)]
    public int MarkerScalePercent { get; set; } = 100;
    [Comment("Size of NPC icons as a percentage. Their names use Label Scale."), Range(50, 200, 5)]
    public int NpcIconScalePercent { get; set; } = 100;
    [Comment("Size of time and weather text and the weather icon as a percentage."), Range(50, 200, 5)]
    public int TextScalePercent { get; set; } = 100;
    [Comment("Size of map marker labels, player names and distance text as a percentage."), Range(50, 200, 5)]
    public int LabelScalePercent { get; set; } = 100;
    [Comment("Size of off-screen arrows as a percentage."), Range(50, 200, 5)]
    public int OffMapArrowScalePercent { get; set; } = 100;
    [Range(0, 500)] public int HorizontalInset { get; set; } = 22;
    [Range(0, 500)] public int VerticalInset { get; set; } = 22;
    [Comment("Leave room for the vanilla quest tracker when the minimap is in the top-right corner.")]
    public bool ReserveQuestTrackerSpace { get; set; } = true;
    [Range(40, 1200, 5)] public int RadiusMetres { get; set; } = 225;
    [Comment("Range the game explores around you on both maps. Revealed areas stay saved."),
        Range(MinimumDiscoveryRangePercent, MaximumDiscoveryRangePercent, 5)]
    public int DiscoveryRangePercent { get; set; } = DefaultDiscoveryRangePercent;
    [Range(MinimumDungeonReveal, MaximumDungeonReveal, 1)]
    public int DungeonExplorationMetres { get; set; } = DefaultDungeonReveal;
    [Range(MinimumDungeonZoom, MaximumDungeonZoom, 1)]
    public int DungeonZoomMetres { get; set; } = 45;
    public bool DungeonChestProximity { get; set; }
    [Range(5, 100, 1)]
    public int DungeonChestProximityMetres { get; set; } = 25;
    public bool HideTeammatesOutsideDungeon { get; set; } = true;
    public bool ShowDungeonBeacons { get; set; } = true;
    public bool ShowBarrierRunes { get; set; }
    public bool ShowArtifacts { get; set; }
    public bool SaveDungeonExploration { get; set; } = true;
    public bool ShowTime { get; set; } = true;
    public bool ShowWeather { get; set; } = true;
    public bool ShowMarkerLabels { get; set; }
    public bool ShowLandmarks { get; set; } = true;
    public bool ShowAltars { get; set; } = true;
    public bool ShowSpires { get; set; } = true;
    public bool ShowCustomPins { get; set; } = true;
    public bool ShowPings { get; set; } = true;
    public bool ShowQuestObjectives { get; set; } = true;
    [Comment("Main quest icons and off-screen arrows. Use the picker in Embervale's grouped settings.")]
    public string MainQuestColor { get; set; } = DefaultMainQuestColor;
    [Comment("Side quest icons and off-screen arrows. Use the picker in Embervale's grouped settings.")]
    public string SideQuestColor { get; set; } = DefaultSideQuestColor;
    [Comment("Show survivor icons and labels on the minimap.")]
    public bool ShowNpcs { get; set; } = true;
    public bool ShowPets { get; set; }
    public bool ShowTameableAnimals { get; set; }
    public bool UseSpeciesIcons { get; set; } = true;
    public bool ShowSpeciesCat { get; set; } = true;
    public bool ShowSpeciesDog { get; set; } = true;
    public bool ShowSpeciesGoat { get; set; } = true;
    public bool ShowSpeciesBunny { get; set; } = true;
    public bool ShowSpeciesCatdeer { get; set; } = true;
    public bool ShowSpeciesYak { get; set; } = true;
    public bool ShowSpeciesTurkey { get; set; } = true;
    public bool ShowSpeciesCapybara { get; set; } = true;
    public bool ShowSpeciesSandDigger { get; set; } = true;
    public bool ShowSpeciesPanda { get; set; } = true;

    internal ushort SpeciesMask => (ushort)(
        (ShowSpeciesCat ? 1 << (int)AnimalSpecies.Cat : 0) |
        (ShowSpeciesDog ? 1 << (int)AnimalSpecies.Dog : 0) |
        (ShowSpeciesGoat ? 1 << (int)AnimalSpecies.Goat : 0) |
        (ShowSpeciesBunny ? 1 << (int)AnimalSpecies.Bunny : 0) |
        (ShowSpeciesCatdeer ? 1 << (int)AnimalSpecies.Catdeer : 0) |
        (ShowSpeciesYak ? 1 << (int)AnimalSpecies.Yak : 0) |
        (ShowSpeciesTurkey ? 1 << (int)AnimalSpecies.Turkey : 0) |
        (ShowSpeciesCapybara ? 1 << (int)AnimalSpecies.Capybara : 0) |
        (ShowSpeciesSandDigger ? 1 << (int)AnimalSpecies.SandDigger : 0) |
        (ShowSpeciesPanda ? 1 << (int)AnimalSpecies.Panda : 0));
    [Comment("Show lore in explored areas. Entries confirmed in your journal are dimmed.")]
    public bool ShowLore { get; set; }
    [Comment("Use matching icons from Kiln's local Game Art cache when available.")]
    public bool UseVanillaIcons { get; set; }
    public bool ShowUpdrafts { get; set; } = true;
    public bool ShowJumpPads { get; set; } = true;
    public bool ShowGrapplePoints { get; set; } = true;
    public bool ShowFossils { get; set; } = true;
    public bool ShowPearlClams { get; set; } = true;
    public bool ShowFishingSpots { get; set; } = true;
    public bool ShowDragonBraziers { get; set; } = true;
    public bool ShowPuzzles { get; set; }
    public bool ShowSecretDoors { get; set; }
    [Comment("Fade collected lore markers. 0% keeps them at full brightness and 100% hides them."), Range(0, 100, 1)]
    public int CollectedLoreDimmingPercent { get; set; } = 55;
    [Comment("Size of lore icons relative to the main marker scale."), Range(50, 200, 5)]
    public int LoreIconScalePercent { get; set; } = 100;
    [Comment("Show gold world loot chests in explored areas.")]
    public bool ShowGoldChests { get; set; } = true;
    [Comment("Show silver world loot chests in explored areas.")]
    public bool ShowSilverChests { get; set; } = true;
    [Comment("Show wooden world loot chests in explored areas.")]
    public bool ShowWoodenChests { get; set; } = true;
    [Comment("Darken looted chest markers. 0% keeps them at full brightness and 100% hides them."), Range(0, 100, 1)]
    public int LootedChestDimmingPercent { get; set; } = 38;
    [Comment("Size of world loot chest icons relative to the main marker scale."), Range(50, 200, 5)]
    public int ChestIconScalePercent { get; set; } = 100;

    [Range(50, 200, 5)] public int LocalPlayerIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int TeamPlayerIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int LocalWaypointIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int TeamWaypointIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int CustomPinIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int PingIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int MainQuestIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int SideQuestIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int OtherQuestIconScalePercent { get; set; } = 100;

    [Range(50, 200, 5)] public int AltarIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int FlameShrineIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int SpireIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int VaultIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int VillageIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int FarmIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int SurvivorCampIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int EnemyCampIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int CaveIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int MineIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int DungeonIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int TombIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int ShroudSiteIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int ShroudLairIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int FastTravelIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int ObeliskIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int NightSanctumIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int BalefireIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int GemForgeIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int WaterSourceIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int GraveIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int LandmarkIconScalePercent { get; set; } = 100;

    [Range(50, 200, 5)] public int GoldChestIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int SilverChestIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int WoodenChestIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int FossilIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int PearlClamIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int FishingSpotIconScalePercent { get; set; } = 100;

    [Range(50, 200, 5)] public int UpdraftIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int JumpPadIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int GrappleIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int DragonBrazierIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int PuzzleIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int SecretDoorIconScalePercent { get; set; } = 100;

    [Range(50, 200, 5)] public int BeaconIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int BarrierRuneIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int ArtifactIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int PetIconScalePercent { get; set; } = 100;
    [Range(50, 200, 5)] public int TameableAnimalIconScalePercent { get; set; } = 100;

    [Comment("World loot chest visibility distance in metres, independent of minimap zoom."),
        Range(WorldLootChest.MinimumRange, WorldLootChest.MaximumRange, 5)]
    public int WorldLootChestRangeMetres { get; set; } = 100;
    public bool ShowPlayers { get; set; } = true;
    public bool ShowPlayerNames { get; set; } = true;
    public bool ShowPlayerDistance { get; set; } = true;
    [Comment("Master switch for off-screen arrows.")]
    public bool ShowOffMapArrows { get; set; } = true;
    public bool ShowQuestOffMapArrows { get; set; } = true;
    public bool ShowPlayerOffMapArrows { get; set; } = true;
    public bool ShowWaypointOffMapArrows { get; set; } = true;
    public bool ShowLocalWaypoint { get; set; } = true;
    public bool ShowTeamWaypoints { get; set; } = true;
    [Comment("Your waypoint icon and off-screen arrow. Use the picker in Embervale's grouped settings.")]
    public string LocalWaypointColor { get; set; } = "#ECC36F";
    [Comment("Other players' waypoint icons and off-screen arrows. Use the picker in Embervale's grouped settings.")]
    public string TeamWaypointColor { get; set; } = "#64DDCD";
    public bool ShareWaypoint { get; set; } = true;
    [Comment("Share newly explored terrain with players who also enable this. Shared reveals are saved to the character and carry to other worlds.")]
    public bool ShareExploration { get; set; }
    [Comment("Character name shared with the party when no name is available from the game.")]
    public string CharacterName { get; set; } = "";

    internal float MarkerScale => Math.Clamp(MarkerScalePercent, 50, 200) / 100f;
    internal float TextScale => Math.Clamp(TextScalePercent, 50, 200) / 100f;
    internal float LabelScale => Math.Clamp(LabelScalePercent, 50, 200) / 100f;
    internal float OffMapArrowScale => Math.Clamp(OffMapArrowScalePercent, 50, 200) / 100f;
    internal byte CollectedLoreAlpha => ApplyDimming(CollectedLoreDimmingPercent);
    internal byte LootedChestBrightness => ApplyDimming(LootedChestDimmingPercent);
    internal int DiscoveryRange => Math.Clamp(DiscoveryRangePercent, MinimumDiscoveryRangePercent, MaximumDiscoveryRangePercent);
    internal int DungeonExploration => Math.Clamp(DungeonExplorationMetres, MinimumDungeonReveal, MaximumDungeonReveal);
    internal int DungeonZoom => Math.Clamp(DungeonZoomMetres, MinimumDungeonZoom, MaximumDungeonZoom);
    internal int DungeonProximity => DungeonChestProximity && ChestRange > 0
        ? Math.Clamp(DungeonChestProximityMetres, 5, 100) : 0;
    internal bool QuestArrows => ShowOffMapArrows && ShowQuestOffMapArrows;
    internal bool PlayerArrows => ShowOffMapArrows && ShowPlayerOffMapArrows;
    internal bool WaypointArrows => ShowOffMapArrows && ShowWaypointOffMapArrows;
    internal int ChestRange => ShowGoldChests || ShowSilverChests || ShowWoodenChests
        ? Math.Clamp(WorldLootChestRangeMetres, WorldLootChest.MinimumRange, WorldLootChest.MaximumRange) : 0;

    internal bool ShowsChest(ChestKind kind) => kind switch
    {
        ChestKind.Gold => ShowGoldChests,
        ChestKind.Silver => ShowSilverChests,
        ChestKind.Wood => ShowWoodenChests,
        _ => false
    };

    private static byte ApplyDimming(int percent) => (byte)((255 * (100 - Math.Clamp(percent, 0, 100)) + 50) / 100);

    internal bool ShowsMarker(int sprite) => sprite switch
    {
        0 => ShowLandmarks && ShowAltars,
        2 => ShowLandmarks && ShowSpires,
        16 => ShowPings,
        >= 20 and <= 29 => ShowCustomPins,
        MapAnnotations.QuestSprite => ShowQuestObjectives,
        MapAnnotations.SurvivorSprite => ShowNpcs,
        MapAnnotations.LoreSprite => ShowLore,
        MapAnnotations.BeaconSprite => ShowDungeonBeacons,
        MapAnnotations.BarrierRuneSprite => ShowBarrierRunes,
        MapAnnotations.ArtifactSprite => ShowArtifacts,
        MapAnnotations.PetSprite => ShowPets,
        MapAnnotations.TameableAnimalSprite => ShowTameableAnimals,
        _ => ShowLandmarks
    };

    internal bool ShowsFeature(MapFeature feature) => feature switch
    {
        MapFeature.Updraft => ShowUpdrafts,
        MapFeature.JumpPad => ShowJumpPads,
        MapFeature.Grapple => ShowGrapplePoints,
        MapFeature.Fossil => ShowFossils,
        MapFeature.PearlClam => ShowPearlClams,
        MapFeature.FishingSpot => ShowFishingSpots,
        MapFeature.DragonBrazier => ShowDragonBraziers,
        MapFeature.Puzzle => ShowPuzzles,
        MapFeature.SecretDoor => ShowSecretDoors,
        _ => false
    };

    internal bool UseKilnCanvasForOverworld => UseKilnCanvas && Orientation == MinimapOrientation.NorthUp;

    internal AnimalMarkerKind AnimalMarkers =>
        (ShowPets ? AnimalMarkerKind.Pet : AnimalMarkerKind.None) |
        (ShowTameableAnimals ? AnimalMarkerKind.Tameable : AnimalMarkerKind.None);

    internal float SizeOfMarker(Annotation marker, MapLayout layout, bool offMap = false)
    {
        bool npc = marker.Symbol.Sprite == MapAnnotations.SurvivorSprite;
        int nominalSize = offMap || marker.IsQuest ? 23 : npc ? 12 : marker.Feature == MapFeature.SecretDoor ? 11 : 18;
        float baseScale = offMap ? OffMapArrowScale : npc ? 1 : MarkerScale;
        return layout.MarkerSize(nominalSize, baseScale * IconScale(marker));
    }

    internal float SizeOfPlayer(MapLayout layout, bool local, bool offMap = false) =>
        layout.MarkerSize(local ? 16 : offMap ? 20 : 18,
            (offMap ? OffMapArrowScale : MarkerScale) * IconScale(local ? LocalPlayerIconScalePercent : TeamPlayerIconScalePercent));

    internal float SizeOfWaypoint(MapLayout layout, bool local, bool offMap, Annotation? tracked = null) =>
        layout.MarkerSize(20, (offMap ? OffMapArrowScale : MarkerScale) *
            IconScale(local ? LocalWaypointIconScalePercent : TeamWaypointIconScalePercent) *
            (tracked is { } marker ? IconScale(marker) : 1));

    private static float IconScale(int percent) => Math.Clamp(percent, 50, 200) / 100f;

    private float IconScale(Annotation marker)
    {
        if (marker.Chest is { } chest)
            return IconScale(ChestIconScalePercent) * IconScale(chest.Kind switch
            {
                ChestKind.Gold => GoldChestIconScalePercent,
                ChestKind.Silver => SilverChestIconScalePercent,
                ChestKind.Wood => WoodenChestIconScalePercent,
                _ => 100
            });
        if (marker.Feature != MapFeature.None)
            return IconScale(marker.Feature switch
            {
                MapFeature.Updraft => UpdraftIconScalePercent,
                MapFeature.JumpPad => JumpPadIconScalePercent,
                MapFeature.Grapple => GrappleIconScalePercent,
                MapFeature.Fossil => FossilIconScalePercent,
                MapFeature.PearlClam => PearlClamIconScalePercent,
                MapFeature.FishingSpot => FishingSpotIconScalePercent,
                MapFeature.DragonBrazier => DragonBrazierIconScalePercent,
                MapFeature.Puzzle => PuzzleIconScalePercent,
                MapFeature.SecretDoor => SecretDoorIconScalePercent,
                _ => 100
            });
        if (marker.IsPersonalPin) return IconScale(CustomPinIconScalePercent);
        if (marker.IsQuest)
            return IconScale(marker.Quest switch
            {
                QuestMarkerKind.Main => MainQuestIconScalePercent,
                QuestMarkerKind.Side => SideQuestIconScalePercent,
                _ => OtherQuestIconScalePercent
            });
        return IconScale(marker.Symbol.Sprite switch
        {
            0 => AltarIconScalePercent,
            16 => PingIconScalePercent,
            MapAnnotations.ShroudSiteSprite => ShroudSiteIconScalePercent,
            MapAnnotations.SurvivorSprite => NpcIconScalePercent,
            MapAnnotations.LoreSprite => LoreIconScalePercent,
            MapAnnotations.BeaconSprite => BeaconIconScalePercent,
            MapAnnotations.BarrierRuneSprite => BarrierRuneIconScalePercent,
            MapAnnotations.ArtifactSprite => ArtifactIconScalePercent,
            MapAnnotations.PetSprite => PetIconScalePercent,
            MapAnnotations.TameableAnimalSprite => TameableAnimalIconScalePercent,
            _ => LandmarkScale(marker)
        });
    }

    private int LandmarkScale(Annotation marker) => marker.Symbol.Category switch
    {
        "flame-shrine" => FlameShrineIconScalePercent,
        "ancient-spire" => SpireIconScalePercent,
        "ancient-vault" => VaultIconScalePercent,
        "village" => VillageIconScalePercent,
        "farm" => FarmIconScalePercent,
        "camp" => SurvivorCampIconScalePercent,
        "enemy-camp" => EnemyCampIconScalePercent,
        "cave" => CaveIconScalePercent,
        "mine" => MineIconScalePercent,
        "dungeon" => DungeonIconScalePercent,
        "tomb" => TombIconScalePercent,
        "shroud-lair" => ShroudLairIconScalePercent,
        "fast-travel" => FastTravelIconScalePercent,
        "ancient-obelisk" => ObeliskIconScalePercent,
        "night-sanctum" => NightSanctumIconScalePercent,
        "balefire" => BalefireIconScalePercent,
        "gem-forge" => GemForgeIconScalePercent,
        _ => marker.NativeType switch
        {
            0x4293eae5 => WaterSourceIconScalePercent,
            0x1ad8f96e => GraveIconScalePercent,
            _ => LandmarkIconScalePercent
        }
    };

    private const string DefaultMainQuestColor = "#FFC76B";
    private const string DefaultSideQuestColor = "#8BCBFF";
    internal static readonly Color DefaultQuestTint = new(248, 217, 142);

    internal Color? QuestColor(QuestMarkerKind kind) => kind switch
    {
        QuestMarkerKind.Main => ParseColor(MainQuestColor, new Color(255, 199, 107)),
        QuestMarkerKind.Side => ParseColor(SideQuestColor, new Color(139, 203, 255)),
        _ => null
    };

    internal Color WaypointColor(bool local) => local
        ? ParseColor(LocalWaypointColor, new Color(236, 195, 111))
        : ParseColor(TeamWaypointColor, new Color(100, 221, 205));

    internal static Color ParseColor(string? text, Color fallback)
    {
        var hex = text.AsSpan().Trim();
        if (!hex.IsEmpty && hex[0] == '#') hex = hex[1..];
        return hex.Length == 6 && uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb)
            ? new Color((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb) : fallback;
    }
}

internal readonly record struct MapLayout(float Left, float Top, float Side, float Scale = 1)
{
    public static MapLayout Fit(MinimapSettings settings, float width, float height, float hudScale, bool showPlate,
        float displayScale = 1)
    {
        float scale = settings.FollowKilnHudScale ? hudScale : displayScale;
        if (!float.IsFinite(scale) || scale <= 0) scale = 1;
        bool top = settings.Corner is MinimapCorner.TopRight or MinimapCorner.TopLeft;
        bool right = settings.Corner is MinimapCorner.TopRight or MinimapCorner.BottomRight;
        float reserve = top && right && settings.ReserveQuestTrackerSpace
            ? MathF.Min(height * 0.25f, MathF.Max(150 * scale, height * 0.14f)) : 0;
        float plate = showPlate ? 1 + EnvironmentPlateLayout.PlateHeight(1, settings.TextScale) : 1;
        float gap = showPlate ? MathF.Min(2 * scale, (height - reserve) * 0.05f) : 0;
        float size = MathF.Min(settings.Size * scale, MathF.Min(width, (height - reserve - gap) / plate) * 0.8f);
        float horizontal = Math.Clamp(settings.HorizontalInset * scale, 0, width - size);
        float vertical = Math.Clamp(settings.VerticalInset * scale, 0, height - size * plate - gap - reserve);
        return new(right ? width - size - horizontal : horizontal,
            top ? reserve + vertical : height - size * plate - gap - vertical, size, scale);
    }

    public float MarkerSize(float nominal, float markerScale) =>
        MathF.Min(nominal * Scale * markerScale, Side * 0.4f);

    public float LabelSize(float labelScale) => MathF.Min(12 * Scale * labelScale, Side * 0.23f);

    public Vector2 MarkerCenter(Vector2 offset, float size, MinimapShape shape)
    {
        // Fit the sprite's full rectangle inside the frame, including the corners of a round map.
        float extent = shape == MinimapShape.Round ? offset.Length() : MathF.Max(MathF.Abs(offset.X), MathF.Abs(offset.Y));
        float diagonal = shape == MinimapShape.Round ? MathF.Sqrt(2) : 1;
        float edge = MathF.Max(0, 0.98f - diagonal * size / Side);
        if (extent > edge) offset *= edge / extent;
        return new(Left + (offset.X + 1) * Side / 2, Top + (offset.Y + 1) * Side / 2);
    }
}

internal readonly record struct EnvironmentPlateLayout(float TextSize, float TextOffset, float WeatherOffset, float WeatherRadius)
{
    public const float HeightRatio = 52f / 384;

    public static float PlateHeight(float mapSide, float textScale) => mapSide * HeightRatio * MathF.Max(1, textScale);

    public static float PreferredTextSize(float mapSide, float textScale = 1) => mapSide * HeightRatio * 0.68f * textScale;

    // Text and the optional icon form a single centered group inside the plate's bevels.
    public static EnvironmentPlateLayout Fit(float mapSide, float measuredTextWidth, bool showWeather, float textScale = 1)
    {
        float height = mapSide * HeightRatio * textScale;
        float radius = showWeather ? height * 0.24f : 0;
        float gap = showWeather ? height * 0.17f : 0;
        float iconWidth = 2 * radius + gap;
        float groupWidth = measuredTextWidth + iconWidth;
        float factor = groupWidth > 0 ? MathF.Min(1, mapSide * 0.82f / groupWidth) : 1;
        return new(PreferredTextSize(mapSide, textScale) * factor, iconWidth * factor / 2,
            (radius - groupWidth / 2) * factor, radius * factor);
    }
}
