using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod : Mod
{
    private const string ModId = "embervale-cultivation";
    private NetChannel? _channel;
    private NetChannel? _reachChannel;
    private NetChannel? _placementChannel;
    private NetChannel? _originChannel;

    public override void OnLoad()
    {
        if (Network.Available)
        {
            _channel = RegisterSurveyChannel("embervale-cultivation:survey", "3", reportReach: false);
            _reachChannel = RegisterSurveyChannel("embervale-cultivation:reach", "1", reportReach: true);
            _placementChannel = RegisterSurveyChannel("embervale-cultivation:placement", "1", reportReach: false, reportStock: true);
            _originChannel = Network.Channel("embervale-cultivation:origin", "1", required: false)
                .Register<GridOriginRequest>(OnGridOriginRequest, NetDirection.ToServer)
                .Register<GridOriginReply>(OnGridOriginReply, NetDirection.ToClient);
        }

        Context.Tick.Post += ProcessSurveys;
        EnsurePlacementFeedback();
        LoadGrowthSettings();
        LoadHarvestSweep();
        if (Client.IsClient)
            LoadClient();
    }

    private NetChannel RegisterSurveyChannel(string name, string version, bool reportReach, bool reportStock = false)
    {
        var channel = Network.Channel(name, version, required: false);
        return channel.Register<SurveyRequest>((request, context) =>
                OnSurveyRequest(request, context, channel,
                    reportReach || reportStock, reportStock),
                NetDirection.ToServer)
            .Register<SurveyReply>(OnSurveyReply, NetDirection.ToClient)
            .Register<PlacementFeedback>(OnPlacementFeedback, NetDirection.ToClient);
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
