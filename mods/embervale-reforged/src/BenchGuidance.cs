using Kiln;

namespace EmbervaleReforged;

internal sealed partial class BenchState
{
    private GearKey? _pinned;
    public bool Returning { get; private set; }
    public readonly record struct Guidance(string Title,string Body,string? Button=null,BenchCommand Command=BenchCommand.None);
    public Guidance EmptyGuide { get; private set; }
    private string? EmptyAction => EmptyGuide.Button;

    private Guidance ExplainEmpty()
    {
        if (View.Issue.Length>0 || View.Progress==null)
            return new("Inventory unavailable",View.Issue);
        if (WorkshopPage)
        {
            if (GemPage && View.Workshop is { Issue.Length:>0 } workshop)
                return new("Gem Forge locked",workshop.Issue);
            if (GemPage && InventoryOnly)
                return new("No matching gems in your inventory","Clear Inventory only to include Magic Chests.",
                    "Include Magic Chests",BenchCommand.InventoryOnly);
            if (_equipmentAction==ForgeAction.Socket && View.Workshop is {Gems.Length:>0} gems && gems.Selection(false)<0)
                return new("Gem requirements",gems.InsertionIssue(0),"Show ineligible",BenchCommand.Show);
            if (OnlyAffordable)
                return new("No affordable actions","Check your materials or clear the filter.","Clear Can afford",BenchCommand.Filter);
            if (_equipmentAction==ForgeAction.Enhance && ShowIneligible)
                return new("No matching equipment","Unequip modded gear into your backpack, or choose another category.",
                    "All categories",BenchCommand.Category);
            return new(GemPage ? "No matching gems or gear" : "No matching equipment",
                ShowIneligible ? "Choose another category or bring matching equipment." :
                "Show ineligible equipment to see requirements.",ShowIneligible ? "All categories" : "Show ineligible",
                ShowIneligible ? BenchCommand.Category : BenchCommand.Show);
        }
        bool raise=_equipmentAction==ForgeAction.Rarity;
        bool Relevant(ForgeGear g) => !g.Loose && (g.Inspectable || g.Can(_equipmentAction));
        if (!View.Gear.Any(Relevant))
            return new("No equipment carried","Bring a weapon, shield or armor in your backpack, or equip it.",
                "View Crucible progression",BenchCommand.Station);
        var group=View.Gear.Where(g=>Relevant(g) && (Group==GearGroup.All || Group==g.Group)).ToArray();
        if (group.Length==0)
            return new("Nothing in this category","Check your other equipment or choose another category.",
                "View all categories",BenchCommand.Category);
        if (OnlyAffordable && group.Any(g=>g.Can(_equipmentAction)))
            return new("No affordable "+(raise?"upgrades":"reforges"),"Clear Can afford to see prices and missing materials.",
                "Clear affordability filter",BenchCommand.Filter);
        bool legendary=raise && group.All(g=>g.Rarity==ItemRarity.Legendary);
        string title=legendary ? "All at maximum rarity" : raise ? "No eligible equipment" : "No available reforges";
        string body="Enable Show ineligible to see what each piece needs.";
        if ((!raise && !View.Bridge) || group.All(g=>!g.Service))
        {
            title=raise ? "Upgrades unavailable" : "Reforging unavailable";
            body="The host cannot make this change right now. Inspect your gear or check with the host.";
        }
        else if (View.Character<1 || View.Progress.RequireFlame && View.Flame<1)
        {
            title="Waiting for progression";
            body="Waiting for your level and Flame Strength. You can still inspect your equipment.";
        }
        return new(title,body,"Show ineligible equipment",BenchCommand.Show);
    }

    public int NeededTier
    {
        get
        {
            if (Station || WorkshopPage || Item is not { } g || View.Progress is not {Enabled:true} p) return 0;
            bool rarity=Action==ForgeAction.Rarity;
            if (rarity ? g.Rarity==ItemRarity.Legendary || g.Costs.Length==0 :
                g.Group==GearGroup.Armor || g.NativeMax<=g.Base || !string.IsNullOrEmpty(g.LevelBlock)) return 0;
            int tier=p.Required(g.Base+(rarity?0:1));
            return tier>p.Tier ? tier : 0;
        }
    }

    public string? Alternative => WorkshopPage || Station || Available || Item==null ? null :
        Action==ForgeAction.Rarity && Item.Rarity==ItemRarity.Legendary && Item.Workshops!=0 && Item.Unlocked<Item.Slots
            ? "Go to Enhance Equipment" :
        Action==ForgeAction.Rarity && Item.CanReforge ? "Reforge Level" :
        Action==ForgeAction.Reforge && Item.CanUpgrade ? "Upgrade Rarity" :
        NeededTier>0 ? "View Crucible Upgrade" : null;

    private void Follow()
    {
        // Only change the page. Neither this route nor its return can submit a request.
        if (Item==null)
        {
            if (EmptyAction!=null) Activate(new(EmptyGuide.Command),1,0);
            return;
        }
        if (Alternative==null) return;
        _pinned=Item.Key;
        if (Alternative=="Go to Enhance Equipment")
        {
            Action=_equipmentAction=ForgeAction.Enhance;
            ChangeList();
            Message="";
            return;
        }
        if (Action==ForgeAction.Rarity ? Item.CanReforge : Item.CanUpgrade)
        {
            Action=_equipmentAction=Action==ForgeAction.Rarity ? ForgeAction.Reforge : ForgeAction.Rarity;
            ChangeList();
            if (OnlyAffordable && !View.Eligible(Item!,Action,true))
                Message="Showing this piece even though you can’t afford it yet.";
            return;
        }
        SelectedTier=NeededTier;
        Returning=true;
        Action=ForgeAction.Station;
        Focus=new(BenchCommand.Tier,SelectedTier);
        Price();
    }

    public void ReturnToItem()
    {
        if (!Station || !Returning || Waiting || Reviewing) return;
        Returning=false;
        Action=_equipmentAction;
        FilterRows();
        int original=Rows.FindIndex(i=>View.Gear[i].Key==_pinned);
        Choose(original>=0 ? Rows[original] : Rows.Count==0 ? -1 : Rows[0]);
        Message=original<0 ? "The original item is no longer available." : "";
        SetPage(Page);
    }
}
