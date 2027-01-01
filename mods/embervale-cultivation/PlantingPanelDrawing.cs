using System.Numerics;
using Kiln;

namespace EmbervaleCultivation;

internal interface IPlantingPanelCanvas
{
    float Measure(string text, float size);
    void Text(float x, float y, string text, float size, Color color, bool heading = false);
    void Line(float x, float y, float x2, float y2, Color color, float stroke);
    void Rect(float x, float y, float width, float height, Color color, float radius);
    void Circle(float x, float y, float r, Color color, float stroke);
    void Polygon(ReadOnlySpan<Vector2> points, Color color);
}

internal static class PlantingPanelDrawing
{
    private const float Width = 568;
    private const float Pad = 22;
    private const float Body = Width - Pad * 2;
    private const float Row = 24;
    private const float PreviewShortcutPadding = 6;
    private static readonly Color Fill = new(27, 21, 16, 243);
    private static readonly Color Track = new(63, 43, 27, 255);
    private static readonly Color Brass = new(169, 133, 80, 255);
    private static readonly Color Ivory = new(255, 240, 207, 255);
    private static readonly Color Parchment = new(220, 203, 170, 255);
    private static readonly Color Gold = new(215, 173, 104, 255);
    private static readonly Color Mint = new(143, 230, 154, 255);
    private static readonly Color Amber = new(242, 186, 85, 255);
    private static readonly Color Coral = new(239, 130, 116, 255);
    private static readonly Color Blue = new(141, 201, 230, 255);
    private static readonly Color Key = new(244, 228, 196, 255);
    private static readonly Color KeyInk = new(48, 37, 27, 255);
    private static readonly Color MutedKey = new(174, 158, 134, 255);
    private static readonly Color Muted = new(178, 161, 138, 255);

    internal static float Scale(float width, float height) => Math.Min(2.4f, Math.Min(width / 960, height / 1080));
    internal static float Bottom(float height) => .81f * height;

    internal static void Draw<T>(T canvas, PlantingPanel panel, float width, float height) where T : IPlantingPanelCanvas
    {
        float scale = Scale(width, height);
        if (scale <= 0)
            return;
        float left = (width - Width * scale) / 2;
        var measure = new Surface<T>(canvas, left, 0, scale);
        float footerWidth = panel.Active && panel.Labels.Length > 0 ? Body - 158 : Body;
        int labelRows = DrawLabels(measure, panel.Labels, Pad, 0, footerWidth, render: false);
        float heightUnits = panel.Active
            ? 112 + Math.Max(0, labelRows - 1) * Row
            : 104 + labelRows * Row + (panel.Shortcuts.Length > 2 ? 29 : 0) + PreviewShortcutPadding;
        if (panel.Note is not null)
            heightUnits += 22;
        var d = new Surface<T>(canvas, left, Bottom(height) - heightUnits * scale, scale);
        Frame(d, heightUnits);

        PanelIcon icon = panel.Status.Kind switch
        {
            PlantingPanelKind.Planting => PanelIcon.Sprout,
            PlantingPanelKind.Recovery => PanelIcon.Retry,
            PlantingPanelKind.Verifying => PanelIcon.Hourglass,
            PlantingPanelKind.Pinned => PanelIcon.Pin,
            _ => PanelIcon.None
        };
        var accent = icon switch
        {
            PanelIcon.Sprout => Mint, PanelIcon.Retry or PanelIcon.Hourglass => Amber,
            PanelIcon.Pin => Blue, _ => Gold
        };
        float start = Pad;
        if (icon != PanelIcon.None)
        {
            Icon(d, icon, Pad + 9, 25, accent, 1.25f);
            start += 27;
        }
        float accentWidth = d.Measure(panel.Highlight, 22);
        float accentX = Width - Pad - accentWidth;
        d.Fit(start, 25, panel.Title, 21,
            accentX - start - 22, Ivory, heading: true);
        d.Line(accentX - 12, 16, accentX - 12, 34, Brass, 1);
        d.Text(accentX, 25, panel.Highlight, 22, panel.Active ? icon == PanelIcon.Retry ? Amber : Mint : Gold);

        float noteY;
        if (panel.Active)
        {
            float length = Body * panel.Progress;
            d.Rect(Pad, 44, Body, 8, Brass, 4);
            d.Rect(Pad + 1, 45, Body - 2, 6, Track, 3);
            if (length > 2)
            {
                var fill = icon == PanelIcon.Retry ? Amber : Mint;
                d.Rect(Pad + 1, 45, length - 2, 6, fill, 3);
                Diamond(d, Pad + length - 1, 48, 5, Ivory, fill);
            }
            Metadata(d, panel, 67);
            DrawLabels(d, panel.Labels, Pad, 91, footerWidth, render: true);
            Shortcut(d, Width - Pad - 156, 91, 156, panel.Shortcuts[0]);
            noteY = heightUnits - 15;
        }
        else
        {
            Metadata(d, panel, 49);
            d.Line(Pad, 66, Width - Pad, 66, Brass, 1);
            Diamond(d, Width / 2, 66, 4, Brass, Fill);
            DrawLabels(d, panel.Labels, Pad, 83, Body, render: true);
            noteY = 74 + labelRows * Row + 7;
            float shortcuts = 78 + labelRows * Row + (panel.Note is null ? 0 : 22) + PreviewShortcutPadding;
            for (int i = 0; i < panel.Shortcuts.Length; i++)
                Shortcut(d, Pad + i % 2 * (Body / 2 + 9), shortcuts + i / 2 * 29,
                    Body / 2 - 12, panel.Shortcuts[i]);
        }
        if (panel.Note is { } note)
        {
            float size = d.FitSize(note, 14, Body);
            d.Text((Width - d.Measure(note, size)) / 2, noteY, note, size, Amber);
        }
    }

    private static void Metadata<T>(Surface<T> d, PlantingPanel panel, float y) where T : IPlantingPanelCanvas
    {
        if (panel.Status.SpacingKnown)
        {
            d.Fit(Pad, y, panel.Dimensions, 16, 179, Parchment);
            d.Line(207, y - 7, 207, y + 7, Brass, 1);
            d.Fit(221, y, panel.Spacing, 16, 214, Parchment);
        }
        float x = Width - Pad - d.Measure(panel.Delay, 17);
        d.Line(x - 35, y - 7, x - 35, y + 7, Brass, 1);
        Icon(d, PanelIcon.Stopwatch, x - 17, y, Gold, 1);
        d.Text(x, y, panel.Delay, 17, Gold);
    }

    private static int DrawLabels<T>(Surface<T> d, PanelLabel[] labels, float start, float y, float width, bool render)
        where T : IPlantingPanelCanvas
    {
        int rows = 0;
        float x = start;
        foreach (var label in labels)
        {
            float iconPad = label.Icon == PanelIcon.None ? 0 : 20;
            float nearWidth = label.NearLimit is { } near ? d.Measure(near, 13) + 5 : 0;
            float size = d.FitSize(label.Text, 15, width - iconPad - nearWidth);
            float textWidth = d.Measure(label.Text, size);
            float itemWidth = iconPad + textWidth + nearWidth;
            if (x > start && x - start + itemWidth + 19 > width)
            {
                x = start;
                y += Row;
                rows++;
            }
            if (x > start)
            {
                if (render)
                    d.Line(x + 8, y - 6, x + 8, y + 6, Brass, 1);
                x += 19;
            }
            if (render)
            {
                var color = Tone(label.Tone);
                if (label.Icon != PanelIcon.None)
                    Icon(d, label.Icon, x + 7, y, color, .8f);
                d.Text(x + iconPad, y, label.Text, size, label.Icon == PanelIcon.Lock ? Ivory : color);
                if (label.NearLimit is { } limit)
                    d.Text(x + iconPad + textWidth + 5, y, limit, 13, Amber);
            }
            x += itemWidth;
        }
        return labels.Length == 0 ? 0 : rows + 1;
    }

    private static void Shortcut<T>(Surface<T> d, float x, float y, float width, PanelShortcut shortcut)
        where T : IPlantingPanelCanvas
    {
        float keyWidth = d.Measure(shortcut.Keys, 14) + 16;
        d.Rect(x, y - 11, keyWidth, 22, shortcut.Enabled ? Key : MutedKey, 4);
        d.Text(x + 8, y, shortcut.Keys, 14, KeyInk);
        d.Fit(x + keyWidth + 9, y, shortcut.Action, 15, width - keyWidth - 9,
            shortcut.Enabled ? Tone(shortcut.Tone) : Muted);
    }

    private static Color Tone(PanelTone tone) => tone switch
    {
        PanelTone.Parchment => Parchment, PanelTone.Gold => Gold, PanelTone.Mint => Mint,
        PanelTone.Amber => Amber, PanelTone.Coral => Coral, PanelTone.Blue => Blue, _ => Ivory
    };

    private static void Frame<T>(Surface<T> d, float h) where T : IPlantingPanelCanvas
    {
        const float c = 10;
        Span<Vector2> points = stackalloc Vector2[]
        {
            new(c, 0), new(Width - c, 0), new(Width, c), new(Width, h - c),
            new(Width - c, h), new(c, h), new(0, h - c), new(0, c)
        };
        // Surface scales polygons in place. Draw the clipped edge before scaling the fill.
        Span<Vector2> outline = stackalloc Vector2[8];
        points.CopyTo(outline);
        d.Polygon(points, Fill);
        for (int i = 0; i < outline.Length; i++)
        {
            var a = outline[i];
            var b = outline[(i + 1) % outline.Length];
            d.Line(a.X, a.Y, b.X, b.Y, Brass, 1.2f);
        }
        Diamond(d, Width / 2, 0, 4.8f, Brass, Fill);
        Diamond(d, Width / 2, h, 4.8f, Brass, Fill);
    }

    private static void Diamond<T>(Surface<T> d, float x, float y, float r, Color edge, Color fill) where T : IPlantingPanelCanvas
    {
        d.Polygon(stackalloc Vector2[] { new(x, y-r), new(x+r, y), new(x, y+r), new(x-r, y) }, edge);
        r -= 1.25f;
        d.Polygon(stackalloc Vector2[] { new(x, y-r), new(x+r, y), new(x, y+r), new(x-r, y) }, fill);
    }

    private static void Icon<T>(Surface<T> d, PanelIcon icon, float x, float y, Color color, float size)
        where T : IPlantingPanelCanvas
    {
        var mark = new Surface<T>(d.Canvas, d.X(x), d.Y(y), d.Scale * size);
        switch (icon)
        {
            case PanelIcon.Ready:
                mark.Circle(0, 0, 6, color, 2); break;
            case PanelIcon.Cross:
                mark.Line(-5, -5, 5, 5, color, 2); mark.Line(5, -5, -5, 5, color, 2); break;
            case PanelIcon.Tick:
                mark.Line(-7, 0, -2, 5, color, 2); mark.Line(-2, 5, 7, -5, color, 2); break;
            case PanelIcon.Stopwatch:
            case PanelIcon.Aim:
                mark.Circle(0, 0, 7, color, 1.7f);
                mark.Line(0, -11, 0, icon == PanelIcon.Aim ? -5 : -8, color, 1.6f);
                if (icon == PanelIcon.Stopwatch)
                {
                    mark.Line(-2.5f, -11, 2.5f, -11, color, 1.5f);
                    mark.Line(0, 0, 3, -4, color, 1.6f);
                }
                else
                {
                    mark.Line(0, 5, 0, 11, color, 1.6f);
                    mark.Line(-11, 0, -5, 0, color, 1.6f);
                    mark.Line(5, 0, 11, 0, color, 1.6f);
                }
                break;
            case PanelIcon.Lock:
                mark.Circle(0, -3, 4, color, 1.6f);
                mark.Rect(-6, -1, 12, 9, color, 1.7f);
                mark.Line(0, 2, 0, 5, Fill, 1.5f);
                break;
            case PanelIcon.Sprout:
                mark.Line(0, 8, 0, -1, color, 1.8f);
                mark.Polygon(stackalloc Vector2[] {new(-10,-7),new(-3,-6),new(0,1),new(-7,-1)}, color);
                mark.Polygon(stackalloc Vector2[] {new(3,-6),new(10,-8),new(7,-1),new(0,2)}, color);
                break;
            case PanelIcon.Pin:
                mark.Polygon(stackalloc Vector2[] {new(-6,-1),new(6,-1),new(0,9)}, color);
                mark.Circle(0, -2, 5, color, 2.8f);
                break;
            case PanelIcon.Hourglass:
                mark.Line(-7, -8, 7, -8, color, 1.8f);
                mark.Line(-7, 8, 7, 8, color, 1.8f);
                mark.Polygon(stackalloc Vector2[] {new(-5,-6),new(5,-6),new(0,-1)}, color);
                mark.Polygon(stackalloc Vector2[] {new(0,1),new(5,6),new(-5,6)}, color);
                break;
            case PanelIcon.Retry:
                for (int j = 0; j < 13; j++)
                {
                    float a = j * .43f, b = (j + 1) * .43f;
                    mark.Line(7 * MathF.Cos(a), 7 * MathF.Sin(a), 7 * MathF.Cos(b), 7 * MathF.Sin(b), color, 1.7f);
                }
                mark.Polygon(stackalloc Vector2[] {new(2,-4),new(8,-9),new(8,-3)}, color);
                break;
        }
    }

    private readonly record struct Surface<T>(T Canvas, float Left, float Top, float Scale) where T : IPlantingPanelCanvas
    {
        internal float X(float x) => Left + x * Scale;
        internal float Y(float y) => Top + y * Scale;
        internal float Measure(string text, float size) => Canvas.Measure(text, size * Scale) / Scale;
        internal float FitSize(string text, float size, float width) =>
            size * Math.Min(1, Math.Max(1, width) / Math.Max(1, Measure(text, size)));
        internal void Fit(float x, float y, string text, float size, float width, Color color, bool heading = false) =>
            Text(x, y, text, FitSize(text, size, heading ? width / 1.12f : width), color, heading);
        internal void Text(float x, float y, string text, float size, Color color, bool heading = false) =>
            Canvas.Text(X(x), Y(y), text, size * Scale, color, heading);
        internal void Line(float x, float y, float x2, float y2, Color color, float stroke) =>
            Canvas.Line(X(x), Y(y), X(x2), Y(y2), color, stroke * Scale);
        internal void Rect(float x, float y, float w, float h, Color color, float r) =>
            Canvas.Rect(X(x), Y(y), w * Scale, h * Scale, color, r * Scale);
        internal void Circle(float x, float y, float r, Color color, float stroke) =>
            Canvas.Circle(X(x), Y(y), r * Scale, color, stroke * Scale);
        internal void Polygon(Span<Vector2> points, Color color)
        {
            for (int i = 0; i < points.Length; i++)
                points[i] = new(X(points[i].X), Y(points[i].Y));
            Canvas.Polygon(points, color);
        }
    }
}
