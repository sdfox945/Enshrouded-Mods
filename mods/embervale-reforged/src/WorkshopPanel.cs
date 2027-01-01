using Kiln;

namespace EmbervaleReforged;

internal sealed partial class BenchDrawing
{
    private static readonly string[] GemLabels=["Insert","Extract","Upgrade","Recycle"];
    private void GemModes(float x,float width)
    {
        float step=(width+5)/4;
        for(int i=0;i<GemLabels.Length;i++)
        {
            int mode=(int)ForgeAction.Socket+i;
            Button(new(x+step*i,154,step-5,42),new(BenchCommand.GemMode,mode),
                GemLabels[i],(int)_state.Action==mode,font:Math.Min(17,17/_port.Text));
        }
    }

    private sealed record GemTip(uint Type,string Name,ItemRarity? Rarity,int Level,string Source);

    private void SelectedGem(float x,float width,float bottom,ForgeGear item)
    {
        var shop=_state.View.Workshop!;
        var candidate=_state.Action==ForgeAction.Socket && _state.GemCandidate(false)>=0 &&
            (uint)_state.Target<shop.Gems.Length && (!_state.InventoryOnly || !shop.Gems[_state.Target].Stored)
                ? shop.Gems[_state.Target] : null;
        uint gem=candidate?.Key.Type??item.Gem;
        int level=candidate?.Level??item.GemLevel;
        string name=candidate?.Name??item.GemName??"Gem";
        string holder=candidate is { } chosen ? (chosen.Stored ? $"Magic Chest, gem {chosen.Number}" : $"Backpack, gem {chosen.Number}") :
            item.Loose ? item.Kind : item.Equipped ? "Equipped socket" : "Carried equipment socket";
        var info=_gemDetails?.Invoke(gem);
        var rarity=candidate?.Rarity??(item.Loose ? item.Rarity : info?.Rarity??ItemRarity.Common);
        if (!item.Loose)
        {
            Text(x,153,width,44,item.Name,24,Tint(item.Rarity),true);
            Text(x,197,width,31,item.Gem!=0 ? $"Socketed: {item.GemName}" : "Empty socket",17,Muted);
        }
        if (gem==0)
        {
            Text(x,237,width,60,"Choose a gem to see its effect.",20,Muted,align:3);
            return;
        }
        float y=item.Loose ? 157 : 233;
        var icon=new BenchBox(x,y,68,68);
        _canvas.Icon(icon,gem);
        if (icon.Contains(_x,_y) || _state.Breakdown && (_state.Action!=ForgeAction.Improve || !_state.Available))
            _gemTip=new(gem,name,rarity,level,holder);
        Text(x+82,y,width-82,34,name,22,Tint(rarity),true);
        Text(x+82,y+35,width-82,32,$"{rarity} · Level {level} · {holder}",16,Muted);
        y+=77;
        Line(x,y,width);

        int target=_state.Action==ForgeAction.Improve && _state.Available ? _state.Target : 0;
        var (current,projected)=info?.Values(gem,level,target,_state.View.GemCreep)??([],[]);
        string? description=info?.AtLevel(gem,level,_state.View.GemCreep).Text??_gemDescription?.Invoke(gem);

        if (_state.Breakdown && _state.Action==ForgeAction.Improve && target>level)
        {
            Text(x,y+6,width,38,"Upgrade cost by region",22,Gold,true);
            y+=48;
            foreach (var group in Enumerable.Range(level,target-level).GroupBy(l=>GemProgression.Region(l+1)))
            {
                var cost=shop.UpgradeStep(group.First());
                var profile=shop.Progress.Profile(group.First(),ForgeAction.Improve);
                Text(x,y,width,38,$"{group.First()} to {group.Last()+1} · {group.Sum(l=>shop.UpgradeStep(l).Needed)} {cost.Name} · cap {profile.Cap}",17,Ivory);
                y+=40;
            }
            return;
        }

        if (!string.IsNullOrWhiteSpace(description))
        {
            float paragraph=ParagraphHeight(description,width,18,_state.Breakdown && _state.Action!=ForgeAction.Improve ? 220 : 160);
            Text(x,y+8,width,paragraph,description,18,Ivory,align:3);
            y+=paragraph+12;
        }
        else y+=8;
        bool compare=projected.Length>0;
        if (current.Length==0) return;
        Text(x,y,width*.60f,36,"Gem statistics",20,Gold,true);
        if (compare)
        {
            Text(x+width*.59f,y,width*.19f,36,$"Lv. {level}",16,Muted,true,2);
            Text(x+width*.80f,y,width*.20f,36,$"Lv. {target}",16,Gold,true,2);
        }
        y+=39;
        DrawGemRows(x,y,width,bottom,current,projected);
    }

    private float ParagraphHeight(string description,float width,float font,float max)
    {
        float em=font*_port.Text;
        int columns=Math.Max(12,(int)(width/(em*.52f)));
        int lines=0;
        foreach (var line in description.Split('\n'))
        {
            int used=0;
            lines++;
            foreach (var word in line.Split(' ',StringSplitOptions.RemoveEmptyEntries))
            {
                int count=word.Length+1;
                if (used>0 && used+count>columns) { lines++; used=0; }
                used+=count;
            }
        }
        return Math.Clamp(lines*em*1.20f+6,em+5,max);
    }

    private void DrawGemRows(float x,float y,float width,float bottom,GemStat[] current,GemStat[] target)
    {
        bool compare=target.Length>0;
        float row=Math.Max(34,36*_port.Text);
        int limit=Math.Max(1,(int)((bottom-y-39)/row));
        int max=Math.Max(0,current.Length-limit);
        int offset=Math.Clamp(_state.GemDetailOffset,0,max);
        GemInfoArea=new(x,y,width,bottom-y);
        _state.GemStatScrollLimit=max;
        for (int i=offset;i<Math.Min(current.Length,offset+limit);i++)
        {
            var stat=current[i];
            var future=target.FirstOrDefault(v=>v.Id==stat.Id);
            Line(x,y,width);
            Text(x,y+2,width*(compare ? .54f:.69f),row-3,stat.Label,16,Ivory);
            float at=compare ? .55f:.71f;
            Text(x+width*at,y,width*(compare ? .23f:.29f),row,stat.Text,18,Ivory,true,2);
            if (compare && future!=null)
            {
                bool improved=future.Text!=stat.Text && (future.Amount-stat.Amount)*stat.Benefit>0;
                Text(x+width*.81f,y,width*.19f,row,future.Text,18,improved?Good:Ivory,true,2);
            }
            y+=row;
        }
        if (max>0)
        {
            Button(new(x,bottom-32,45,31),new(BenchCommand.GemStatsPrevious),"Up",enabled:offset>0,font:18);
            Text(x+52,bottom-32,width-106,31,$"{offset+1}–{Math.Min(offset+limit,current.Length)} of {current.Length}",15,Muted,false,1);
            Button(new(x+width-45,bottom-32,45,31),new(BenchCommand.GemStatsNext),"Down",enabled:offset<max,font:18);
        }
    }

    private void DrawGemTip(GemTip gem,float column,float height)
    {
        var info=_gemDetails?.Invoke(gem.Type);
        var values=info?.Values(gem.Type,gem.Level,0,_state.View.GemCreep).Current??[];
        string? description=info?.AtLevel(gem.Type,gem.Level,_state.View.GemCreep).Text??_gemDescription?.Invoke(gem.Type);
        float width=Math.Min(422,column-35), line=30*_port.Text;
        float paragraph=string.IsNullOrWhiteSpace(description) ? 0 : ParagraphHeight(description,width-28,17,_state.Breakdown ? 220 : 144);
        int maxRows=Math.Max(1,(int)((height-355-paragraph)/line));
        bool more=values.Length>maxRows;
        float h=94+paragraph+line*Math.Min(values.Length,maxRows)+(more ? 42 : 21);
        // Only the first two columns may show a tooltip. Leave the purchase area clear.
        float x=_state.Breakdown || _x>=column ? 28 : column+20;
        float y=Math.Clamp(_y-65,151,Math.Max(151,height-h-77));
        var box=new BenchBox(x,y,width,h);
        _canvas.Panel(box.Inset(-4),0x080914aa,7);
        _canvas.Panel(box,Slate,5);
        _canvas.Panel(box,Tint(gem.Rarity??info?.Rarity??ItemRarity.Common),5,1.5f);
        _canvas.Icon(new(x+14,y+13,49,49),gem.Type);
        Text(x+74,y+12,width-86,34,gem.Name,20,Tint(gem.Rarity??info?.Rarity??ItemRarity.Common),true);
        var rarity=gem.Rarity??info?.Rarity;
        Text(x+74,y+48,width-86,32,$"{(rarity.HasValue ? rarity+" · " : "")}Level {gem.Level} · {gem.Source}",16,Muted);
        if (paragraph>0) Text(x+14,y+84,width-28,paragraph,description!,17,Ivory,align:3);
        y+=88+paragraph;
        foreach (var stat in values.Take(maxRows))
        {
            Line(x+14,y,width-28);
            Text(x+14,y,width*.64f,line,stat.Label,15,Ivory);
            Text(x+width*.70f,y,width*.25f,line,stat.Text,17,Gold,true,2);
            y+=line;
        }
        if (more) Text(x+14,y,width-28,29,"More statistics in the Gem Forge.",15,Muted);
    }

    private void WorkshopPanel(float x,float width,float bottom,ForgeGear item,long now)
    {
        var shop=_state.View.Workshop!;
        var action=_state.Action;
        bool enhance=action==ForgeAction.Enhance;
        string title=enhance ? EnhancementText.Heading : GemLabels[(int)action-(int)ForgeAction.Socket]+" Gem";
        float y=enhance ? 154 : 208;
        Text(x,y,width,42,_state.Reviewing ? "Confirm "+title : title,24,Ivory,true);
        y+=47;
        Line(x,y,width);
        y+=7;
        if (enhance)
        {
            int referral=shop.ReferralCraftsmen(item);
            Text(x,y,width,46,EnhancementText.RanksWithCraftsmen(referral!=0 ? referral : item.Workshops,item.Unlocked,item.Slots),19,Gold,true);
            if (item.CompleteTrack || item.Inspection!=EnhancementInspection.Existing)
            {
                EnhancementReferralPanel(x,width,y+54,bottom,item,shop,referral);
                return;
            }
        }
        else
        {
            var cap=shop.Progress;
            Text(x,y,width,39,$"Gem caps · Station {cap.StationCap} / Flame {cap.FlameCap} / Effective {cap.Effective}",16,Gold,true);
        }
        y+=50;
        string reason=shop.Reason(item,action);
        if (action==ForgeAction.Socket && _state.InventoryOnly && _state.GemCandidate(false)<0 && reason.Length==0)
            reason="No matching gems in your inventory. Clear Inventory only to include Magic Chests.";
        if (reason.Length>0)
        {
            Text(x,y,width,130,reason,21,Bad);
            Payment(x,width,bottom,y+133,title,now);
            return;
        }
        if (enhance)
        {
            Text(x,y,width,38,$"Level {item.Level} to {item.Base+_state.Target}   ·   Slots {item.Unlocked} to {_state.Target} of {item.Slots}",20,Good,true);
            y+=44;
            if (!_state.Reviewing)
            {
                float unit=(width-18)/6;
                Button(new(x,y,unit*2,42),new(BenchCommand.First),"Once",font:18);
                Button(new(x+unit*2+6,y,unit,42),new(BenchCommand.Less),"−");
                Button(new(x+unit*3+12,y,unit,42),new(BenchCommand.More),"+");
                Button(new(x+unit*4+18,y,unit*2,42),new(BenchCommand.Last),"Maximum",font:17);
                y+=53;
            }
            var next=_state.View.Perk(item,item.Unlocked);
            Text(x,y,width,60,next!=null ? $"{EnhancementText.Next} · {next.Summary}" : EnhancementText.SeeBonus,18,Muted);
            y+=67;
        }
        else if (action==ForgeAction.Socket)
        {
            var gem=shop.Gems[_state.Target];
            var choice=new BenchBox(x+49,y,width-98,60);
            Text(choice.X+4,choice.Y,choice.W-8,choice.H,"Choose another gem",17,Muted,false,1);
            if (choice.Contains(_x,_y))
                _gemTip=new(gem.Key.Type,gem.Name,gem.Rarity,gem.Level,gem.Stored ? "Magic Chest" : "Backpack");
            if (!_state.Reviewing)
            {
                Button(new(x,y+4,44,53),new(BenchCommand.PrevGem),"‹");
                Button(new(x+width-44,y+4,44,53),new(BenchCommand.NextGem),"›");
            }
            y+=73;
            string problem=shop.InsertionIssue(_state.Target);
            string note=problem.Length>0 ? problem : shop.Progress.FreeInsertion ?
                "Ascendant · Free insertion" : $"Gem level {gem.Level}   ·   {shop.Material(gem.Level).Name}";
            Text(x,y,width,53,note,17,problem.Length>0 ? Bad : Gold,true);
            y+=59;
        }
        else if (action==ForgeAction.Improve)
        {
            int maximum=shop.Maximum(item);
            int count=Math.Max(1,_state.Target-item.GemLevel);
            Text(x,y,width,46,$"Level {item.GemLevel} to {_state.Target} · {count} {(count==1?"upgrade":"upgrades")} · Max {maximum}",19,Good,true);
            y+=49;
            if (!_state.Reviewing)
            {
                var keys=new[]{BenchCommand.First,BenchCommand.Less,BenchCommand.AffordableMax,BenchCommand.More,BenchCommand.Last};
                var labels=new[]{"Next","−","Affordable","+","Max"};
                float step=width/5;
                for (int i=0;i<keys.Length;i++)
                    Button(new(x+i*step,y,step-4,42),new(keys[i]),labels[i],
                        enabled:i!=2 || shop.AffordableTarget(item)>item.GemLevel,font:i==2 ? 14 : 17);
                y+=50;
            }
        }
        else if (action==ForgeAction.Recycle)
        {
            var reward=shop.Material(item.GemLevel);
            Text(x,y,width,60,item.Loose ? "Recycling permanently destroys this gem." :
                $"This destroys the gem. {item.Name} stays with you.",18,Bad,true);
            y+=62;
            _canvas.Icon(new(x,y,52,52),reward.Item);
            Text(x+59,y,width-59,52,$"Receive {shop.Yield(item.GemLevel)} {reward.Name} · Owned {reward.Held}",18,Good,true);
            y+=57;
        }
        else
        {
            Text(x,y,width,70,$"Return {item.GemName} to your backpack at no cost.",19,Good,true);
            y+=78;
        }
        Payment(x,width,bottom,y,title,now);
    }

    private void EnhancementReferralPanel(float x,float width,float y,float bottom,ForgeGear item,WorkshopQuote shop,int referral)
    {
        if (item.CompleteTrack)
        {
            Text(x,y,width,43,EnhancementText.Complete,25,Good,true);
            Text(x,y+47,width,65,EnhancementText.AllUnlocked,19,Muted);
            return;
        }
        if (referral==0)
        {
            Text(x,y,width,104,shop.Reason(item,ForgeAction.Enhance),21,Bad);
            return;
        }

        var bonus=_state.View.Perk(item,item.Unlocked);
        Text(x,y,width,40,EnhancementText.Next,23,Ivory,true);
        Text(x,y+40,width,37,EnhancementText.Level(item.Level+1),20,Gold,true);
        Text(x,y+85,width,58,bonus?.Summary??EnhancementText.SeeBonus,22,Ivory,true);
        float priceAt=y+160;
        if (bonus?.Detail is { Length:>0 } detail)
        {
            Text(x,y+147,width,86,detail.Replace('\n',' '),17,Muted,false,3);
            priceAt=y+245;
        }
        Line(x,priceAt,width);
        Text(x,priceAt+7,width,41,EnhancementText.SeePrice,17,Muted);

        var banner=new BenchBox(x,bottom-133,width,112);
        _canvas.Panel(banner,0x252e3cff,5);
        _canvas.Panel(new(x,banner.Y+5,3,banner.H-10),Gold,1);
        Text(x+15,banner.Y+4,width-30,40,EnhancementText.AvailableAt(referral),22,Gold,true);
        Text(x+15,banner.Y+44,width-30,61,EnhancementText.Obtain(referral),18,Ivory,false,3);
    }
}
