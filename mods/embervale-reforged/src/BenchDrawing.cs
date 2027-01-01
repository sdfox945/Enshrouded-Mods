using Kiln;

namespace EmbervaleReforged;

internal interface IBenchCanvas
{
    void Panel(BenchBox box, uint color, float radius = 0, float border = 0);
    void Text(BenchBox box, string text, float size, uint color, bool bold, int align);
    void Icon(BenchBox box, uint id);
}

// Logical coordinates are projected once, by the canvas. Input uses the inverse projection.
internal sealed partial class BenchDrawing
{
    private const uint Ivory = 0xfff0d6ff, Gold = 0xf6c372ff, Muted = 0xc0bbc0ff, Rule = 0xb99e765c;
    private const uint Slate = 0x191b29ff, Soft = 0x242735ff, Amber = 0xffbc47ff;
    private const uint Good = 0xbfe499ff, Bad = 0xff9583ff;
    private static readonly string[] Categories = ["All", "Weapons", "Armor", "Shields", "Rings", "Other"];
    private IBenchCanvas _canvas = null!;
    private BenchState _state = null!;
    private BenchPort _port;
    private float _x, _y;
    private bool _showFocus;
    private Func<uint,string?>? _gemDescription;
    private Func<uint,GemReadout?>? _gemDetails;
    private GemTip? _gemTip;
    internal BenchBox GemInfoArea { get; private set; }
    public readonly BenchScroll Scroll = new();
    public BenchControl Hover { get; private set; }
    public string? Tip { get; private set; }
    public readonly List<(BenchControl Control, BenchBox Box)> Controls = [];

    private static uint Tint(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Uncommon => 0xa7d98bff, ItemRarity.Rare => 0x82c4ffff,
        ItemRarity.Epic => 0xda8bf7ff, ItemRarity.Legendary => Amber, _ => Ivory,
    };

    private void Line(float x, float y, float w, uint color = Rule) =>
        _canvas.Panel(new(x, y, w, 1.4f), color);

    private void Diamond(float x, float y, int radius, bool full)
    {
        // These marks are drawn as geometry because the game font lacks diamond and arrow glyphs.
        for (int dy = 1-radius; dy < radius; dy++)
        {
            int width = radius - Math.Abs(dy);
            uint rim = full ? 0xffda80ff : 0xa09badff;
            _canvas.Panel(new(x-width,y+dy,width*2,1.1f),rim);
            if (width <= 2) continue;
            if (!full) _canvas.Panel(new(x-width+2,y+dy,2*width-4,1.1f),Slate);
            else
            {
                _canvas.Panel(new(x-width+2,y+dy,width-2,1.1f),dy < 0 ? 0xffbe48ff : 0xd97c11ff);
                _canvas.Panel(new(x,y+dy,width-2,1.1f),dy < 0 ? 0xf39c21ff : 0xffb635ff);
            }
        }
    }

    private void Arrow(float x, float y)
    {
        _canvas.Panel(new(x-10,y-1,19,2),Gold);
        for (int d = -7; d <= 7; d++)
            _canvas.Panel(new(x+7-Math.Abs(d),y+d-0.5f,3,1.2f),Gold);
    }

    private void Text(float x, float y, float w, float h, string text, float font = 22,
        uint color = Ivory, bool bold = false, int align = 0) =>
        _canvas.Text(new(x, y, w, h), text, font * _port.Text, color, bold, align);

    private void Button(BenchBox b, BenchControl control, string text, bool selected = false, bool enabled = true,
        bool primary = false, float font = 22)
    {
        enabled &= control.Command == BenchCommand.Close || (!_state.Waiting &&
            (!_state.Reviewing || control.Command is BenchCommand.Cancel or BenchCommand.Confirm));
        bool hover = enabled && b.Contains(_x, _y);
        bool focus = enabled && _showFocus && control == _state.Focus;
        if (enabled) Controls.Add((control,b));
        if (hover) Hover = control;
        uint fill = !enabled ? 0x222431ff : primary ? hover ? 0xd68a21ff : 0xae6212ff
            : selected ? 0x513822ff : hover || focus ? 0x3b3740ff : Soft;
        uint edge = focus ? Ivory : !enabled ? 0x555561ff : selected || primary || hover ? Amber : 0x78747cbb;
        if (selected || primary && enabled) _canvas.Panel(b.Inset(-3), 0xf3972020, 6);
        _canvas.Panel(b, fill, 4);
        if (enabled && (selected || primary))
        {
            for (int i=0; i<12; i++)
            {
                uint shine = (uint)((12-i)*(primary ? 5 : 3));
                _canvas.Panel(new(b.X+2,b.Y+2+i*(b.H-4)/12,b.W-4,(b.H-4)/12+.1f),0xffb93700|shine);
            }
        }
        _canvas.Panel(b, edge, 4, focus ? 2.6f : selected || primary ? 1.8f : 1);
        if (primary && enabled)
        {
            Line(b.X+11,b.Y+4,b.W-22,0xffdc8699);
            Line(b.X+11,b.Bottom-5,b.W-22,0x733600ff);
        }
        if (text.Length > 0)
            _canvas.Text(b.Inset(5), text, font*_port.Text, enabled ? Ivory : Muted, true, 1);
    }

    public void Draw(IBenchCanvas canvas, BenchPort port, BenchState state, float mouseX, float mouseY,
        bool showFocus, bool pad, long now,Func<uint,string?>? gemDescription=null,Func<uint,GemReadout?>? gemDetails=null)
    {
        _canvas = canvas;
        _gemDescription=gemDescription;
        _gemDetails=gemDetails;
        _gemTip=null;
        GemInfoArea=default;
        state.GemStatScrollLimit=0;
        _state = state;
        _port = port;
        _x = mouseX;
        _y = mouseY;
        _showFocus = showFocus;
        Hover = default;
        Tip = null;
        Controls.Clear();
        float w = port.Width, h = port.Height;
        var outer = new BenchBox(0, 0, w, h);
        canvas.Panel(outer.Inset(-6), 0x08091288, 10);
        canvas.Panel(outer, 0x141724f9, 7);
        canvas.Panel(outer, 0xb88d51ff, 7, 1.6f);
        canvas.Panel(outer.Inset(5), 0x87673c88, 5, 1);
        foreach (float px in new[] { 6f, w-6 })
        {
            Diamond(px,6,5,true);
            Diamond(px,h-6,5,true);
        }
        var progress=state.View.Progress;
        if (progress==null)
        {
            Text(40,30,w-140,65,"Ember Crucible",32,Gold,true);
            Text(40,135,w-120,100,state.View.Issue,23,Muted);
            Button(new(w-76,20,43,43),new(BenchCommand.Close),"×",font:31);
            return;
        }
        canvas.Icon(new(30,9,64,64),progress.Current.Icon);
        Text(105,10,367,61,$"{progress.Current.Title} {ForgeProgress.Numerals[progress.Tier]}",Math.Min(24,22/port.Text),Gold,true);
        canvas.Panel(new(480,22,1.5f,38),Rule);
        Text(502,10,210,61,"Gear Bench",31,Ivory,true);
        float stat=Math.Min(19,19/port.Text);
        Text(w-759,15,187,50,state.View.Character>0 ? $"Character Level {state.View.Character}" : "Level pending",stat,Ivory,true,1);
        Text(w-571,15,183,50,state.View.Flame>0 ? $"Flame Strength {state.View.Flame}" : "Flame pending",stat,Ivory,true,1);
        int limit=progress.BaseLimit(state.View.Character,state.View.Flame);
        Text(w-387,15,291,50,limit>0 ? $"Gear Base Level Limit {limit}" : "Progress pending",stat,Gold,true,1);
        if (new BenchBox(w-387,15,291,50).Contains(mouseX,mouseY))
            Tip="Base level is gear level before bonuses.\nUnlocked enhancements add to displayed level.";
        Button(new(w-76,20,43,43), new(BenchCommand.Close), "×", font: 31);
        Line(32,80,w-64);
        Tabs(32,w-64);
        Line(32,h-68,w-64);
        float col = w/3;
        canvas.Panel(new(col,151,1.4f,h-242), Rule);
        canvas.Panel(new(col*2,151,1.4f,h-242), Rule);
        if (state.View.Token == Guid.Empty)
        {
            Text(42, 122, col-80, 150, state.View.Status, 25);
            return;
        }
        if (state.Station) StationPage(col,h-89,progress,now);
        else
        {
            Browser(32,col-62,h-89);
            if (state.GemPage) GemModes(col*2+28,col-61);
            if (state.Item is { } item)
            {
                if (state.GemPage) SelectedGem(col+34,col-68,h-89,item);
                else Selected(col+34,col-68,h-89,item);
                if (state.WorkshopPage) WorkshopPanel(col*2+28,col-61,h-89,item,now);
                else Operations(col*2+28,col-61,h-89,item,now);
                if (state.Breakdown && !state.GemPage) Breakdown(col+30,col-60,h-89,item,progress);
            }
            else Empty(col,h-89);
        }
        Footer(w,h,pad);
        if (_gemTip is { } gemTip && !state.Reviewing) DrawGemTip(gemTip,col,h);
        else if (Tip is {Length:>0} tip && !state.Reviewing) DrawTip(tip,col,h);
    }

    // UiDraw.Tooltip is tied to the previous widget. These rows and diamonds are custom draw
    // commands, so paint their details explicitly, including when a controller owns focus.
    private void DrawTip(string tip,float col,float height)
    {
        string[] lines=tip.Split('\n');
        float w=Math.Min(470,col-28);
        if (_state.Action==ForgeAction.Enhance)
            lines=lines.SelectMany(text=>EnhancementText.Wrap(text,Math.Clamp((int)((w-28)/(10*_port.Text)),28,52))).ToArray();
        float line=32*_port.Text;
        float h=line*lines.Length+32;
        float x=_showFocus ? col*1.5f-w/2 : _x>col*2 ? _x-w-24 : _x+24;
        float y=_showFocus ? 384-h/2 : Math.Clamp(_y-h/2,94,height-82-h);
        var b=new BenchBox(Math.Clamp(x,22,col*3-w-22),y,w,h);
        _canvas.Panel(b.Inset(-4),0x080914aa,8);
        _canvas.Panel(b,Slate,5);
        _canvas.Panel(b,Gold,5,1.4f);
        for (int i=0;i<lines.Length;i++)
            Text(b.X+17,y+16+i*line,w-34,line,lines[i],19,i==0?Gold:Ivory,i==0);
    }

    private void Footer(float w,float h,bool pad)
    {
        float at=36, factor=Math.Min(1.15f,(w-100)/1640f);
        void Key(string key)
        {
            float width=Math.Max(36,17+key.Length*12)*factor;
            _canvas.Panel(new(at,h-53,width,35),0x202331ff,4);
            _canvas.Panel(new(at,h-53,width,35),0xbda87ddd,4,1.3f);
            Text(at+3,h-53,width-6,34,key,17,Ivory,true,1);
            at+=width+6;
        }
        void Label(string label,int width)
        {
            Text(at+2,h-56,(width-8)*factor,41,label,Math.Min(16,17/_port.Text),Gold);
            at+=width*factor+9;
        }
        Key(pad?"B":"Esc"); Label(_state.Reviewing?"Cancel":_state.Returning?"Back":"Close",83);
        if (_state.Reviewing)
        {
            Key(pad?"D-pad":"Left"); if(!pad) Key("Right"); Label("Choose",96);
        }
        else
        {
            if (!_state.Station) { Key(pad?"LB":"PgUp"); Key(pad?"RB":"PgDn"); Label("Category",107); }
            Key(pad?"X":"Q"); if (!pad) Key("E"); Label("Operation",128);
            if (!_state.Station)
            {
                Key(pad?"Y":"F"); Label("Can afford",112);
                Key(pad?"L3":"Shift+F"); Label("Ineligible",108);
            }
            if (_state.Item!=null || _state.Station) { Key(pad?"R3":"Tab"); Label("Details",95); }
            if (_state.Action==ForgeAction.Reforge && _state.Available)
            {
                Key(pad?"LT":"Shift"); Key(pad?"RT":"Ctrl"); Label("Accelerate",135);
            }
        }
        Key(pad?"A":"Enter"); Label("Select",85);
    }

    private void Tabs(float x,float w)
    {
        string[] labels=["Enhance Equipment","Upgrade Rarity","Reforge Level","Gem Forge","Upgrade Crucible"];
        float tab=(w-32)/5;
        for (int i=0;i<5;i++)
            Button(new(x+i*(tab+8),91,tab,45),new(BenchState.Tabs[i]),labels[i],
                _state.Tab==i,font:Math.Min(21,21/_port.Text));
    }

    private bool PointAt(BenchBox box,BenchCommand command,int index)
    {
        bool active=!_state.Reviewing && (_showFocus ? _state.Focus==new BenchControl(command,index) : box.Contains(_x,_y));
        if (active) _canvas.Panel(box.Inset(-2),Ivory,4,1.5f);
        return active;
    }

    private void Browser(float x, float w, float bottom)
    {
        if (_state.CanFollowUpgrade)
            Button(new(x,148,w,37),new(BenchCommand.NewSlot),"Enhance New Slot",primary:true,font:18);
        else if (_state.GemPage)
        {
            Text(x,145,w*.52f,39,"Equipment & gems",20,Ivory,true);
            var filter=new BenchBox(x+w*.52f,148,w*.48f,37);
            Button(filter,new(BenchCommand.InventoryOnly),"",_state.InventoryOnly,font:16);
            var check=new BenchBox(filter.X+12,filter.Y+9,19,19);
            _canvas.Panel(check,_state.InventoryOnly ? Gold : Rule,3,1.7f);
            if (_state.InventoryOnly)
            {
                for (int i=0;i<4;i++) _canvas.Panel(new(check.X+4+i,check.Y+9+i,2.4f,2.4f),Gold);
                for (int i=0;i<8;i++) _canvas.Panel(new(check.X+7+i,check.Y+12-i,2.4f,2.4f),Gold);
            }
            Text(check.Right+9,filter.Y,filter.Right-check.Right-14,filter.H,"Inventory only",16,Ivory,true);
        }
        else Text(x,145,w,39,"Equipment",24,Ivory,true);
        var show=new BenchBox(x,190,w*.56f,40);
        var afford=new BenchBox(x+w*.56f+7,190,w*.44f-7,40);
        Button(show,new(BenchCommand.Show),_state.ShowIneligible ? "Show ineligible · On" : "Show ineligible",_state.ShowIneligible,font:19);
        Button(afford,new(BenchCommand.Filter),_state.OnlyAffordable ? "Can afford · On" : "Can afford",_state.OnlyAffordable,font:19);
        if (show.Contains(_x,_y) || afford.Contains(_x,_y))
            Tip="Show ineligible keeps locked gear visible.\nCan afford filters eligible pieces only.\nFor reforging it checks one level.";
        float third = (w-12)/3;
        for (int i=0; i < Categories.Length; i++)
            Button(new(x + i%3*(third+6), 237 + i/3*46, third,41), new(BenchCommand.Category,i),
                Categories[i], (int)_state.Group == i, font:20);

        const float top = 334;
        int count = _state.Rows.Count;
        int page = Math.Max(1,(int)((bottom-top) / (94 * Math.Clamp(_port.Text, .88f, 1.28f))));
        _state.SetPage(page);
        Scroll.Set(new(x,top,w,bottom-top-6),_state);
        if (count == 0) return;
        float step = (bottom-top)/page;
        float width = count > page ? w-25 : w;
        if (Scroll.Rail.H>0)
        {
            var rail=Scroll.Rail;
            var thumb=Scroll.Thumb;
            bool hover=rail.Contains(_x,_y) || Scroll.Dragging;
            _canvas.Panel(new(rail.X+8,rail.Y,9,rail.H),0x393847ff,3);
            _canvas.Panel(new(rail.X+(hover?5:8),thumb.Y,hover?15:9,thumb.H),
                Scroll.Dragging ? Ivory : hover ? Amber : Gold,3);
        }
        for (int i = 0; i < page && _state.Scroll+i < count; i++)
        {
            int index = _state.Rows[_state.Scroll+i];
            var gear = _state.View.Gear[index];
            float y = top+step*i;
            var b = new BenchBox(x,y,width,step-8);
            var control = new BenchControl(BenchCommand.Item,index);
            Button(b,control,"",index == _state.Row);
            float icon = Math.Min(b.H-10,90);
            var tile = new BenchBox(x+7, y+(b.H-icon)/2, icon, icon);
            _canvas.Panel(tile, Tint(gear.Rarity) & 0xffffff00 | 0x28,3);
            _canvas.Panel(tile,Tint(gear.Rarity) & 0xffffff00 | 0x99,3,1);
            _canvas.Icon(tile.Inset(4),gear.Key.Type);
            float left = tile.Right + 16;
            float room = b.Right-left-11;
            bool enhancing=_state.Action==ForgeAction.Enhance;
            bool complete=enhancing && gear.CompleteTrack;
            int referral=enhancing ? _state.View.Workshop?.ReferralCraftsmen(gear)??0 : 0;
            bool locked=!complete && referral==0 && (_state.WorkshopPage
                ? _state.View.Workshop?.Reason(gear,_state.Action)!="" : !gear.Can(_state.Action));
            if (locked)
            {
                Padlock(tile);
            }
            Text(left,y+4,room,b.H*.57f,gear.Name,22,locked?Muted:Ivory,true);
            string level = gear.Level>0 ? $"Lv. {gear.Level}" : gear.Kind;
            string detail = gear.Loose ? $"{level} · {gear.Kind}" : _state.Copies.TryGetValue(index,out int copy)
                ? $"{level}  ·  Copy {copy}" : $"{level}  ·  {gear.Rarity}";
            Text(left,y+b.H*.61f,room*.64f,b.H*.31f,detail,18,Tint(gear.Rarity));
            if (gear.Loose && !locked) Text(left+room*.64f,y+b.H*.61f,room*.36f,b.H*.31f,$"#{index-(_state.View.Gear.Length-_state.View.Workshop!.Gems.Length)+1}",17,Gold,true,2);
            else if (complete) Text(left+room*.64f,y+b.H*.61f,room*.36f,b.H*.31f,EnhancementText.Complete,16,Good,true,2);
            else if (referral!=0) Text(left+room*.64f,y+b.H*.61f,room*.36f,b.H*.31f,
                EnhancementText.Single(referral) ? EnhancementText.Craftsmen(referral) : EnhancementText.VisitArtisan,17,Gold,true,2);
            else if (locked) Text(left+room*.64f,y+b.H*.61f,room*.36f,b.H*.31f,"Locked",17,Muted,true,2);
            else if (gear.Equipped) Text(left+room*.64f,y+b.H*.61f,room*.36f,b.H*.31f,"Equipped",18,Gold,true,2);
            if (Hover==control && gear.Loose)
                _gemTip=new(gear.Gem,gear.GemName??gear.Name,gear.Rarity,gear.GemLevel,gear.Kind);
            else if (Hover == control || (_showFocus && _state.Focus == control && gear.Name.Length > 40))
                Tip = $"{gear.Name}\n{gear.Kind} · {gear.Rarity}" + (gear.Level>0 ? $" · Level {gear.Level}" : "") +
                    $"\n{gear.Unlocked} / {gear.Slots} unlocked" +
                    (gear.GemName == null ? "" : $"\n{gear.GemName}") +
                    (gear.DurabilityMax>0 ? $"\nDurability {gear.Durability} / {gear.DurabilityMax}" : "");
        }
    }

    private void Selected(float x,float w,float bottom,ForgeGear item)
    {
        Text(x, 150,w,60,item.Name,31,Tint(item.Rarity),true);
        string level = item.Level>0 ? $"Level {item.Level}  ·  " : "";
        Text(x,212,w,32,$"{item.Rarity}  ·  {level}{item.Kind}",22,Ivory,true);
        if (!item.Loose && item.Base>0 && item.Inspection!=EnhancementInspection.MissingLevel)
            Text(x,246,w,29,EnhancementText.BaseAndRanks(item.Base,item.Unlocked),17,Muted);
        if (_state.Action==ForgeAction.Enhance && !item.Loose)
        {
            SelectedEnhancements(x,w,bottom,item);
            return;
        }
        float lower = bottom-(item.HasSocket ? 242 : 151);
        float icon = Math.Min(w*.83f, lower-282);
        float cx = x+w/2, cy = 278+(lower-278)/2;
        for (int i=15; i>0; i--)
        {
            float r = icon*.58f*i/15;
            _canvas.Panel(new(cx-r,cy-r,r*2,r*2), Tint(item.Rarity) & 0xffffff00 | 0x03, r);
        }
        _canvas.Icon(new(cx-icon/2,cy-icon/2,icon,icon), item.Key.Type);
        Line(x,lower,w);
        if (item.Loose)
        {
            Text(x,lower+12,w,45,$"Loose gemstone · Level {item.Level}",23,Gold,true,1);
            Text(x,lower+62,w,50,item.Kind,20,Muted,false,1);
            return;
        }
        var durability = item.Durability is { } d && item.DurabilityMax is { } max && max > 0
            ? $"Durability  {d} / {max}" : _state.Copies.TryGetValue(_state.Row,out int copy) ? $"Copy {copy}" : item.Kind;
        Text(x,lower+5,w*.69f,39,durability,19,Muted);
        Text(x+w*.69f,lower+5,w*.31f,39,item.Equipped ? "Equipped" : "Carried",18,Gold,true,2);
        Text(x,lower+48,w*.59f,38,"Enhancements",23,Ivory,true);
        Text(x+w*.59f,lower+48,w*.41f,38,$"{item.Unlocked} / {item.Slots} unlocked",17,Muted,false,2);
        bool preview = item.CanUpgrade && _state.Action == ForgeAction.Rarity;
        int slots = item.Slots + (preview ? 1 : 0);
        if (slots == 0) Text(x,lower+86,w,46,"No enhancement slots",19,Muted);
        for (int i=0; i<slots; i++)
        {
            float at = cx+(i-(slots-1)*.5f)*57;
            bool active = (item.OpenMask & (1<<i)) != 0;
            bool next = i == item.Slots;
            var b = new BenchBox(at-20,lower+91,40,40);
            if (next)
            {
                _canvas.Panel(b,Gold,6,1.4f);
                Text(at-19,b.Y,38,39,"+",25,Gold,false,1);
            }
            else
            {
                Diamond(at,b.Y+20,19,active);
                if (!active && _state.Action==ForgeAction.Enhance && i<_state.Target)
                {
                    _canvas.Panel(b.Inset(6),i==item.Unlocked ? Gold : Good,4,1.5f);
                    Text(at-10,b.Y,20,40,"+",19,Good,true,1);
                }
            }
            if (PointAt(b,BenchCommand.Detail,i))
            {
                string perk = item.Perks is { } perks && i<perks.Length ? perks[i] : "";
                string status = next ? "New · locked after upgrade" : active ? "Unlocked" : "Locked · use Enhance Equipment";
                Tip = $"Enhancement {i+1}  ·  {status}" + (string.IsNullOrWhiteSpace(perk) ? "" : $"\n{perk}");
            }
        }
        if (!item.HasSocket) return;
        Line(x,lower+149,w);
        Text(x,lower+153,w,36,"Gem socket",23,Ivory,true);
        if (item.Gem != 0)
        {
            var socketIcon=new BenchBox(x,lower+190,52,52);
            _canvas.Icon(socketIcon,item.Gem);
            if (socketIcon.Contains(_x,_y))
                _gemTip=new(item.Gem,item.GemName??"Socketed gem",null,item.GemLevel,"Equipment socket");
            Text(x+66,lower+190,w-66,52,$"{item.GemName} · Lv. {item.GemLevel}",20);
        }
        else Text(x,lower+190,w,46,item.SocketRead ? "Empty socket" : "Gem information unavailable",20,Muted);
    }

    private void SelectedEnhancements(float x,float w,float bottom,ForgeGear item)
    {
        int slots=Math.Clamp(item.Slots,0,5);
        const float step=38;
        float lower=bottom-84-step*Math.Max(1,slots);
        float icon=Math.Min(w*.76f,lower-282);
        float cx=x+w/2, cy=(lower+278)/2;
        for (int i=9;i>0;i--)
        {
            float radius=icon*.58f*i/9;
            _canvas.Panel(new(cx-radius,cy-radius,radius*2,radius*2),Tint(item.Rarity)&0xffffff00|0x04,radius);
        }
        _canvas.Icon(new(cx-icon/2,cy-icon/2,icon,icon),item.Key.Type);
        Line(x,lower,w);
        string identity=_state.Copies.TryGetValue(_state.Row,out int copy) ? $"Copy {copy}" : item.Kind;
        Text(x,lower+4,w*.64f,29,identity,17,Muted);
        Text(x+w*.64f,lower+4,w*.36f,29,item.Equipped ? "Equipped" : "Backpack",17,Gold,true,2);
        Text(x,lower+35,w*.53f,34,EnhancementText.Track,22,Ivory,true);
        Text(x+w*.53f,lower+35,w*.47f,34,EnhancementText.Ranks(item.Unlocked,item.Slots),17,Muted,false,2);
        if (slots==0) Text(x,lower+69,w,39,EnhancementText.NoRanks,17,Muted);
        for (int i=0;i<slots;i++)
        {
            float y=lower+72+i*step;
            bool earned=(item.OpenMask & (1<<i))!=0;
            bool next=!earned && i==item.Unlocked;
            var rect=new BenchBox(x,y,w,step-2);
            bool focus=PointAt(rect,BenchCommand.Detail,i);
            _canvas.Panel(rect,focus ? 0x383648ff : next ? 0x403425ff : Soft,3);
            if (next) Line(x+3,y+step-3,w-6,Gold);
            Diamond(x+14,y+17,8,earned);
            if (next) _canvas.Panel(new(x+11,y+14,6,6),Gold,1);
            var bonus=_state.View.Perk(item,i);
            uint color=next ? Gold : earned ? Ivory : Muted;
            float nameAt=w*.25f+23;
            Text(x+28,y,w*.25f-5,step-2,item.Base>0 ? EnhancementText.Level(item.Base+i+1) : $"#{i+1}",16,color,earned||next);
            Text(x+nameAt,y,w-nameAt-8,step-2,bonus?.Summary??EnhancementText.SeeBonus,17,color,earned||next);
            if (focus)
            {
                var detail=bonus?.Detail is { Length:>0 } longer ? $"{bonus.Summary}\n{longer}" : bonus?.Summary??EnhancementText.SeeBonus;
                Tip=EnhancementText.RankDetail(item.Base+i+1,earned ? EnhancementText.Earned : next ? EnhancementText.Next : EnhancementText.Later,detail);
            }
        }
    }

    private void StationPage(float col,float bottom,ForgeProgress p,long now)
    {
        Scroll.Set(default,_state);
        float row=(bottom-198)/p.Tiers.Length;
        Text(32,148,col-58,46,"Crucible progression",27,Ivory,true);
        for(int i=1;i<=p.Tiers.Length;i++)
        {
            var t=p.Tiers[i-1];
            var b=new BenchBox(32,198+(i-1)*row,col-62,row-6);
            Button(b,new(BenchCommand.Tier,i),"",i==_state.SelectedTier);
            float size=Math.Min(b.H-6,56);
            _canvas.Icon(new(b.X+6,b.Y+3,size,size),t.Icon);
            float left=b.X+size+14;
            Text(left,b.Y,b.W-size-122,b.H,$"{ForgeProgress.Numerals[i]}  {t.Name.Replace(" Ember Crucible","").Replace(" Crucible","")}",
                19,i<=p.Tier+1?Ivory:Muted,true);
            string status=i==p.Tier?"Current":i<p.Tier?"Earned":i==p.Tier+1?"Next":"Locked";
            Text(b.Right-104,b.Y,90,b.H,status,16,i==p.Tier?Amber:i<p.Tier?Good:Muted,true,2);
        }
        StationDetails(col,bottom,p,now);
    }

    private void Breakdown(float x,float w,float bottom,ForgeGear item,ForgeProgress p)
    {
        _canvas.Panel(new(x,148,w,bottom-148),Slate,5);
        Text(x+14,150,w-28,52,p.Tier==11 ? "Before Ascendant savings" : "Reforge by base level",23,Gold,true);
        float y=206;
        foreach(var rate in p.Bands)
        {
            int start=Math.Max(item.Base,rate.From-1);
            int end=Math.Min(_state.Target-item.Unlocked,rate.To);
            if(end<=start) continue;
            Line(x+12,y,w-24);
            Text(x+15,y+2,85,48,$"{start}–{end}",18,Ivory,true);
            Text(x+104,y+2,w-116,48,$"{(end-start)*rate.Metal.Needed} {rate.Metal.Name}  ·  {(end-start)*rate.Runes} Runes",17,Muted);
            y+=52;
        }
    }

    private void Operations(float x,float w,float bottom,ForgeGear item,long now)
    {
        bool raise=_state.Action==ForgeAction.Rarity;
        var p=_state.View.Progress!;
        bool review=_state.Reviewing;


        if (!_state.Available) { Locked(x,w,bottom,item,now); return; }
        int target=raise ? item.Base : Math.Max(item.Base+1,_state.Target-item.Unlocked);
        int tier=p.Required(target);
        string heading=raise?"Upgrade":"Reforge";
        Text(x,156,w*.58f,42,review?$"Confirm {heading}":_state.Available?$"{heading} Preview":"Requirements",23,Ivory,true);
        if (tier>0 && p.Enabled)
        {
            int flame=p.FlameNeeded(target);
            string label=p.RequireFlame ? $"Tier {ForgeProgress.Numerals[tier]} · Flame {flame}" : $"Tier {ForgeProgress.Numerals[tier]}";
            Text(x+w*.59f,156,w*.41f,42,label,17,tier>p.Tier || p.RequireFlame && flame>_state.View.Flame ? Bad : Gold,true,2);
        }
        Line(x,200,w);
        float y=210;
        if (raise)
        {
            void Compare(string name,string from,string to,uint before,uint after)
            {
                Text(x,y,w*.39f,33,name,18);
                Text(x+w*.39f,y,w*.23f,33,from,19,before,true,2);
                Arrow(x+w*.675f,y+16);
                Text(x+w*.73f,y,w*.27f,33,to,19,after,true,1);
                Line(x,y+34,w);
                y+=36;
            }
            Compare("Rarity",item.Rarity.ToString(),(item.Rarity+1).ToString(),Tint(item.Rarity),Tint(item.Rarity+1));
            Compare("Item level",$"{item.Level}",$"{item.Level}",Ivory,Ivory);
            Compare("Unlocked",$"{item.Unlocked} / {item.Slots}",$"{item.Unlocked} / {item.Slots+1}",Ivory,Gold);
            if(item.UpgradedFullLevel is { } full) Compare("Fully enhanced",$"{item.FullLevel}",$"{full}",Ivory,Gold);
            Text(x,y,w,54,"Unlock the new slot in Enhance Equipment.",18,Muted);
            y+=58;
        }
        else
        {
            Text(x,y,w,36,$"Level {item.Level} to {_state.Target}   ·   Gear base {item.Base} to {target}",20,Gold,true);
            y+=40;
            if (!review)
            {
                float each=(w-24)/5.6f;
                float at=x;
                var keys=new[]{BenchCommand.First,BenchCommand.Less,BenchCommand.AffordableMax,BenchCommand.More,BenchCommand.Last};
                string[] labels=["Min","−","Affordable","+","Max"];
                for(int i=0;i<5;i++)
                {
                    float width=i==2 ? each*1.6f : each;
                    Button(new(at,y,width,39),new(keys[i]),labels[i],enabled:i!=2 || item.AffordableCap>item.Level,font:i is 1 or 3 ? 25:16);
                    at+=width+6;
                }
                y+=42;
            }
            Text(x,y,w,50,$"Gear Base Level Limit {item.LevelCap-item.Unlocked}  ·  {item.Unlocked} enhancement levels",17,Muted);
            y+=50;
            Text(x,y,w,38,item.SafeCap<item.LevelCap ? $"Split at level {item.SafeCap} · final limit {item.LevelCap}" :
                $"Limit {item.LevelCap}  ·  Affordable to {item.AffordableCap}",17,Gold);
            y+=40;
        }
        Payment(x,w,bottom,y,heading,now);
    }

    private void Payment(float x,float w,float bottom,float y,string action,long now)
    {
        bool review=_state.Reviewing;
        if (_state.Costs.Length>0)
        {
            bool detail=_state.Action is ForgeAction.Reforge or ForgeAction.Improve && _state.Available && !review;
            bool station=_state.Station;
            bool savings=_state.Costs.Any(c=>c.Standard>0);
            Text(x,y,detail?w*.62f:w,38,station ? "Materials" : savings ? "Ascendant price" : "Required materials",21,Ivory,true);
            if (detail) Button(new(x+w*.63f,y,w*.37f,36),new(BenchCommand.Breakdown),"By region",_state.Breakdown,font:17);
            y+=43;
            int columns=_state.Costs.Length>5 ? 2 : 1;
            float step=Math.Min(69,(bottom-142-y)/((_state.Costs.Length+columns-1)/columns));
            float width=columns==2 ? (w-6)/2 : w;
            for (int i=0;i<_state.Costs.Length;i++)
            {
                var cost=_state.Costs[i];
                var b=new BenchBox(x+(i%columns)*(width+6),y+step*(i/columns),width,step-3);
                _canvas.Panel(b,Soft,4);
                _canvas.Panel(b,Rule,4,1);
                if (PointAt(b,BenchCommand.Material,i))
                {
                    Tip=$"{cost.Name}\nBackpack  {cost.Held-cost.Stored}\nMagic Chests  {cost.Stored}\nTotal available  {cost.Held}\nRequired  {cost.Needed}";
                    if (cost.Standard>0) Tip+=$"\nStandard  {cost.Standard}  ·  Saved  {cost.Standard-cost.Needed}";
                }
                float size=Math.Min(54,b.H-4);
                _canvas.Icon(new(b.X+4,b.Y+(b.H-size)/2,size,size),cost.Item);
                float left=b.X+size+9;
                float room=b.Right-left-5;
                bool compact=columns==2;
                string status=cost.Enough?"Met":"Missing";
                bool stack=compact || ((cost.Held>=10000 || cost.Needed>=10000) && b.H>=39);
                if (!stack && station && _state.SelectedTier!=11)
                {
                    Text(left,b.Y,room*.23f,b.H,status,16,cost.Enough?Good:Bad,true);
                    left+=room*.24f;
                    room*=.76f;
                }
                Text(left,b.Y,stack?room:room*.56f,stack?b.H*.50f:b.H,cost.Name,stack?16:18,Ivory,true);
                Text(stack?left:left+room*.56f,stack?b.Y+b.H*.5f:b.Y,stack?room:room*.44f,
                    stack?b.H*.50f:b.H,(stack && station ? status+"  " : "")+$"{cost.Held} / {cost.Needed}",
                    stack?16:18,cost.Enough ? Good:Bad,true,stack?0:2);
            }
        }
        var message=_state.Message;
        if (message.Length==0 && _state.Costs.Any(c=>c.Standard>0) && _state.Affordable)
        {
            var first=_state.Costs[0];
            message=_state.Costs.Length==1
                ? $"Ascendant · Standard {first.Standard} · Saved {first.Standard-first.Needed}"
                : "Ascendant savings applied. Inspect each material for the standard price.";
        }
        if (message.Length==0 && _state.Station && _state.SelectedTier==11 && !_state.Resuming)
            message=_state.View.Progress?.StationIssue is { Length:>0 } blocked ? blocked :
                _state.Costs.Length>0 && !_state.Costs[0].Enough ? "Carry the Placeable Gem Forge in your backpack." : "";
        if (message.Length==0 && _state.Costs.Length>0)
            message=_state.PayLimit ? _state.View.Bridge ? "Consolidate materials into eight inventories or fewer." : "Split payment requires companion 0.4.0."
                : !_state.Affordable ? "Missing materials. "+(_state.View.Storage.Length==0?"Check backpack and Magic Chests.":_state.View.Storage)
                : review ? "Confirm to spend the materials shown." : _state.View.Storage.Length>0 ? _state.View.Storage : "Backpack + Magic Chests / required";
        if (_state.Action==ForgeAction.Enhance && string.IsNullOrEmpty(_state.Message))
        {
            var missing=_state.Costs.Where(c=>!c.Enough).Select(c=>c.Name).ToArray();
            if (missing.Length>0) message=$"Insufficient {string.Join(" and ",missing)}.";
        }
        if (_state.Station && _state.SelectedTier==11 && string.IsNullOrEmpty(message))
            message="Chests containing a spare Placeable Gem Forge are excluded from fusion payments.";
        Text(x,bottom-141,w,69,message,17,_state.Message.Length>0 ? Gold:_state.Affordable?Muted:Bad,true);
        if (!review && _state.Alternative is { } alternative)
            Button(new(x,bottom-64,w,64),new(BenchCommand.Context),alternative,primary:true,font:23);
        else if (review)
        {
            Button(new(x,bottom-64,w*.37f,64),new(BenchCommand.Cancel),"Cancel");
            Button(new(x+w*.39f,bottom-64,w*.61f,64),new(BenchCommand.Confirm),_state.Action==ForgeAction.Recycle ? "Destroy Gem" : _state.Station && _state.SelectedTier==11 && !_state.Resuming ? "Fuse permanently" : "Confirm",primary:true,font:23);
        }
        else
        {
            string label=_state.TimedOut(now) ? "Checking result with host…" :
                _state.Waiting ? _state.ProcessingLabel :
                !_state.Available ? "Locked" : _state.Resuming ? "Resume Upgrade" :
                !_state.ConfirmPurchase ? _state.ActionLabel : _state.Action switch
                {
                    ForgeAction.Improve when _state.Item is { } gem && _state.Target>gem.GemLevel+1=>$"Review {_state.Target-gem.GemLevel} Upgrades",
                    ForgeAction.Improve=>"Review Gem Upgrade",
                    ForgeAction.Socket=>"Review Insertion",
                    ForgeAction.Extract=>"Review Extraction",
                    ForgeAction.Recycle=>"Review Recycling",
                    _=>$"Review {action}"
                };
            Button(new(x,bottom-64,w,64),new(BenchCommand.Review),label,enabled:_state.Available && _state.Affordable,
                primary:true,font:25);
        }
    }
}
