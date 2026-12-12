using System.Globalization;
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace FoodBuffDuration;

public sealed partial class FoodBuffDurationMod
{
    [KilnTest]
    public void ConfiguredMultiplierIsLive()
    {
        Assert.True(Settings.Ready);
        var active = (double)Settings.Get(SettingName);
        Assert.True(Math.Abs(_config!.Value.Multiplier - active) < 0.000002);
    }

    [KilnTest]
    public void ServerSettingsSaveRequiresPermissionAndUpdatesLiveMultiplier()
    {
        Assert.NotNull(_settingsWindow);
        var config = _config!;
        var original = config.Value.Multiplier;
        var originalLive = (double)Settings.Get(SettingName);
        var requested = original == 6.25 ? 4 : 6.25;
        var text = requested.ToString(CultureInfo.InvariantCulture);
        var viewer = new ServerUiViewer(new EntityId(900), "Settings fixture", 0, 0, false);
        var host = viewer with { Hosted = true };

        try
        {
            Assert.False(SaveMultiplier(viewer, text).Ok);
            Assert.False(SaveMultiplier(host, "NaN").Ok);
            Assert.False(SaveMultiplier(host, "10.01").Ok);
            Assert.Equal(original, config.Value.Multiplier);
            Assert.Equal(originalLive, (double)Settings.Get(SettingName));

            var saved = SaveMultiplier(host, text);
            Assert.True(saved.Ok, saved.Message);
            Assert.Equal(requested, config.Value.Multiplier);
            Assert.Equal(requested, (double)Settings.Get(SettingName));
        }
        finally
        {
            Assert.True(config.TrySet(MultiplierKey, original, out var error), error);
        }
    }

    [KilnTest]
    public void KeepFoodBuffsOnDeathChangesOnlyNormalFoodDeathFlags()
    {
        Assert.False(new FoodBuffDurationConfig().KeepFoodBuffsOnDeath);
        Assert.True(CanEditBuffData());
        var config = _config!;
        var original = config.Value.KeepFoodBuffsOnDeath;
        var viewer = new ServerUiViewer(new EntityId(900), "Settings fixture", 0, 0, false);
        var host = viewer with { Hosted = true };
        if (original)
        {
            var retained = Content.Buffs.Where(IsNormalFoodBuff).ToArray();
            Assert.True(retained.Length > 0);
            foreach (var buff in retained)
                Assert.False(buff.Get(DespawnOnDeath).Bool);
        }

        try
        {
            Assert.True(SaveFoodRetention(host, false).Ok);
            var foodBuffs = Content.Buffs.Where(buff => buff.Get("slot").Name == "Food").ToArray();
            var targets = foodBuffs.Where(buff => buff.Id != HungryBuffId && !buff.Get(FoodPoisonFlag).Bool &&
                buff.Get(DespawnOnDeath).Bool).ToArray();
            var poison = foodBuffs.Where(buff => buff.Get(FoodPoisonFlag).Bool).ToArray();
            Assert.True(targets.Length > 0);
            Assert.True(poison.Length > 0);
            var baseline = foodBuffs.ToDictionary(buff => buff.Id, buff => buff.Get(DespawnOnDeath).Bool);
            var durations = foodBuffs.ToDictionary(buff => buff.Id, buff => buff.Get("defaultLifeTime").AsDouble);

            Assert.False(SaveFoodRetention(viewer, true).Ok);
            Assert.False(config.Value.KeepFoodBuffsOnDeath);
            var enabled = SaveFoodRetention(host, true);
            Assert.True(enabled.Ok, enabled.Message);
            Assert.True(config.Value.KeepFoodBuffsOnDeath);
            foreach (var buff in targets)
                Assert.False(buff.Get(DespawnOnDeath).Bool);
            foreach (var buff in poison)
                Assert.Equal(baseline[buff.Id], buff.Get(DespawnOnDeath).Bool);
            foreach (var buff in foodBuffs)
                Assert.Equal(durations[buff.Id], buff.Get("defaultLifeTime").AsDouble);

            var disabled = SaveFoodRetention(host, false);
            Assert.True(disabled.Ok, disabled.Message);
            foreach (var buff in foodBuffs)
                Assert.Equal(baseline[buff.Id], buff.Get(DespawnOnDeath).Bool);
        }
        finally
        {
            Assert.True(config.TrySet(KeepFoodBuffsOnDeathKey, original, out var error), error);
        }
    }
}
