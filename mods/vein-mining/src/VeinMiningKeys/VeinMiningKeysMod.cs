using Kiln;

namespace VeinMining;

// Standalone client entry point for the legacy package.
public sealed class VeinMiningKeysMod : Mod
{
    private VeinMiningClient? _client;

    public override void OnLoad()
    {
        if (!Ui.Available || !Network.Available)
            return;

        var client = new VeinMiningClient();
        var legacy = Network.Channel(VeinControls.Channel, VeinControls.Version, required: false)
            .Register<VeinToggleRequest>(direction: NetDirection.ToServer)
            .Register<VeinToggleReply>((reply, _) => VeinMiningClient.ShowResult(reply), NetDirection.ToClient);
        var gestures = Network.Channel(VeinControls.GestureChannel, VeinControls.Version, required: false)
            .Register<MiningGesture>(direction: NetDirection.ToServer)
            .Register<MiningModeState>(client.ReceiveModes, NetDirection.ToClient)
            .Register<VeinToggleReply>((reply, _) => VeinMiningClient.ShowResult(reply), NetDirection.ToClient);
        var preview = Network.Channel(VeinControls.PreviewChannel, VeinControls.PreviewVersion, required: false)
            .Register<VeinPreviewRequest>(direction: NetDirection.ToServer)
            .Register<VeinPreviewState>(client.ReceivePreview, NetDirection.ToClient);
        client.Start(legacy, gestures, preview);
        _client = client;
    }

    public override void OnUnload() => _client?.Stop();

    [Subscribe]
    private void Draw(RenderFrameEvent frame) => _client?.Draw(frame);
}
