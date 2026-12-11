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

    private ModConfig<FoodBuffDurationConfig>? _config;
    private double _previousMultiplier;
    private double? _appliedMultiplier;

    public override void OnLoad()
    {
        _config = Config.Register<FoodBuffDurationConfig>(ConfigKind.Server);
        _config.Changed += OnConfigChanged;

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
