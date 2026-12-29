using Kiln;

namespace EmbervaleLanterns;

public enum Restoration : byte { None, Vitality, Endurance, Arcane, ShroudTime }
internal readonly record struct LampRules(int Frost, int Radius, int Passive = 0,
    Restoration Orb = Restoration.None, int Percent = 0, int Interval = 0);

public sealed class LanternGameplay
{
    [RequiresRestart, Synced, Comment("Use the official Character slot by default. False selects Backpack mode. Empty all lantern slots on all characters before changing this file setting. Restart all participants.")]
    public bool CharacterSlot { get; set; } = true;

    [RequiresRestart, Comment("Register optional status definitions on startup. Turn off on all installations if Kiln rejects joins for added buffs. Orbs and recall remain independent.")]
    public bool RegisterModifiers { get; set; } = true;

    [Synced, Comment("Gameplay bonuses.")]
    public bool Bonuses { get; set; } = true;
    [Synced, Comment("Automatic recall.")]
    public bool AutoRecall { get; set; } = true;
    [Synced, Range(10, 200, 1), Comment("Recall distance (m).")]
    public int RecallMetres { get; set; } = 50;
    [Synced, Comment("Recall notification.")]
    public bool RecallNotification { get; set; } = true;
    [Synced, Comment("Owner bonuses stay active while a Tier IV lantern is equipped or deployed, lit or unlit.")]
    public bool Passives { get; set; } = true;
    [Synced, Comment("Deployed Tier IV lanterns generate orbs even when unlit. Distance recall keeps an existing orb for 30 seconds.")]
    public bool Orbs { get; set; } = true;
    [Synced, Comment("Allow nearby collectors.")]
    public bool SharedOrbs { get; set; } = true;
    [Synced, Range(5, 300, 1), Comment("Orb lifetime (s).")]
    public int OrbLifetime { get; set; } = 60;
    [Synced, Comment("Frost resistance while deployed and lit.")]
    public bool Warmth { get; set; } = true;
    [Synced, Comment("Share warmth.")]
    public bool SharedWarmth { get; set; } = true;
    [Synced, Comment("Add overlapping warmth up to 10.")]
    public bool StackWarmth { get; set; } = false;
    [Synced, Range(0, 10, 1), Comment("Scrap · Frost resistance (points).")]
    public int ScrapFrost { get; set; } = 1;
    [Synced, Range(1, 20, 1), Comment("Scrap · Warmth radius (m).")]
    public int ScrapRadius { get; set; } = 3;
    [Synced, Range(0, 10, 1), Comment("Copper · Frost resistance (points).")]
    public int CopperFrost { get; set; } = 2;
    [Synced, Range(1, 20, 1), Comment("Copper · Warmth radius (m).")]
    public int CopperRadius { get; set; } = 4;
    [Synced, Range(0, 10, 1), Comment("Globe · Frost resistance (points).")]
    public int GlobeFrost { get; set; } = 3;
    [Synced, Range(1, 20, 1), Comment("Globe · Warmth radius (m).")]
    public int GlobeRadius { get; set; } = 5;
    [Synced, Range(0, 10, 1), Comment("Camp · Stamina regeneration (points).")]
    public int CampStamina { get; set; } = 5;
    [Synced, Comment("Camp · Orb type.")]
    public Restoration CampOrb { get; set; } = Restoration.Endurance;
    [Synced, Range(1, 100, 1), Comment("Camp · Restore (% of maximum).")]
    public int CampPercent { get; set; } = 25;
    [Synced, Range(5, 300, 1), Comment("Camp · Generation interval (s).")]
    public int CampInterval { get; set; } = 30;
    [Synced, Range(0, 10, 1), Comment("Camp · Frost resistance (points).")]
    public int CampFrost { get; set; } = 5;
    [Synced, Range(1, 20, 1), Comment("Camp · Warmth radius (m).")]
    public int CampRadius { get; set; } = 8;
    [Synced, Range(0, 90, 15), Comment("Shroud · Maximum Shroud time (s). Step 15.")]
    public int ShroudSeconds { get; set; } = 30;
    [Synced, Comment("Shroud Time orb: up to 20 s in ordinary Shroud every 30 s. Choose None to disable.")]
    public Restoration ShroudOrb { get; set; } = Restoration.ShroudTime;
    internal const int ShroudOrbSeconds = 20;
    internal const int ShroudOrbInterval = 30;
    internal Restoration ShroudOrbKind => ShroudOrb == Restoration.None ? Restoration.None : Restoration.ShroudTime;

    internal static Restoration StandardOrb(Restoration value) => value == Restoration.ShroudTime ? Restoration.None : value;
    [Synced, Range(0, 10, 1), Comment("Shroud · Frost resistance (points).")]
    public int ShroudFrost { get; set; } = 3;
    [Synced, Range(1, 20, 1), Comment("Shroud · Warmth radius (m).")]
    public int ShroudRadius { get; set; } = 5;
    [Synced, Range(0, 5, 1), Comment("Guardian · Physical resistance (%).")]
    public int GuardianResistance { get; set; } = 3;
    [Synced, Comment("Guardian · Orb type.")]
    public Restoration GuardianOrb { get; set; } = Restoration.Vitality;
    [Synced, Range(1, 100, 1), Comment("Guardian · Restore (% of maximum).")]
    public int GuardianPercent { get; set; } = 25;
    [Synced, Range(5, 300, 1), Comment("Guardian · Generation interval (s).")]
    public int GuardianInterval { get; set; } = 60;
    [Synced, Range(0, 10, 1), Comment("Guardian · Frost resistance (points).")]
    public int GuardianFrost { get; set; } = 4;
    [Synced, Range(1, 20, 1), Comment("Guardian · Warmth radius (m).")]
    public int GuardianRadius { get; set; } = 6;
    [Synced, Range(0, 25, 5), Comment("Wayfarer · Sprint stamina saved (%). Step 5.")]
    public int WayfarerSavings { get; set; } = 10;
    [Synced, Comment("Wayfarer · Orb type.")]
    public Restoration WayfarerOrb { get; set; } = Restoration.Endurance;
    [Synced, Range(1, 100, 1), Comment("Wayfarer · Restore (% of maximum).")]
    public int WayfarerPercent { get; set; } = 15;
    [Synced, Range(5, 300, 1), Comment("Wayfarer · Generation interval (s).")]
    public int WayfarerInterval { get; set; } = 20;
    [Synced, Range(0, 10, 1), Comment("Wayfarer · Frost resistance (points).")]
    public int WayfarerFrost { get; set; } = 3;
    [Synced, Range(1, 20, 1), Comment("Wayfarer · Warmth radius (m).")]
    public int WayfarerRadius { get; set; } = 5;
    [Synced, Range(0, 3, 1), Comment("Arcanist · Mana regeneration (points).")]
    public int ArcanistMana { get; set; } = 1;
    [Synced, Comment("Arcanist · Orb type.")]
    public Restoration ArcanistOrb { get; set; } = Restoration.Arcane;
    [Synced, Range(1, 100, 1), Comment("Arcanist · Restore (% of maximum).")]
    public int ArcanistPercent { get; set; } = 25;
    [Synced, Range(5, 300, 1), Comment("Arcanist · Generation interval (s).")]
    public int ArcanistInterval { get; set; } = 30;
    [Synced, Range(0, 10, 1), Comment("Arcanist · Frost resistance (points).")]
    public int ArcanistFrost { get; set; } = 3;
    [Synced, Range(1, 20, 1), Comment("Arcanist · Warmth radius (m).")]
    public int ArcanistRadius { get; set; } = 5;

    internal LampRules For(int index) => index switch
    {
        0 => new(ScrapFrost, ScrapRadius),
        1 => new(CopperFrost, CopperRadius),
        2 => new(GlobeFrost, GlobeRadius),
        3 => new(CampFrost, CampRadius, CampStamina, StandardOrb(CampOrb), CampPercent, CampInterval),
        4 => new(ShroudFrost, ShroudRadius, ShroudSeconds, ShroudOrbKind, Interval: ShroudOrbInterval),
        5 => new(GuardianFrost, GuardianRadius, GuardianResistance, StandardOrb(GuardianOrb), GuardianPercent, GuardianInterval),
        6 => new(WayfarerFrost, WayfarerRadius, WayfarerSavings, StandardOrb(WayfarerOrb), WayfarerPercent, WayfarerInterval),
        7 => new(ArcanistFrost, ArcanistRadius, ArcanistMana, StandardOrb(ArcanistOrb), ArcanistPercent, ArcanistInterval),
        _ => default,
    };
}
