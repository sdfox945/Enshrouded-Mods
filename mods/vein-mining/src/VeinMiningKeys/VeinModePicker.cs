using Kiln;

namespace VeinMining;

public enum VeinModePickerPosition
{
    BelowCrosshair,
    TopLeft,
    TopCenter,
    TopRight,
    CenterLeft,
    CenterRight,
    BottomLeft,
    BottomCenter,
    BottomRight,
}

internal sealed record VeinModePicker(string[] Labels, int SelectedIndex)
{
    internal sealed record Appearance(VeinModePickerPosition Position, int SizePercent);

    private static readonly Color Background = new(19, 22, 28, 236);
    private static readonly Color Border = new(188, 166, 127, 145);
    private static readonly Color SelectedBackground = new(236, 201, 133);
    private static readonly Color SelectedText = new(34, 26, 18);
    private static readonly Color LabelText = new(240, 237, 229);

    public void Draw(RenderFrameEvent frame, Appearance appearance)
    {
        if (frame.Width <= 0 || frame.Height <= 0 || frame.Scale <= 0)
            return;

        var draw = frame.PlayHud;
        float scale = frame.Scale * (appearance.SizePercent / 100f);
        float margin = MathF.Min(24 * frame.Scale, MathF.Min(frame.Width, frame.Height) * 0.05f);
        Span<float> labelWidths = stackalloc float[Labels.Length];
        float panelWidth = 8 * scale;
        float textHeight = 18 * scale;
        for (int i = 0; i < Labels.Length; i++)
        {
            var (width, height) = draw.MeasureText(Labels[i], 18 * scale);
            labelWidths[i] = width + 22 * scale;
            panelWidth += labelWidths[i];
            textHeight = MathF.Max(textHeight, height);
        }

        float panelHeight = textHeight + 18 * scale;
        float availableWidth = frame.Width - 2 * margin;
        float availableHeight = frame.Height - 2 * margin;
        float fit = MathF.Min(1, MathF.Min(availableWidth / panelWidth, availableHeight / panelHeight));
        scale *= fit;
        panelWidth = MathF.Min(availableWidth, panelWidth * fit);
        panelHeight = MathF.Min(availableHeight, panelHeight * fit);

        float centerX = (frame.Width - panelWidth) * 0.5f;
        float centerY = (frame.Height - panelHeight) * 0.5f;
        float right = frame.Width - margin - panelWidth;
        float bottom = frame.Height - margin - panelHeight;
        var (x, y) = appearance.Position switch
        {
            VeinModePickerPosition.TopLeft => (margin, margin),
            VeinModePickerPosition.TopCenter => (centerX, margin + 48 * frame.Scale),
            VeinModePickerPosition.TopRight => (right, margin),
            VeinModePickerPosition.CenterLeft => (margin, centerY),
            VeinModePickerPosition.CenterRight => (right, centerY),
            VeinModePickerPosition.BottomLeft => (margin, bottom),
            VeinModePickerPosition.BottomCenter => (centerX, bottom - 74 * frame.Scale),
            VeinModePickerPosition.BottomRight => (right, bottom),
            _ => (centerX, frame.Height * 0.5f + 54 * frame.Scale),
        };
        y = Math.Clamp(y, margin, MathF.Max(margin, bottom));

        float radius = 7 * scale;
        draw.FillRect(x, y, x + panelWidth, y + panelHeight, Background, radius);
        draw.Rect(x, y, x + panelWidth, y + panelHeight, Border, MathF.Max(1, scale), radius);

        float cellX = x + 4 * scale;
        for (int i = 0; i < Labels.Length; i++)
        {
            float width = labelWidths[i] * fit;
            bool selected = i == SelectedIndex;
            if (selected)
                draw.FillRect(cellX, y + 4 * scale, cellX + width, y + panelHeight - 4 * scale,
                    SelectedBackground, 4 * scale);
            draw.Text(cellX + width * 0.5f, y + panelHeight * 0.5f, Labels[i], selected ? SelectedText : LabelText,
                18 * scale, TextAlign.Center, TextStyle.Plain, middle: true);
            cellX += width;
        }
    }
}
