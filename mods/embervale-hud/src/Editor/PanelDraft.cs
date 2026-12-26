using Kiln;

namespace EmbervaleHud;

// Geometry and hidden flags stay with Kiln. No writes to the shared layout file.
internal sealed class PanelDraft(string id, string title, float width, float height, HudPanelLayout initial)
{
    internal string Id => id;
    internal string Title => title;
    internal HudPanel? Handle { get; private set; }
    internal UiRect Rect => Handle?.Rect ?? default;
    internal float Pixels => Handle?.Scale ?? 0;
    internal HudPanelLayout Layout { get; private set; }
    internal int SavedAlpha { get; set; } = 100;
    private HudPanelSnapshot? _snapshot;

    internal bool Register()
    {
        Handle ??= Hud.Panel(id, new HudPanelOptions
        {
            Title = title,
            Width = width,
            Height = height,
            PlayHudOnly = true,
            Anchor = initial.Anchor,
            OffsetX = initial.OffsetX,
            OffsetY = initial.OffsetY,
            MinScale = .6f,
            MaxScale = 1.8f,
            Units = HudPanelUnits.Canvas1080
        });
        Handle.Visible = false;
        return Handle.Available;
    }

    internal void Release()
    {
        _snapshot = null;
        Handle?.Dispose();
        Handle = null;
    }

    internal bool Owns(HudPanelSnapshot p) => p.LineGroup == null && p.ModId == ExperimentalProfile.Id &&
        p.Id == id && Handle is { Available: true } handle && handle.Id == id;

    internal bool Bind(IReadOnlyList<HudPanelSnapshot> all)
    {
        _snapshot = null;
        foreach (var p in all)
        {
            if (!Owns(p)) continue;
            _snapshot = p;
            Layout = p.Layout;
            return true;
        }
        return false;
    }

    internal bool Stage(HudArrangement lease, HudPanelLayout desired)
    {
        if (_snapshot is not { } snapshot || !Owns(snapshot)) return false;
        if (Layout == desired) return true;
        bool ok = desired == snapshot.Defaults ? lease.Reset(snapshot) : lease.SetLayout(snapshot, desired);
        if (ok) Layout = desired;
        return ok;
    }
    internal void Finish(bool applied)
    {
        if (!applied && _snapshot != null) Layout = _snapshot.Layout;
        _snapshot = null;
    }

    internal static float Snap(float position, float length, float dimension, float tolerance,
        float siblingStart, float siblingSize, out float guide)
    {
        var end = Math.Max(0, dimension - length);
        guide = -1;
        var value = Math.Clamp(position, 0, end);
        if (value <= tolerance) { guide = 0; return 0; }
        if (end - value <= tolerance) { guide = dimension; return end; }
        if (Math.Abs(value - end / 2) <= tolerance) { guide = dimension / 2; return end / 2; }
        if (siblingSize <= 0) return value;
        if (Math.Abs(value - siblingStart) <= tolerance && siblingStart <= end)
        {
            guide = siblingStart;
            return siblingStart;
        }
        var aligned = siblingStart + siblingSize - length;
        if (aligned >= 0 && aligned <= end && Math.Abs(value - aligned) <= tolerance)
        {
            guide = siblingStart + siblingSize;
            return aligned;
        }
        return value;
    }
}
