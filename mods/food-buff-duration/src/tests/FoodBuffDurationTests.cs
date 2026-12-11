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
}
