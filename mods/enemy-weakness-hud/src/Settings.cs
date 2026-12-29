using Kiln;

namespace EnemyWeaknessHud;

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

public enum HealthTextMode
{
    Off,
    Percent,
    CurrentAndMax,
    Both,
}

public sealed class ServerSettings
{
    internal const int DefaultDistance = 100;
    internal const int MaximumDistance = 160;

    [Synced] public AccessSettings Access { get; set; } = new();
    [Synced] public TargetsSettings Targets { get; set; } = new();
    [Synced] public LimitsSettings Limits { get; set; } = new();

    public sealed class AccessSettings
    {
        [Comment("Allow the mod to send enemy readings to players.")]
        [ConfigKey("enableHudReadings")]
        public bool Enabled { get; set; } = true;

        [Comment("Allow players to use the crosshair panel, including its locked-target display.")]
        public bool AllowCrosshairPanel { get; set; } = true;

        [Comment("Allow players to see the HUD above targets.")]
        [ConfigKey("allowOverheadHud")]
        public bool AllowOverheadStrip { get; set; } = true;

        [Comment("Allow clients to see active Focused Light and Corruption stacks on enemies eligible for the HUD.")]
        public bool AllowEnemyMarks { get; set; } = true;
    }

    public sealed class TargetsSettings
    {
        [Comment("Hide readings through terrain and voxel construction, including when the visibility check is unavailable.")]
        [ConfigKey("requireClearVoxelLineOfSight")]
        public bool RequireVoxelVisibility { get; set; } = true;

        [Comment("Include wildlife with enemy AI, such as wolves.")]
        [ConfigKey("includeHostileWildlife")]
        public bool IncludeWildlife { get; set; } = true;

        [Comment("Show aimed-at passive wildlife in the crosshair panel and overhead HUD. Each display follows its own visibility settings. Farm animals and friendly creatures stay excluded.")]
        public bool AllowPassiveWildlifeInspection { get; set; }

        [ConfigKey("showPVPOpponents")]
        [Comment("Show name, level, and health for hostile players. Uses the server's PvP rules, including teams and safe zones.")]
        public bool ShowPvpOpponents { get; set; }

        [Comment("Show nearby players' names and health above them, including allies and when PvP is off. Uses the overhead HUD's limits.")]
        public bool ShowPlayerHealthOverhead { get; set; }

        [Comment("Allow health readouts for destructible enemy spawners.")]
        public bool IncludeDestructibleSpawners { get; set; } = true;
    }

    public sealed class LimitsSettings
    {
        [Comment("Farthest distance in meters at which the server supplies readings.")]
        [ConfigKey("maximumHudDistance")]
        [Range(5, ServerSettings.MaximumDistance, 1)]
        public int MaxDistanceMeters { get; set; } = ServerSettings.DefaultDistance;

        [Comment("Maximum number of overhead targets supplied to each player.")]
        [ConfigKey("maxOverheadTargets")]
        [Range(1, EnemySnapshot.MaxTargets)]
        public int MaxOverheadEnemies { get; set; } = 4;

        [Comment("Seconds that recently engaged targets stay eligible for overhead display.")]
        [ConfigKey("rememberCombatTargets")]
        [Range(2, 20)]
        public int RecentCombatSeconds { get; set; } = 8;
    }
}

public sealed class ClientSettings
{
    public CrosshairPanelSettings CrosshairPanel { get; set; } = new();
    public OverheadHudSettings OverheadHud { get; set; } = new();
    public AimDotSettings AimDot { get; set; } = new();
    public ScaleAndAppearanceSettings ScaleAndAppearance { get; set; } = new();
    public PositionAndRangeSettings PositionAndRange { get; set; } = new();
    public EnemyLevelsSettings EnemyLevels { get; set; } = new();
    public DamageReadingsSettings DamageReadings { get; set; } = new();
    public WildlifeSettings Wildlife { get; set; } = new();
    public EnemyMarksSettings EnemyMarks { get; set; } = new();

    public sealed class EnemyMarksSettings
    {
        [Comment("Show active gem marks beside the overhead damage icons.")]
        public bool ShowMarksOverhead { get; set; } = true;

        [Comment("Show active gem marks and stack counts in the crosshair panel.")]
        public bool ShowMarksInPanel { get; set; } = true;

        [Comment("Show the enemy's Focused Light mark, up to three stacks.")]
        public bool ShowFocusedLight { get; set; } = true;

        [Comment("Show the enemy's Corruption mark, up to five stacks.")]
        public bool ShowCorruption { get; set; } = true;

        [Comment("Use the game's gem status icons when available. Turn off to use the mod's fallback icons.")]
        public bool UseGameMarkIcons { get; set; } = true;
    }

    public sealed class WildlifeSettings
    {
        [Comment("Show hearts, completed steps, and alert warnings above an aimed tameable animal. The crosshair panel shows its progress, action, and alert level.")]
        public bool ShowTamingProgress { get; set; }
    }

    public sealed class CrosshairPanelSettings
    {
        [Comment("Show the detailed damage and level readout for the target you aim at.")]
        public bool ShowCrosshairPanel { get; set; } = true;

        [Comment("Choose an anchor near the aim point or in a screen corner.")]
        [ConfigKey("panelPosition")]
        public CrosshairPanelPlacement CrosshairPanelPosition { get; set; } = CrosshairPanelPlacement.BelowCrosshair;

        [Comment("Gap from the chosen crosshair or screen-edge anchor, in pixels at 1080p.")]
        [ConfigKey("panelGapPixels")]
        [Range(12, 150, 2)]
        public int CrosshairOffsetPixels { get; set; } = 46;

        [Comment("Hide the ordinary aim panel during combat.")]
        [ConfigKey("hidePanelDuringCombat")]
        public bool HideCrosshairInCombat { get; set; } = true;

        [Comment("Keep the panel visible for your locked target, including in combat.")]
        public bool KeepPanelOnLockedTarget { get; set; }

        [Comment("Draw a health bar below the target name in the crosshair panel.")]
        public bool ShowPanelHealthBar { get; set; }

        [Comment("Choose what to show inside the crosshair panel health bar.")]
        public HealthTextMode PanelHealthText { get; set; } = HealthTextMode.Off;
    }

    public sealed class OverheadHudSettings
    {
        [Comment("Show the compact display above eligible targets.")]
        [ConfigKey("showOverheadHud")]
        public bool ShowOverheadStrip { get; set; } = true;

        [Comment("Show overhead readings for visible enemies even before you aim at them or enter combat.")]
        public bool ShowVisibleEnemies { get; set; }

        [Comment("Allow the overhead HUD while aiming outside combat.")]
        [ConfigKey("showOverheadHudOutsideCombat")]
        public bool ShowOverheadOutsideCombat { get; set; }

        [Comment("Draw the health bar above eligible enemies.")]
        public bool ShowOverheadHealthBar { get; set; } = true;

        [Comment("Choose what to show inside overhead health bars, including spawner bars.")]
        public HealthTextMode OverheadHealthText { get; set; } = HealthTextMode.Off;

        [Comment("Show the crosshair-shaped icon beside the locked target's overhead bar.")]
        [ConfigKey("showLockOnMarker")]
        public bool ShowTargetLockMarker { get; set; } = true;

        [Comment("Draw a health bar when aiming at or engaging a destructible enemy spawner.")]
        [ConfigKey("showDestructibleSpawnerHealth")]
        public bool ShowSpawnerHealth { get; set; } = true;

        [Comment("Show how close the enemy is to being overpowered.")]
        public bool ShowStunGauge { get; set; } = true;

        [Comment("Keep the stun gauge visible even when it is empty.")]
        public bool ShowEmptyStunGauge { get; set; }
    }

    public sealed class AimDotSettings
    {
        [Comment("Draw a dot at screen center independently of the detailed panel.")]
        [ConfigKey("showAimDot")]
        public bool ShowCrosshairDot { get; set; }
    }

    public sealed class ScaleAndAppearanceSettings
    {
        [Comment("Size of the detailed crosshair panel in percent of its normal size.")]
        [ConfigKey("crosshairPanelScale")]
        [Range(65, 300, 5)]
        public int CrosshairSizePercent { get; set; } = 100;

        [Comment("Diameter of the aim dot in pixels at 1080p.")]
        [ConfigKey("aimDotDiameter")]
        [Range(2, 12, 1)]
        public int CrosshairDotSize { get; set; } = 4;

        [Comment("Scale in percent for the health and stun bars, level number, and lock-on marker.")]
        [ConfigKey("overheadBarGroupScale")]
        [Range(60, 300, 5)]
        public int OverheadSizePercent { get; set; } = 100;

        [Comment("Scale in percent for overhead damage icons and their multipliers.")]
        [Range(60, 300, 5)]
        public int OverheadDamageIconScale { get; set; } = 100;

        [Comment("Opacity in percent for HUD backgrounds.")]
        [ConfigKey("backgroundOpacity")]
        [Range(20, 100, 5)]
        public int OpacityPercent { get; set; } = 92;
    }

    public sealed class PositionAndRangeSettings
    {
        [Comment("Move the overhead HUD left with negative values, right with positive values. Pixels at 1080p.")]
        [ConfigKey("overheadHorizontalOffset")]
        [Range(-60, 80, 2)]
        public int OverheadHorizontalOffsetPixels { get; set; }

        [Comment("Move the overhead HUD down with negative values, up with positive values. Pixels at 1080p.")]
        [ConfigKey("overheadVerticalOffset")]
        [Range(-80, 100, 2)]
        public int OverheadVerticalOffsetPixels { get; set; } = 18;

        [Comment("Maximum display distance in meters, subject to the server limit.")]
        [ConfigKey("hudDisplayDistance")]
        [Range(5, ServerSettings.MaximumDistance, 1)]
        public int DisplayDistanceMeters { get; set; } = ServerSettings.DefaultDistance;

        [Comment("Maximum number of overhead displays on screen at once.")]
        [ConfigKey("maxOverheadTargets")]
        [Range(1, EnemySnapshot.MaxTargets)]
        public int MaxOverheadEnemies { get; set; } = 3;

        [Comment("Time between reading requests in milliseconds. Lower values update more often.")]
        [ConfigKey("hudUpdateInterval")]
        [Range(125, 500, 25)]
        public int RefreshMilliseconds { get; set; } = 150;
    }

    public sealed class EnemyLevelsSettings
    {
        [Comment("Show levels next to overhead health bars and in the crosshair panel.")]
        public bool ShowEnemyLevel { get; set; } = true;

        [Comment("Color levels green or red when the configured difference is reached.")]
        public bool ColorEnemyLevels { get; set; } = true;

        [Comment("Minimum level difference for green or red. Smaller differences use off-white.")]
        [Range(1, 10, 1)]
        public int EnemyLevelColorThreshold { get; set; } = 5;
    }

    public sealed class DamageReadingsSettings
    {
        [Comment("Show damage types that deal extra damage to the target.")]
        public bool ShowWeaknesses { get; set; } = true;

        [Comment("Show damage types that deal reduced damage to the target.")]
        public bool ShowResistances { get; set; } = true;

        [Comment("Show damage types that the target is immune to.")]
        public bool ShowImmunities { get; set; } = true;

        [Comment("Show damage types near normal damage for eligible targets in the crosshair panel.")]
        [ConfigKey("showNeutralDamageInPanel")]
        public bool ShowNeutralInCrosshair { get; set; }

        [Comment("Show the damage multiplier next to each overhead damage icon.")]
        [ConfigKey("showDamageMultipliersOverhead")]
        public bool ShowOverheadMultipliers { get; set; }

        [Comment("Use distinct colors for weakness, resistance, immunity, and neutral damage.")]
        [ConfigKey("colorDamageIndicators")]
        public bool ColorCode { get; set; } = true;

        [Comment("When damage colors are on, color by damage type. The arrow, cross, or dash still shows the effect.")]
        public bool ColorByDamageType { get; set; }

        [Comment("Use the game's weapon tooltip icons when available. Turn off to use the original mod icons.")]
        public bool UseGameDamageIcons { get; set; } = true;

        [Comment("Treat smaller changes in damage as neutral. Enter the difference from normal damage in percent.")]
        [ConfigKey("minimumDamageDifference")]
        [Range(0, 30)]
        public int MinimumDifferencePercent { get; set; } = 1;
    }
}
