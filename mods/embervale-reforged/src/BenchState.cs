using Kiln;

namespace EmbervaleReforged;

internal enum BenchCommand
{
    None, Close, Category, Filter, Item, Rarity, Reforge, First, Less, AffordableMax, More, Last, Review, Confirm, Cancel, Detail, Material, Show, Station, Tier, Breakdown, Context, Return, Enhance, Gems, GemMode, NextGem, PrevGem, NewSlot, InventoryOnly, GemStatsPrevious, GemStatsNext
}

internal readonly record struct BenchControl(BenchCommand Command, int Index = 0);
internal readonly record struct BenchBox(float X, float Y, float W, float H)
{
    public float Right => X + W;
    public float Bottom => Y + H;
    public bool Contains(float x, float y) => x >= X && x < Right && y >= Y && y < Bottom;
    public BenchBox Inset(float pad) => new(X + pad, Y + pad, W - 2 * pad, H - 2 * pad);
}

internal readonly record struct BenchPort(float X, float Y, float Width, float Height, float Unit, float Text)
{
    public static BenchPort Fit(float width, float height, int preference)
    {
        float zoom = Math.Clamp(preference, 75, 150) / 100f;
        float coverage = Math.Clamp(.89f + .33f * (zoom - 1), .80f, .965f);
        float w = width * coverage;
        float h = height * coverage;
        float unit = Math.Min(w / 1480f, h / 850f);
        return new((width - w) / 2, (height - h) / 2, w / unit, h / unit, unit,
            Math.Clamp(zoom * .68f + .32f, .83f, 1.34f));
    }

    public BenchBox Project(BenchBox b) => new(X + b.X * Unit, Y + b.Y * Unit, b.W * Unit, b.H * Unit);
}

internal sealed partial class BenchState
{
    public ForgeView View { get; private set; } = ForgeView.Closed(Guid.Empty, "");
    public GearGroup Group { get; private set; }
    public bool OnlyAffordable { get; private set; }
    public bool ShowIneligible { get; private set; }
    public bool GemPage => WorkshopQuote.IsGem(Action);
    public bool WorkshopPage => GemPage || Action==ForgeAction.Enhance;
    public static readonly BenchCommand[] Tabs = [BenchCommand.Enhance,BenchCommand.Rarity,BenchCommand.Reforge,BenchCommand.Gems,BenchCommand.Station];
    public int Tab => GemPage ? 3 : Action switch { ForgeAction.Enhance=>0, ForgeAction.Reforge=>2, ForgeAction.Station=>4, _=>1 };
    private ForgeAction _gemMode=ForgeAction.Socket;
    private readonly Dictionary<ForgeAction,(GearKey Item,int Target,int Scroll)> _selections=[];
    private GearKey? _newSlot;
    public bool CanFollowUpgrade => _newSlot!=null && Action==ForgeAction.Rarity && !Reviewing && !Waiting;
    public bool Station => Action==ForgeAction.Station;
    public int SelectedTier { get; private set; }
    public bool Breakdown { get; private set; }
    private ForgeAction _equipmentAction = ForgeAction.Rarity;
    public ForgeAction Action { get; private set; }
    public int Row { get; private set; } = -1;
    public int Target { get; private set; }
    public int Scroll { get; private set; }
    public int Page { get; private set; } = 5;
    public List<int> Rows { get; } = [];
    public Dictionary<int,int> Copies { get; } = [];
    public ForgeAction? Feedback { get; private set; }
    public ForgeGear? Item => Row >= 0 ? View.Gear[Row] : null;
    public ForgeCost[] Costs { get; private set; } = [];
    public bool Resuming => Station && View.Progress is { Paid:true } p && SelectedTier==p.Tier+1;
    public bool PayLimit => !WorkshopPage && !Resuming && Costs.Length>0 && Costs.All(c=>c.Enough) &&
        (Station ? View.Progress!.Tiers[SelectedTier-1].Fragmented :
         Item!=null && (Action==ForgeAction.Rarity ? Item.PaymentBlocked : Target>Item.AffordableCap));
    public bool Available => Station ? View.Progress?.StationReason(SelectedTier,View.Flame)=="" :
        Item is { } item && (WorkshopPage ? View.Workshop?.Reason(item,Action)=="" && (Action!=ForgeAction.Socket || GemCandidate(false)>=0) : item.Can(Action));
    public bool Affordable => WorkshopPage ? Item!=null && View.Workshop?.Payable(Item,Action,Target)==true : Resuming || !PayLimit && Costs.Length!=0 && Costs.All(c=>c.Enough);
    private ForgeRequest CurrentRequest => new(View.Token,Station ? -1 : Row,Action,Station ? SelectedTier : Target,View.Visit);
    private int LastTarget(ForgeGear item) => Math.Max(item.Level,Math.Min(item.LevelCap,item.SafeCap));
    public bool Reviewing => _review != null;
    public bool Waiting => _sentAt != 0;
    public bool Refreshing { get; private set; }

    public void BeginRefresh(ForgeRefreshing phase)
    {
        if (Waiting && phase.Visit==View.Visit && phase.Token==View.Token) Refreshing=true;
    }

    public string ProcessingLabel => Refreshing ? "Refreshing…" : Action switch
    {
        ForgeAction.Enhance=>"Enhancing…",
        ForgeAction.Reforge=>"Reforging…",
        ForgeAction.Socket=>"Inserting…",
        ForgeAction.Extract=>"Extracting…",
        ForgeAction.Recycle=>"Recycling…",
        ForgeAction.Improve when GemProgress is { } p=>$"Upgrading… {p.Done} / {p.Total}",
        ForgeAction.Station when SelectedTier==11=>"Fusing…",
        _=>"Upgrading…"
    };
    public string Message { get; private set; } = "";
    public BenchControl Focus { get; private set; }
    private ForgeRequest? _review;
    private long _sentAt;
    private PurchasePreferences _preferences=PurchasePreferences.Default;
    public bool InventoryOnly => _preferences.InventoryOnly;
    public bool ConfirmPurchase => _preferences.Confirms(Action,Station ? SelectedTier : Target);
    public GemOrderProgress? GemProgress { get; private set; }
    public void UpdateProgress(GemOrderProgress progress)
    {
        if (Waiting && progress.Token==View.Token && progress.Visit==View.Visit &&
            progress.Done>(GemProgress?.Done??0))
            GemProgress=progress;
    }

    public void Preferences(PurchasePreferences preferences)
    {
        bool refilter=InventoryOnly!=preferences.InventoryOnly;
        _preferences=preferences;
        if (refilter && GemPage && !Waiting)
        {
            CancelReview();
            ChangeList();
        }
    }
    public int GemCandidate(bool affordable) => View.Workshop?.Selection(affordable,InventoryOnly)??-1;
    public string ActionLabel => Action switch
    {
        ForgeAction.Rarity=>"Upgrade Rarity",
        ForgeAction.Reforge=>"Reforge Equipment",
        ForgeAction.Enhance=>"Enhance Equipment",
        ForgeAction.Socket=>"Insert Gem",
        ForgeAction.Extract=>"Extract Gem",
        ForgeAction.Recycle=>"Recycle Gem",
        ForgeAction.Improve when Item is { } gem && Target>gem.GemLevel+1=>$"Upgrade {Target-gem.GemLevel} Levels",
        ForgeAction.Improve=>"Upgrade Gem",
        _=>"Upgrade Crucible"
    };
    private bool _showSelection;

    public bool Accept(ForgeView view)
    {
        Feedback = null;
        if (view.Open && View.Visit!=Guid.Empty && view.Visit==View.Visit) return false;
        if (!view.Open && (View.Token==Guid.Empty || view.Previous!=View.Token)) return false;
        bool reviewed=Reviewing, sent=Waiting && !view.Refresh;
        ForgeRequest? preserve=null;
        if (_review is { } review && view.Refresh && View.Remap(view,review,out var mapped)) preserve=mapped;
        int position = Rows.IndexOf(Row);
        var previous = Item;
        var oldFocus = Focus;
        if (!view.Open && sent && view.Success==Action) Feedback = view.Success;
        var priorTier=View.Progress?.Tier;
        var previousGem = Action==ForgeAction.Socket && View.Workshop is { } oldShop && (uint)Target<oldShop.Gems.Length
            ? oldShop.Gems[Target].Key : (GearKey?)null;
        View = view;
        if (view.Open || sent) _newSlot=null;
        if (Feedback==ForgeAction.Rarity && previous!=null && view.Workshop!=null &&
            view.Gear.Any(g=>g.Key==previous.Key && g.Slots>previous.Slots && g.Unlocked<g.Slots))
            _newSlot=previous.Key;
        if (view.Open || (sent && view.Success is ForgeAction.Rarity or ForgeAction.Reforge))
            _pinned=null;
        if (view.Open) Returning=false;
        if (view.Open || priorTier!=view.Progress?.Tier)
            SelectedTier=Math.Min(view.Progress?.Tiers.Length ?? 1,(view.Progress?.Tier ?? 0)+1);
        Breakdown=false;
        _review = null;
        if (!view.Refresh)
        {
            _sentAt=0;
            Refreshing=false;
            GemProgress=null;
        }
        if (!view.Refresh || !Waiting) Message=view.Status;
        if (view.Open)
        {
            Group = GearGroup.All;
            Action = ForgeAction.Rarity;
            _gemMode = ForgeAction.Socket;
            _selections.Clear();
            OnlyAffordable = ShowIneligible = false;
            _equipmentAction=Action;
            Scroll = 0;
            previous = null;
            position = 0;
        }
        else if (reviewed && preserve==null && Message.Length==0)
            Message = "The quote changed. Review the updated cost.";

        FilterRows();
        int found = previous==null ? -1 : Rows.FindIndex(i=>View.Gear[i].Key==previous.Key);
        if (found >= 0)
        {
            Row = Rows[found];
            if (Action==ForgeAction.Socket && previousGem!=null && view.Workshop!=null)
            {
                int gemIndex=Array.FindIndex(view.Workshop.Gems,g=>g.Key==previousGem);
                Target=gemIndex>=0 && (!InventoryOnly || !view.Workshop.Gems[gemIndex].Stored) ? gemIndex : Math.Max(0,GemCandidate(OnlyAffordable));
            }
            else if (Action==ForgeAction.Socket && view.Workshop!=null)
                Target=Math.Max(0,GemCandidate(OnlyAffordable));
            else if (Action==ForgeAction.Enhance)
                Target=Math.Clamp(Target,Math.Min(Item!.Slots,Item.Unlocked+1),Item.Slots);
            else if (Action==ForgeAction.Improve && view.Workshop is { } gemShop)
                Target=sent ? Item!.GemLevel+1 :
                    Math.Clamp(Target,Item!.GemLevel+1,Math.Max(Item.GemLevel+1,gemShop.Maximum(Item)));
            else if (!WorkshopPage)
                Target=Item!.CanReforge ? Math.Clamp(Target,Item.Level+1,LastTarget(Item)) : Item.Level;
            Price();
            _showSelection = sent;
            Focus = sent || reviewed || !Available || oldFocus.Command is BenchCommand.Item or BenchCommand.Context ||
                (oldFocus.Command==BenchCommand.Review && !Affordable)
                ? new(BenchCommand.Item,Row) : oldFocus;
        }
        else
        {
            Choose(Rows.Count==0 ? -1 : Rows[Math.Clamp(position,0,Rows.Count-1)]);
            _showSelection = sent || view.Open;
        }
        if (CanFollowUpgrade) Focus=new(BenchCommand.NewSlot);
        else if (Station) Focus=new(BenchCommand.Tier,SelectedTier);
        else if (Item==null && EmptyAction!=null) Focus=new(BenchCommand.Context);
        SetPage(Page);
        if (preserve!=null && preserve==CurrentRequest && Available && Affordable)
        {
            _review=preserve;
            Focus=oldFocus;
        }
        return true;
    }

    private void FilterRows()
    {
        Rows.Clear();
        Copies.Clear();
        EmptyGuide=default;
        if (View.Issue.Length>0) { EmptyGuide=ExplainEmpty(); return; }
        for (int i=0;i<View.Gear.Length;i++)
        {
            var item=View.Gear[i];
            if ((Group==GearGroup.All || Group==item.Group || item.Loose && GemPage) &&
                (View.Eligible(item,_equipmentAction,OnlyAffordable,ShowIneligible,InventoryOnly) ||
                 item.Key==_pinned && (_equipmentAction==ForgeAction.Enhance || item.Can(_equipmentAction))))
                Rows.Add(i);
        }
        if (Rows.Count==0) EmptyGuide=ExplainEmpty();
        foreach (var group in Rows.GroupBy(i => {
            var g = View.Gear[i];
            return (g.Key.Type,g.Name,g.Rarity,g.Level,g.Equipped);
        }).Where(g=>g.Count()>1))
        {
            int number=0;
            foreach (int i in group.OrderBy(i=>View.Gear[i].Key.Serial).ThenBy(i=>View.Gear[i].Key.Entity))
                Copies[i]=++number;
        }
    }

    private void Choose(int index)
    {
        Row = index;
        _showSelection = true;
        Focus = index>=0 ? new(BenchCommand.Item,index) :
            new(EmptyAction!=null ? BenchCommand.Context : BenchCommand.Filter);
        Target = Item==null ? 0 : Action==ForgeAction.Enhance ? Math.Min(Item.Slots,Item.Unlocked+1) :
            Action==ForgeAction.Socket && View.Workshop!=null ? Math.Max(0,GemCandidate(OnlyAffordable)) :
            Action==ForgeAction.Improve ? Item.GemLevel+1 : GemPage ? 0 : LastTarget(Item);
        Price();
    }

    private void ChangeList()
    {
        FilterRows();
        if (Rows.Contains(Row))
        {
            if (Action==ForgeAction.Socket && View.Workshop is { } quote &&
                ((uint)Target>=quote.Gems.Length || InventoryOnly && quote.Gems[Target].Stored ||
                OnlyAffordable && !quote.Payable(Item!,Action,Target))) Target=Math.Max(0,GemCandidate(OnlyAffordable));
            _showSelection=true;
            Price();
            Focus=new(BenchCommand.Item,Row);
        }
        else Choose(Rows.Count==0 ? -1 : Rows[0]);
        SetPage(Page);
    }

    private void RememberSelection()
    {
        if (!Station && Item!=null) _selections[Action]=(Item.Key,Target,Scroll);
    }

    private void RestoreSelection()
    {
        if (!_selections.TryGetValue(Action,out var saved))
        {
            Choose(Row);
            return;
        }
        int same=Rows.FirstOrDefault(i=>View.Gear[i].Key==saved.Item,-1);
        Choose(same<0 ? Row : same);
        if (same<0 || Item==null) return;
        Scroll=saved.Scroll;
        if (Action==ForgeAction.Enhance && Available)
            Target=Math.Clamp(saved.Target,Item.Unlocked+1,Item.Slots);
        else if (Action==ForgeAction.Reforge && Item.CanReforge)
            Target=Math.Clamp(saved.Target,Item.Level+1,LastTarget(Item));
        Price();
    }

    private void Price()
    {
        _review = null;
        Breakdown=false;
        GemDetailOffset=0;
        GemStatScrollLimit=0;
        if (Station)
            Costs = View.Progress==null || Resuming || SelectedTier<=View.Progress.Tier ? [] :
                View.Progress.Tiers[SelectedTier-1].Costs;
        else if (WorkshopPage && !Available)
            Costs=[];
        else if (Action==ForgeAction.Reforge && Item is {CanReforge:false} blocked)
            Costs=string.IsNullOrEmpty(blocked.LevelBlock) && blocked.Group!=GearGroup.Armor &&
                blocked.NativeMax>blocked.Base && blocked.Base is >0 and <50
                ? View.Progress?.Reforge(blocked.Base,blocked.Base+1) ?? [] : [];
        else
            Costs = Item is { } item ? View.Price(item,Action,Target) : [];
    }

    public void SetPage(int page)
    {
        if (_showSelection)
        {
            int selected = Rows.IndexOf(Row);
            if (selected >= 0) Scroll = Math.Clamp(Scroll, Math.Max(0, selected - page + 1), selected);
            _showSelection = false;
        }
        Page = page;
        Scroll = Math.Clamp(Scroll, 0, Math.Max(0, Rows.Count - Page));
    }

    public void ScrollTo(int first)
    {
        if (!Reviewing && !Waiting) Scroll = Math.Clamp(first,0,Math.Max(0,Rows.Count-Page));
    }

    public void Wheel(int amount)
    {
        if (Reviewing || Waiting) return;
        ScrollTo(Scroll-amount);
    }

    public void Move(int dx, int dy)
    {
        if (Waiting) return;
        if (Reviewing)
        {
            Focus = new(dx > 0 || dy > 0 ? BenchCommand.Confirm : BenchCommand.Cancel);
            return;
        }
        if (CanFollowUpgrade && (Focus.Command==BenchCommand.NewSlot || dx>0 && (Focus.Command==BenchCommand.Item || Item==null)))
        {
            Focus=Focus.Command==BenchCommand.NewSlot && dx<=0 ?
                Item==null ? new(BenchCommand.Context) : new(BenchCommand.Item,Row) : new(BenchCommand.NewSlot);
            return;
        }
        if (GemPage && dy!=0 && GemStatScrollLimit>0 && Focus.Command is
            BenchCommand.Breakdown or BenchCommand.GemStatsPrevious or BenchCommand.GemStatsNext)
        {
            ScrollGemStats(dy);
            return;
        }
        if (WorkshopPage && Focus.Command is not (BenchCommand.Material or BenchCommand.Detail))
        {
            if (Focus.Command==BenchCommand.Item && dy!=0 && Rows.Count>0)
                Choose(Rows[Math.Clamp(Rows.IndexOf(Row)+dy,0,Rows.Count-1)]);
            else if (GemPage && Focus.Command==BenchCommand.GemMode && dx!=0)
                Activate(new(BenchCommand.GemMode,(int)ForgeAction.Socket+((int)Action-(int)ForgeAction.Socket+dx+4)%4),1,0);
            else if (Action==ForgeAction.Improve && Focus.Command is >=BenchCommand.First and <=BenchCommand.Last && dx!=0)
                Focus=new((BenchCommand)Math.Clamp((int)Focus.Command+dx,(int)BenchCommand.First,(int)BenchCommand.Last));
            else if (Focus.Command==BenchCommand.More && dx!=0)
                Activate(new(dx<0 ? BenchCommand.Less : BenchCommand.More),1,0);
            else if (Focus.Command==BenchCommand.NextGem && dx!=0)
                Activate(new(dx<0 ? BenchCommand.PrevGem : BenchCommand.NextGem),1,0);
            else if (dy>0 && Focus.Command==BenchCommand.GemMode && Action==ForgeAction.Socket && Available)
                Focus=new(BenchCommand.NextGem);
            else if (dy>0 && Focus.Command==BenchCommand.GemMode && Action==ForgeAction.Improve && Available)
                Focus=new(BenchCommand.More);
            else if (dy<0 && Focus.Command==BenchCommand.GemMode) Focus=new(BenchCommand.InventoryOnly);
            else if (dy>0 && Available && Affordable) Focus=new(BenchCommand.Review);
            else if (dx<0 || dy<0 && Focus.Command!=BenchCommand.Review)
                Focus=Item!=null ? new(BenchCommand.Item,Row) : new(BenchCommand.Context);
            else if (GemPage) Focus=new(BenchCommand.GemMode,(int)Action);
            else if (Available) Focus=new(BenchCommand.More);
            return;
        }
        if (Station)
        {
            if (dx<0) Focus=new(BenchCommand.Tier,SelectedTier);
            else if (dx>0 && Returning && Focus.Command!=BenchCommand.Return) Focus=new(BenchCommand.Return);
            else if (dx>0 && Available && Affordable) Focus=new(BenchCommand.Review);
            else if (dy!=0 && Focus.Command==BenchCommand.Material) Inspect(dy);
            else if (dy!=0) Activate(new(BenchCommand.Tier,Math.Clamp(SelectedTier+dy,1,View.Progress!.Tiers.Length)),1,0);
            return;
        }
        if (Rows.Count == 0)
        {
            Focus = dx>0 ? new(Action==ForgeAction.Rarity ? BenchCommand.Rarity : BenchCommand.Reforge) :
                new(EmptyAction!=null ? BenchCommand.Context : BenchCommand.Filter);
            return;
        }
        if (Focus.Command is BenchCommand.Detail or BenchCommand.Material)
        {
            if (dx<0) Focus = new(BenchCommand.Item,Row);
            else if (dx>0) Focus = new(Action==ForgeAction.Rarity ? BenchCommand.Rarity : BenchCommand.Reforge);
            else Inspect(dy);
            return;
        }
        if (dx < 0 && Focus.Command is not (BenchCommand.First or BenchCommand.Less or BenchCommand.AffordableMax or BenchCommand.More or BenchCommand.Last))
        {
            Focus = new(BenchCommand.Item, Row);
            _showSelection = true;
            return;
        }
        switch (Focus.Command)
        {
            case BenchCommand.Context:
                Focus=new(Action==ForgeAction.Reforge ? BenchCommand.Reforge : BenchCommand.Rarity);
                break;
            case BenchCommand.Item:
                if (dx>0 && Alternative!=null) Focus=new(BenchCommand.Context);
                else if (dx > 0) Focus = new(Action == ForgeAction.Reforge ? BenchCommand.Reforge : BenchCommand.Rarity);
                else if (Rows.IndexOf(Row)==0 && dy<0) _showSelection=true;
                else
                {
                    Message = "";
                    Choose(Rows[Math.Clamp(Rows.IndexOf(Row) + dy, 0, Rows.Count - 1)]);
                }
                break;
            case BenchCommand.Filter:
                Focus = new(BenchCommand.Item, Row);
                _showSelection = true;
                break;
            case BenchCommand.Rarity:
            case BenchCommand.Reforge:
                if (dy > 0 && Action == ForgeAction.Reforge && Available) Focus = new(BenchCommand.More);
                else if (dy > 0 && Alternative!=null) Focus=new(BenchCommand.Context);
                else if (dy > 0 && Available && Affordable) Focus = new(BenchCommand.Review);
                else if (dx > 0) Activate(new(Action == ForgeAction.Rarity ? BenchCommand.Reforge : BenchCommand.Rarity), 1, 0);
                else if (dy < 0) Focus = new(BenchCommand.Item, Row);
                break;
            case BenchCommand.Review:
                Focus = new(Action == ForgeAction.Reforge ? BenchCommand.More : BenchCommand.Rarity);
                break;
            default:
                if (dy != 0) Focus = new(dy > 0 && Affordable ? BenchCommand.Review : BenchCommand.Reforge);
                else if (dx < 0 && Focus.Command == BenchCommand.First) Focus = new(BenchCommand.Item, Row);
                else
                {
                    var next=(BenchCommand)Math.Clamp((int)Focus.Command+dx,(int)BenchCommand.First,(int)BenchCommand.Last);
                    if (next==BenchCommand.AffordableMax && Item!.AffordableCap<=Item.Level)
                        next=dx<0 ? BenchCommand.Less : BenchCommand.More;
                    Focus=new(next);
                }
                break;
        }
    }

    public void Inspect(int step)
    {
        if (GemPage && !Reviewing && !Waiting && Item!=null)
        {
            if (GemStatScrollLimit>0 && Action!=ForgeAction.Improve)
            {
                Focus=new(BenchCommand.GemStatsNext);
                return;
            }
            Breakdown=!Breakdown;
            Focus=new(BenchCommand.Breakdown);
            return;
        }
        if (Reviewing || Waiting || (!Station && Item==null)) return;
        int slots = Station ? 0 : Item!.Slots + (Action==ForgeAction.Rarity && Item.CanUpgrade ? 1 : 0);
        int current = Focus.Command switch
        {
            BenchCommand.Detail => Focus.Index,
            BenchCommand.Material => slots+Focus.Index,
            _ => step>0 ? -1 : 0
        };
        int count = slots+Costs.Length;
        if (Action is ForgeAction.Reforge or ForgeAction.Improve && Available && Costs.Length>0 && step>0 && current==count-1)
        {
            Breakdown=true;
            Focus=new(BenchCommand.Breakdown);
            return;
        }
        Breakdown=false;
        if (count==0) return;
        int next = (current+step+count)%count;
        Focus = next<slots ? new(BenchCommand.Detail,next) : new(BenchCommand.Material,next-slots);
    }

    public void CancelReview()
    {
        _review = null;
        Focus = new(BenchCommand.Review);
    }

    // Return true when back dismissed a secondary view. This does not activate any action.
    public bool DismissSecondary()
    {
        if (Reviewing) { CancelReview(); return true; }
        if (Breakdown)
        {
            Breakdown=false;
            GemDetailOffset=0;
            Focus=Item!=null ? new(BenchCommand.Item,Row) : new(BenchCommand.Filter);
            return true;
        }
        if (Returning && !Waiting) { ReturnToItem(); return true; }
        return false;
    }

    public int GemDetailOffset { get; private set; }
    public int GemStatScrollLimit { get; set; }
    public void ScrollGemStats(int delta) =>
        GemDetailOffset=Math.Clamp(GemDetailOffset+delta,0,GemStatScrollLimit);

    public void Failure(string reason)
    {
        Refreshing=false;
        _sentAt = 0;
        Message = reason;
    }

    public bool TimedOut(long now) => Waiting && now - _sentAt > (Action==ForgeAction.Improve ? 90_000 : 20_000);

    private ForgeRequest Submit(long now)
    {
        var request=CurrentRequest;
        _review=null;
        GemProgress=null;
        Refreshing=false;
        _sentAt=Math.Max(1,now);
        return request;
    }

    public ForgeRequest? Activate(BenchControl control, int amount, long now)
    {
        if (Waiting) return null;
        if (Reviewing)
        {
            if (control.Command == BenchCommand.Cancel) CancelReview();
            else if (control.Command==BenchCommand.Confirm && Available && Affordable && _review==CurrentRequest)
                return Submit(now);
            return null;
        }
        if (Station && control.Command is BenchCommand.Category or BenchCommand.Filter or BenchCommand.Show
            or BenchCommand.Item or BenchCommand.First or BenchCommand.Last or BenchCommand.Less or BenchCommand.More) return null;
        Message = "";
        if (control.Command==BenchCommand.NewSlot && CanFollowUpgrade)
        {
            _pinned=_newSlot;
            if (!View.Gear.Any(g=>g.Key==_pinned && (Group==GearGroup.All || g.Group==Group))) Group=GearGroup.All;
            _newSlot=null;
            Action=_equipmentAction=ForgeAction.Enhance;
            FilterRows();
            Choose(Rows.FirstOrDefault(i=>View.Gear[i].Key==_pinned,-1));
            SetPage(Page);
            return null;
        }
        switch (control.Command)
        {
            case BenchCommand.Context:
                if (!Station) Follow();
                break;
            case BenchCommand.Return:
                if (Station && Returning) ReturnToItem();
                break;
            case BenchCommand.Show:
                _pinned=null;
                ShowIneligible=!ShowIneligible;
                ChangeList();
                break;
            case BenchCommand.Station:
                if (View.Progress==null) break;
                RememberSelection();
                Action=ForgeAction.Station;
                Focus=new(BenchCommand.Tier,SelectedTier);
                Price();
                break;
            case BenchCommand.Tier:
                if (!Station || control.Index<1 || control.Index>View.Progress!.Tiers.Length) break;
                SelectedTier=control.Index;
                Focus=control;
                Price();
                break;
            case BenchCommand.GemStatsPrevious:
            case BenchCommand.GemStatsNext:
                ScrollGemStats(control.Command==BenchCommand.GemStatsNext ? 1 : -1);
                Focus=control;
                break;
            case BenchCommand.Breakdown:
                if (Action is ForgeAction.Reforge or ForgeAction.Improve && Costs.Length>0) Breakdown=!Breakdown;
                break;
            case BenchCommand.Category:
            case BenchCommand.Filter:
                _pinned=null;
                if (control.Command == BenchCommand.Filter) OnlyAffordable = !OnlyAffordable;
                else Group = (GearGroup)control.Index;
                ChangeList();
                break;
            case BenchCommand.Item:
                if (Rows.Contains(control.Index) && control.Index != Row) Choose(control.Index);
                else Focus = new(BenchCommand.Item, Row);
                break;
            case BenchCommand.GemMode:
            case BenchCommand.Gems:
            case BenchCommand.Enhance:
            case BenchCommand.Rarity:
            case BenchCommand.Reforge:
                RememberSelection();
                Returning=false;
                if (control.Command==BenchCommand.GemMode && WorkshopQuote.IsGem((ForgeAction)control.Index))
                    _gemMode=(ForgeAction)control.Index;
                Action = control.Command switch {
                    BenchCommand.Rarity=>ForgeAction.Rarity, BenchCommand.Reforge=>ForgeAction.Reforge,
                    BenchCommand.Enhance=>ForgeAction.Enhance, _=>_gemMode
                };
                if (_equipmentAction!=Action || _pinned!=null)
                {
                    _pinned=null;
                    _newSlot=null;
                    _equipmentAction=Action;
                    ChangeList();
                    RestoreSelection();
                    SetPage(Page);
                }
                else Price();
                Focus=control.Command==BenchCommand.GemMode ? control :
                    Item==null ? new(EmptyAction!=null ? BenchCommand.Context : BenchCommand.Filter) :
                    WorkshopPage ? new(BenchCommand.Item,Row) : control;
                break;
            case BenchCommand.PrevGem:
            case BenchCommand.NextGem:
                if (Action==ForgeAction.Socket && View.Workshop is { Gems.Length:>0 } shop)
                {
                    int direction=control.Command==BenchCommand.NextGem ? 1 : -1;
                    for (int offset=1;offset<=shop.Gems.Length;offset++)
                    {
                        int candidate=(Target+shop.Gems.Length+offset*direction)%shop.Gems.Length;
                        if (InventoryOnly && shop.Gems[candidate].Stored) continue;
                        if (OnlyAffordable && !shop.Payable(Item!,Action,candidate)) continue;
                        Target=candidate;
                        break;
                    }
                    Focus=new(BenchCommand.NextGem);
                    Price();
                }
                break;
            case BenchCommand.Detail:
            case BenchCommand.Material:
                Focus=control;
                break;
            case BenchCommand.AffordableMax:
            case BenchCommand.First:
            case BenchCommand.Less:
            case BenchCommand.More:
            case BenchCommand.Last:
                if (Action==ForgeAction.Enhance && Item is { } gear && Available)
                {
                    Target=control.Command switch {
                        BenchCommand.First=>gear.Unlocked+1, BenchCommand.Last=>gear.Slots,
                        BenchCommand.Less=>Math.Max(gear.Unlocked+1,Target-amount),
                        _=>Math.Min(gear.Slots,Target+amount)
                    };
                    Focus=new(BenchCommand.More);
                    Price();
                    break;
                }
                if (Action==ForgeAction.Improve && Item is { } gem && View.Workshop is { } quote && Available)
                {
                    int first=gem.GemLevel+1;
                    int maximum=quote.Maximum(gem);
                    Target=control.Command switch
                    {
                        BenchCommand.First=>first,
                        BenchCommand.Last=>maximum,
                        BenchCommand.AffordableMax=>Math.Max(first,quote.AffordableTarget(gem)),
                        BenchCommand.Less=>Math.Max(first,Target-amount),
                        _=>Math.Min(maximum,Target+amount)
                    };
                    Focus=control;
                    Price();
                    break;
                }
                if (Action != ForgeAction.Reforge || Item is not { CanReforge: true } item) break;
                Target = control.Command switch
                {
                    BenchCommand.First => item.Level + 1,
                    BenchCommand.Last => LastTarget(item),
                    BenchCommand.AffordableMax => Math.Max(item.Level+1,item.AffordableCap),
                    BenchCommand.Less => Math.Max(item.Level + 1, Target - amount),
                    _ => Math.Min(LastTarget(item), Target + amount),
                };
                Focus = control;
                Price();
                break;
            case BenchCommand.Review:
                if (!Available || !Affordable || View.Token == Guid.Empty) break;
                Breakdown=false;
                if (!ConfirmPurchase) return Submit(now);
                _review = CurrentRequest;
                Focus = new(BenchCommand.Cancel);
                break;
        }
        return null;
    }
}
