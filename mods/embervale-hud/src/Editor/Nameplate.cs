using Kiln;
using System.Globalization;

namespace EmbervaleHud;

internal sealed record FrameStyle(bool Name=true,int Align=0,int Size=100,bool Mirror=false,int Bits=63,
    int Width=296,int Thickness=27,int Gap=3,bool XpText=false,bool Quiet=false,bool HideFull=false,
    bool HideMana=false,bool Reduced=false,bool Trail=true,bool Glow=true,bool Regen=true,int Emblem=0,
    bool NativeVitals=false,bool NativeBuffs=false,bool NativeAir=false,bool NativeFog=false)
{
    internal static readonly FrameStyle Default=new();
    internal bool Shows(int i)=>(Bits&(1<<(i-2)))!=0;
    internal bool Valid()=>Align is >=0 and <=2&&Size is >=75 and <=125&&Bits is >=0 and <64&&Width is >=200 and <=300&&
        Thickness is >=20 and <=32&&Gap is >=1 and <=6&&Emblem is >=0 and <=2;
}

internal sealed partial class PanelEditor
{
    private void FrameControls(Layout layout,CardState card)
    {
        var f=card.Frame??FrameStyle.Default;
        void SetFrame(FrameStyle s)=>Change(layout.Set(0,card with {Frame=s}));
        Section("PLAYER FRAME", "Detach via Layout");
        if(Switch("Character name",f.Name))SetFrame(f with {Name=!f.Name});
        if(Switch("Mirror frame",f.Mirror))SetFrame(f with {Mirror=!f.Mirror});
        if(Switch("Reduced motion",f.Reduced))SetFrame(f with {Reduced=!f.Reduced});
        if(Switch("XP numbers",f.XpText))SetFrame(f with {XpText=!f.XpText});
        if(!_prefs.Advanced)return;
        int a=Triple("Start","Center","End",f.Align);
        if(a>=0)SetFrame(f with {Align=a});
        int emblem=Triple("Level","Guardian","Ranger",f.Emblem);
        if(emblem>=0)SetFrame(f with {Emblem=emblem});
        int Adjust(string name,int value,int step,int min,int max)
        {
            if(!Row())return value;
            _p.Text(18,_y+6,name+"  "+value,16,Ink);
            if(Button(280,_y,60,"−"))return Math.Max(min,value-step);
            if(Button(346,_y,60,"+"))return Math.Min(max,value+step);
            return value;
        }
        var next=f with {Size=Adjust("Name size %",f.Size,5,75,125),Width=Adjust("Bar width",f.Width,8,200,300),
            Thickness=Adjust("Thickness",f.Thickness,1,20,32),Gap=Adjust("Spacing",f.Gap,1,1,6)};
        if(next!=f)SetFrame(next);
        for(int i=2;i<=7;i++)
            if(Switch("Include "+Element.All[i].Title,f.Shows(i)))SetFrame(f with {Bits=f.Bits^(1<<(i-2))});
        Section("GAME VITALS","Requires effects replacement");
        if(Switch("Replace native vitals",f.NativeVitals))SetFrame(f with {NativeVitals=!f.NativeVitals});
        if(Switch("Skill and low meter glow",f.Glow))SetFrame(f with {Glow=!f.Glow});
        if(Switch("Damage trail",f.Trail))SetFrame(f with {Trail=!f.Trail});
        if(Switch("Show resource gains",f.Regen))SetFrame(f with {Regen=!f.Regen});
        if(Switch("Fade outside combat",f.Quiet))SetFrame(f with {Quiet=!f.Quiet});
        if(Switch("Hide full bars",f.HideFull))SetFrame(f with {HideFull=!f.HideFull});
        if(Switch("Hide unused mana",f.HideMana))SetFrame(f with {HideMana=!f.HideMana});
        if(Row()&&Button(18,_y,396,"Reattach meters and level"))
        {
            var v=layout;
            for(int i=1;i<=7;i++)if(!v.Locked(i))v=v.At(i,v[i].Position with {Hidden=true});
            Change(v.Set(0,card with {Frame=f with {Bits=63}}));
        }
    }

    private readonly Motion[] _motions=new Motion[4];
    private struct Motion
    {
        internal float From,Current;
        internal long Time,Seen;
        internal float Update(float value,long now,bool snap,out bool gained)
        {
            if(snap||Seen==0||now-Seen>1000||now<Seen){From=Current=value;Time=now;}
            if(Current!=value){From=Current;Current=value;Time=now;}
            Seen=now;
            float t=Math.Clamp((now-Time)/480f,0,1);
            gained=t<1&&Current>From;
            return Current+(From-Current)*(1-t)*(1-t);
        }
    }
    private static string ShortName(string name)
    {
        if(name.Length<=28)return name;
        var it=StringInfo.GetTextElementEnumerator(name);
        int n=0;
        while(it.MoveNext())if(++n==27)return name[..it.ElementIndex]+"…";
        return name;
    }
    private static readonly uint[] DefaultMeters=[0xcf292b,0x30b35b,0x3295d8];
    private static uint ResourceColor(Skin t,int i)
    {
        uint v=i==0?t.Health:i==1?t.Stamina:t.Mana;
        return t.Name=="Embervale"&&v==(i==0?0xe68576u:i==1?0x9ccb89u:0x87bfeau)?DefaultMeters[i]:v;
    }
    private void Nameplate(Paint p,Layout view,Skin t,CardState c,bool editing,long now)
    {
        var f=c.Frame??FrameStyle.Default;
        bool minimal=t.Name is "Minimalist" or "Embervale Minimal",rpg=t.Name=="Embervale RPG";
        bool mirror=f.Mirror;
        float L(float x,float w)=>mirror?408-x-w:x;
        bool show=(editing||_feed!=null);
        Readout? Read(Slot id)
        {
            int i=(int)id;
            if(!show||!f.Shows(i)||!view.Hidden(i)||i>=5&&!view.Hidden(1))return null;
            return editing?Examples[i]:_feed?.Get(id,now);
        }
        var ink=Tint(t.Contrast?0xffffff:t.Text,t.Foreground);
        var level=Read(Slot.Level);
        var points=Read(Slot.Points);
        bool badge=int.TryParse(points?.Value,out int n)&&n>0;
        bool med=level!=null||f.Emblem!=0;
        float bx=minimal?66:med?105:badge?55:8,bw=f.Width;
        float y=42;
        string? name=f.Name?(editing?Examples[0]?.Value:_feed?.Identity(now)?.Value):null;
        if(!editing&&_feed?.Fresh(now)!=true)return;
        if(!string.IsNullOrWhiteSpace(name))
        {
            float x=L(bx+10,bw-29);
            p.Caption(x,8,ShortName(name),24*f.Size*.01f,ink,bw-29,mirror?2-f.Align:f.Align);
        }
        for(int j=0;j<3;j++)
        {
            var id=(Slot)(j+2);
            if(Read(id) is not {} v||f.HideFull&&v.Fraction>=1||f.HideMana&&j==2&&v.Fraction>=1)continue;
            float h=Math.Min(f.Thickness,(174-42-(f.XpText?23:15)-3)/3f-f.Gap)+(j==0?3:0);
            float x=L(bx,bw);
            var color=Tint(ResourceColor(t,j));
            bool low=v.Warn(c.Warning);
            if(low&&f.Glow)p.Sprite(Motif.Glow,x-12,y-14,bw+24,h+28,new Color(255,76,33,185));
            if(v.Fraction>=0)
            {
                float tail=_motions[j].Update(v.Fraction,now,f.Reduced||editing,out bool gained);
                p.Bar(x,y,bw,h,v.Fraction,color,mirror,minimal,f.Trail?tail:0);
                if(f.Regen&&gained)p.Caption(x+ (mirror?23:bw-45),y+3,"+",18,Tint(0xb2ffbb),20,1);
                if(low)p.Sprite(Motif.Alert,x+(mirror?24:bw-44),y+3,18,18);
            }
            p.Caption(x+35,y+(h-17*t.TextSize*.01f)*.5f-1,(p.Illustrated?"":v.Label+"  ")+v.Format(c.Numbers),17*t.TextSize*.01f,ink,bw-70,1);
            y+=h+f.Gap;
        }
        if(Read(Slot.Experience) is {Fraction:>=0} xp)
        {
            float x=L(bx+10,bw-22);
            p.Bar(x,y+1,bw-22,f.XpText?21:13,xp.Fraction,Tint(t.Accent==0xe4ba7b?0xffc047:t.Accent),mirror,minimal);
            if(f.XpText||xp.Value=="MAX")p.Caption(x+10,y-1,xp.Value,16,ink,bw-42,1);
        }
        float size=minimal?69:rpg?143:136;
        float mx=L(0,size),my=minimal?48:10;
        if(med)
        {
            if(!minimal)p.Sprite(Motif.Medal,mx-1,my+2,size+2,size+2,new Color(12,6,3,200));
            p.Sprite(minimal?Motif.Badge:Motif.Medal,mx,my,size,size,new Color(230,215,195));
            if(f.Emblem!=0)p.Sprite(f.Emblem==1?Motif.Helm:Motif.Scout,mx+size*.255f,my+size*.26f,size*.49f,size*.49f);
            if(level!=null)
            {
                float font=f.Emblem==0?size*.35f:18;
                p.Caption(mx+size*.21f,my+size*(f.Emblem==0?.535f:.685f)-font*.55f,level.Value,font,Tint(0xffd178),size*.58f,1);
            }
        }
        if(badge)
        {
            float sx=med?mx+(size-40)/2:L(4,40),sy=med?my+size*.72f:49;
            if(f.Glow&&!minimal)p.Sprite(Motif.Glow,sx-16,sy-16,72,72);
            p.Sprite(Motif.Badge,sx,sy,40,40);
            p.Caption(sx+5,sy+9,points!.Compact??("+"+points.Value),18,Tint(0xffebab),30,1);
        }
    }

    private static Motif EffectSymbol(Slot id,string value)
    {
        if(value.Contains("Road",StringComparison.OrdinalIgnoreCase))return Motif.Boot;
        if(value.Contains("Fruit",StringComparison.OrdinalIgnoreCase))return Motif.Berries;
        if(value.Contains("Hungry",StringComparison.OrdinalIgnoreCase))return Motif.Cook;
        if(value.Contains("Health",StringComparison.OrdinalIgnoreCase))return Motif.Heal;
        return Symbol(id);
    }
    private void Tiles(Paint p,Skin skin,CardState c,Slot id,Readout[] rows,long now,float height,Layout layout,bool editing)
    {
        var pref=c.Timers??EffectOptions.Default;
        if(id!=Slot.Food||pref.Joined==0){TileRun(p,skin,c,id,rows,now,height,0,rows.Length);return;}
        int total=0;
        for(int pass=0;pass<2;pass++)
        {
            int offset=0;
            for(int cat=0;cat<4;cat++)
            {
                var slot=Slot.Food+cat;
                if(cat>0&&(!layout.Hidden((int)slot)||!pref.Includes(cat)))continue;
                var list=cat==0?rows:editing?PreviewEffects(slot,layout[(int)slot].Timers):_feed?.Listing(slot,now)??[];
                if(pass==1)TileRun(p,skin,c,slot,list,now,height,offset,total);
                offset+=Math.Min(pref.Rows,list.Length);
            }
            total=offset;
        }
    }
    private static void TileRun(Paint p,Skin skin,CardState c,Slot id,Readout[] rows,long now,float height,int offset,int total)
    {
        var prefs=c.Timers??EffectOptions.Default;
        var count=Math.Min(prefs.Rows,rows.Length);
        int per=Math.Min(total,prefs.Columns);
        if(per<=0)return;
        int lines=(total+per-1)/per;
        float size=Math.Min(72*skin.IconSize/100f,Math.Min(408f/(prefs.Down?lines:per),height/(prefs.Down?per:lines)))-4;
        for(int i=0;i<count;i++)
        {
            var e=rows[i];if(e.Until<=now)continue;
            int pos=offset+i;
            float x=(prefs.Down?pos/per:pos%per)*(size+4),y=(prefs.Down?pos%per:pos/per)*(size+4);
            bool warn=e.Alert&&!e.Label.Contains("On the Road",StringComparison.OrdinalIgnoreCase);
            var frame=id==Slot.Penalties?Motif.Harm:id==Slot.Benefits?Motif.Good:Motif.Tile;
            if(!p.Sprite(frame,x,y,size,size,warn?new Color(255,174,124):null))p.Box(x,y,size,size,Tint(0x181510),5);
            p.Sprite(EffectSymbol(id,e.Label),x+size*.1f,y+size*.05f,size*.8f,size*.72f);
            if(e.Rank!=null)p.Caption(x+3,y+1,e.Rank,12,Gold,size-7,2);
            if(e.Value!="—")
                p.Caption(x+4,y+size*.635f,e.Timer??e.Value,Math.Min(18,size*.28f),Tint(warn?0xffce84:skin.Text),size-8,1);
            if(prefs.Labels||id is Slot.Benefits or Slot.Penalties && !e.Label.Contains("Road",StringComparison.OrdinalIgnoreCase))
            {
                var label=e.Compact??e.Label;
                p.Caption(x+3,y+size*.31f,label,14,Tint(skin.Text),size-6,1);
            }
        }
    }
}
