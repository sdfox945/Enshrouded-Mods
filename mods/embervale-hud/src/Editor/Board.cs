using Kiln;

namespace EmbervaleHud;

// Pixel conversion uses the same anchor/pivot convention as Kiln's Canvas1080.
// Positions are authored in 1080-high units. The viewport is used only for fitting.
internal readonly record struct Board(float Width, float Height, float Unit)
{
    internal static Board Of(float w, float h) => new(w * 1080f / h, 1080, h / 1080f);
    internal UiRect Box(int index, HudPanelLayout p)
    {
        float scale = Math.Min(p.Scale, Math.Min(Width / 408, Height / Element.All[index].Height));
        float w = 408 * scale, h = Element.All[index].Height * scale;
        return new(Math.Clamp((Width - w) * ((int)p.Anchor % 3) * .5f + p.OffsetX, 0, Math.Max(0, Width - w)),
            Math.Clamp((Height - h) * ((int)p.Anchor / 3) * .5f + p.OffsetY, 0, Math.Max(0, Height - h)), w, h);
    }
    internal HudPanelLayout At(int i, HudPanelLayout p, float x, float y)
    {
        var r = Box(i, p);
        return p with
        {
            OffsetX = Math.Clamp(x, 0, Math.Max(0, Width - r.Width)) - (Width - r.Width) * ((int)p.Anchor % 3) * .5f,
            OffsetY = Math.Clamp(y, 0, Math.Max(0, Height - r.Height)) - (Height - r.Height) * ((int)p.Anchor / 3) * .5f
        };
    }
    internal static UiRect Union(UiRect a, UiRect b)
    {
        float x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
        return new(x, y, Math.Max(a.X + a.Width, b.X + b.Width) - x, Math.Max(a.Y + a.Height, b.Y + b.Height) - y);
    }
    internal UiRect Bounds(Layout d,int i)
    {
        var r=Box(i,d[i].Position);
        if(d.For(i) is {} group)
            for(int k=0;k<Element.Count;k++)if(group.Has(k))r=Union(r,Box(k,d[k].Position));
        return r;
    }
    internal Layout Move(Layout d,int i,float x,float y)
    {
        if(d.Locked(i))return d;
        var r=Bounds(d,i);
        var group=d.For(i);
        var dx=Math.Clamp(x,0,Math.Max(0,Width-r.Width))-r.X;
        var dy=Math.Clamp(y,0,Math.Max(0,Height-r.Height))-r.Y;
        if(dx==0&&dy==0)return d;
        for(int k=0;k<Element.Count;k++)
        {
            if(i!=k&&group?.Has(k)!=true)continue;
            var p=d[k].Position;
            var b=Box(k,p);
            d=d.At(k,At(k,p,b.X+dx,b.Y+dy));
        }
        return d;
    }

    internal Layout Join(Layout d,PanelGroup? prior,PanelGroup? next,int reference)
    {
        if(next==null)return d.Replace(prior,null);
        if(!next.Valid()||!next.Has(reference))return d;
        for(int i=0;i<d.GroupCount;i++)
        {
            var g=d.Get(i);
            if(g!=prior && ((g.Members&next.Members)!=0 || string.Equals(g.Name,next.Name,StringComparison.OrdinalIgnoreCase)))return d;
        }
        for(int k=0;k<Element.Count;k++)
        {
            if(!next.Has(k))continue;
            var p=d[k].Position;
            var b=Box(k,p);
            if(p.Anchor!=d[reference].Position.Anchor)
                d=d.At(k,At(k,p with {Anchor=d[reference].Position.Anchor},b.X,b.Y));
        }
        return d.Replace(prior,next);
    }
    internal Layout Link(Layout d,int i)=>d.For(i) is {} g?d.Replace(g,null):Join(d,null,PanelGroup.New,i);

    internal Layout Anchor(Layout d,int i,HudAnchor anchor)
    {
        if(d.Locked(i))return d;
        var group=d.For(i);
        var box=Bounds(d,i);
        float ax=((int)anchor%3)*.5f,ay=((int)anchor/3)*.5f;
        float x=Math.Clamp(32+(Width-box.Width-64)*ax,0,Math.Max(0,Width-box.Width));
        float y=Math.Clamp(32+(Height-box.Height-64)*ay,0,Math.Max(0,Height-box.Height));
        for(int k=0;k<Element.Count;k++)
        {
            if(k!=i && group?.Has(k)!=true)continue;
            var pos=d[k].Position;
            var r=Box(k,pos);
            d=d.At(k,At(k,pos with {Anchor=anchor},x+r.X-box.X,y+r.Y-box.Y));
        }
        return d;
    }

    internal Layout Arrange(Layout d,PanelGroup group,bool distribute=false)
    {
        if(!group.Valid()||d.For(group.First) is not {} old||d.Locked(group.First)||old.Members!=group.Members)return d;
        if(group.Direction==Arrangement.Free)return d.Replace(old,group);
        bool row=group.Direction==Arrangement.Horizontal;
        var area=Bounds(d,group.First);
        float width=0,height=0,totalX=0,totalY=0;
        for(int i=0;i<Element.Count;i++)
        {
            if(!group.Has(i))continue;
            var b=Box(i,d[i].Position);
            width=Math.Max(width,b.Width);height=Math.Max(height,b.Height);
            totalX+=b.Width;totalY+=b.Height;
        }
        if(row && totalX>Width && totalY<=Height)
            return Arrange(d,group with {Direction=Arrangement.Vertical},distribute);
        if(!row && totalY>Height && totalX<=Width)
            return Arrange(d,group with {Direction=Arrangement.Horizontal},distribute);
        float room=row?Width-totalX:Height-totalY;
        if(room<0)return d;
        float extent=row?area.Width:area.Height;
        float gap=Math.Clamp(distribute?(extent-(row?totalX:totalY))/(group.Count-1):group.Gap,0,Math.Min(240,room/(group.Count-1)));
        if(distribute)gap=MathF.Floor(gap);
        d=d.Replace(old,group with {Gap=(int)gap});
        if(row)width=totalX+gap*(group.Count-1);else height=totalY+gap*(group.Count-1);
        float x=Math.Clamp(area.X,0,Math.Max(0,Width-width)),y=Math.Clamp(area.Y,0,Math.Max(0,Height-height));
        float align=(int)group.Align*.5f;
        for(int n=0;n<Element.Count;n++)
        {
            int k=group.Reverse?Element.Count-1-n:n;
            if(!group.Has(k))continue;
            var p=d[k].Position;
            var r=Box(k,p);
            d=d.At(k,At(k,p,x+(row?0:(width-r.Width)*align),y+(row?(height-r.Height)*align:0)));
            if(row)x+=r.Width+gap;else y+=r.Height+gap;
        }
        return d;
    }

    internal Layout Resize(Layout d,int i,float scale,bool keepTopLeft=false)
    {
        if(d.Locked(i))return d;
        var pos=d[i].Position;
        var r=Box(i,pos);
        pos=pos with {Scale=Math.Clamp(scale,.6f,1.8f)};
        var changed=d.At(i,keepTopLeft?At(i,pos,r.X,r.Y):pos);
        if(d.For(i) is not {} g || g.Direction==Arrangement.Free)return changed;
        var result=Arrange(changed,g);
        return ReferenceEquals(result,changed)?d:result;
    }
    internal Layout ScaleGroup(Layout d,PanelGroup group,float factor)
    {
        if(d.Locked(group.First))return d;
        var area=Bounds(d,group.First);
        float w=area.Width*factor,h=area.Height*factor;
        if(w>Width+.001f || h>Height+.001f)return d;
        float x=Math.Min(area.X,Width-w),y=Math.Min(area.Y,Height-h);
        var original=d;
        for(int k=0;k<Element.Count;k++)
        {
            if(!group.Has(k))continue;
            var p=d[k].Position;
            var b=Box(k,p);
            float scale=MathF.Round(p.Scale*factor,4);
            if(scale is <.6f or >1.8f)return original;
            d=d.At(k,At(k,p with {Scale=scale},x+(b.X-area.X)*factor,y+(b.Y-area.Y)*factor));
        }
        var scaled=group with {Gap=Math.Min(240,(int)Math.Round(group.Gap*factor))};
        return group.Direction==Arrangement.Free?d:Arrange(d,scaled);
    }

    internal static float Snap(float x, float size, float span, ToolPrefs prefs, float sibling, float siblingSize, out float guide)
    {
        float end = Math.Max(0, span - size);
        x = Math.Clamp(x, 0, end);
        if (prefs.Guides)
        {
            var picked = PanelDraft.Snap(x, size, span, prefs.Distance, sibling, siblingSize, out guide);
            if (guide >= 0) return picked;
            // Adjacent edges, center alignment and the opposite edge.
            if (siblingSize > 0)
            {
                float center = sibling + siblingSize / 2;
                if (Math.Abs(x + size / 2 - center) <= prefs.Distance && center >= size / 2 && center <= span - size / 2)
                { guide = center; return center - size / 2; }
                if (Math.Abs(x + size - sibling) <= prefs.Distance && sibling >= size) { guide = sibling; return sibling - size; }
                if (Math.Abs(x - sibling - siblingSize) <= prefs.Distance && sibling + siblingSize <= end)
                { guide = sibling + siblingSize; return guide; }
            }
        }
        guide = -1;
        if (!prefs.GridSnap) return x;
        float grid = MathF.Round(x / prefs.GridSize) * prefs.GridSize;
        if (Math.Abs(grid - x) <= prefs.Distance && grid <= end) { guide = grid; return grid; }
        return x;
    }
}
