using System.Globalization;
using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private const string PlantGrowthFactor = "plantGrowthSpeedFactor";
    private const string GrowthMultiplierKey = "growthMultiplier";
    private const string GrowthMultiplierField = "growth-multiplier";
    private const string GrowthInputHint = "Enter 0 to use the world setting, or a multiplier between 0.25 and 100.";

    private sealed record GrowthOverride(string ConfigPath, double Previous, double Applied);

    private WorldConfig<CultivationWorldSettings>? _worldSettings;
    private IDisposable? _growthWindow;
    private GrowthOverride? _growthOverride;
    private bool _growthPending;

    private void LoadGrowthSettings()
    {
        _worldSettings = Config.RegisterWorld<CultivationWorldSettings>();
        LoadPlantingReach(_worldSettings);
        _worldSettings.Changed += OnGrowthConfigChanged;
        _growthPending = true;
        Context.Tick.Pre += ApplyPendingGrowth;
        Events.On<ServerStartedEvent>(_ => _growthPending = true);
        Events.On<ServerStoppingEvent>(_ =>
        {
            RestoreGrowthOnExit();
            _growthPending = false;
        });

        if (ServerUi.Available)
        {
            _growthWindow = ServerUi.Register(new ServerWindow
            {
                Id = "growth",
                Title = "Embervale Cultivation",
                Visible = CanEditWorldSettings,
                Page = _ => WorldSettingsPage(),
                Submit = submit => ValueTask.FromResult(SubmitWorldSettings(submit))
            });
        }
    }

    private void UnloadGrowthSettings()
    {
        _growthWindow?.Dispose();
        Context.Tick.Pre -= ApplyPendingGrowth;
        if (_worldSettings is not null)
        {
            _worldSettings.Changed -= OnGrowthConfigChanged;
            UnloadPlantingReach(_worldSettings);
        }
        RestoreGrowthOnExit();
    }

    private static bool CanEditWorldSettings(ServerUiViewer viewer) => !viewer.Player.IsNone &&
        (viewer.Hosted || (Capabilities.Is("kiln.chat") && Commands.IsAdmin(CommandSource.ForPlayer(viewer.Player))));

    private static bool HasGrowthAuthority() => !Client.IsClient || (Client.Available && Client.IsHosting);

    private static double? LiveGrowthMultiplier() =>
        HasGrowthAuthority() && Settings.Available && Settings.Ready && Settings.Has(PlantGrowthFactor) &&
        Settings.Get(PlantGrowthFactor) is double value ? value : null;

    private ServerPage WorldSettingsPage() => new([
        new ServerTextRow { Id = "growth-heading", Style = ServerTextStyle.Heading, Text = "Plant growth" },
        new ServerTextRow
        {
            Id = "current-rate",
            Text = LiveGrowthMultiplier() is double live
                ? FormattableString.Invariant($"Current world growth speed: {live:G}×")
                : "World growth speed is unavailable."
        },
        new ServerFieldRow
        {
            Id = GrowthMultiplierField,
            Label = "Plant growth multiplier",
            Kind = ServerFieldKind.Text,
            Value = _worldSettings!.Value.GrowthMultiplier.ToString(CultureInfo.InvariantCulture),
            MaxBytes = 24
        },
        new ServerTextRow
        {
            Id = "growth-help",
            Text = $"{GrowthInputHint} Applies to all planted crops and saplings when a growth stage is scheduled."
        },
        new ServerButtonRow { Id = "save", Label = "Save growth speed", Sends = [GrowthMultiplierField] },
        .. PlantingReachRows(),
        .. HarvestSweepSettingsRows()
    ]);

    private ServerUiReply SubmitWorldSettings(ServerUiSubmit submit)
    {
        if (!CanEditWorldSettings(submit.Viewer) || !HasGrowthAuthority())
            return ServerUiReply.Refuse("Only the world host or a server admin can edit these settings.");

        return submit.Button switch
        {
            "save" => SaveGrowthMultiplier(submit.Text(GrowthMultiplierField)),
            SavePlantingReachButton => SavePlantingReach(submit),
            SaveHarvestSweepButton => SaveHarvestSweepSettings(submit),
            _ => ServerUiReply.Refuse("Unknown setting.")
        };
    }

    private ServerUiReply SaveGrowthMultiplier(string? text)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
            !CultivationWorldSettings.IsValid(value))
            return ServerUiReply.Refuse(GrowthInputHint);

        if (_worldSettings is not { FilePath.Length: > 0 } config || LiveGrowthMultiplier() is not double current)
            return ServerUiReply.Refuse("The world's growth settings are unavailable. Try again after the world finishes loading.");

        var previous = config.Value.GrowthMultiplier;
        if (!config.TrySet(GrowthMultiplierKey, value, out var error))
            return ServerUiReply.Refuse(error);

        error = ApplyGrowthMultiplier(config.FilePath, value, current);
        if (error is not null)
        {
            if (!config.TrySet(GrowthMultiplierKey, previous, out var restoreError))
                error = $"Could not apply: {error}. Could not restore the saved setting: {restoreError}";
            _growthPending = false;
            return ServerUiReply.Refuse(error);
        }

        _growthPending = false;
        return ServerUiReply.Done(value == 0 ? "Using the world's growth speed." : FormattableString.Invariant($"World growth speed saved at {value:G}×."));
    }

    private void OnGrowthConfigChanged(ConfigChangedEvent change)
    {
        if (change.Source == ConfigChangeSource.World || change.Has(GrowthMultiplierKey))
            _growthPending = true;
    }

    private void ApplyPendingGrowth(in TickInfo _)
    {
        if (!_growthPending || _worldSettings is not { FilePath.Length: > 0 } config ||
            !HasGrowthAuthority() || !Settings.Available || !Settings.Ready)
            return;

        _growthPending = false;
        var requested = config.Value.GrowthMultiplier;
        if (requested == 0 && _growthOverride is null)
            return;

        if (LiveGrowthMultiplier() is not double current)
        {
            Log.Warn("This game build does not expose the world's plant growth speed.");
            return;
        }

        if (ApplyGrowthMultiplier(config.FilePath, requested, current) is { } error)
            Log.Warn($"Could not apply plant growth speed: {error}");
    }

    private string? ApplyGrowthMultiplier(string configPath, double requested, double current)
    {
        if (!CultivationWorldSettings.IsValid(requested))
            return GrowthInputHint;

        var owned = _growthOverride is { } previous && previous.ConfigPath == configPath && previous.Applied == current
            ? previous : null;
        _growthOverride = owned;
        var target = requested == 0 ? owned?.Previous ?? current : requested;
        if (target == current)
            return null;

        if (!Capabilities.Is("kiln.settings"))
            return "Kiln's game settings service is unavailable.";

        if (!Settings.TrySet(PlantGrowthFactor, target, out var change, out var reason, anyValue: true))
            return reason;

        if (change is not { Changed: true, After: double applied })
            return null;

        _growthOverride = requested == 0 ? null : new(configPath, owned?.Previous ?? current, applied);
        Log.Info(FormattableString.Invariant($"Plant growth speed set to {applied:G}× (previously {current:G}×)."));
        return null;
    }

    private void RestoreGrowthOnExit()
    {
        var previous = _growthOverride;
        if (previous is not null && _worldSettings?.FilePath == previous.ConfigPath &&
            LiveGrowthMultiplier() is double current &&
            ApplyGrowthMultiplier(previous.ConfigPath, 0, current) is { } error)
            Log.Warn($"Could not restore the world's plant growth speed: {error}");

        _growthOverride = null;
    }
}
