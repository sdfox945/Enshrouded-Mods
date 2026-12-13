using Kiln;

namespace EmbervaleCultivation;

public sealed class GridPreferences
{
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
}

public sealed partial class EmbervaleCultivationMod
{
    private sealed record WheelEdit(GridSettings Settings, long SaveAfter);

    private ModConfig<GridPreferences>? _preferences;
    private IDisposable? _settingsPage;
    private GridSettings _lastApplied;
    private GridSettings _draft;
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
        _settingsPage = Ui.AddConfigPage(ModId, DrawSettings);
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

    private void DrawSettings(UiDraw ui)
    {
        var applied = CurrentSettings();
        if (_lastApplied != applied)
        {
            _draft = applied;
            _lastApplied = applied;
        }

        ui.TextWrapped("Equip a seedling to preview a grid. Hold G and scroll to change the plants per row, or add Shift to change rows. Hold G and click to plant.");
        ui.Separator();
        if (ui.Button("Crop patch"))
            _draft = GridSettings.Default;
        ui.SameLine();
        if (ui.Button("Orchard"))
            _draft = new GridSettings(3, 3, 12, 16);
        ui.SameLine();
        if (ui.Button("Long row"))
            _draft = new GridSettings(1, 16, 3, 4);

        int rows = _draft.Rows;
        int columns = _draft.Columns;
        ui.Slider("Rows", ref rows, 1, GridSettings.MaxSide);
        ui.Slider("Seedlings per row", ref columns, 1, GridSettings.MaxSide);
        float along = (float)(_draft.PlantSpacing * GridSettings.SpacingUnit);
        float between = (float)(_draft.RowSpacing * GridSettings.SpacingUnit);
        bool automatic = _draft.AutoSpacing;
        ui.Checkbox("Fit spacing to the selected plant", ref automatic);
        ui.Slider(automatic ? "Minimum plant spacing (m)" : "Plant spacing (m)", ref along, 0.5f, 8);
        ui.Slider(automatic ? "Minimum row spacing (m)" : "Row spacing (m)", ref between, 0.5f, 8);
        _draft = new GridSettings(rows, columns, SpacingSteps(along), SpacingSteps(between), automatic);

        ui.Text($"{_draft.Count} spots · {(columns - 1) * _draft.PlantSpacing * GridSettings.SpacingUnit:0.##} m wide · {(rows - 1) * _draft.RowSpacing * GridSettings.SpacingUnit:0.##} m deep");
        if (!_draft.Valid)
        {
            ui.TextWrapped($"Reduce the grid to {GridSettings.MaxCells} spots or fewer.");
            return;
        }
        if (_draft != applied && ui.Button("Apply layout"))
        {
            var settings = _draft;
            Context.Scheduler.Post(() => SaveSettings(settings));
        }
        if (_settingsMessage is { } message && _draft == applied)
            ui.TextWrapped(message);
    }
}
