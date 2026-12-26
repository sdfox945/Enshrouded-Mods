using Kiln;
namespace EmbervaleHud;

internal sealed record PackStyle(int Format=0,bool Meter=false,bool NearOnly=false,bool Name=true)
{
    internal static readonly PackStyle Default=new();
    internal bool Valid()=>Format is >=0 and <=3;
}
internal sealed record Encounter(string Name,string? Level,Color Color,float Stun,DamageBadge[] Badges,bool Locked,
    string State,float Distance);
internal sealed partial class PanelEditor
{
    private static readonly Readout[] PickupSamples=[
        new("Purple Berries","+2") {Compact="+2 Purple Berries",Amount=2},
        new("Plant Fiber","+4") {Compact="+4 Plant Fiber",Amount=4},
        new("Wood Logs","+7") {Compact="+7 Wood Logs",Amount=7}];
    private static Motif Illustration(Slot slot,string name)
    {
        if(name.Contains("Berries",StringComparison.OrdinalIgnoreCase))return Motif.Berries;
        if(name.Contains("Fiber",StringComparison.OrdinalIgnoreCase))return Motif.Sprout;
        if(name.Contains("Logs",StringComparison.OrdinalIgnoreCase))return Motif.Logs;
        if(name.Contains("Pickaxe",StringComparison.OrdinalIgnoreCase))return Motif.Pick;
        if(name.Contains("Bonemeal",StringComparison.OrdinalIgnoreCase))return Motif.Flour;
        return Symbol(slot);
    }

    private void DrawGains(Paint p,CardState card,Skin t,long now,bool editing,float height)
    {
        var options=card.Gains??GainStyle.Default;
        var rows=editing?PickupSamples:_feed?.Gains(now)??[];
        int i=0;float step=Math.Min(59,height/options.Limit);
        foreach(var item in rows)
        {
            if(item.Until<=now)continue;
            float fade=editing||!options.Motion||t.Contrast?1:Math.Clamp(Math.Min((now-item.Born)/140f,(item.Until-now)/420f),0,1);
            var surface=p.Soft(fade);
            float y=options.Up?height-(i+1)*step:i*step;
            float x=56+(1-fade)*14;
            string name=item.Label;
            surface.Sprite(Motif.Shade,x+step-15,y,315,step,Tint(0xffffff,Minimal(t)?46:78));
            surface.Sprite(Illustration(Slot.Receipts,name),x,y,step,step,item:item.Item);
            surface.Caption(x+step+6,y+(step-21)/2,item.Compact??name,19*t.TextSize/100f,Tint(t.Text,t.Foreground),282);
            if(++i>=options.Limit)return;
        }
        if(i==0&&!editing&&_feed?.Get(Slot.Receipts,now) is {} legacy)
            Ribbon(p,t,Slot.Receipts,legacy,card,height-64);
    }
    private static void Pack(Paint p,Skin t,CardState c,Readout bag)
    {
        var options=c.Bag??PackStyle.Default;
        bool warning=bag.Warn(c.Warning)||bag.Fraction>=1;
        if(options.NearOnly&&!warning)return;
        bool simple=Minimal(t);
        string s=options.Format switch
        {
            1=>bag.Free??bag.Value,2=>bag.Percent??bag.Value,3=>bag.Value,_=>bag.Compact??bag.Value
        };
        float x=options.Format==3?6:169;
        if(!simple)p.Sprite(Motif.Plank,x+24,19,371-x,66);
        else p.Sprite(Motif.Shade,x,20,406-x,64);
        p.Sprite(Motif.Pack,x,9,83,83);
        p.Caption(x+82,37,s,22*t.TextSize/100f,Tint(warning?0xffb35d:t.Text),279-x,1);
        if(options.Meter)p.Bar(x+82,65,274-x,7,bag.Fraction,Tint(warning?0xf98433:t.Accent),bare:true);
        if(warning)p.Sprite(Motif.Alert,x+52,57,27,27);
    }
    private static bool Minimal(Skin t)=>t.Name is "Minimalist" or "Embervale Minimal";
    private static void Ribbon(Paint p,Skin t,Slot slot,Readout v,CardState c,float y)
    {
        bool equipment=Demand.Gear.Has(slot);
        bool hasMeter=v.Fraction>=0&&c.Mode!=Presentation.Numeric;
        bool warn=v.Alert||v.Warn(c.Warning);
        bool floating=c.Mode==Presentation.Floating;
        string label=equipment&&v.Fraction<0?v.Value:v.Label;
        string number=equipment&&v.Fraction<0?"":v.Format(c.Numbers);
        if(equipment&&c.Bag?.Name==false&&v.Item!=0)label="";
        bool last=slot==Slot.LastHit;
        var ink=Tint(t.Contrast?0xffffff:t.Text,t.Foreground);
        var tint=Tint(warn?0xff8a53:last?v.Label.Contains("Healing")?0x77f5a3u:0xffd271u:t.Accent);
        float size=Math.Min(slot is Slot.Level or Slot.Points or Slot.Experience?52:78,58*t.IconSize*.01f);
        float band=equipment&&v.Fraction<0?Math.Clamp(140+label.Length*12,235,408):408;
        if(!floating)p.Sprite(Motif.Shade,v.Item!=0?size:0,y,band-(v.Item!=0?size:0),70,Tint(t.Back==0x211d22?0xffffffu:0xffead7u,t.Background));
        bool icon=c.Mode!=Presentation.Numeric;
        if(icon)
        {
            var art=last?v.Label.Contains("Healing")?Motif.Heal:Motif.Blade:Illustration(slot,label);
            p.Sprite(art,12,y+34-size/2,size,size,item:v.Item);
            if(warn)p.Sprite(Motif.Alert,48,y+35,23,23);
        }
        float left=icon?16+size:30,w=370-left;
        float textY=y+(hasMeter?12:21);
        bool one=number.Length==0||label.Length==0;
        float portion=one?w:Math.Min(w*.65f,Math.Max(w*.36f,w-number.Length*11-17));
        p.Caption(left,textY,label,20*t.TextSize*.01f,ink,portion);
        if(number.Length>0)p.Caption(one?left:left+portion+7,textY,number,20*t.TextSize*.01f,last||warn?tint:ink,one?w:w-portion-7,2);
        if(hasMeter)
        {
            var fill=slot switch{Slot.Health=>ResourceColor(t,0),Slot.Stamina or Slot.Gliding=>ResourceColor(t,1),
                Slot.Mana or Slot.Breath=>ResourceColor(t,2),Slot.Shroud=>0xffbb37u,_=>t.Accent};
            p.Bar(left,y+40,w,c.Mode==Presentation.Compact?11:17,v.Fraction,warn?tint:Tint(fill),bare:Minimal(t));
        }
    }
    private static readonly Motif[] AffinityArt=[Motif.Blade,Motif.Arrows,Motif.Pick,Motif.Tonic,Motif.Camp,Motif.Tear,Motif.Fog,Motif.Sun];
    private static void Enemy(Paint p,Skin t,Slot id,Readout v,CardState c,float y,float h)
    {
        bool boss=id==Slot.Boss;
        bool party=id is Slot.Opponents or Slot.Nearby;
        bool simple=Minimal(t)||c.Mode==Presentation.Compact;
        var opt=c.Combat??CombatOptions.Default;
        var info=v.Encounter;
        float d=Math.Min(h-4,party?57:76),left=d-5;
        float barWidth=398-left;
        var ink=Tint(t.Text,t.Foreground);
        float th=Math.Min(party?22:28,h*.39f);
        float bar=y+Math.Min(30,h*.45f);
        float top=bar-22;
        if(boss&&!simple)p.Sprite(Motif.Crest,0,y-1,408,40);
        p.Sprite(Motif.Shade,left-26,top-8,434-left,th+39);
        string label=info?.Name??v.Label;
        if(info?.Locked==true)p.Caption(left-4,top,"◆",14,Tint(t.Accent),12);
        p.Caption(left+9,top,label,(boss?22:18)*t.TextSize/100f,ink,barWidth*.62f);
        p.Caption(left+barWidth*.66f,top,info?.State??"",15,Tint(t.Accent),barWidth*.31f,2);
        uint color=id==Slot.Nearby?0x4db582u:ResourceColor(t,0);
        p.Bar(left,bar,barWidth,th,v.Fraction,Tint(color),bare:simple);
        p.Caption(left+16,bar+(th-16)*.5f-1,v.Value,16,ink,barWidth-54,1);
        if(info is {Stun:>0}&&!party)p.Bar(left+10,bar+th,barWidth-34,7,info.Stun,Tint(0xffdc89),bare:true);
        float cy=y+Math.Min(65,h)*.5f-d*.45f;
        if(info?.Level is { } level)
        {
            p.Sprite(simple?Motif.Badge:Motif.Medal,0,cy,d,d);
            p.Caption(d*.23f,cy+d*.32f,level,d*.32f,info.Color,d*.54f,1);
        }
        else p.Sprite(Symbol(id),4,cy,d,d);
        if(info==null||party||simple)return;
        int displayed=0;
        foreach(var badge in info.Badges)
        {
            if(badge.Type<0||badge.Type>=8||badge.Affinity==Affinity.Neutral)continue;
            float x=left+6+displayed*82;
            var (prefix,tone)=badge.Affinity switch
            {
                Affinity.Immunity=>("Ø",0xddd4c5u),Affinity.Resistance=>("−",0x85c8ffu),_=>("+",0xffbd59u)
            };
            p.Sprite(Motif.Shade,x-6,bar+th+7,91,30);
            p.Sprite(AffinityArt[badge.Type],x,bar+th+6,27,27);
            p.Caption(x,bar+th+19,prefix,13,Tint(tone),13);
            p.Caption(x+28,bar+th+12,opt.Factors?badge.Number:badge.Name,14,Tint(tone),52);
            if(++displayed>=4)break;
        }
    }
    private void Ornament(Paint p,Layout view,int index,bool editing,long now,float h)
    {
        var t=view.Appearance(index);var c=view[index];Slot id=(Slot)index;

        if(id==Slot.Receipts){DrawGains(p,c,t,now,editing,h);return;}
        if(Demand.Combat.Has(id))
        {
            var rows=editing?CombatExamples[index-(int)Slot.Target]:_feed?.CombatRows(id,now);
            if(rows==null||rows.Length==0)return;
            var opt=c.Combat??CombatOptions.Default;int count=Math.Min(rows.Length,opt.Rows);
            float step=Math.Min(h/count,id is Slot.Target or Slot.Boss?h:69);
            for(int i=0;i<count;i++)
            {
                var row=rows[i];if(!editing&&row.Until<=now)continue;
                Enemy(p,t,id,row,c,opt.Reverse?h-step*(i+1):step*i,step);
            }
            return;
        }
        if(id==Slot.Character)
        {
            float y=1;
            foreach(var key in CharacterRows)
            {
                if(!view.Hidden((int)key))continue;
                var entry=editing?Examples[(int)key]:_feed?.Get(key,now);
                if(entry==null||key==Slot.Points&&entry.Value=="0")continue;
                Ribbon(p,t,key,entry,c,y);y+=56;
            }
            return;
        }
        var v=editing?Examples[index]:_feed?.Get(id,now);
        if(v==null||id==Slot.Points&&v.Value=="0")return;
        if(id==Slot.Pack)Pack(p,t,c,v);else Ribbon(p,t,id,v,c,(h-70)/2);
    }
}
