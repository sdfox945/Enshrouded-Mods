using System.Globalization;
using System.Numerics;
using System.Security;
using System.Text;
using EmbervaleCultivation;
using Kiln;

internal static class PanelChecks
{
    internal static void Run(Action<bool, string> check, string? output)
    {
        var grid = new GridSettings(8, 12, 6, 6);
        var preview = new PlantingPanelStatus(PlantingPanelKind.Preview, grid, true, 180, 300, 0, 96,
            false, false, false, true, false, 0);
        var active = preview with { Kind = PlantingPanelKind.Planting, Confirmed = 58, ScrollHeld = true, JumpDodgeHeld = true };
        var recover = active with { Kind = PlantingPanelKind.Recovery, Confirmed = 94, RetryDelay = 360,
            ScrollHeld = false, JumpDodgeHeld = false };
        var wait = recover with { Kind = PlantingPanelKind.Verifying, Confirmed = 93, MoveCloser = true };
        var pin = preview with { Kind = PlantingPanelKind.Pinned };
        var full = PlantingPanel.Create(preview, [new("96 ready", PanelTone.Mint, PanelIcon.Ready),
            new("8,656 selected", PanelTone.Ivory)], null, 96, 8656);
        var partial = PlantingPanel.Create(preview, [new("86 ready", PanelTone.Mint, PanelIcon.Ready, "(6 near limit)"),
            new("10 too far", PanelTone.Coral, PanelIcon.Cross), new("8,656 selected", PanelTone.Ivory)], null, 86, 8656);
        var held = PlantingPanel.Create(active, [], null, seedling: "Beet Seedling");
        var spark = PlantingPanel.Create(active with { JumpDodgeHeld = false }, [], null);
        var retry = PlantingPanel.Create(recover, [], null);
        var pinned = PlantingPanel.Create(pin, [new("93 planted", PanelTone.Blue, PanelIcon.Tick),
            new("3 ready", PanelTone.Mint, PanelIcon.Ready), new("8,563 selected", PanelTone.Ivory)], null, 3, 8563);
        var invalid = PlantingPanel.Create(preview with { Kind = PlantingPanelKind.Unavailable, CanConfirm = false },
            [new("Aim at suitable soil", PanelTone.Amber, PanelIcon.Aim)], null);
        var verifying = PlantingPanel.Create(wait, [], null);
        var lowStock = PlantingPanel.Create(preview, [new("96 ready", PanelTone.Mint, PanelIcon.Ready),
            new("42 available", PanelTone.Amber)], null, 96, 42);
        var longWarning = PlantingPanel.Create(pin with { Review = true }, [
            new("24 planted", PanelTone.Blue, PanelIcon.Tick), new("12 ready", PanelTone.Mint, PanelIcon.Ready),
            new("21 near crops", PanelTone.Coral, PanelIcon.Cross), new("19 different soil", PanelTone.Coral, PanelIcon.Cross),
            new("20 awaiting verification", PanelTone.Amber, PanelIcon.Hourglass)],
            "Some pinned spots still need verification. Check your original seedling stack and try again.", 12, 67);
        PlantingPanel[] panels = [full, partial, held, spark, retry, pinned, invalid, verifying, lowStock, longWarning];
        check(full.Highlight == "96 total" && full.Dimensions == "16.50 m × 10.50 m" && full.Spacing == "1.50 m spacing",
            "Original planted-center dimensions and total capacity.");
        check(PlantingPanel.Create(preview with { Grid = grid with { RowSpacing = 7 } }, [], null).Spacing == "1.50 × 1.75 m spacing",
            "Unequal spacing is expressed once along each axis.");
        check(full.Delay == "180 ms" && retry.Delay == "180 ms" && retry.Labels[0].Text == "Retry delay 360 ms",
            "Configured delay and effective retry delay stay distinct.");
        check(partial.Labels[0].NearLimit == "(6 near limit)" && partial.Shortcuts[^1].Action == "Plant 86" &&
            lowStock.Shortcuts[^1].Action == "Plant 42", "Near-limit is a ready subset and stock constrains the displayed action.");
        check(pinned.Shortcuts[^1].Action == "Fill 3 gaps" && longWarning.Shortcuts[^1].Action == "Verify spots" &&
            PlantingPanel.Create(pin, [], null, 1, 8).Shortcuts[^1].Action == "Fill 1 gap" && pinned.Dimensions == full.Dimensions,
            "Pinned review, pluralization and original footprint.");
        check(!invalid.Shortcuts[^1].Enabled && full.Shortcuts[0].Keys == "G + Scroll" &&
            held.Shortcuts.Single().Keys == "G + Backspace", "The hints reflect existing controls and inactive planting.");
        check(held.Progress == 58f / 96 && retry.Progress == 94f / 96 && verifying.Progress == 93f / 96 &&
            PlantingPanel.Create(active with { Confirmed = 101 }, [], null).Progress == 1 &&
            PlantingPanel.Create(active with { Planned = 0 }, [], null).Progress == 0, "Progress follows confirmations and clamps safely.");
        check(held.Labels.Length == 2 && spark.Labels.Length == 1 && verifying.Labels.Single().Text == "Move closer to verify 3 spots" &&
            PlantingPanel.Create(wait with { MoveCloser = false }, [], "Waiting for survey data").Labels.Length == 0,
            "Lock indicators reflect these samples and unknown verification does not guess distance.");

        var sheet = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='1240' height='1110' viewBox='0 0 1240 1110'>");
        for (int i = 0; i < panels.Length; i++)
        {
            foreach (var (w, h) in new[] { (3840,2160), (2560,1440), (1920,1080), (1280,720), (1024,768) })
            {
                var canvas = new SvgCanvas(w, h);
                PlantingPanelDrawing.Draw(canvas, panels[i], w, h);
                check(canvas.InBounds && Math.Abs(canvas.MaxY - PlantingPanelDrawing.Bottom(h)) <= 5 * PlantingPanelDrawing.Scale(w, h),
                    $"Panel {i + 1} fits the viewport and shares the bottom anchor at {w}×{h}.");
                if (!panels[i].Active)
                {
                    var panel = panels[i];
                    float scale = PlantingPanelDrawing.Scale(w, h);
                    float bottom = canvas.TextBounds
                        .Where(text => text.Value == panel.Note || panel.Labels.Any(label =>
                            text.Value == label.Text || text.Value == label.NearLimit))
                        .Max(text => text.Bottom);
                    check(canvas.FirstKeyTop - bottom >= 6 * scale - .01f,
                        $"Preview status and held notes clear the first keycap at {w}×{h}.");
                    if (panel.Shortcuts.Length == 4)
                        check(canvas.KeycapRows.Count == 2 && Math.Abs(canvas.KeycapRows.Max() - canvas.KeycapRows.Min() - 29 * scale) < .05f,
                            "Both rows retain their existing spacing.");
                }
                if (w != 1920)
                    continue;
                sheet.Append(FormattableString.Invariant(
                    $"<svg x='{(i % 2) * 620}' y='{(i / 2) * 222}' width='620' height='222' viewBox='650 660 620 222'><rect x='650' y='660' width='620' height='222' fill='{(i % 2 == 0 ? "#6f684d" : "#292a22")}'/>{canvas.Markup}</svg>"));
            }
        }
        if (output is not null)
            File.WriteAllText(output, sheet.Append("</svg>").ToString());
    }

    private sealed class SvgCanvas(float width, float height) : IPlantingPanelCanvas
    {
        internal readonly StringBuilder Markup = new();
        internal bool InBounds = true;
        internal float MaxY;
        internal float FirstKeyTop = float.PositiveInfinity;
        internal readonly HashSet<float> KeycapRows = [];
        internal readonly List<(string Value, float Bottom)> TextBounds = [];
        private void Bounds(float x, float y)
        {
            InBounds &= x >= 0 && x <= width && y >= 0 && y <= height;
            MaxY = Math.Max(MaxY, y);
        }
        private static string Ink(Color c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";
        private void Add(FormattableString command) => Markup.Append(command.ToString(CultureInfo.InvariantCulture));
        public float Measure(string text, float size) => text.Sum(c => c switch
        {
            ' ' => .32f, 'i' or 'l' or 'I' or '.' or ':' => .31f, 'W' or 'M' or 'w' or 'm' => .84f,
            _ => char.IsUpper(c) ? .67f : .55f
        }) * size;
        public void Text(float x, float y, string text, float size, Color color, bool heading = false)
        {
            Bounds(x, y - size / 2); Bounds(x + Measure(text, size), y + size / 2);
            TextBounds.Add((text, y + size / 2));
            Add($"<text x='{x:0.##}' y='{y + size * .34f:0.##}' font-family='{(heading ? "Georgia,serif" : "Segoe UI,sans-serif")}' font-size='{size:0.##}' font-weight='{(heading ? 700 : 500)}' fill='{Ink(color)}'>{SecurityElement.Escape(text)}</text>");
        }
        public void Line(float x, float y, float x2, float y2, Color color, float stroke)
        {
            Bounds(x, y); Bounds(x2, y2);
            Add($"<path d='M{x:0.##} {y:0.##} L{x2:0.##} {y2:0.##}' stroke='{Ink(color)}' stroke-width='{stroke:0.##}' stroke-linecap='round'/>");
        }
        public void Rect(float x, float y, float w, float h, Color color, float radius)
        {
            Bounds(x, y); Bounds(x + w, y + h);
            if (color is { R: 244, G: 228, B: 196 } or { R: 174, G: 158, B: 134 })
            {
                FirstKeyTop = Math.Min(FirstKeyTop, y);
                KeycapRows.Add(y);
            }
            Add($"<rect x='{x:0.##}' y='{y:0.##}' width='{w:0.##}' height='{h:0.##}' fill='{Ink(color)}' rx='{radius:0.##}'/>");
        }
        public void Circle(float x, float y, float r, Color color, float stroke)
        {
            Bounds(x - r, y - r); Bounds(x + r, y + r);
            Add($"<circle cx='{x:0.##}' cy='{y:0.##}' r='{r:0.##}' fill='none' stroke='{Ink(color)}' stroke-width='{stroke:0.##}'/>");
        }
        public void Polygon(ReadOnlySpan<Vector2> points, Color color)
        {
            Markup.Append("<polygon points='");
            foreach (var p in points)
            {
                Bounds(p.X, p.Y);
                Add($"{p.X:0.##},{p.Y:0.##} ");
            }
            Add($"' fill='{Ink(color)}' fill-opacity='{color.A / 255f:0.###}'/>");
        }
    }
}
