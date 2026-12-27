using Kiln;

namespace EnemyWeaknessHud;

internal sealed class HudLegend : IDisposable
{
    private const string Title = "Enemy HUD Legend";
    private static readonly Color IconColor = new(245, 241, 231);
#pragma warning disable KILNX033 // Tint artwork in the legend using Kiln's game-look drawing API.
    private static readonly UiNineSliceOptions IconStretch = new() { Stretch = true };
#pragma warning restore KILNX033

    private readonly byte[]? _legacyBytes;
    private readonly byte[]? _effectBytes;
    private readonly byte[]? _typeBytes;
    private readonly MenuEntry? _menu;
    private readonly UiScreen _screen;
    private readonly ModConfig<ClientSettings> _config;
    private UiImage? _legacy;
    private UiImage? _effect;
    private UiImage? _type;

    internal HudLegend(ModFiles files, ModConfig<ClientSettings> config)
    {
        _config = config;
        _legacyBytes = ReadImage("assets/enemy-hud-legend.png");
        _effectBytes = ReadImage("assets/legend-effect.png");
        _typeBytes = ReadImage("assets/legend-damage-type.png");

#pragma warning disable KILN150 // Keep the player's chosen look. Draw fits the image to the available layout area.
        _screen = Ui.Screen(Title, Draw, new UiScreenOptions { Width = 1320, Height = 830, TitleBar = false });
#pragma warning restore KILN150
        _menu = Ui.Menus.Add(MenuLocation.PauseMenu, Title, _screen.Open);

        byte[]? ReadImage(string path) => files.Exists(path) ? files.ReadAllBytes(path) : null;
    }

    internal bool HasImage => _legacyBytes is not null || _effectBytes is not null || _typeBytes is not null;

    private void Draw(UiDraw ui)
    {
        var settings = _config.Value.DamageReadings;
        bool typeColors = settings.ColorCode && settings.ColorByDamageType;
        _legacy ??= LoadImage(_legacyBytes);
        UiImage? current = typeColors
            ? _type ??= LoadImage(_typeBytes)
            : settings.UseGameDamageIcons
                ? _effect ??= LoadImage(_effectBytes)
                : _legacy;
        if (current is { Width: > 0, Height: > 0 } && _legacy is { Width: > 0, Height: > 0 })
            DrawImage(ui, current, settings.UseGameDamageIcons, typeColors);
        else if (_legacy is { Width: > 0, Height: > 0 })
            DrawImage(ui, _legacy);
        else
            DrawTextFallback(ui);

        if (ui.Button("Close"))
            ui.CloseScreen();
        ui.DefaultFocus();
    }

    private static UiImage? LoadImage(byte[]? bytes) => bytes is null ? null : Ui.LoadImage(bytes);

    // The two templates share a 1280 x 744 grid with the original legend's icon cells.
    private void DrawImage(UiDraw ui, UiImage image, bool gameIcons = false, bool typeColors = false)
    {
        var area = ui.Cursor;
        float scale = Math.Min(area.AvailWidth / image.Width, (area.AvailHeight - 3 * area.LineHeight) / image.Height);
        if (scale <= 0)
        {
            DrawTextFallback(ui);
            return;
        }

        float width = image.Width * scale;
        ui.SetCursor(area.X + (area.AvailWidth - width) / 2, area.Y);
        var origin = ui.Cursor;
        ui.Image(image, width, image.Height * scale);
        if (image == _legacy)
            return;

        var below = ui.Cursor;
        for (int type = 0; type < DamageIcons.Names.Length; type++)
        {
            float x = 88 + 319 * (type % 2);
            float y = 301 + 81 * (type / 2);
            DrawIcon(type, x, y, 41);
        }
        if (typeColors)
        {
            const int fire = 4;
            for (int row = 0; row < 4; row++)
                DrawIcon(fire, 756, 298 + 81 * row, 35);
        }
        ui.SetCursor(area.X, below.Y);

        void DrawIcon(int type, float x, float y, float size)
        {
            if (gameIcons && DamageIcons.GameImage(type) is { Width: > 0, Height: > 0 } icon)
            {
                float imageScale = size * scale / Math.Max(icon.Width, icon.Height);
                float halfWidth = icon.Width * imageScale / 2;
                float halfHeight = icon.Height * imageScale / 2;
                float centerX = origin.ScreenX + x * scale;
                float centerY = origin.ScreenY + y * scale;
                Color tint = typeColors ? DamageIcons.TypeColor(type) : IconColor;
#pragma warning disable KILNX033 // The classic image supplies a fallback when game artwork is unavailable.
                if (ui.NineSliceImage(icon, centerX - halfWidth, centerY - halfHeight,
                    centerX + halfWidth, centerY + halfHeight, IconStretch, tint))
                    return;
#pragma warning restore KILNX033
                ui.SetCursor(origin.X + x * scale - halfWidth, origin.Y + y * scale - halfHeight);
                ui.Image(icon, halfWidth * 2, halfHeight * 2);
                return;
            }

            const float cellSize = 43;
            float legacyX = 88 + 319 * (type % 2) - cellSize / 2;
            float legacyY = 301 + 81 * (type / 2) - cellSize / 2;
            ui.SetCursor(origin.X + (x - size / 2) * scale, origin.Y + (y - size / 2) * scale);
            ui.ImagePart(_legacy!, size * scale, size * scale,
                legacyX / 1280, legacyY / 744, (legacyX + cellSize) / 1280, (legacyY + cellSize) / 744);
        }
    }

    private static void DrawTextFallback(UiDraw ui)
    {
        ui.Text(Title);
        ui.TextWrapped("Damage types\n" + string.Join(", ", DamageIcons.Names));
        ui.TextWrapped("Up triangle · Weakness    Down triangle · Resistance    Cross · Immunity    Dash · Neutral");
        ui.TextWrapped("Red bar · Health    Pale bar · Stun buildup    Crosshair beside the bar · Locked target");
    }

    public void Dispose()
    {
        _menu?.Dispose();
        _screen.Dispose();
        _legacy?.Dispose();
        _effect?.Dispose();
        _type?.Dispose();
    }
}
