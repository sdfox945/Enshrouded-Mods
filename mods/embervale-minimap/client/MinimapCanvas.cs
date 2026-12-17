// SPDX-License-Identifier: MIT
using System.Numerics;
#if EMBERVALE_KILN_PACKAGE
using Kiln;
#endif

namespace EmbervaleMinimap;

internal static class CanvasLayout
{
    public static MapLayout InGameUnits(MapLayout box, Vector2 pixels, Vector2? canvas)
    {
        float scale = canvas is { X: > 0, Y: > 0 } units
            ? MathF.Min(pixels.X / units.X, pixels.Y / units.Y)
            : MathF.Min(pixels.X / 1920, pixels.Y / 1080);
        if (!(scale > 0) || !float.IsFinite(scale)) return default;
        var margin = canvas is { X: > 0, Y: > 0 } actual ? (pixels - actual * scale) / 2 : Vector2.Zero;
        return new((box.Left - margin.X) / scale, (box.Top - margin.Y) / scale, box.Side / scale, box.Scale);
    }
}

#if EMBERVALE_KILN_PACKAGE
internal sealed class MinimapCanvas
{
    private const string CanvasName = "Embervale Minimap";
    internal readonly record struct Placement(MapLayout Box, Vector2 Center, float Radius);

    private MapCanvas? _canvas;
    private Placement _placement;
    private bool _failed;
    private volatile bool _drawing;
    private long _waitUntil;
    private Vector2 _screen;
    private Vector2? _canvasUnits;
    public bool Drawing => _drawing;

    public Placement? Update(Placement next, Vector2 screen, Action<string> log)
    {
        if (_failed) return null;
        try
        {
            long now = Environment.TickCount64;
            bool ready = _canvas?.Ready == true;
            if (_canvas is null)
            {
                if (!Map.CanvasesAvailable) return Fail(Map.CanvasesUnavailableReason, log);
                _waitUntil = now + 6000;
            }
            else if (ready) _waitUntil = now + 6000;
            else if (now >= _waitUntil) return Fail(_canvas.Reason, log);

            if (ready && (_canvasUnits is null || _screen != screen)) _canvasUnits = _canvas?.UiCanvasSize;
            _screen = screen;
            var clip = CanvasLayout.InGameUnits(next.Box, screen, _canvasUnits);
            if (clip.Side <= 0) return Fail("the HUD rectangle is invalid", log);
            float x = next.Center.X, z = next.Center.Y;
            float r = next.Radius;
            var previous = _placement;
            var world = new MapWorldBounds(x - r, z - r, x + r, z + r);
            var rect = new UiRect(clip.Left, clip.Top, clip.Side, clip.Side);
            if (_canvas is null)
                _canvas = Map.DrawCanvas(new(world, rect, CanvasName));
            else if (_canvas.View.World != world || _canvas.View.Clip != rect)
                _canvas.Update(new(world, rect, CanvasName));
            _placement = next;

            _drawing = ready;
            // Kiln applies an update on its next UI frame. Keep the HUD aligned to the last submitted view.
            return ready ? previous : null;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or KilnUnavailableException)
        {
            return Fail(e.Message, log);
        }
    }

    public void Close()
    {
        if (_canvas is null && !_failed) return;
        _drawing = false;
        _canvas?.Dispose();
        _canvas = null;
        _canvasUnits = null;
        _failed = false;
    }

    private Placement? Fail(string reason, Action<string> log)
    {
        Close();
        _failed = true;
        log($"Kiln map canvas fell back to Embervale: {reason}");
        return null;
    }
}
#endif
