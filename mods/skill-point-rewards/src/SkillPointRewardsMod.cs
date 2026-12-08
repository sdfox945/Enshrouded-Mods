using Kiln;
using Kiln.Registry;

namespace SkillPointRewards;

[RegistryEntryPoints(RegistryEntryPoint.GameStart)]
public sealed partial class SkillPointRewardsMod : Mod
{
    // The numbered plants are three parts of Cold Heights well_15.
    internal static readonly string[] ColdHeightsRoots =
        ["game:knowledge_ca2edb80", "game:knowledge_7654d075", "game:knowledge_5bedbb6a"];

    public override void OnRegistry(RegistryContext context)
    {
        if (context.Phase != RegistryPhase.Alter || !Registries.Available)
            return;

        var settings = Config.Register<SkillPointSettings>().Value;
        Registries.For(context).Alter(stage =>
        {
            if (settings.PointsPerLevel != SkillPointSettings.VanillaLevel)
                stage.Balance.SkillPointsPerLevel = settings.PointsPerLevel;

            ApplyWorldRewards(stage, settings);
        });
    }

    private void ApplyWorldRewards(RegistryStage stage, SkillPointSettings settings)
    {
        var changeRoots = settings.PointsPerShroudRoot != SkillPointSettings.VanillaRoot;
        var changeWells = settings.PointsPerElixirWell != SkillPointSettings.VanillaWell;
        var overrides = ParseLocationOverrides(settings.LocationOverrides, Log.Warn);
        if (!changeRoots && !changeWells && overrides.Count == 0)
            return;

        var rewards = stage.Knowledge.Select("*").ToArray();
        var knownIds = rewards.Select(reward => reward.Id.ToString()).ToHashSet(StringComparer.Ordinal);
        foreach (var id in overrides.Keys)
        {
            if (id != ColdHeightsOverride && !knownIds.Contains(id))
                Log.Warn($"Location override '{id}' did not match a skill-point reward on this build.");
        }
        var customCold = overrides.TryGetValue(ColdHeightsOverride, out var coldTotal);
        if (!customCold)
            coldTotal = settings.PointsPerElixirWell;
        var coldComplete = ColdHeightsRoots.All(knownIds.Contains);
        if (!coldComplete && (customCold || changeWells))
            Log.Warn("Cold Heights reward skipped because its three entries are not all available.");

        foreach (var reward in rewards)
        {
            var id = reward.Id.ToString();
            var part = Array.IndexOf(ColdHeightsRoots, id);
            if (part >= 0)
            {
                var amount = ColdHeightsReward(coldTotal, part);
                if (coldComplete && (customCold || amount != SkillPointSettings.VanillaRoot))
                    reward.SkillPoints = amount;
                continue;
            }

            if (overrides.TryGetValue(id, out var amountOverride))
                reward.SkillPoints = amountOverride;
            else if (changeRoots && reward.Kind == KnowledgeRewardKind.ShroudRoot)
                reward.SkillPoints = settings.PointsPerShroudRoot;
            else if (changeWells && reward.Kind == KnowledgeRewardKind.ElixirWell)
                reward.SkillPoints = settings.PointsPerElixirWell;
        }
    }

    internal static int ColdHeightsReward(int total, int part)
    {
        var share = Math.DivRem(total, ColdHeightsRoots.Length, out var remainder);
        return share + (part < remainder ? 1 : 0);
    }
}

public sealed class SkillPointSettings
{
    internal const int VanillaLevel = 2;
    internal const int VanillaRoot = 1;
    internal const int VanillaWell = 3;

    [Comment("Skill points per level above level 1. Restart to apply.")]
    [Range(0, 100)]
    [RequiresRestart]
    public int PointsPerLevel { get; set; } = VanillaLevel;

    [Comment("Skill points per standalone Shroud Root on a character's first clear. Restart to apply.")]
    [Range(0, 255)]
    [RequiresRestart]
    public int PointsPerShroudRoot { get; set; } = VanillaRoot;

    [Comment("Total skill points per Elixir Well. Cold Heights splits this total across its three roots. Restart to apply.")]
    [Range(0, 255)]
    [RequiresRestart]
    public int PointsPerElixirWell { get; set; } = VanillaWell;

    [Comment("Optional location overrides as id=points. Use a game:knowledge_XXXXXXXX id or cold-heights for the whole three-root well. Restart to apply.")]
    [RequiresRestart]
    public List<string> LocationOverrides { get; set; } = [];

    [Comment("Send private chat receipts for natural level-ups and newly earned root or well rewards. Set this on the host or dedicated server.")]
    public bool RewardNotifications { get; set; }
}
