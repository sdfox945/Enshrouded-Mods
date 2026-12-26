using System.Numerics;
using Kiln;

namespace EmbervaleProvisions;

internal sealed class GameSurface : Surface, RingSurface, IDisposable
{
    private UiDraw _ui = null!;
    private RenderDraw _draw = null!;
    private Viewport _port;
    private float _text;
    private uint? _art;
    private Box _area;
    public void NoticeArt(RenderFrameEvent frame)
    {
        if (_art is { } item && Ui.ItemImage(new ItemId(item)) is { } image)
            frame.Draw.ImageTrimmed(image, _area.X, _area.Y, _area.Right, _area.Bottom);
        _art = null;
    }
    private float Scale => _port.Scale;
    public void RingLayer(RenderFrameEvent frame, float zoom, int sector, int opacity)
    {
        _port = new(frame.Width, frame.Height, zoom);
        _draw = frame.Draw;
        try { Ring.Draw(this, sector, opacity); }
        finally { _draw = null!; }
    }

    public void Paint(UiDraw ui, Presentation view, Viewport port, long now)
    {
        _ui = ui;
        _text = view.Options.Text / 100f;
        _port = port;
        try { view.Draw(this, now); }
        finally { _ui = null!; }
    }

    public void Disk(Vector2 center, float radius, uint color)
    {
        var p = _port.Project(center);
        _draw.FillCircle(p.X, p.Y, radius * Scale, Color.FromRgba(color), 96);
    }
    public void Line(Vector2 a, Vector2 b, float width, uint color) =>
        _draw.Line(_port.Project(a), _port.Project(b), Color.FromRgba(color), width * Scale);
    public void Triangle(Vector2 a, Vector2 b, Vector2 c, uint color) =>
        _draw.FillTriangle(_port.Project(a), _port.Project(b), _port.Project(c), Color.FromRgba(color));

    public void Frame(Box bounds, uint color, float rounding, float stroke)
    {
        var b = _port.Project(bounds);
        _ui.DrawRect(UiLayer.Window, b.X, b.Y, b.Right, b.Bottom, Color.FromRgba(color), rounding * Scale, stroke * Scale);
    }

    public void Text(Box bounds, string value, float size, uint color, bool center, bool bold)
    {
        var b = _port.Project(bounds);
        using var font = _ui.Font(bold ? UiFont.GameBold : UiFont.Game);
        size = Math.Min(b.H * .92f, Math.Max(13, size * Scale * _text));
        var metrics = _ui.MeasureText(value, size);
        if (metrics.Width > b.W)
        {
            if (b.H >= Math.Max(24, Scale * 32) && value.Contains(' ') && bounds.H >= 40)
            {
                int split = value.LastIndexOf(' ', Math.Min(value.Length - 1, (int)(value.Length * b.W / metrics.Width)));
                if (split > 0)
                {
                    var half = bounds with { H = bounds.H / 2 };
                    Text(half, value[..split], size / Scale / _text, color, center, bold);
                    Text(half with { Y = half.Bottom }, value[(split + 1)..], size / Scale / _text, color, center, bold);
                    return;
                }
            }
            size = Math.Max(Math.Min(b.H * .9f, Math.Max(12, 14 * Scale)), size * b.W / metrics.Width);
            metrics = _ui.MeasureText(value, size);
            if (metrics.Width > b.W)
            {
                int length = Math.Clamp((int)(value.Length * b.W / metrics.Width) - 1, 0, value.Length);
                do
                {
                    if (length > 0 && char.IsHighSurrogate(value[length - 1])) length--;
                    string clipped = value[..length] + "…";
                    metrics = _ui.MeasureText(clipped, size);
                    if (metrics.Width <= b.W || length == 0) { value = clipped; break; }
                    length--;
                } while (true);
            }
        }
        _ui.DrawText(UiLayer.Window, center ? b.Center.X - metrics.Width / 2 : b.X, b.Center.Y - metrics.Height / 2,
            value, Color.FromRgba(color), size);
    }

    private UiImage? _favorite;
    private bool _loaded;
    public void Favorite(Box bounds)
    {
        if (!_loaded)
        {
            _loaded = true;
            using var resource = typeof(GameSurface).Assembly.GetManifestResourceStream("EmbervaleProvisions.Favorite.png");
            if (resource != null)
            {
                var png = new byte[resource.Length];
                resource.ReadExactly(png);
                _favorite = Ui.LoadImage(png);
            }
        }
        if (_favorite == null) { Text(bounds, "Fav", 14, Presentation.Light, true, true); return; }
        var b = _port.Project(bounds);
        _ui.SetCursor(b.X, b.Y);
        _ui.Image(_favorite, b.W, b.H);
    }
    public void Reset()
    {
        _art = null;
        _lastDraft = null;
        _visible = "";
    }
    public void Dispose() => _favorite?.Dispose();

    public void Counter(Box bounds, string value, float size, uint color)
    {
        var b = _port.Project(bounds);
        using var font = _ui.Font(UiFont.Game);
        size = Math.Min(b.H * .92f, Math.Max(13, size * Scale * _text));
        var metrics = _ui.MeasureText(value, size);
        _ui.DrawText(UiLayer.Window, b.Right - metrics.Width, b.Center.Y - metrics.Height / 2, value, Color.FromRgba(color), size);
    }

    // This single-line API ignores height. Set the actual font and symmetric
    // frame padding so ImGui lays out the text, caret, selection and mouse hits together.
    public static bool EditName(UiDraw ui, Viewport port, Presentation m, bool focus)
    {
        var metrics = NameMetrics.For(Presentation.Field, port, m.Options.Text, ui.Scale);
        var b = metrics.Inner;
        using var font = ui.Font(UiFont.Game);
        using var scale = ui.FontSize(metrics.FontUnits);
        float height = ui.MeasureText("Mg").Height;
        float pad = metrics.PaddingY(height);
        using var padding = ui.PushVar(UiStyleVar.FramePadding, metrics.PaddingX, pad);
        using var ink = ui.PushColor(UiColorSlot.Text, Color.FromRgba(Presentation.White));
        using var selection = ui.PushColor(UiColorSlot.TextSelectedBg, Color.FromRgba(0xa26d38dc));
        using var idle = ui.PushColor(UiColorSlot.FrameBg, Color.FromRgba(0x0d1120ff));
        using var active = ui.PushColor(UiColorSlot.FrameBgActive, Color.FromRgba(0x121729ff));
        using var hover = ui.PushColor(UiColorSlot.FrameBgHovered, Color.FromRgba(0x161c30ff));
        ui.SetCursor(b.X, b.Y);
        if (focus) ui.FocusKeyboardHere();
        bool submitted = ui.TextField("##provisionsName", ref m.Name, 128, UiTextFieldFlags.EnterReturns, b.W);
        if (m.Name.Length == 0)
            ui.DrawText(UiLayer.Window, b.X + metrics.PaddingX + 3 * port.Scale, b.Y + pad, "Enter a meal name", Color.FromRgba(Presentation.Muted), height);
        return submitted;
    }

    private string? _lastDraft;
    private string _visible = "";
    private float _advance, _lastSize, _lastWidth;
    public void Draft(Box bounds, string value, float size, bool caret)
    {
        using var font = _ui.Font(UiFont.Game);
        var b = _port.Project(bounds.Inset(4));
        size = Math.Min(b.H * .92f, Math.Max(13, size * Scale * _text));
        float start = b.X + 10 * Scale, y = b.Center.Y - size * .5f, available = b.W - 20 * Scale;
        if (_lastDraft != value || _lastSize != size || _lastWidth != available)
        {
            _lastDraft = value; _lastSize = size; _lastWidth = available;
            _visible = value;
            _advance = _ui.MeasureText(_visible, size).Width;
            // Keep the editing end visible without splitting a grapheme or altering the draft.
            while (_advance > available && _visible.Length > 0)
            {
                _visible = _visible[System.Globalization.StringInfo.GetNextTextElementLength(_visible)..];
                _advance = _ui.MeasureText(_visible, size).Width;
            }
        }
        if (_visible.Length > 0) _ui.DrawText(UiLayer.Window, start, y, _visible, Color.FromRgba(Presentation.White), size);
        if (caret)
        {
            float x = start + _advance;
            _ui.DrawRect(UiLayer.Window, x, y, x + Math.Max(1, Scale * 1.3f), y + size, Color.FromRgba(Presentation.Light));
        }
    }

    public void Notify(UiDraw ui, string message, DisplayOptions options, uint? item, Panel? page)
    {
        if (message.Length == 0) return;
        using var font = ui.Font(UiFont.Game);
        float unit = Math.Min(ui.Width / 1600f, ui.Height / 900f) * options.Global * options.Notice / 10000f;
        float size = Math.Max(14, 19 * unit);
        float limit = ui.Width * .77f;
        float width = ui.MeasureText(message, size).Width;
        string second = "";
        if (width > limit)
        {
            int split = message.LastIndexOf(' ', Math.Clamp((int)(message.Length * limit / width), 1, message.Length - 1));
            if (split > 0) { second = message[(split + 1)..]; message = message[..split]; }
            width = Math.Max(ui.MeasureText(message, size).Width, ui.MeasureText(second, size).Width);
            if (width > limit) { size *= limit / width; width = limit; }
        }
        float h = size * (second.Length > 0 ? 2.9f : 1.9f);
        float x = (ui.Width - width) / 2, y = ui.Height * .012f;
        if (page is Panel.Bag or Panel.Meals && y + h > ui.Height * .052f)
        {
            // Keep the header's right hand ornament as the only covered area.
            var port = new Viewport(ui.Width, ui.Height, options.Zoom(page.Value));
            var region = port.Project(new Box(837, 47, 590, 77));
            float fit = Math.Min(1, Math.Min(region.W / (width + size * 2), region.H / h));
            size *= fit; h *= fit; width *= fit;
            x = region.Center.X - width / 2; y = region.Center.Y - h / 2;
        }
        if (page == null && item != null)
        {
            _art = item;
            _area = new(x - size - h - 3, y, h, h);
        }
        ui.DrawRect(UiLayer.Foreground, x - size, y, x + width + size, y + h, Color.FromRgba(0x121422f3), size * .4f);
        ui.DrawRect(UiLayer.Foreground, x - size, y, x + width + size, y + h, Color.FromRgba(Presentation.Gold), size * .4f, 1);
        ui.DrawText(UiLayer.Foreground, x, y + size * .3f, message, Color.FromRgba(Presentation.White), size);
        if (second.Length > 0) ui.DrawText(UiLayer.Foreground, x, y + size * 1.43f, second, Color.FromRgba(Presentation.Light), size);
    }

    public void Icon(Box bounds, uint item)
    {
        var b = _port.Project(bounds);
        _ui.SetCursor(b.X, b.Y);
        // Kiln owns and caches these images, including the installed item definitions.
        uint id = item switch
        {
            Presentation.BagArt => EmbervaleProvisionsMod.BagItem.Value,
            Presentation.EmptyArt => EmbervaleProvisionsMod.Silhouette.Value,
            _ => item
        };
        _ui.ItemIconTrimmed(new ItemId(id), Math.Min(b.W, b.H));
    }
}
