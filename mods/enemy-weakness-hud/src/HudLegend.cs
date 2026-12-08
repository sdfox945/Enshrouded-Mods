using Kiln;

namespace EnemyWeaknessHud;

internal sealed class HudLegend : IDisposable
{
    private const string Title = "Enemy HUD Legend";
    private const string ImagePath = "assets/enemy-hud-legend.png";

    private readonly byte[]? _imageBytes;
    private readonly MenuEntry? _menu;
    private readonly UiScreen _screen;
    private UiImage? _image;

    internal HudLegend(ModFiles files)
    {
        if (files.Exists(ImagePath))
            _imageBytes = files.ReadAllBytes(ImagePath);

        _screen = Ui.Screen(Title, Draw, new UiScreenOptions { Width = 1320, Height = 830, TitleBar = false });
        _menu = Ui.Menus.Add(MenuLocation.PauseMenu, Title, _screen.Open);
    }

    internal bool HasImage => _imageBytes is not null;

    private void Draw(UiDraw ui)
    {
        if (_image is null && _imageBytes is not null)
            _image = Ui.LoadImage(_imageBytes);

        if (_image is { Width: > 0, Height: > 0 } image)
        {
            var area = ui.Cursor;
            float scale = Math.Min(area.AvailWidth / image.Width, (area.AvailHeight - 2 * area.LineHeight) / image.Height);
            if (scale > 0)
            {
                float width = image.Width * scale;
                ui.SetCursor(area.X + (area.AvailWidth - width) / 2, area.Y);
                ui.Image(image, width, image.Height * scale);
            }
        }
        else
        {
            ui.Text(Title);
            ui.TextWrapped("Damage types\nBlade · Cutting    Arrow · Piercing    Hammer · Blunt    Fang and drop · Poison\n" +
                "Flame · Fire    Snowflake · Ice    Curling mist · Shroud    Bolt · Shock");
            ui.TextWrapped("Effect markers\nUp triangle · Weakness    Down triangle · Resistance    Cross · Immunity    Dash · Neutral");
            ui.TextWrapped("Red bar · Health    Pale bar · Stun buildup    Crosshair beside the bar · Locked target");
        }

        if (ui.Button("Close"))
            ui.CloseScreen();
        ui.DefaultFocus();
    }

    public void Dispose()
    {
        _menu?.Dispose();
        _screen.Dispose();
        _image?.Dispose();
    }
}
