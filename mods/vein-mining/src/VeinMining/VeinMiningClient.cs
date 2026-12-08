using Kiln;

namespace VeinMining;

public enum VeinActivation
{
    Toggle,
    Hold,
}

public sealed class VeinMiningKeysConfig
{
    [Comment("Toggle uses a quick tap to latch mining on or off. Hold arms mining until the key is released.")]
    public VeinActivation Activation { get; set; }

    [Comment("Show the target just below the crosshair while a mining mode is active.")]
    public bool ShowCrosshairHint { get; set; } = true;

    [Comment("Choose where the mining mode picker appears while the mining key is held.")]
    public VeinModePickerPosition ModePickerPosition { get; set; } = VeinModePickerPosition.BelowCrosshair;

    [Comment("Size of the mode picker as a percentage of the normal HUD size. The target hint has its own setting.")]
    [Range(75, 200, 5)]
    public int ModePickerSizePercent { get; set; } = 125;
}

internal sealed class VeinMiningClient(
    Func<MiningGesture, bool>? sendHostedGesture = null,
    Func<bool>? sendHostedToggle = null,
    Func<HostedMiningView?>? readHostedView = null)
{
    private const string ToggleBinding = "vein-mining.toggle";
    private const string DefaultKey = "Backquote";
    private static readonly MiningMode[] AllModes = Enum.GetValues<MiningMode>();

    private ModConfig<VeinMiningKeysConfig>? _config;
    private NetChannel? _legacyChannel;
    private NetChannel? _gestures;
    private NetChannel? _previewChannel;
    private KeyBinding? _binding;
    private ToolInputSession? _wheel;
    private uint _world;
    private HostedMiningSession _hostedSession;
    private NetPeer? _server;
    private long _nextRequest;
    private long _nextHold;
    private uint _pressId;
    private long _pressedAt;
    private bool _held;
    private bool _used;
    private VeinActivation _activation;
    private MiningMode _mode;
    private MiningModeState _modes = new(MiningMode.Vein, 1);
    private volatile VeinModePicker? _picker;
    private volatile VeinModePicker.Appearance? _pickerAppearance;
    private volatile string? _hint;

    internal void Start(NetChannel? legacyChannel, NetChannel? gestures, NetChannel? previewChannel)
    {
        _legacyChannel = legacyChannel;
        _gestures = gestures;
        _previewChannel = previewChannel;
        _binding = KeyBindings.Register(ToggleBinding, DefaultKey, BeginPress, "Vein mining and mode picker", "Vein Mining");
        _binding.OnRelease = () => EndPress(allowTap: true);
        var config = Config.Register<VeinMiningKeysConfig>(ConfigKind.Client);
        _config = config;
        UpdatePickerAppearance(config.Value);
        config.Changed += _ => UpdatePickerAppearance(config.Value);
        Client.Tick += OnClientTick;
    }

    internal void Stop()
    {
        EndPress(allowTap: false, send: Client.IsRemote);
        Client.Tick -= OnClientTick;
        _hint = null;
    }

    private void BeginPress()
    {
        bool local = sendHostedGesture is not null && Client.IsHosting;
        if (_held || !Ui.Available || (!local && !Client.IsRemote) || _binding is null)
            return;

        _activation = _config?.Value.Activation ?? VeinActivation.Toggle;
        // A wheel notch has no release, so it can only act as a toggle binding.
        if ((!local && (!Network.Available || Network.Server?.HasChannel(VeinControls.GestureChannel) != true)) || !_binding.IsDown)
        {
            if (_activation == VeinActivation.Toggle &&
                (local ? sendHostedToggle?.Invoke() : _legacyChannel?.SendToServer(new VeinToggleRequest())) == true)
                return;
            Hud.Toast("Hold and mode selection need a holdable key and a world running Vein Mining.", ToastKind.Warning);
            return;
        }

        if (++_pressId == 0)
            _pressId++;
        _pressedAt = Environment.TickCount64;
        _nextHold = _pressedAt + 200;
        _held = SendGesture(MiningGestureAction.Hold);
        _used = false;
        if (!_held)
        {
            if (local)
                Hud.Toast("Vein Mining is waiting for the local player to spawn.", ToastKind.Warning);
            return;
        }

        if (ToolInput.Available)
        {
            _wheel = ToolInput.Begin(new ToolInputOptions
            {
                DisplayName = "Vein Mining modes",
                Wheel = true,
                OnWheel = scroll =>
                {
                    if (!scroll.Horizontal && scroll.Delta != 0)
                        ScrollModes(Math.Sign(scroll.Delta));
                },
                OnEnd = reason =>
                {
                    if (reason != ToolInputEnd.Closed)
                        EndPress(allowTap: false);
                },
            });
        }
        if (_activation == VeinActivation.Hold)
            ShowPicker();
    }

    private void EndPress(bool allowTap, bool send = true)
    {
        if (!_held)
            return;

        _held = false;
        _picker = null;
        var wheel = _wheel;
        _wheel = null;
        wheel?.Dispose();
        if (!send)
            return;

        bool tap = allowTap && !_used && _activation == VeinActivation.Toggle &&
            Environment.TickCount64 - _pressedAt < VeinControls.TapMilliseconds && !GameInput.IsHeld(GameAction.PrimaryAttack);
        _ = SendGesture(tap ? MiningGestureAction.Tap : MiningGestureAction.Release);
    }

    private bool SendGesture(MiningGestureAction action)
    {
        var gesture = new MiningGesture(action, _pressId, _mode);
        return Client.IsHosting ? sendHostedGesture?.Invoke(gesture) == true :
            Client.IsRemote && _gestures?.SendToServer(gesture) == true;
    }

    private void ScrollModes(int direction)
    {
        if (!_held)
            return;

        _used = true;
        int candidate = (int)_mode;
        for (int i = 0; i < 4; i++)
        {
            candidate = (candidate + direction + 4) % 4;
            if (_modes.Allows((MiningMode)candidate))
            {
                _mode = (MiningMode)candidate;
                break;
            }
        }
        _ = SendGesture(MiningGestureAction.Hold);
        ShowPicker();
    }

    private void ShowPicker()
    {
        var modes = _wheel is { Ok: true } ? AllModes.Where(_modes.Allows).ToArray() : [];
        int selected = Array.IndexOf(modes, _mode);
        _picker = selected >= 0
            ? new(modes.Select(VeinControls.ModeName).ToArray(), selected)
            : new([VeinControls.ModeName(_mode)], 0);
    }

    private void UpdatePickerAppearance(VeinMiningKeysConfig config) =>
        _pickerAppearance = new(config.ModePickerPosition, config.ModePickerSizePercent);

    internal void ReceiveModes(MiningModeState modes, NetContext context)
    {
        if (Client.IsRemote && context.Sender == _server)
            ApplyModes(modes);
    }

    private void ApplyModes(MiningModeState modes)
    {
        var previousModes = _modes;
        var previousMode = _mode;
        _modes = modes;
        if (!_held || !_modes.Allows(_mode))
            _mode = modes.Mode;
        if (_picker is not null && (modes.EnabledModes != previousModes.EnabledModes || _mode != previousMode))
            ShowPicker();
    }

    internal static void ShowResult(VeinToggleReply reply)
    {
        if (Ui.Available)
            Hud.Toast(reply.Message, reply.State == VeinToggleState.Unavailable ? ToastKind.Warning : ToastKind.Info);
    }

    internal void ReceivePreview(VeinPreviewState preview, NetContext context)
    {
        if (Client.IsRemote && context.Sender == _server)
            ApplyPreview(preview);
    }

    private void ApplyPreview(VeinPreviewState preview) =>
        _hint = preview.Active && preview.OreName.Length > 0 && _config?.Value.ShowCrosshairHint == true
            ? preview.OreName
            : null;

    private void OnClientTick(in TickInfo tick)
    {
        uint world = Client.ClientWorldSession;
        var server = Client.IsRemote && Network.Available ? Network.Server : null;
        var hosted = readHostedView is not null && Client.IsHosting ? HostedMiningSession.Capture() : default;
        if (world != _world || server != _server || hosted != _hostedSession)
        {
            EndPress(allowTap: false, send: false);
            _world = world;
            _server = server;
            _hostedSession = hosted;
            _hint = null;
            _modes = new(MiningMode.Vein, 1);
            _mode = MiningMode.Vein;
            _nextRequest = 0;
        }

        bool local = !hosted.Player.IsNone;
        if (local)
        {
            var view = readHostedView?.Invoke();
            if (view is not null && view.Session == hosted)
            {
                ApplyModes(view.Modes);
                ApplyPreview(view.Preview);
            }
            else
                _hint = null;
        }

        long now = Environment.TickCount64;
        if (_held && (_binding?.IsDown != true || (!local && server is not { State: NetPeerState.Ready })))
            EndPress(allowTap: false);
        if (_held)
        {
            _used |= GameInput.IsHeld(GameAction.PrimaryAttack);
            if (_picker is null && now - _pressedAt >= VeinControls.TapMilliseconds)
                ShowPicker();
            if (now >= _nextHold)
            {
                _ = SendGesture(MiningGestureAction.Hold);
                _nextHold = now + 200;
            }
        }

        if (server is { State: NetPeerState.Ready } && now >= _nextRequest && !Client.LocalPlayer.IsNone)
        {
            _ = SendGesture(MiningGestureAction.Query);
            if (_config?.Value.ShowCrosshairHint == true && _previewChannel is { } previewChannel)
                _ = previewChannel.SendToServer(new VeinPreviewRequest());
            _nextRequest = now + 3000;
        }

        if (!local && (_config?.Value.ShowCrosshairHint != true || _previewChannel is null ||
            server is not { State: NetPeerState.Ready } || !server.HasChannel(VeinControls.PreviewChannel)))
        {
            _hint = null;
        }
    }

    internal void Draw(RenderFrameEvent frame)
    {
        if (!frame.PlayHudShown || frame.MenuOpen || frame.Capturing ||
            (!Client.IsRemote && (readHostedView is null || !Client.IsHosting)))
            return;

        float scale = frame.Scale;
        if (_hint is { } text)
            frame.PlayHud.Text(frame.Width * 0.5f, frame.Height * 0.5f + 28 * scale, text,
                new Color(184, 234, 161), 16 * scale, TextAlign.Center);
        if (_picker is { } picker && _pickerAppearance is { } appearance)
            picker.Draw(frame, appearance);
    }
}
