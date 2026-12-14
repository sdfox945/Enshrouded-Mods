using System.Globalization;
using Kiln;

namespace EmbervaleCultivation;

public sealed class PlantGrowthSettings
{
    internal const double MinMultiplier = 0.25;
    internal const double MaxMultiplier = 20;

    [Range(0, MaxMultiplier)]
    [Comment("Absolute plant growth rate for this world (0.25 to 20). Use 0 for the world's own rate.")]
    public double GrowthMultiplier { get; set; }

    internal static bool IsValid(double multiplier) =>
        multiplier == 0 || multiplier is >= MinMultiplier and <= MaxMultiplier;
}

public sealed partial class EmbervaleCultivationMod
{
    private const string PlantGrowthFactor = "plantGrowthSpeedFactor";
    private const string GrowthMultiplierKey = "growthMultiplier";
    private const string GrowthMultiplierField = "growth-multiplier";
    private const string GrowthInputHint = "Enter 0 to use the world setting, or a multiplier between 0.25 and 20.";

    private sealed record GrowthOverride(string ConfigPath, double Previous, double Applied);

    private WorldConfig<PlantGrowthSettings>? _growthSettings;
    private IDisposable? _growthWindow;
    private GrowthOverride? _growthOverride;
    private bool _growthPending;

    private void LoadGrowthSettings()
    {
        _growthSettings = Config.RegisterWorld<PlantGrowthSettings>();
        _growthSettings.Changed += OnGrowthConfigChanged;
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
                Visible = CanEditGrowth,
                Page = _ => GrowthSettingsPage(),
                Submit = submit => ValueTask.FromResult(SaveGrowthMultiplier(submit.Viewer, submit.Text(GrowthMultiplierField)))
            });
        }
    }

    private void UnloadGrowthSettings()
    {
        _growthWindow?.Dispose();
        Context.Tick.Pre -= ApplyPendingGrowth;
        if (_growthSettings is not null)
            _growthSettings.Changed -= OnGrowthConfigChanged;
        RestoreGrowthOnExit();
    }

    private static bool CanEditGrowth(ServerUiViewer viewer) => !viewer.Player.IsNone &&
        (viewer.Hosted || (Capabilities.Is("kiln.chat") && Commands.IsAdmin(CommandSource.ForPlayer(viewer.Player))));

    private static bool HasGrowthAuthority() => !Client.IsClient || (Client.Available && Client.IsHosting);

    private static double? LiveGrowthMultiplier() =>
        HasGrowthAuthority() && Settings.Available && Settings.Ready && Settings.Has(PlantGrowthFactor) &&
        Settings.Get(PlantGrowthFactor) is double value ? value : null;

    private ServerPage GrowthSettingsPage() => new([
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
            Value = _growthSettings!.Value.GrowthMultiplier.ToString(CultureInfo.InvariantCulture),
            MaxBytes = 24
        },
        new ServerTextRow
        {
            Id = "growth-help",
            Text = $"{GrowthInputHint} Applies to all planted crops and saplings when a growth stage is scheduled."
        },
        new ServerButtonRow { Id = "save", Label = "Save growth speed", Sends = [GrowthMultiplierField] }
    ]);

    private ServerUiReply SaveGrowthMultiplier(ServerUiViewer viewer, string? text)
    {
        if (!CanEditGrowth(viewer))
            return ServerUiReply.Refuse("Only the world host or a server admin can edit plant growth.");

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
            !PlantGrowthSettings.IsValid(value))
            return ServerUiReply.Refuse(GrowthInputHint);

        if (_growthSettings is not { FilePath.Length: > 0 } config || LiveGrowthMultiplier() is not double current)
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
        if (!_growthPending || _growthSettings is not { FilePath.Length: > 0 } config ||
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
        if (!PlantGrowthSettings.IsValid(requested))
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
        if (previous is not null && _growthSettings?.FilePath == previous.ConfigPath &&
            LiveGrowthMultiplier() is double current &&
            ApplyGrowthMultiplier(previous.ConfigPath, 0, current) is { } error)
            Log.Warn($"Could not restore the world's plant growth speed: {error}");

        _growthOverride = null;
    }
}
