using Kiln;

namespace GliderUpdraft;

public sealed class FlightSettings
{
    [Comment("Multipliers for all four vanilla gliders. Tier multipliers are applied on top.")]
    public GliderSettings Glider { get; set; } = new();
    public GliderSettings Tier1 { get; set; } = new();
    public GliderSettings Tier2 { get; set; } = new();
    public GliderSettings Tier3 { get; set; } = new();
    public GliderSettings Tier4 { get; set; } = new();
    public UpdraftSettings Updraft { get; set; } = new();
    public AssistSettings Assists { get; set; } = new();
}

public sealed record GliderSettings
{
    [Comment("Forward acceleration multiplier. Higher usually means faster travel.")]
    [Range(0.25, 3, 0.05)] public double Acceleration { get; set; } = 1;

    [Comment("Forward air resistance multiplier. Lower usually means faster travel.")]
    [Range(0.5, 3, 0.05)] public double ForwardDrag { get; set; } = 1;

    [Comment("Sideways air resistance multiplier. Higher reduces sideways drift.")]
    [Range(0.5, 3, 0.05)] public double SidewaysDrag { get; set; } = 1;

    [Comment("Vertical air resistance multiplier. Higher slows descent.")]
    [Range(0.5, 3, 0.05)] public double VerticalDrag { get; set; } = 1;

    [Comment("Left and right turn speed multiplier.")]
    [Range(0.25, 3, 0.05)] public double TurnSpeed { get; set; } = 1;

    [Comment("Nose-up and nose-down response multiplier.")]
    [Range(0.25, 3, 0.05)] public double PitchSpeed { get; set; } = 1;

    [Comment("Banking speed multiplier.")]
    [Range(0.25, 3, 0.05)] public double BankSpeed { get; set; } = 1;
}

public sealed record UpdraftSettings
{
    [Comment("Vertical push multiplier for each existing Updraft impulse.")]
    [Range(0, 4, 0.05)] public double Lift { get; set; } = 1;

    [Comment("How long each Updraft push lasts. This does not control the charge timer.")]
    [Range(0.25, 3, 0.05)] public double Duration { get; set; } = 1;

    [Comment("Mana cost multiplier. Set 0 for a free Updraft.")]
    [Range(0, 4, 0.05)] public double ManaCost { get; set; } = 1;
}

public sealed class AssistSettings
{
    [Comment("Remove stamina drain while gliding.")]
    public bool UnlimitedGliding { get; set; }

    [Comment("Gravity multiplier during a glide. 1 is vanilla and 0 removes glide gravity.")]
    [Range(0, 1, 0.05)] public double Sink { get; set; } = 1;

    [Comment("Allow climbing with the back input and holding the current pitch.")]
    public bool UpwardSteering { get; set; }

    [Comment("Maximum angle above level when upward steering is enabled, in degrees.")]
    [Range(0, 85, 1)] public double ClimbAngle { get; set; } = 60;

    [Comment("Enable Kiln's sprint boost while gliding.")]
    public bool SprintBoost { get; set; }

    [Comment("Seconds to wait after each glider opening before enabling boost. 0 enables it immediately.")]
    [Range(0, 3, 0.05)] public double BoostDelaySeconds { get; set; } = 0.6;

    [Comment("Forward acceleration while boosting, in m/s².")]
    [Range(0, 50, 1)] public double BoostThrust { get; set; } = 15;

    [Comment("Top speed from sprint boost, in m/s. Kiln server limits may lower it.")]
    [Range(5, 60, 1)] public double BoostSpeed { get; set; } = 35;

    [Comment("Maximum climb speed under boost, in m/s.")]
    [Range(0, 30, 1)] public double BoostClimb { get; set; } = 15;

    [Comment("Deceleration after releasing sprint, in m/s². 0 uses the game's drag.")]
    [Range(0, 30, 1)] public double BoostCoast { get; set; } = 8;

    [Comment("Upward acceleration in boost mode, in m/s². Kiln ignores it with upward steering active.")]
    [Range(0, 15, 0.5)] public double BoostLift { get; set; }
}
