using Kiln;

namespace EmbervaleHud;

internal sealed partial class PanelEditor
{
    private static readonly Color Ink = new(234, 244, 244), Soft = new(161, 183, 194),
        Ocean = new(12, 22, 32), Slate = new(21, 36, 49), Border = new(57, 81, 95),
        Mint = new(105, 229, 202), Gold = new(255, 195, 113), Well = new(10, 21, 31);
    private static readonly string[] Percents = Enumerable.Range(0, 181).Select(i => i + "%").ToArray();
    private static readonly string[] Anchors = ["Top left","Top center","Top right","Middle left",
        "Center","Middle right","Bottom left","Bottom center","Bottom right"];

    // All coordinates below are local to a surface. Kiln provides the final panel scale in pixels.
    private readonly struct Paint(UiDraw ui, float left, float top, float scale, int opacity = 100, UiLayer layer = UiLayer.Window, UiImage? atlas=null,ItemArt? items=null)
    {
        internal Paint Soft(float factor)=>new(ui,left,top,scale,(int)(opacity*Math.Clamp(factor,0,1)),layer,atlas,items);
        internal bool Illustrated=>atlas!=null;
        internal bool Sprite(Motif m,float x,float y,float w,float h,Color? c=null,bool flip=false,uint item=0)
        {
            var rect=Bounds(x,y,w,h);var tint=Fade(c??new Color(255,255,255));
            return item!=0&&items?.Enqueue(item,rect,tint)==true||Foundry.Stamp(ui,atlas,layer,m,rect,tint,flip);
        }
        internal void Bar(float x,float y,float w,float h,float ratio,Color color,bool mirror=false,bool bare=false,float trail=0)
        {
            float rw=Math.Clamp(ratio,0,1);
            var white=new Color(255,255,255,color.A);
            if(bare||!Sprite(Motif.Track,x,y,w,h,white,mirror))
            {
                Box(x,y,w,h,new Color(15,10,8,210),2);
                if(!Sprite(Motif.Texture,x+(mirror?w*(1-rw):0),y,w*rw,h,color))
                    Box(x+(mirror?w*(1-rw):0),y,w*rw,h,color);
                return;
            }
            var width=w*.914f;
            if(trail>rw+.001f)Sprite(Motif.Texture,x+(mirror?width*(1-trail)+w*.074f:w*.012f),y+h*.15f,width*trail,h*.7f,new Color(235,175,107,194));
            Sprite(Motif.Texture,x+(mirror?width*(1-rw)+w*.074f:w*.012f),y+h*.15f,width*rw,h*.7f,color);
            Sprite(Motif.Rim,x,y,w,h,white,mirror);
        }
        private Color Fade(Color c) => opacity == 100 ? c : c with { A = (byte)(c.A * opacity / 100) };
        internal UiRect Bounds(float x, float y, float w, float h) =>
            new(left + scale * x, top + scale * y, scale * w, scale * h);
        internal void Box(float x, float y, float w, float h, Color c, float radius = 0, float stroke = 0)
        {
            ui.DrawRect(layer, left + x * scale, top + y * scale, left + (x + w) * scale, top + (y + h) * scale, Fade(c),
                radius * scale, stroke == 0 ? 0 : Math.Max(1, stroke * scale));
        }
        internal void Text(float x, float y, string value, float size, Color c, float center = 0)
        {
            var px = left + x * scale;
            if (center != 0) px += (center * scale - ui.MeasureText(value, size * scale).Width) / 2;
            ui.DrawText(layer, px, top + y * scale, value, Fade(c), size * scale);
        }

        internal void Caption(float x,float y,string value,float size,Color c,float width,int align=0)
        {
            if(value.Length==0||width<=0)return;
            float actual=ui.MeasureText(value,size*scale).Width/scale;
            float fitted=actual>width?size*width/actual:size;
            float sx=x+Math.Max(0,width-actual)*align*.5f,sy=y+(size-fitted)*.5f;
            Text(sx+1.4f,sy+1.5f,value,fitted,new Color(4,2,1,238));
            Text(sx-.6f,sy-.5f,value,fitted,new Color(5,4,3,185));
            Text(sx,sy,value,fitted,c);
        }
        internal void Fit(float x, float y, string value, float size, Color c, float width, bool center = false)
        {
            float actual = ui.MeasureText(value, size * scale).Width;
            float fitted = actual > width * scale ? size * width * scale / actual : size;
            Text(x, y + (size - fitted) * .5f, value, fitted, c, center ? width : 0);
        }
    }
    private static Color Tint(uint rgb, int alpha = 100) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, (byte)(255 * alpha / 100));
    private void Card(UiDraw ui, Layout view, int index, bool editing, bool selected)
    {
        var panel = Item(index);
        var r = panel.Rect;
        float scale = panel.Pixels;
        if (scale <= 0 || r.Width <= 0) return;
        var card = view[index];
        long now=Environment.TickCount64;
        if(!editing&&card.Mode==Presentation.Adjacent && index is >=2 and <=4 && view.For(index)==null && Ui.PlayerBars.Available)
        {
            Span<PlayerBarAnchor> bars=stackalloc PlayerBarAnchor[4];
            Ui.PlayerBars.CopyAll(bars);
            PlayerBar target=index==2?PlayerBar.Health:index==3?PlayerBar.Stamina:PlayerBar.Mana;
            foreach(ref readonly var bar in bars)
            {
                if(!bar.IsVisible||!bar.HasScreenRect||bar.Bar!=target)continue;
                float left=bar.ScreenPosition.X+bar.ScreenSize.X+6*scale;
                float adjacentY=bar.ScreenPosition.Y+(bar.ScreenSize.Y-r.Height)/2;
                if(left+r.Width>ui.Width)left=bar.ScreenPosition.X-r.Width-6*scale;
                if(left>=0&&left+r.Width<=ui.Width)r=new(left,Math.Clamp(adjacentY,0,Math.Max(0,ui.Height-r.Height)),r.Width,r.Height);
                break;
            }
        }
        var t = view.Appearance(index);
        bool hidden = view.Hidden(index);
        var layer = editing ? UiLayer.Window : UiLayer.Background;
        int opacity=hidden?25:t.Contrast?100:card.Opacity;
        if(!editing&&index==0&&card.Frame?.Quiet==true&&_feed?.InCombat==false)opacity=opacity*65/100;
        var p = new Paint(ui,r.X,r.Y,scale,opacity,layer,_art.Resolve(),editing?null:_icons);
        float h = r.Height / scale;
        using(var font=ui.Font(t.Font))
        {
            if(index==0)Nameplate(p,view,t,card,editing,now);
            else if(Demand.Effects.Has((Slot)index))
            {
                var rows=editing?PreviewEffects((Slot)index,card.Timers):_feed?.Listing((Slot)index,now);
                if(rows!=null)Tiles(p,t,card,(Slot)index,rows,now,h,view,editing);
            }
            else Ornament(p,view,index,editing,now,h);
        }
        if(editing)Rim(ui,r,scale,h,view,index,hidden,selected);
    }
    private void Rim(UiDraw ui,UiRect r,float scale,float h,Layout view,int index,bool hidden,bool selected)
    {
        var t=view.Appearance(index);var rim = new Paint(ui, r.X, r.Y, scale);
        if (hidden)
        {
            rim.Box(0, 0, 408, h, Well with { A = 168 }, 10);
            rim.Text(0, h * .5f - 12, view.For(index)?.Hidden == true ? "GROUP HIDDEN" : "HIDDEN", 19, Ink, 408);
        }
        if (selected || hidden || view.For(index) != null)
            rim.Box(1, 1, 406, h - 2, selected ? Mint : hidden ? Soft : Gold, t.Radius, selected ? 3 : 1);
        if (selected)
        {
            if (view.Locked(index))
            {
                rim.Box(302, h - 32, 95, 24, Well, 4);
                rim.Text(302, h - 28, "LOCKED", 14, Gold, 95);
            }
            else
            {
                rim.Box(394, h - 14, 14, 14, Mint, 3);
                rim.Box(398, h - 10, 6, 6, Ocean, 1);
            }
        }
    }
    private static bool Overlap(UiRect a, UiRect b) => a.X < b.X + b.Width && a.Y < b.Y + b.Height && b.X < a.X + a.Width && b.Y < a.Y + a.Height;
    private bool Touches(UiRect rect)
    {
        for(int i=0;i<Element.Count;i++)
            if((!Design.Hidden(i)||i==_selected)&&Overlap(Item(i).Rect,rect))return true;
        return false;
    }
    private bool Free(UiRect r)=>!Touches(r)&&(!_tools||!Overlap(_dock,r));

    private void Advisory(UiDraw ui, UiRect rect, string name)
    {
        bool overlap = Touches(rect);
        var guide = new Paint(ui, rect.X, rect.Y, 1);
        guide.Box(0, 0, rect.Width, rect.Height, overlap ? new(241, 116, 90, 60) : new(249, 196, 105, 25), 5);
        guide.Box(0, 0, rect.Width, rect.Height, overlap ? new(255, 141, 110) : Gold, 5, 2);
        if (rect.Width > 100) guide.Fit(4, 4, name, 16 * _unit, Gold, rect.Width - 8, true);
        _overlap |= overlap;
    }
    private bool _overlap;
    private void Canvas(UiDraw ui)
    {
        var plane = new Paint(ui, 0, 0, 1);
        float w = ui.Width, h = ui.Height, u = _board.Unit;
        _overlap = false;
        if (_prefs.Background == Backdrop.Grid) plane.Box(0, 0, w, h, Ocean);
        if (_prefs.Background != Backdrop.Game && _prefs.GridAlpha != 0)
        {
            float step=_prefs.GridSize*u;
            float unit=Math.Clamp(Math.Max(ui.Scale,u),1,4);
            float fine=Math.Max(1,MathF.Round(_prefs.Weight*unit));
            float edge=_prefs.Outline?Math.Max(1,MathF.Round(unit*.7f)):0;
            bool scene=_prefs.Background==Backdrop.GameGrid;
            int alpha=scene?_prefs.GridAlpha:Math.Max(1,_prefs.GridAlpha/3);
            if(scene&&edge>0)edge=Math.Max(1,unit);
            for(int axis=0;axis<2;axis++)
            {
                float span=axis==0?w:h;
                for(int i=0;i<2048&&i*step<span;i++)
                {
                    bool major=i%5==0;
                    if(Math.Abs(i*step-span/2)<fine+edge)continue;
                    var color=Tint(major?_prefs.Major:_prefs.Fine,major?alpha:scene?alpha:alpha*2/3);
                    Stripe(plane,axis==0,i*step,w,h,Math.Min(step*.45f,major?fine+unit:fine),color,scene?edge:0);
                }
                Stripe(plane,axis==0,span/2,w,h,fine+unit,Tint(_prefs.Center,Math.Min(100,alpha*3/2)),edge);
            }
        }
        if (_prefs.SafeArea && w > 64 * u) plane.Box(32 * u, 32 * u, w - 64 * u, h - 64 * u, Border with { A = 140 }, 6, 1);
        if (_prefs.MapGuide) Advisory(ui, new(w - 242 * u, 22 * u, 220 * u, 220 * u), "Minimap estimate");
        if(_prefs.NativeGuide&&Ui.GameHud.PartsAvailable)
        {
            var parts=Ui.GameHud.Parts;
            for(int n=0;n<parts.Count;n++)
                if(parts[n] is {Drawn:true,IsHidden:false,ScreenRect: {} rect})Advisory(ui,rect,parts[n].DisplayName);
        }
        if (_prefs.NativeGuide && Ui.PlayerBars.Available)
        {
            Span<PlayerBarAnchor> bars = stackalloc PlayerBarAnchor[4];
            Ui.PlayerBars.CopyAll(bars);
            foreach (ref readonly var b in bars)
                if (b.IsVisible && b.HasScreenRect)
                    Advisory(ui, new(b.ScreenPosition.X, b.ScreenPosition.Y, b.ScreenSize.X, b.ScreenSize.Y), "Native bar");
        }
        for(int i=0;i<Design.GroupCount;i++)
        {
            var g=Design.Get(i);
            if(g.Hidden && !g.Has(_selected))continue;
            var rect=_board.Bounds(Design,g.First);
            plane.Box(rect.X*u-5*u,rect.Y*u-5*u,(rect.Width+10)*u,(rect.Height+10)*u,Gold,9*u,1.5f*u);
        }
        if (_drag is Drag.Move or Drag.Resize || _dialog) return;
        var head = new Paint(ui, 48 * _unit, 48 * _unit, _unit);
        if (_prefs.Hints && Free(head.Bounds(0, 0, 470, 78)))
        {
            head.Box(0, 0, 350, 75, Ocean with { A = 230 }, 9);
            head.Box(1, 10, 4, 20, Gold, 2);
            head.Box(10, 6, 4, 28, Gold, 2);
            head.Box(19, 14, 4, 12, Gold, 2);
            head.Text(38, 7, "EMBERVALE    /    HUD EDITOR", 18, Ink);
            head.Fit(38, 40, _draft.Book.Active ?? "Custom layout", 18, Mint,300);
        }
        var foot = new Paint(ui, 48 * _unit, h - 87 * _unit, _unit);
        if ((_prefs.Hints || !_tools) && Free(foot.Bounds(0, 0, 735, 40)))
        {
            foot.Box(0, 0, 735, 40, Well with { A = 238 }, 8);
            foot.Text(15, 9, _padActive ? "Stick   Move      A   Select / drag      X   Next      Y   Undo      Back   Tools" :
                "Tab   Select      Arrows   Nudge      F   Tools      Enter   Apply      Esc   Cancel", 17, Soft);
        }
        if (!_tools)
        {
            float x = w - 164 * _unit;
            var pull = new Paint(ui, x, 8 * _unit, _unit);
            pull.Box(0, 0, 152, 34, Slate, 8);
            pull.Text(0, 7, "F   Show tools", 16, Mint, 152);
            _pull = pull.Bounds(0, 0, 152, 34);
        }
    }
    private UiRect _pull;
    private static void Stripe(Paint p,bool horizontalAxis,float at,float w,float h,float width,Color ink,float edge)
    {
        float start=MathF.Round(at-width/2);
        if(horizontalAxis)
        {
            if(edge>0)p.Box(start-edge,0,width+2*edge,h,new Color(1,5,10,ink.A));
            p.Box(start,0,width,h,ink);
        }
        else
        {
            if(edge>0)p.Box(0,start-edge,w,width+2*edge,new Color(1,5,10,ink.A));
            p.Box(0,start,w,width,ink);
        }
    }
    private void Guides(UiDraw ui)
    {
        var paint=new Paint(ui,0,0,1);
        float unit=Math.Clamp(Math.Max(ui.Scale,_board.Unit),1,4);
        if(_guideX>=0)Stripe(paint,true,_guideX*_board.Unit,ui.Width,ui.Height,3*unit,Tint(_prefs.Snap),unit);
        if(_guideY>=0)Stripe(paint,false,_guideY*_board.Unit,ui.Width,ui.Height,3*unit,Tint(_prefs.Snap),unit);
    }
}
