using System.Globalization;
using Kiln;

namespace FoodBuffDuration;

public sealed class FoodBuffDurationConfig
{
    [Comment("Multiplier relative to normal food buff duration. Applies to newly consumed food.")]
    [Range(0.5, 10, 0.25)]
    public double Multiplier { get; set; } = 4;
}

public sealed partial class FoodBuffDurationMod : Mod
{
    private const string SettingName = "foodBuffDurationFactor";
    private const string MultiplierKey = "multiplier";

    private ModConfig<FoodBuffDurationConfig>? _config;
    private IDisposable? _settingsWindow;
    private double _previousMultiplier;
    private double? _appliedMultiplier;

    public override void OnLoad()
    {
        _config = Config.Register<FoodBuffDurationConfig>(ConfigKind.Server);
        _config.Changed += OnConfigChanged;
        if (ServerUi.Available)
        {
            _settingsWindow = ServerUi.Register(new ServerWindow
            {
                Id = "settings",
                Title = "Food Buff Duration",
                Visible = CanEditSettings,
                Page = _ => new ServerPage([
                    new ServerFieldRow
                    {
                        Id = MultiplierKey,
                        Label = "Multiplier (0.5–10)",
                        Kind = ServerFieldKind.Text,
                        Value = _config.Value.Multiplier.ToString(CultureInfo.InvariantCulture),
                        MaxBytes = 24
                    },
                    new ServerTextRow { Id = "help", Text = "Applies to food consumed after saving." },
                    new ServerButtonRow { Id = "save", Label = "Save", Sends = [MultiplierKey] },
                ]),
                Submit = submit => ValueTask.FromResult(SaveMultiplier(submit.Viewer, submit.Text(MultiplierKey)))
            });
        }

        if (!Settings.Available)
        {
            Log.Warn("Food buff duration could not be applied because Kiln's settings service is unavailable.");
            return;
        }

        if (Settings.Ready)
            ApplyMultiplier();
        else
            Context.Tick.Pre += ApplyWhenSettingsReady;
    }

    private void ApplyWhenSettingsReady(in TickInfo _)
    {
        // A locally hosted world can start before Kiln finds its live settings.
        if (!Settings.Ready)
            return;

        Context.Tick.Pre -= ApplyWhenSettingsReady;
        ApplyMultiplier();
    }

    private void OnConfigChanged(ConfigChangedEvent _) => ApplyMultiplier();

    private static bool CanEditSettings(ServerUiViewer viewer) => !viewer.Player.IsNone &&
        (viewer.Hosted || (Capabilities.Is("kiln.chat") && Commands.IsAdmin(CommandSource.ForPlayer(viewer.Player))));

    private ServerUiReply SaveMultiplier(ServerUiViewer viewer, string? text)
    {
        if (!CanEditSettings(viewer))
            return ServerUiReply.Refuse("Only the world host or a server admin can edit this setting.");

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var multiplier) ||
            !double.IsFinite(multiplier))
            return ServerUiReply.Refuse("Enter a multiplier between 0.5 and 10, such as 4 or 6.25.");

        return _config!.TrySet(MultiplierKey, multiplier, out var reason)
            ? ServerUiReply.Done(FormattableString.Invariant($"Saved {multiplier:G}×."))
            : ServerUiReply.Refuse(reason);
    }

    private void ApplyMultiplier()
    {
        if (_config is null || !Settings.Ready)
            return;

        if (!Settings.Has(SettingName) || Settings.Get(SettingName) is not double current)
        {
            Log.Warn("This game build does not expose the world's food buff duration setting.");
            return;
        }

        var requested = _config.Value.Multiplier;
        if (current == requested)
            return;

        if (!Settings.TrySet(SettingName, requested, out var change, out var error, anyValue: true))
        {
            Log.Warn($"Could not set food buff duration: {error}");
            return;
        }

        if (change is not { Changed: true, After: double applied })
            return;

        if (_appliedMultiplier != current)
            _previousMultiplier = current;

        _appliedMultiplier = applied;
        Log.Info(FormattableString.Invariant($"Food buff duration set to {applied:G}× (previously {current:G}×)."));
    }

    public override void OnUnload()
    {
        _settingsWindow?.Dispose();
        Context.Tick.Pre -= ApplyWhenSettingsReady;
        if (_config is not null)
            _config.Changed -= OnConfigChanged;

        if (_appliedMultiplier is not double applied || !Settings.Ready || !Settings.Has(SettingName) ||
            Settings.Get(SettingName) is not double current || current != applied)
            return;

        if (Settings.TrySet(SettingName, _previousMultiplier, out _, out var error, anyValue: true))
            Log.Info(FormattableString.Invariant($"Food buff duration restored to {_previousMultiplier:G}×."));
        else
            Log.Warn($"Could not restore food buff duration: {error}");
    }
}
