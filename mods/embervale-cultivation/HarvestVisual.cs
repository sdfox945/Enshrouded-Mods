using System.Numerics;
using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private readonly record struct VisibleSweep(HarvestVisual Wave, long Start, uint World);
    private volatile VisibleSweep[] _visibleSweeps = [];

    private static readonly Vector2[] ScytheOutline =
    [
        new(-0.48f, -0.10f), new(0.30f, -0.10f), new(0.70f, 0.12f), new(0.98f, 0.72f),
        new(0.48f, 0.42f), new(0.04f, 0.33f), new(-0.43f, 0.43f), new(-0.23f, 0.19f),
        new(-0.40f, 0.12f), new(-0.17f, -0.74f), new(-0.09f, -0.72f), new(-0.27f, 0.02f)
    ];

    private void OnHarvestVisual(HarvestVisual wave, NetContext context)
    {
        if (Client.IsRemote && context.Sender.IsServer)
            Client.Post(() => ShowHarvestVisual(wave));
    }

    private void ShowHarvestVisual(HarvestVisual wave)
    {
        if (!wave.Valid || !Client.InGame)
            return;

        var now = Environment.TickCount64;
        var world = Client.ClientWorldSession;
        _visibleSweeps = [.. _visibleSweeps.Where(w => w.World == world && now - w.Start < w.Wave.Duration * 1000)
            .TakeLast(15), new(wave, now, world)];
    }

    private void DrawHarvestSweeps(RenderFrameEvent frame)
    {
        if (!frame.PlayHudShown || !frame.Camera.Valid)
            return;

        var world = Client.ClientWorldSession;
        var now = Environment.TickCount64;
        foreach (var sweep in _visibleSweeps)
        {
            double progress = (now - sweep.Start) / (sweep.Wave.Duration * 1000);
            if (sweep.World == world && progress is >= 0 and < 1)
            {
                double fade = Math.Min(1, (1 - progress) * 5);
                DrawHarvestSwirl(frame, sweep.Wave, progress, (byte)(215 * fade));
                DrawSweepEdges(frame, sweep.Wave, progress, (byte)(175 * fade));
                DrawScythe(frame, sweep.Wave, Math.Max(0, progress - 0.08), 45);
                DrawScythe(frame, sweep.Wave, progress, (byte)(235 * fade));
            }
        }
    }

    private static void DrawHarvestSwirl(RenderFrameEvent frame, HarvestVisual wave, double progress, byte alpha)
    {
        var center = wave.At(progress);
        int arcs = wave.SwirlArcs;
        Span<Vector2> points = stackalloc Vector2[21];
        for (int arc = 0; arc < arcs; arc++)
        {
            double start = progress * Math.Tau * 2 + arc * Math.Tau / arcs;
            int count = 0;
            for (int i = 0; i < points.Length; i++)
            {
                double t = i / (double)(points.Length - 1);
                double angle = start + t * Math.Tau * 0.9 / arcs;
                double radius = wave.HalfWidth * (0.72 + 0.28 * t);
                var at = center with { X = center.X + radius * Math.Cos(angle), Z = center.Z + radius * Math.Sin(angle) };
                if (frame.Camera.Project(at, frame.Width, frame.Height, out var screen, out _))
                    points[count++] = screen;
                else
                {
                    DrawGreenTrail(frame, points[..count], alpha);
                    count = 0;
                }
            }
            DrawGreenTrail(frame, points[..count], alpha);
        }
    }

    private static void DrawSweepEdges(RenderFrameEvent frame, HarvestVisual wave, double progress, byte alpha)
    {
        Span<Vector2> points = stackalloc Vector2[2];
        for (int side = -1; side <= 1; side += 2)
        {
            if (frame.Camera.Project(wave.EdgeAt(Math.Max(0, progress - 0.18), side), frame.Width, frame.Height, out points[0], out _) &&
                frame.Camera.Project(wave.EdgeAt(progress, side), frame.Width, frame.Height, out points[1], out _))
                DrawGreenTrail(frame, points, alpha);
        }
    }

    private static void DrawGreenTrail(RenderFrameEvent frame, ReadOnlySpan<Vector2> points, byte alpha)
    {
        if (points.Length < 2)
            return;

        frame.PlayHud.Polyline(points, new Color(61, 226, 127, (byte)(alpha / 3)), 5f);
        frame.PlayHud.Polyline(points, new Color(149, 255, 185, alpha), 2.2f);
    }

    private static void DrawScythe(RenderFrameEvent frame, HarvestVisual wave, double progress, byte alpha)
    {
        double size = wave.Width * 0.22 + 0.65;
        double angle = Math.Atan2(wave.Z, wave.X) + progress * Math.Tau * 3;
        double cos = Math.Cos(angle), sin = Math.Sin(angle);
        var front = wave.At(progress);
        Span<Vector2> outline = stackalloc Vector2[ScytheOutline.Length];
        for (int i = 0; i < outline.Length; i++)
        {
            var p = ScytheOutline[i];
            var at = front with { X = front.X + size * (p.X * cos - p.Y * sin), Z = front.Z + size * (p.X * sin + p.Y * cos) };
            if (!frame.Camera.Project(at, frame.Width, frame.Height, out outline[i], out _))
                return;
        }

        var draw = frame.PlayHud;
        var dark = new Color(36, 135, 77, alpha);
        var edge = new Color(137, 255, 165, alpha);
        draw.FillTriangle(outline[0], outline[1], outline[5], dark);
        draw.FillTriangle(outline[1], outline[2], outline[5], dark);
        draw.FillTriangle(outline[2], outline[3], outline[4], edge);
        draw.FillTriangle(outline[2], outline[4], outline[5], dark);
        draw.FillTriangle(outline[5], outline[6], outline[7], dark);
        draw.FillTriangle(outline[0], outline[7], outline[5], dark);
        draw.FillTriangle(outline[8], outline[9], outline[10], dark);
        draw.FillTriangle(outline[8], outline[10], outline[11], dark);
        draw.Polyline(outline, edge, 2.5f, closed: true);
    }
}
