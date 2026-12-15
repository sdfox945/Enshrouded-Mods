using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace FoodBuffDuration;

public sealed partial class FoodBuffDurationMod
{
    [KilnTest]
    public async Task BuffDismissalRequiresAnEnabledPageAndAnActiveBuff()
    {
        Assert.False(new FoodBuffDurationConfig().AllowBuffDismissal);
        Assert.NotNull(_buffsWindow);
        Assert.True(Capabilities.Is(BuffListCapability) && BuffRemovalReady());
        var config = _config!;
        bool original = config.Value.AllowBuffDismissal;
        var viewer = new ServerUiViewer(new EntityId(int.MaxValue), "Buff fixture", 0, 0, false);
        var host = viewer with { Hosted = true };
        const string flask = "dismiss-f7393647";

        try
        {
            Assert.True(SaveBuffDismissal(host, false).Ok);
            Assert.False(SaveBuffDismissal(viewer, true).Ok);
            Assert.False(SaveBuffDismissal(host, null).Ok);
            Assert.False(CanViewBuffs(viewer));
            Assert.False((await DismissBuff(viewer, flask)).Ok);

            var enabled = SaveBuffDismissal(host, true);
            Assert.True(enabled.Ok, enabled.Message);
            Assert.True(CanViewBuffs(viewer));
            Assert.False(CanViewBuffs(viewer with { Player = default }));
            Assert.False((await DismissBuff(viewer, "dismiss-invalid")).Ok);
            Assert.False((await DismissBuff(viewer, flask)).Ok);
            Assert.True((await DismissBuff(viewer, RefreshBuffs)).Ok);
        }
        finally
        {
            Assert.True(config.TrySet(BuffDismissalKey, original, out var error), error);
        }
    }

    [KilnTest]
    public void BuffsPageOffersOnlyEligibleEffectsWithAConfirmation()
    {
        Assert.True(CanEditBuffData());
        var food = Content.Buffs.First(IsNormalFoodBuff);
        var poison = Content.Buffs.First(buff => buff.Get("slot").Name == "Food" && buff.Get(FoodPoisonFlag).Bool);
        var time = TimeSpan.FromMinutes(90);
        EntityBuff[] active =
        [
            new(food.Id, "Food", time),
            new(poison.Id, "Food", time),
            new(HungryBuffId, "Food", time),
            new(StarvingBuffId, "Food", time),
            new(ElixirBuff, "Buff", time),
            new(ElixirCrazed, "Debuff", time),
            new(0x9029b5e1, "Buff", time), // Bandaged
            new(0xf7393647, "Buff", TimeSpan.Zero),
            new(0xde2de3b3, "Buff", time),
            new(0xde2de3b3, "Buff", time) // Duplicate ids cannot identify a single effect.
        ];

        var page = BuildBuffList(DismissibleBuffs(active));
        var buttons = page.Rows.OfType<ServerButtonRow>().Where(button => button.Id != RefreshBuffs).ToArray();
        Assert.Equal(2, buttons.Length);
        Assert.Equal($"dismiss-{food.Id:x8}", buttons[0].Id);
        Assert.Equal($"dismiss-{ElixirBuff:x8}", buttons[1].Id);
        Assert.Equal("Mysterious Flask · 1:30:00", buttons[1].Label);
        Assert.True(buttons.All(button => !string.IsNullOrEmpty(button.Confirm) && button.Sends.Count == 0));
    }

    [KilnTest]
    public void PauseRequestAndReplyRoundTrip()
    {
        var request = new BuffRequest(29, ElixirBuff);
        var writer = new NetWriter();
        request.Encode(writer);
        var reader = new NetReader(writer.WrittenSpan);
        Assert.Equal(request, BuffRequest.Decode(ref reader));

        var reply = new BuffReply(29, "Ready", [new(ElixirBuff, "Mysterious Flask", "1:30:00")]);
        writer = new NetWriter();
        reply.Encode(writer);
        reader = new NetReader(writer.WrittenSpan);
        var decoded = BuffReply.Decode(ref reader);
        Assert.Equal(reply.Sequence, decoded.Sequence);
        Assert.Equal(reply.Message, decoded.Message);
        Assert.Equal(reply.Buffs.Single(), decoded.Buffs.Single());
    }
}
