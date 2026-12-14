using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod : Mod
{
    private const string ModId = "embervale-cultivation";
    private const string ChannelName = "embervale-cultivation:survey";
    private NetChannel? _channel;

    public override void OnLoad()
    {
        if (Network.Available)
        {
            _channel = Network.Channel(ChannelName, "3", required: false)
                .Register<SurveyRequest>(OnSurveyRequest, NetDirection.ToServer)
                .Register<SurveyReply>(OnSurveyReply, NetDirection.ToClient)
                .Register<PlacementFeedback>(OnPlacementFeedback, NetDirection.ToClient);
        }

        Context.Tick.Post += ProcessSurveys;
        EnsurePlacementFeedback();
        LoadGrowthSettings();
        LoadHarvestSweep();
        if (Client.IsClient)
            LoadClient();
    }

    public override void OnUnload()
    {
        UnloadHarvestSweep();
        UnloadGrowthSettings();
        _placementFeedbackSubscription?.Dispose();
        Context.Tick.Post -= ProcessSurveys;
        if (Client.IsClient)
            UnloadClient();
    }
}
