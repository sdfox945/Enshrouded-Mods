using Kiln;
namespace EmbervaleHud;

// ItemImage is a deferred Kiln view. Only RenderDraw resolves it at arbitrary screen coordinates.
// Publish an immutable-by-lock front buffer. Never queue any item other than this player's own rows.
internal sealed class ItemArt
{
    private readonly record struct Icon(UiImage Image,UiRect Box,Color Tint);
    private readonly object _gate=new();
    private Icon[] _front=new Icon[18],_back=new Icon[18];
    private int _count,_pending;
    private long _painted,_built;
    internal void Begin()=>_pending=0;
    internal bool Enqueue(uint id,UiRect box,Color tint)
    {
        if(id==0||_pending==_back.Length||Environment.TickCount64-Volatile.Read(ref _painted)>120||
           !Ui.ItemIconsAvailable||Ui.ItemImage(new ItemId(id)) is not {} image)return false;
        _back[_pending++]=new(image,box,tint);
        return true;
    }
    internal void Publish()
    {
        lock(_gate)
        {
            (_front,_back)=(_back,_front);_count=_pending;
            _built=Environment.TickCount64;
        }
    }
    internal void Reset()
    {
        lock(_gate)
        {
            _painted=_built=0;_count=_pending=0;
            Array.Clear(_front);Array.Clear(_back);
        }
    }
    internal void Render(RenderFrameEvent evt)
    {
        long now=Environment.TickCount64;
        Volatile.Write(ref _painted,now);
        if(now-Volatile.Read(ref _built)>120||_count==0)return;
        var screen=Ui.Screens.Current;
        if(screen.Kind!=ScreenKind.InGame||screen.PopupOpen||Ui.MenuOpen||Hud.IsArranging)return;
        lock(_gate)
        {
            for(int i=0;i<_count;i++)
            {
                var item=_front[i];var b=item.Box;
                evt.Draw.ImageTrimmed(item.Image,b.X,b.Y,b.X+b.Width,b.Y+b.Height,item.Tint);
            }
        }
    }
}
