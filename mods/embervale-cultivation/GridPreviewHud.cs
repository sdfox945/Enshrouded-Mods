using System.Numerics;
using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private static readonly Color PanelFill = new(32, 25, 21, 232);
    private static readonly Color PanelEdge = new(155, 125, 92, 190);
    private static readonly Color MarkerBacking = new(18, 15, 13, 240);
    private static readonly Color ReadyMarker = new(145, 246, 180);
    private static readonly Color PendingMarker = new(252, 213, 135);
    private static readonly Color BlockedMarker = new(255, 145, 135);
    private static readonly Color UnknownMarker = new(225, 223, 213);
    private static readonly Color OccupiedMarker = new(159, 201, 255);

    private static string DescribeSoil(SurveyCell[] cells)
    {
        int ready = 0, different = 0, steep = 0, outside = 0, unavailable = 0, occupied = 0, nearCrop = 0;
        foreach (var cell in cells)
        {
            switch (cell.State)
            {
                case CellState.MatchingGround: ready++; break;
                case CellState.DifferentGround: different++; break;
                case CellState.SteepSlope: steep++; break;
                case CellState.OutsideSurvey: outside++; break;
                case CellState.Occupied: occupied++; break;
                case CellState.NearCrop: nearCrop++; break;
                default: unavailable++; break;
            }
        }

        var labels = new List<string>(7) { $"{ready}/{cells.Length} ready" };
        if (occupied > 0) labels.Add($"{occupied} already planted");
        if (nearCrop > 0) labels.Add($"{nearCrop} near existing crops");
        if (different > 0) labels.Add($"{different} different soil");
        if (steep > 0) labels.Add($"{steep} steep");
        if (outside > 0) labels.Add($"{outside} too far");
        if (unavailable > 0) labels.Add($"{unavailable} no soil reading");
        return string.Join("  ·  ", labels);
    }

    private void DrawPreview(RenderFrameEvent frame)
    {
        if (_overlay is not { } overlay || !frame.PlayHudShown || !frame.Camera.Valid || frame.Width <= 0 || frame.Height <= 0)
            return;

        float scale = Math.Clamp(Math.Min(frame.Height / 1080f, frame.Width / 920f), 0.64f, 2.4f);
        var draw = frame.PlayHud;
        if (overlay.Preview is { } preview)
        {
            for (int i = 0; i < preview.Positions.Length; i++)
            {
                var cell = preview.Cells?[i];
                var point = preview.Positions[i];
                var world = point with { Y = (cell?.Height ?? point.Y) + 0.08 };
                float margin = 13 * scale;
                if (frame.Camera.Project(world, frame.Width, frame.Height, out var screen, out _) &&
                    screen.X >= margin && screen.X <= frame.Width - margin &&
                    screen.Y >= margin && screen.Y <= frame.Height - margin)
                    DrawMarker(draw, screen, cell?.State, scale);
            }
        }

        DrawControls(frame, draw, overlay, scale);
    }

    private static void DrawMarker(RenderDraw draw, Vector2 at, CellState? state, float scale)
    {
        float radius = 9.5f * scale;
        float x = at.X, y = at.Y;
        draw.FillCircle(x, y, radius + 2 * scale, MarkerBacking, 18);
        if (state is null or CellState.MatchingGround)
        {
            var color = state is null ? PendingMarker : ReadyMarker;
            draw.Circle(x, y, radius - scale, color, 2.1f * scale, 18);
            draw.FillCircle(x, y, 2.3f * scale, color, 10);
        }
        else if (state == CellState.Occupied)
        {
            draw.Line(x - 4 * scale, y, x - scale, y + 3 * scale, OccupiedMarker, 2.1f * scale);
            draw.Line(x - scale, y + 3 * scale, x + 5 * scale, y - 4 * scale, OccupiedMarker, 2.1f * scale);
        }
        else if (state == CellState.Unavailable)
        {
            float arm = 4.5f * scale;
            draw.Line(x - arm, y, x + arm, y, UnknownMarker, 2.4f * scale);
        }
        else
        {
            float arm = 4.5f * scale;
            draw.Line(x - arm, y - arm, x + arm, y + arm, BlockedMarker, 2.4f * scale);
            draw.Line(x - arm, y + arm, x + arm, y - arm, BlockedMarker, 2.4f * scale);
        }
    }

    private static void DrawControls(RenderFrameEvent frame, RenderDraw draw, Overlay overlay, float scale)
    {
        float center = frame.Width * 0.5f;
        float width = 510 * scale;
        float left = center - width * 0.5f;
        float bottom = frame.Height * 0.81f;
        float top = bottom - (overlay.StackStatus is null ? 108 : 128) * scale;
        float rounding = 6 * scale;
        draw.FillRect(left, top, left + width, bottom, PanelFill, rounding);
        draw.Rect(left, top, left + width, bottom, PanelEdge, scale, rounding);

        var grid = overlay.Settings;
        var heading = $"{grid.Rows} rows × {grid.Columns} plants";
        if (overlay.Preview?.DisplayLayout?.Settings is { } spacing)
            heading += $"  ·  {spacing.PlantSpacing * GridSettings.SpacingUnit:0.##} × {spacing.RowSpacing * GridSettings.SpacingUnit:0.##} m";
        float gameScale = Math.Min(frame.Width / 1920f, frame.Height / 1080f);
        draw.GameText(center, top + 6 * scale, heading, GameTextStyle.Title, 19 * scale / gameScale, TextAlign.Center);

        float statusSize = 16 * scale;
        float available = width - 28 * scale;
        float measured = draw.MeasureText(overlay.Status, statusSize).Width;
        if (measured > available)
            statusSize *= available / measured;
        draw.Text(center, top + 30 * scale, overlay.Status, new Color(242, 223, 187), statusSize, TextAlign.Center);

        float keyRow = top + 52 * scale;
        if (overlay.StackStatus is { } stackStatus)
        {
            draw.Text(center, keyRow - 2 * scale, stackStatus, new Color(242, 223, 187), 15 * scale, TextAlign.Center);
            keyRow += 20 * scale;
        }
        float first = left + 16 * scale;
        float second = left + 266 * scale;
        DrawShortcut(draw, first, keyRow, "G + Scroll", "Plants per row", scale);
        DrawShortcut(draw, first, keyRow + 25 * scale, "G + Shift + Scroll", "Rows", scale);
        DrawShortcut(draw, second, keyRow, "G + Left Click", "Plant grid", scale);
        DrawShortcut(draw, second, keyRow + 25 * scale, "G + R", "Rotate grid", scale);
    }

    private static void DrawShortcut(RenderDraw draw, float x, float y, string keys, string action, float scale)
    {
        float capSize = 14 * scale;
        float capHeight = 20 * scale;
        float capWidth = draw.MeasureText(keys, capSize).Width + 12 * scale;
        draw.FillRect(x, y, x + capWidth, y + capHeight, new Color(244, 231, 208), 4 * scale);
        draw.Text(x + capWidth * 0.5f, y + capHeight * 0.5f, keys, new Color(40, 29, 23), capSize,
            TextAlign.Center, TextStyle.Plain, middle: true);
        draw.Text(x + capWidth + 8 * scale, y + capHeight * 0.5f, action, Color.White, 16 * scale,
            TextAlign.Left, TextStyle.Plain, middle: true);
    }
}
