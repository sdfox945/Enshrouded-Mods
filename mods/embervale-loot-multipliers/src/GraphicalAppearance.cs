using System.Text.Json;
using Kiln;

namespace Embervale.LootMultipliers;

internal sealed record EditorAppearance
{
    public bool FollowKiln { get; init; } = true;
    public int InterfacePercent { get; init; } = 100;
    public int TextPercent { get; init; } = 100;
    public bool RememberSize { get; init; } = true;
    public bool RememberPosition { get; init; } = true;
    public float Width { get; init; } = 0.78f;
    public float Height { get; init; } = 0.83f;
    public float CenterX { get; init; } = 0.5f;
    public float CenterY { get; init; } = 0.5f;

    public EditorAppearance Normalized() => this with
    {
        InterfacePercent = Math.Clamp(InterfacePercent, 75, 150),
        TextPercent = Math.Clamp(TextPercent, 80, 140),
        Width = Ratio(Width, 0.28f, 0.98f, 0.78f), Height = Ratio(Height, 0.28f, 0.98f, 0.83f),
        CenterX = Ratio(CenterX, 0, 1, 0.5f), CenterY = Ratio(CenterY, 0, 1, 0.5f),
    };

    private static float Ratio(float value, float minimum, float maximum, float fallback) =>
        float.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : fallback;
}

internal readonly record struct EditorScale(float Unit, float Text)
{
    public static EditorScale Resolve(float gamePixels, float kilnSize, float kilnText, EditorAppearance settings, float fallback)
    {
        float basis = Positive(gamePixels, Positive(fallback, 1));
        float size = settings.FollowKiln ? Positive(kilnSize, 1) : settings.InterfacePercent / 100f;
        float unit = Math.Clamp(basis * size, 0.45f, 5f);
        float text = 21 * unit * Positive(kilnText, 1) * (settings.TextPercent / 100f);
        return new(unit, Math.Clamp(text, 13, 112));
    }

    private static float Positive(float value, float fallback) => float.IsFinite(value) && value > 0 ? value : fallback;
}

internal readonly record struct EditorWindow(float Width, float Height, float X, float Y)
{
    public static EditorWindow Fit(float width, float height, float minWidth, float minHeight, EditorAppearance settings)
    {
        float w = Math.Clamp(width * (settings.RememberSize ? settings.Width : 0.78f),
            Math.Min(minWidth, width * 0.96f), width * 0.96f);
        float h = Math.Clamp(height * (settings.RememberSize ? settings.Height : 0.83f),
            Math.Min(minHeight, height * 0.96f), height * 0.96f);
        float insetX = Math.Min(0.5f, w / (2 * width) + 0.02f);
        float insetY = Math.Min(0.5f, h / (2 * height) + 0.02f);
        float x = Math.Clamp(settings.RememberPosition ? settings.CenterX : 0.5f, insetX, 1 - insetX);
        float y = Math.Clamp(settings.RememberPosition ? settings.CenterY : 0.5f, insetY, 1 - insetY);
        return new(w, h, x, y);
    }
}

public sealed partial class EmbervaleLootMultipliersMod
{
    private static readonly JsonSerializerOptions AppearanceJson = new()
        { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };
    private static readonly string[] ScaleModes = ["Follow Kiln", "Custom"];
    private static readonly string[] ScalePresets = ["Compact (75%)", "Standard (100%)", "Large (125%)", "Extra Large (150%)"];
    private static readonly int[] PreferredScales = [75, 100, 125, 150];
    private static readonly string[] InterfaceScales = Enumerable.Range(0, 16).Select(index => $"{75 + index * 5}%").ToArray();
    private static readonly string[] TextScales = Enumerable.Range(0, 13).Select(index => $"{80 + index * 5}%").ToArray();
    private EditorAppearance _appearance = new();
    private string? _appearancePath;
    private string? _appearanceNotice;
    private bool _appearanceOpen;
    private bool _placeEditor;
    private (float Width, float Height) _editorViewport;
    private float _editorViewportScale;
    private EditorScale _editorScale;
    private float _editorFontFactor = 1;
    private UiCursor? _editorWindowCursor;
    private long _geometrySampleAt;
    private (float X, float Y, float Width, float Height) _lastEditorGeometry;
    private bool _skipGeometrySample;

    private void LoadEditorAppearance()
    {
        _appearancePath = Path.Combine(Config.Directory, "appearance", ModId + ".json");
        try
        {
            if (File.Exists(_appearancePath))
                _appearance = (JsonSerializer.Deserialize<EditorAppearance>(File.ReadAllText(_appearancePath), AppearanceJson) ?? new()).Normalized();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            _appearanceNotice = "Could not read local appearance. The editor is using its defaults.";
        }
    }

    private void SetEditorAppearance(EditorAppearance value)
    {
        _appearance = value.Normalized();
        SaveEditorAppearance();
    }

    private void SaveEditorAppearance()
    {
        if (_appearancePath is not { } path) return;
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(_appearance, AppearanceJson));
            File.Move(temporary, path, overwrite: true);
            _appearanceNotice = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _appearanceNotice = "Appearance previewed. The local preferences could not be saved.";
            try { File.Delete(temporary); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
        }
    }

    private void RestoreEditorAppearance()
    {
        SetEditorAppearance(new());
        _placeEditor = true;
        _skipGeometrySample = true;
    }

    private void CaptureEditorGeometry(UiCursor window, float width, float height)
    {
        if (width <= 0 || height <= 0 || window.WindowWidth <= 0 || window.WindowHeight <= 0) return;
        var rect = (window.WindowX, window.WindowY, window.WindowWidth, window.WindowHeight);
        long now = Environment.TickCount64;
        if (_lastEditorGeometry != rect)
        {
            _lastEditorGeometry = rect;
            _geometrySampleAt = now;
            return;
        }
        if (_skipGeometrySample && now - _geometrySampleAt < 650) return;
        _skipGeometrySample = false;
        if (now - _geometrySampleAt < 650) return;
        SaveRememberedGeometry(window, width, height);
    }

    private void SaveRememberedGeometry(UiCursor window, float width, float height)
    {
        static float Quantize(float raw) => MathF.Round(raw, 3);
        var updated = (_appearance with
        {
            Width = _appearance.RememberSize ? Quantize(window.WindowWidth / width) : _appearance.Width,
            Height = _appearance.RememberSize ? Quantize(window.WindowHeight / height) : _appearance.Height,
            CenterX = _appearance.RememberPosition ? Quantize((window.WindowX + window.WindowWidth / 2) / width) : _appearance.CenterX,
            CenterY = _appearance.RememberPosition ? Quantize((window.WindowY + window.WindowHeight / 2) / height) : _appearance.CenterY,
        }).Normalized();
        if (updated != _appearance) SetEditorAppearance(updated);
    }

    private void PlaceEditor(UiDraw ui, EditorScale scale)
    {
        var viewport = (ui.Width, ui.Height);
        if (viewport.Width <= 0 || viewport.Height <= 0) return;
        if (!_placeEditor && viewport == _editorViewport && Math.Abs(ui.Scale - _editorViewportScale) < 0.001f)
        {
            var window = ui.Cursor;
            float minWidth = Math.Min(395 * scale.Unit, viewport.Width * 0.94f);
            float minHeight = Math.Min(430 * scale.Unit, viewport.Height * 0.94f);
            if (window.WindowWidth + 1 >= minWidth && window.WindowHeight + 1 >= minHeight) return;
            _graphicalSettings?.Resize(Math.Max(minWidth, window.WindowWidth) / ui.Scale, Math.Max(minHeight, window.WindowHeight) / ui.Scale);
            return;
        }

        _placeEditor = false;
        _editorViewport = viewport;
        _editorViewportScale = ui.Scale;
        _skipGeometrySample = true;
        _geometrySampleAt = Environment.TickCount64;
        var fitted = EditorWindow.Fit(viewport.Width, viewport.Height, 395 * scale.Unit, 430 * scale.Unit, _appearance);
        _graphicalSettings?.Resize(fitted.Width / ui.Scale, fitted.Height / ui.Scale);
        _graphicalSettings?.MoveTo(fitted.X, fitted.Y);
    }

    private void DrawEditorAppearance(UiDraw ui)
    {
        EditorHeading(ui, "Appearance");
        EditorHelp(ui, "These preferences apply to this ELM window on this device.");
        int mode = _appearance.FollowKiln ? 0 : 1;
        if (DrawEditorCombo(ui, "Interface scale", ref mode, ScaleModes, local: true))
            SetEditorAppearance(_appearance with { FollowKiln = mode == 0 });
        if (!_appearance.FollowKiln)
        {
            int size = (_appearance.InterfacePercent - 75) / 5;
            if (DrawEditorCombo(ui, "Custom size", ref size, InterfaceScales, local: true))
                SetEditorAppearance(_appearance with { InterfacePercent = 75 + size * 5 });
            int preset = Array.IndexOf(PreferredScales, _appearance.InterfacePercent);
            if (DrawEditorCombo(ui, "Scale preset", ref preset, ScalePresets, local: true))
                SetEditorAppearance(_appearance with { InterfacePercent = PreferredScales[preset] });
            EditorHelp(ui, "Custom size replaces Kiln's interface percentage for ELM.");
        }
        int text = (_appearance.TextPercent - 80) / 5;
        if (DrawEditorCombo(ui, "Text size", ref text, TextScales, local: true))
            SetEditorAppearance(_appearance with { TextPercent = 80 + text * 5 });
        EditorHelp(ui, "Text size adjusts ELM text relative to Kiln's text preference.");
        bool sizeMemory = _appearance.RememberSize;
        if (ui.Checkbox("Remember window size", ref sizeMemory))
            SetEditorAppearance(_appearance with { RememberSize = sizeMemory });
        bool positionMemory = _appearance.RememberPosition;
        if (ui.Checkbox("Remember window position", ref positionMemory))
            SetEditorAppearance(_appearance with { RememberPosition = positionMemory });
        if (EditorAction(ui, "Restore appearance defaults")) RestoreEditorAppearance();
        if (_appearanceNotice is { } notice) EditorHelp(ui, notice);
    }
}
