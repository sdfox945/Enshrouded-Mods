using System.Numerics;
using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private static readonly Color MarkerBacking = new(18, 15, 13, 240);
    private static readonly Color ReadyMarker = new(145, 246, 180);
    private static readonly Color PendingMarker = new(252, 213, 135);
    private static readonly Color BlockedMarker = new(255, 145, 135);
    private static readonly Color UnknownMarker = new(225, 223, 213);
    private static readonly Color OccupiedMarker = new(159, 201, 255);

    private static string DescribeSoil(SurveyCell[] cells)
    {
        int ready = 0, different = 0, steep = 0, outside = 0, unavailable = 0, occupied = 0, nearCrop = 0, held = 0;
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
                case CellState.Unverified: held++; break;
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
        if (held > 0) labels.Add($"{held} awaiting verification");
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
                {
                    bool edge = cell is { State: CellState.MatchingGround } ready &&
                        preview.Reach is { EstimatedReach: double limit } reading &&
                        reading.Origin.NearEstimatedReach(point with { Y = ready.Height }, limit);
                    DrawMarker(draw, screen, cell?.State, scale, edge);
                }
            }
        }

        PlantingPanelDrawing.Draw(new KilnPanelCanvas(draw, Math.Min(frame.Width / 1920f, frame.Height / 1080f)),
            overlay.Panel, frame.Width, frame.Height);
    }

    private static void DrawMarker(RenderDraw draw, Vector2 at, CellState? state, float scale, bool edge)
    {
        float radius = 9.5f * scale;
        float x = at.X, y = at.Y;
        draw.FillCircle(x, y, radius + 2 * scale, MarkerBacking, 18);
        if (state is null or CellState.MatchingGround)
        {
            var color = state is null || edge ? PendingMarker : ReadyMarker;
            draw.Circle(x, y, radius - scale, color, 2.1f * scale, 18);
            draw.FillCircle(x, y, 2.3f * scale, color, 10);
        }
        else if (state == CellState.Occupied)
        {
            draw.Line(x - 4 * scale, y, x - scale, y + 3 * scale, OccupiedMarker, 2.1f * scale);
            draw.Line(x - scale, y + 3 * scale, x + 5 * scale, y - 4 * scale, OccupiedMarker, 2.1f * scale);
        }
        else if (state is CellState.Unavailable or CellState.Unverified)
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

    private PlantingPanelStatus ReadPanelStatus(GridSettings settings)
    {
        var batch = _batch;
        var layout = batch?.Preview.DisplayLayout ?? _pinnedGrid?.Continuation.Layout ?? _preview?.DisplayLayout;
        var grid = layout?.Settings ?? settings;
        int delay = batch?.RequestedInterval ?? _preferences!.Value.PlantingIntervalMs;
        if (batch is not null)
        {
            bool verifying = batch.VerificationWait is not null || _pending is { Mode: SurveyMode.CheckBatch } ||
                batch.NextInPass >= batch.Pass.Length || batch.Stopping || batch.YieldToPinned;
            var mode = verifying ? PlantingPanelKind.Verifying :
                batch.Retrying ? PlantingPanelKind.Recovery : PlantingPanelKind.Planting;
            long now = Environment.TickCount64;
            long heldAt = Volatile.Read(ref batch.GroundSampleAt);
            return new(mode, grid, layout.HasValue || !grid.AutoSpacing, delay, batch.Interval,
                batch.Pace.ConfirmedCount, batch.OriginalTargets.Length, batch.Hotbar is { Active: true },
                batch.GroundActions is not null && heldAt > 0 && now - heldAt <= 150,
                false, false,
                batch.VerificationWait is not null && layout is { } checkedLayout &&
                    FreshOrigin(batch, now) is { } reach && !reach.Origin.WithinGridSurvey(checkedLayout.Anchor),
                batch.Preview.Plot.Item.Value);
        }
        bool review = _pinnedGrid?.Review is not null;
        bool canConfirm = _controlsActive && grid.Valid && _pending is not { Mode: SurveyMode.Confirm } &&
            _preview?.Cells is not null && (review || _preview.Ready > 0);
        return new(_pinnedGrid is not null ? PlantingPanelKind.Pinned :
            _preview?.Cells is null ? PlantingPanelKind.Unavailable : PlantingPanelKind.Preview,
            grid, grid.Valid && (layout.HasValue || !grid.AutoSpacing), delay, 0, 0, 0,
            false, false, review, canConfirm, false, 0);
    }

    private PlantingPanel DescribePanel(PlantingPanelStatus state, Preview? preview, string status, string? stackStatus,
        Overlay? previous)
    {
        if (state.Item != 0)
        {
            string? note = _batch?.PauseReason;
            if (state.Kind == PlantingPanelKind.Verifying && !state.MoveCloser && _batch?.VerificationWait is not null)
                note = "Waiting for survey data";
            if (state.Kind == PlantingPanelKind.Planting && status == "Waiting for planting input…")
                note = status;
            string? seedling = null;
            if (state.Kind == PlantingPanelKind.Planting)
            {
                if (previous?.Presentation is { Kind: PlantingPanelKind.Planting } old && old.Item == state.Item)
                    return PlantingPanel.Create(state, [], note, seedling: previous.Panel.Seedling);
#pragma warning disable KILNX033 // The cached game catalog already supplies the localized name on either client mode.
                if (GameItemCatalog.Get(new ItemId(state.Item)) is { Named: true } item)
                    seedling = item.DisplayName;
#pragma warning restore KILNX033
            }
            return PlantingPanel.Create(state, [], note, seedling: seedling);
        }

        var labels = new List<PanelLabel>();
        string? message = null;
        if (_surveyMessage is not null || preview?.Cells is not { } cells || _pending is { Mode: SurveyMode.Confirm })
        {
            const string prefix = "Grid pinned  ·  ";
            var prompt = status.StartsWith(prefix, StringComparison.Ordinal) ? status[prefix.Length..] : status;
            labels.Add(new(prompt == "Aim at soil." ? "Aim at suitable soil" : prompt, PanelTone.Amber, PanelIcon.Aim));
        }
        else
        {
            Span<int> counts = stackalloc int[(int)CellState.Unverified + 1];
            counts.Clear();
            int near = 0;
            for (int i = 0; i < cells.Length; i++)
            {
                var cell = cells[i];
                counts[(int)cell.State]++;
                if (cell.State == CellState.MatchingGround && preview.Reach is { EstimatedReach: double estimate } reach &&
                    reach.Origin.NearEstimatedReach(preview.Positions[i] with { Y = cell.Height }, estimate))
                    near++;
            }
            if (counts[(int)CellState.Occupied] is > 0 and var occupied)
                labels.Add(new($"{occupied} planted", PanelTone.Blue, PanelIcon.Tick));
            labels.Add(new($"{preview.Ready} ready", PanelTone.Mint, PanelIcon.Ready,
                near > 0 ? $"({near} near limit)" : null));
            AddCount(labels, counts[(int)CellState.OutsideSurvey], "too far");
            AddCount(labels, counts[(int)CellState.NearCrop], "near crops");
            AddCount(labels, counts[(int)CellState.DifferentGround], "different soil");
            AddCount(labels, counts[(int)CellState.SteepSlope], "steep");
            AddCount(labels, counts[(int)CellState.Unavailable], "no soil reading");
            AddCount(labels, counts[(int)CellState.Unverified], "awaiting verification", PanelTone.Amber);
            if (preview.Seedlings is int available)
                labels.Add(new(available < preview.Ready ? $"{available:N0} available" : $"{available:N0} selected",
                    available < preview.Ready ? PanelTone.Amber : PanelTone.Ivory));
            else if (stackStatus is not null)
                message = stackStatus;
            foreach (var advisory in new[] { "crop detection unavailable", "estimated spacing" })
                if (preview.Result.Contains(advisory, StringComparison.Ordinal))
                    message = message is null ? advisory : $"{message} · {advisory}";
        }
        return PlantingPanel.Create(state, labels.ToArray(), message, preview?.Ready ?? 0, preview?.Seedlings);
    }

    private static void AddCount(List<PanelLabel> labels, int count, string reason, PanelTone tone = PanelTone.Coral)
    {
        if (count != 0)
            labels.Add(new($"{count} {reason}", tone, tone == PanelTone.Coral ? PanelIcon.Cross : PanelIcon.Hourglass));
    }

    private readonly struct KilnPanelCanvas(RenderDraw draw, float gameScale) : IPlantingPanelCanvas
    {
        public float Measure(string text, float size) => draw.MeasureText(text, size).Width;
        public void Text(float x, float y, string text, float size, Color color, bool heading = false)
        {
            if (heading)
                draw.GameText(x, y - size * .5f, text, GameTextStyle.Title, size / gameScale);
            else
                draw.Text(x, y, text, color, size, style: TextStyle.Plain, middle: true);
        }
        public void Line(float x, float y, float x2, float y2, Color color, float stroke) => draw.Line(x, y, x2, y2, color, stroke);
        public void Rect(float x, float y, float width, float height, Color color, float radius)
            => draw.FillRect(x, y, x + width, y + height, color, radius);
        public void Circle(float x, float y, float r, Color color, float stroke)
            => draw.Circle(x, y, r, color, stroke, 20);
        public void Polygon(ReadOnlySpan<Vector2> points, Color color) => draw.FillPolygon(points, color);
    }
}
