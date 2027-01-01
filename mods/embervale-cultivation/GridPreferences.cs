using Kiln;

namespace EmbervaleCultivation;

public sealed class GridPreferences
{
    internal const int DefaultPlantingInterval = 180;
    internal const int MinPlantingInterval = 160;
    internal const int MaxPlantingInterval = 500;
    internal const int PlantingIntervalStep = 20;
    private int _plantingInterval = DefaultPlantingInterval;

    [Range(1, GridSettings.MaxSide)]
    [Comment("Number of rows.")]
    public int Rows { get; set; } = GridSettings.Default.Rows;

    [Range(1, GridSettings.MaxSide)]
    [Comment("Seedlings per row.")]
    public int Columns { get; set; } = GridSettings.Default.Columns;

    [Range(0.5, 8, 0.25)]
    [Comment("Distance in metres between seedlings in a row.")]
    public double PlantSpacing { get; set; } = 1;

    [Range(0.5, 8, 0.25)]
    [Comment("Distance in metres between rows.")]
    public double RowSpacing { get; set; } = 1;

    [Comment("Widen the configured spacing when the selected plant's placement box needs more room.")]
    public bool AutoSpacing { get; set; } = true;

    [Range(MinPlantingInterval, MaxPlantingInterval, PlantingIntervalStep)]
    [Comment("Minimum pause between planting inputs. Try 160–180 ms in Spark mode and 180 ms or higher on foot. Shorter delays may need more retries.")]
    public int PlantingIntervalMs
    {
        get => _plantingInterval;
        set
        {
            int capped = Math.Clamp(value, MinPlantingInterval, MaxPlantingInterval);
            _plantingInterval = MinPlantingInterval +
                (capped - MinPlantingInterval + PlantingIntervalStep / 2) / PlantingIntervalStep * PlantingIntervalStep;
        }
    }

    [Comment("Hold hotbar scrolling during planting where Kiln supports it. Selecting another item directly stops planting.")]
    public bool LockHotbarDuringPlanting { get; set; } = true;

    [Comment("Hold mapped jump and dodge during active on-foot planting when supported. Walking and camera look stay available. G + Backspace cancels.")]
    public bool OnFootPlantingLock { get; set; }

    [Comment("Log grid checks, placement requests and server feedback for each attempted spot to the local Kiln log.")]
    public bool PlantingDiagnostics { get; set; }
}

public sealed partial class EmbervaleCultivationMod
{
    private sealed record WheelEdit(GridSettings Settings, long SaveAfter);

    private ModConfig<GridPreferences>? _preferences;
    private IDisposable? _presetActions;
    private volatile string? _settingsMessage;
    private volatile WheelEdit? _wheelEdit;
    private WheelEdit? _savingWheelEdit;

    private void RegisterSettings()
    {
        try
        {
            if (PreferenceMigration.CopyLayout(Config.Directory, ModId))
                Log.Info("Migrated the previous client layout to Embervale Cultivation.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not migrate the previous client layout. {error.Message}");
        }

        _preferences = Config.Register<GridPreferences>(ConfigKind.Client);
        RegisterPresetActions();
    }

    private GridSettings CurrentSettings()
    {
        if (_wheelEdit is { } wheel)
            return wheel.Settings;

        var settings = _preferences!.Value;
        return new(settings.Rows, settings.Columns, SpacingSteps(settings.PlantSpacing), SpacingSteps(settings.RowSpacing), settings.AutoSpacing);
    }

    private void QueueWheelSettings(GridSettings settings) => _wheelEdit = new WheelEdit(settings, Environment.TickCount64 + 400);

    private void FlushWheelSettings(bool force = false)
    {
        if (_savingWheelEdit is not null || _wheelEdit is not { } edit || (!force && Environment.TickCount64 < edit.SaveAfter))
            return;

        _savingWheelEdit = edit;
        Context.Scheduler.Post(() =>
        {
            SaveSettings(edit.Settings);
            Client.Post(() =>
            {
                if (ReferenceEquals(_wheelEdit, edit))
                    _wheelEdit = null;
                _savingWheelEdit = null;
            });
        });
    }

    private static int SpacingSteps(double metres) => double.IsFinite(metres)
        ? (int)Math.Round(Math.Clamp(metres, 0.5, 8) / GridSettings.SpacingUnit)
        : GridSettings.Default.PlantSpacing;

    private void SaveSettings(GridSettings settings)
    {
        var config = _preferences!;
        var value = config.Value;
        value.Rows = settings.Rows;
        value.Columns = settings.Columns;
        value.PlantSpacing = settings.PlantSpacing * GridSettings.SpacingUnit;
        value.RowSpacing = settings.RowSpacing * GridSettings.SpacingUnit;
        value.AutoSpacing = settings.AutoSpacing;
        config.Save();
        _settingsMessage = config.LastWriteError is null ? "Layout saved." : "Layout applied for this session. Kiln could not save the settings file.";
    }

#pragma warning disable KILNX033 // Native settings action row. Kiln renders the config fields directly.
    private void RegisterPresetActions()
    {
        _presetActions = Ui.AddSettingsActions(ModId, new UiSettingsActions
        {
            Caption = "Grid presets",
            Description = "Choose a starting layout for the planting grid.",
            Buttons =
            [
                new("Crop patch", () => ApplyPreset(GridSettings.Default)),
                new("Orchard", () => ApplyPreset(new GridSettings(3, 3, 12, 16))),
                new("Long row", () => ApplyPreset(new GridSettings(1, 16, 3, 4)))
            ],
            Status = () => CurrentSettings().Valid ? _settingsMessage : $"Reduce the grid to {GridSettings.MaxCells} spots or fewer."
        });
    }
#pragma warning restore KILNX033

    private void ApplyPreset(GridSettings settings) => Client.Post(() =>
    {
        _wheelEdit = null;
        Context.Scheduler.Post(() => SaveSettings(settings));
    });
}
