using System.Globalization;
using Kiln;

namespace EmbervaleReforged;

#pragma warning disable KILNX033
internal sealed class GameBenchCanvas : IBenchCanvas
{
    private UiDraw _ui = null!;
    private BenchPort _port;

    public void Begin(UiDraw ui, BenchPort port)
    {
        _ui = ui;
        _port = port;
    }

    public void Panel(BenchBox box, uint color, float radius, float border)
    {
        var b = _port.Project(box);
        _ui.DrawRect(UiLayer.Window, b.X, b.Y, b.Right, b.Bottom, Color.FromRgba(color),
            radius * _port.Unit, border == 0 ? 0 : Math.Max(1, border * _port.Unit));
    }

    public void Icon(BenchBox box, uint id)
    {
        if (id == 0) return;
        var b = _port.Project(box);
        float side = Math.Min(Math.Min(b.W,b.H), 480);
        _ui.SetCursor(b.X + (b.W-side)/2, b.Y + (b.H-side)/2);
        _ui.ItemIconTrimmed(new ItemId(id),side);
    }

    public void Text(BenchBox box, string text, float size, uint color, bool bold, int align)
    {
        if (text.Length == 0) return;
        var b = _port.Project(box);
        using var font = _ui.Font(bold ? UiFont.GameBold : UiFont.Game);
        float height = Math.Min(b.H*.94f, Math.Max(13,size*_port.Unit));
        float min = Math.Min(height, Math.Max(12,16*_port.Unit));
        var measured = _ui.MeasureText(text,height);
        float wrap = 0;
        if (measured.Width > b.W)
        {
            if (align==3 || b.H >= 2.05f*min && align==0)
            {
                wrap = b.W;
                if (align!=3) height = Math.Min(height,b.H/2.05f);
                measured = _ui.MeasureText(text,height,wrap);
                while (measured.Height > b.H && height > min)
                {
                    height = Math.Max(min, height*.9f);
                    measured = _ui.MeasureText(text,height,wrap);
                }
            }
            if (wrap == 0 || measured.Height > b.H || measured.Width > b.W+1)
            {
                wrap = 0;
                height = Math.Max(min, height * b.W / _ui.MeasureText(text,height).Width);
                measured = _ui.MeasureText(text,height);
                if (measured.Width > b.W)
                {
                    int[] offsets = StringInfo.ParseCombiningCharacters(text);
                    int lo = 0, hi = offsets.Length;
                    while (hi-lo > 1)
                    {
                        int mid = (lo+hi)/2;
                        if (_ui.MeasureText(text[..offsets[mid]] + "…",height).Width <= b.W) lo = mid;
                        else hi = mid;
                    }
                    text = text[..offsets[lo]] + "…";
                    measured = _ui.MeasureText(text,height);
                }
            }
        }
        float x = align switch { 1 => b.X+(b.W-measured.Width)/2, 2 => b.Right-measured.Width, _ => b.X };
        _ui.DrawText(UiLayer.Window,x,align==3 ? b.Y+3*_port.Unit : b.Y+(b.H-measured.Height)/2,text,Color.FromRgba(color),height,wrap);
    }
}
#pragma warning restore KILNX033
