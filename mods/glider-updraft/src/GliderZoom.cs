using System.Diagnostics;
using Kiln;

namespace GliderUpdraft;

public sealed partial class GliderUpdraftMod
{
    private const string FlightKeys = "Glider & Updraft Tweaks";
    private KeyBinding? _zoomKey;
    private int _zoomInput;
    private uint _clientWorld;
    private bool _clientGliding;

    private static readonly CameraOverride ZoomView = new(
        Lens: new CameraLens(35), Duration: TimeSpan.FromSeconds(120));
    private bool _zoomWanted;
    private CameraLease? _zoomLease;
    private Task<CameraResult>? _zoomOperation;
    private long _zoomStarted;

    private void RegisterGliderZoom()
    {
        if (!Client.IsClient || !Ui.Available)
            return;

        _zoomKey = KeyBindings.Register("glider-updraft.zoom", "None",
            () => Interlocked.Increment(ref _zoomInput), "Toggle zoom while gliding", FlightKeys);
        _zoomKey.Enabled = false;
        Client.Tick += UpdateGliderZoom;
    }

    private void UpdateGliderZoom(in TickInfo _)
    {
        var world = Client.ClientWorldSession;
        var player = Client.LocalPlayer;
        var gliding = Client.InGame && !player.IsNone && PlayerStates.Available &&
            PlayerStates.Is(player, PlayerStateId.HangGliding);
        if (world != _clientWorld || gliding != _clientGliding)
        {
            _clientWorld = world;
            _clientGliding = gliding;
            _zoomWanted = false;
            Interlocked.Exchange(ref _zoomInput, 0);
        }

        var now = Stopwatch.GetTimestamp();
        bool canZoom = gliding && Capabilities.Is("camera.local") && Capabilities.Is("camera.local_fov");
        _zoomKey!.Enabled = canZoom;
        bool toggle = (Interlocked.Exchange(ref _zoomInput, 0) & 1) != 0;
        _zoomWanted = canZoom && (_zoomWanted ^ toggle);
        UpdateZoom(now);
    }

    private void UpdateZoom(long now)
    {
        if (_zoomOperation is { } pending)
        {
            if (!pending.IsCompleted)
                return;
            _zoomOperation = null;
            if (pending.IsCompletedSuccessfully && pending.Result.Ok)
                _zoomLease = pending.Result.Lease;
            else
            {
                _ = pending.Exception;
                _zoomWanted = false;
                Hud.Toast("Glider zoom is unavailable.");
            }
        }

        if (!_zoomWanted)
        {
            EndZoom();
            return;
        }

        if (_zoomLease is null && Capabilities.Is("camera.local"))
        {
            _zoomStarted = now;
            _zoomOperation = Camera.SetLocal(ZoomView);
        }
        else if (_zoomLease is { } lease && Capabilities.Is("camera.service") &&
            Stopwatch.GetElapsedTime(_zoomStarted, now) >= TimeSpan.FromSeconds(100))
        {
            _zoomStarted = now;
            _zoomOperation = Camera.Update(lease, ZoomView, CameraUpdateTiming.Restart);
        }
    }

    private void EndZoom()
    {
        if (_zoomLease is not { } lease)
            return;

        _zoomLease = null;
        if (Capabilities.Is("camera.service"))
            _ = Camera.End(lease);
    }

    private void UnregisterGliderZoom()
    {
        if (_zoomKey is null)
            return;

        Client.Tick -= UpdateGliderZoom;
        _zoomKey.Dispose();
        // Kiln also removes any pending or active camera lease owned by this mod at unload.
    }
}
