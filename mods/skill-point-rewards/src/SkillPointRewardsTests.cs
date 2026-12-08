using Kiln;
using Kiln.Registry;
using Kiln.Testing;
using System.Globalization;
using Assert = Kiln.Testing.Assert;

namespace SkillPointRewards;

public sealed class SkillPointRewardsTests
{
    [KilnTest]
    public void LiveLevelRateMatchesConfig()
    {
        Assert.True(Progression.Available);
        var progression = Progression.Status;
        Assert.True(progression is { Levels: true });
        var settings = RunningSettings();
        Assert.Equal(settings.PointsPerLevel, progression!.SkillPointsPerLevel);
    }

    [KilnTest]
    public void LiveWorldRewardsMatchConfig()
    {
        Assert.True(Registries.Available);
        Assert.True(ReflectedResources.Available);
        var resource = ReflectedResources.Get(
            Guid.Parse("cb1eeb8b-f58a-4785-bf0f-6dd5437e9a5b"), "keen::GameKnowledgeResource");
        Assert.NotNull(resource);
        // The game sums the skillPoints list. Knowledge.Info reports the separate player object metadata.
        var gameRewards = Enumerable.Range(0, resource!.Count("skillPoints")).ToDictionary(
            row => resource.Get<uint>($"skillPoints[{row}].knowledgeId.id.value"),
            row => resource.Get<int>($"skillPoints[{row}].amount"));
        var settings = RunningSettings();
        var coldHeights = SkillPointRewardsMod.ColdHeightsRoots.ToArray();
        var overrides = SkillPointRewardsMod.ParseLocationOverrides(settings.LocationOverrides, _ => { });
        var coldTotal = overrides.GetValueOrDefault(SkillPointRewardsMod.ColdHeightsOverride, settings.PointsPerElixirWell);

        Registries.Read(stage =>
        {
            var rewards = stage.Knowledge.Select("*").ToArray();
            Assert.Equal(gameRewards.Count, rewards.Length);
            Assert.Equal(Progression.Status!.KnowledgeEntries, rewards.Length);
            Assert.Equal(coldHeights.Length, rewards.Count(reward => coldHeights.Contains(reward.Id.ToString())));
            foreach (var reward in rewards)
            {
                var id = reward.Id.ToString();
                var coldHeightsPart = Array.IndexOf(coldHeights, id);
                var expected = coldHeightsPart >= 0
                    ? SkillPointRewardsMod.ColdHeightsReward(coldTotal, coldHeightsPart)
                    : overrides.GetValueOrDefault(id,
                        reward.Kind == KnowledgeRewardKind.ElixirWell ? settings.PointsPerElixirWell : settings.PointsPerShroudRoot);
                var flag = uint.Parse(id.AsSpan("game:knowledge_".Length), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                Assert.Equal(expected, reward.SkillPoints, $"Registry reward {id}");
                Assert.Equal(expected, gameRewards[flag], $"Game reward {id}");
            }
        });
    }

    [KilnTest]
    public void ColdHeightsSharesOneWellReward()
    {
        for (var total = 0; total <= 255; total++)
        {
            var first = SkillPointRewardsMod.ColdHeightsReward(total, 0);
            var second = SkillPointRewardsMod.ColdHeightsReward(total, 1);
            var third = SkillPointRewardsMod.ColdHeightsReward(total, 2);
            Assert.Equal(total, first + second + third);
            Assert.True(first >= second && second >= third && first - third <= 1);
        }
    }

    [KilnTest]
    public void LocationOverridesValidateIndividually()
    {
        var warnings = new List<string>();
        var values = SkillPointRewardsMod.ParseLocationOverrides(
            [" game:knowledge_00EC3C3E = 0 ", "cold-heights=7", "cold-heights=5",
             "game:knowledge_ca2edb80=5", "unrecognized=1", "game:knowledge_6534dc35=256"], warnings.Add);
        Assert.Equal(0, values["game:knowledge_00ec3c3e"]);
        Assert.Equal(7, values["cold-heights"]);
        Assert.Equal(2, values.Count);
        Assert.Equal(4, warnings.Count);
    }

    [KilnTest]
    public void AppliedSnapshotRoundTripsAndIdentifiesSpecificMismatches()
    {
        var captured = RewardSnapshot.ReadApplied();
        Assert.NotNull(captured);
        var writer = new NetWriter();
        captured!.Encode(writer);
        var reader = new NetReader(writer.ToArray());
        var decoded = RewardSnapshot.Decode(ref reader);
        Assert.Equal("Matches client", captured.CompareTo(decoded));
        Assert.Equal(captured.ColdSplit(), decoded.ColdSplit());

        var local = new RewardSnapshot(2, new()
        {
            [1] = new(1, RewardKind.Root),
            [2] = new(2, RewardKind.Root),
            [3] = new(3, RewardKind.Well)
        });
        var remote = new RewardSnapshot(2, new()
        {
            [1] = new(2, RewardKind.Root),
            [2] = new(1, RewardKind.Root),
            [3] = new(3, RewardKind.Well)
        });
        Assert.Equal("Differs: roots", local.CompareTo(remote));
        Assert.Equal("00000001 · client +1 / server +2", local.FirstWorldDifference(remote));

        writer.Clear();
        local.Encode(writer);
        writer.UInt16(0);
        var padded = new NetReader(writer.ToArray());
        Assert.Equal("Matches client", local.CompareTo(RewardSnapshot.Decode(ref padded)));
    }

    [KilnTest]
    public void ConfigEditStaysPendingAndKeepsTheAppliedLevelRate()
    {
        var config = Config.All.Single(file => file.Id == "skill-point-rewards");
        var running = (int)config.Get("pointsPerLevel")!;
        var next = running == 30 ? 31 : 30;
        Assert.True(config.TrySet("pointsPerLevel", next, out var error), error);
        try
        {
            Assert.True(config.PendingRestart.Contains("pointsPerLevel"));
            Assert.Equal(running, (int)config.Get("pointsPerLevel")!);
            Assert.Equal(next, (int)config.Entries.Single(entry => entry.Path == "pointsPerLevel").FileValue!);
            Assert.Equal(running, RewardSnapshot.ReadApplied()!.Level);
        }
        finally
        {
            Assert.True(config.TrySet("pointsPerLevel", running, out error), error);
        }

        var activeOverrides = ((IEnumerable<string>)config.Get("locationOverrides")!).ToArray();
        Assert.True(config.TrySet("locationOverrides", new[] { "cold-heights=33" }, out error), error);
        try
        {
            Assert.True(config.PendingRestart.Contains("locationOverrides"));
            Assert.True(((IEnumerable<string>)config.Get("locationOverrides")!).SequenceEqual(activeOverrides));
        }
        finally
        {
            Assert.True(config.TrySet("locationOverrides", activeOverrides, out error), error);
        }
    }

    private static SkillPointSettings RunningSettings()
    {
        var config = Config.All.Single(file => file.Id == "skill-point-rewards");
        return new SkillPointSettings
        {
            PointsPerLevel = (int)config.Get("pointsPerLevel")!,
            PointsPerShroudRoot = (int)config.Get("pointsPerShroudRoot")!,
            PointsPerElixirWell = (int)config.Get("pointsPerElixirWell")!,
            LocationOverrides = ((IEnumerable<string>)config.Get("locationOverrides")!).ToList(),
        };
    }
}
