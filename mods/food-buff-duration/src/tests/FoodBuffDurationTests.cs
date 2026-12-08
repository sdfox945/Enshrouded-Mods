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
}
