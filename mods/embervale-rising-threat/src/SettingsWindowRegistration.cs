using Kiln;

namespace Embervale.RisingThreat;

// Called from the existing authority tick probe. The permission belongs to the mod load,
// while the window belongs to the current world.
internal sealed class SettingsWindowRegistration(Func<bool> available, Action registerPermission,
    Func<IDisposable> registerWindow, Action<string> info, Action<string> warn)
{
    private enum Status { NotProbed, Waiting, Failed, Registered }
    private Status _status;
    private Type? _lastFailure;
    private bool _reportedWaiting;
    private bool _permissionRegistered;
    private IDisposable? _window;

    public void Probe()
    {
        if (_window is not null) return;
        try
        {
            if (!available())
            {
                if (!_reportedWaiting)
                    info("Embervale Rising Threat settings are waiting for Kiln Server windows.");
                _reportedWaiting = true;
                _status = Status.Waiting;
                return;
            }
            if (!_permissionRegistered)
            {
                registerPermission();
                _permissionRegistered = true;
            }
            _window = registerWindow();
            string outcome = _status is Status.Failed or Status.Waiting ? "registered after retry" : "registered";
            _status = Status.Registered;
            _lastFailure = null;
            info($"Embervale Rising Threat settings {outcome}. Open Insert > Server > Embervale Rising Threat.");
        }
        catch (Exception error) when (error is KilnUnavailableException or NotSupportedException or
            KeyNotFoundException or InvalidOperationException or ArgumentException)
        {
            if (_lastFailure != error.GetType())
                warn($"Embervale Rising Threat settings registration failed ({error.GetType().Name}). {error.Message}");
            _status = Status.Failed;
            _lastFailure = error.GetType();
        }
    }

    public void CloseWorld()
    {
        _window?.Dispose();
        _window = null;
        _status = Status.NotProbed;
        _lastFailure = null;
        _reportedWaiting = false;
    }
}
