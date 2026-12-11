using Kiln;

namespace EnemyWeaknessHud;

public sealed class ServerSettings
{
    internal const int DefaultDistance = 100;
    internal const int MaximumDistance = 160;

    [Comment("Allow players with the mod to inspect enemy defenses.")]
    public bool Enabled { get; set; } = true;

    public bool AllowCrosshairPanel { get; set; } = true;
    public bool AllowOverheadStrip { get; set; } = true;

    [Comment("Hide readouts through terrain and voxel construction. Hide the readout if the visibility query is unavailable.")]
    public bool RequireVoxelVisibility { get; set; } = true;

    [Comment("Also show wild creatures that have enemy AI, such as wolves.")]
    public bool IncludeWildlife { get; set; } = true;
    public bool IncludeDestructibleSpawners { get; set; } = true;

    [Range(5, MaximumDistance, 1)] public int MaxDistanceMeters { get; set; } = DefaultDistance;
    [Range(1, EnemySnapshot.MaxTargets)] public int MaxOverheadEnemies { get; set; } = 4;
    [Range(2, 20)] public int RecentCombatSeconds { get; set; } = 8;
}

public enum CrosshairPanelPlacement
{
    BelowCrosshair,
    AboveCrosshair,
    LeftOfCrosshair,
    RightOfCrosshair,
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
}

public sealed class ClientSettings
{
    public bool ShowCrosshairPanel { get; set; } = true;
    [Comment("Place the detailed enemy panel near the crosshair or in a screen corner.")]
    public CrosshairPanelPlacement CrosshairPanelPosition { get; set; } = CrosshairPanelPlacement.BelowCrosshair;
    public bool HideCrosshairInCombat { get; set; } = true;
    [Comment("Draw an aiming dot at the center of the screen, even when the enemy panel is hidden.")]
    public bool ShowCrosshairDot { get; set; }
    [Comment("Diameter of the aiming dot at 1080p, in pixels. Scales with the viewport.")]
    [Range(2, 12, 1)] public int CrosshairDotSize { get; set; } = 4;
    public bool ShowOverheadStrip { get; set; } = true;
    public bool ShowOverheadOutsideCombat { get; set; }
    public bool ShowOverheadHealthBar { get; set; } = true;
    [Comment("Show the enemy's level next to its overhead health bar and in the crosshair panel.")]
    public bool ShowEnemyLevel { get; set; } = true;
    [Comment("Use green and red for enemies far enough below or above your level.")]
    public bool ColorEnemyLevels { get; set; } = true;
    [Comment("Minimum level difference for green or red. Smaller differences use off-white.")]
    [Range(1, 10, 1)] public int EnemyLevelColorThreshold { get; set; } = 5;
    [Comment("Show a small crosshair on the left of the locked enemy's overhead HUD.")]
    public bool ShowTargetLockMarker { get; set; } = true;
    [Comment("Show a health bar when you aim at or damage a destructible enemy spawner.")]
    public bool ShowSpawnerHealth { get; set; } = true;
    [Comment("Show how close the enemy is to being overpowered, based on its remaining stun stamina.")]
    public bool ShowStunGauge { get; set; } = true;
    [Comment("Keep the stun gauge visible even when it is empty.")]
    public bool ShowEmptyStunGauge { get; set; }
    public bool ShowWeaknesses { get; set; } = true;
    public bool ShowResistances { get; set; } = true;
    public bool ShowImmunities { get; set; } = true;
    public bool ShowNeutralInCrosshair { get; set; }
    public bool ShowOverheadMultipliers { get; set; }

    [Comment("Use distinct colors alongside the arrow and cross symbols.")]
    public bool ColorCode { get; set; } = true;

    [Comment("Treat smaller deviations from normal damage as neutral. Immunities are always separate.")]
    [Range(0, 30)] public int MinimumDifferencePercent { get; set; } = 1;
    [Range(5, ServerSettings.MaximumDistance, 1)] public int DisplayDistanceMeters { get; set; } = ServerSettings.DefaultDistance;
    [Range(1, EnemySnapshot.MaxTargets)] public int MaxOverheadEnemies { get; set; } = 3;
    [Comment("Size of the crosshair panel relative to the viewport. Independent of Kiln's menu size.")]
    [Range(65, 300, 5)] public int CrosshairSizePercent { get; set; } = 100;
    [Comment("Size of the enemy health bar and symbols relative to the viewport. Independent of Kiln's menu size.")]
    [Range(60, 300, 5)] public int OverheadSizePercent { get; set; } = 100;
    [Comment("Gap between the detailed panel and the selected crosshair or screen-edge anchor, in pixels at 1080p.")]
    [Range(12, 150, 2)] public int CrosshairOffsetPixels { get; set; } = 46;
    [Range(-60, 80, 2)] public int OverheadHorizontalOffsetPixels { get; set; }
    [Range(-80, 100, 2)] public int OverheadVerticalOffsetPixels { get; set; } = 18;
    [Range(20, 100, 5)] public int OpacityPercent { get; set; } = 92;
    [Range(125, 500, 25)] public int RefreshMilliseconds { get; set; } = 150;
}
