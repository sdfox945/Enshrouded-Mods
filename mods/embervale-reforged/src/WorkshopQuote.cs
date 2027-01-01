using Kiln;

namespace EmbervaleReforged;

internal sealed record ForgeType(Guid Template,int Cap,uint Material,float Modifier);
internal sealed record GemEntry(GearKey Key,string Name,int Level,ItemRarity Rarity,bool Stored,int Number,int Limit=105)
{
    public ForgeGear Display() => new(Key,Name,Stored ? "Magic Chest" : "Backpack",GearGroup.Other,
        false,Rarity,Level,0,0,0,null,null,false,Key.Type,Name,Level,"Loose gem",[],0,"Loose gem","",Loose:true,GemLimit:Limit);
}

internal sealed record Rates(int Seed,float Creep,float Weapons,float Armor,float Rings,float Factor,
    int Start,int End,int AdvancedFrom,float Divisor)
{
    public static Rates Read(Func<string,double> balance,double factor)
    {
        float Field(string key) => WorkshopNumbers.Checked($"balance.{key}",balance(key));
        int Whole(string key,int max) => WorkshopNumbers.Whole($"balance.{key}",balance(key),max);
        var result=new Rates(Whole("unlockCost.seed",100000),Field("unlockCost.creep"),
            Field("unlockCost.weapons"),Field("unlockCost.armor"),Field("unlockCost.rings"),
            WorkshopNumbers.Checked("Settings.perkCostFactor",factor),Whole("salvage.start",100000),
            Whole("salvage.end",100000),Whole("unlockCost.advancedFrom",5),Field("unlockCost.advanced"));
        if (result.Seed<=0 || result.Divisor<=0 || result.Factor<=0)
            throw new ArgumentException("The Rune seed, world perk factor and Legendary Rune divisor must be positive.");
        return result;
    }

    // Stock 1326332 rounds once before the level multiplier and again for each currency.
    public (int Normal,int Legendary) Price(GearGroup group,int level,int unlocked,bool legendary)
    {
        float kind=group switch { GearGroup.Armor=>Armor, GearGroup.Rings=>Rings, _=>Weapons };
        float raw=(Seed*Creep*level+Seed)*(Factor*kind);
        if (!float.IsFinite(raw) || raw<0 || raw>1_000_000) return default;
        int unit=WorkshopQuote.Round(raw);
        float amount=unit*((End-Start)/100f*level+Start);
        bool advanced=legendary && unlocked>=AdvancedFrom-1;
        if (!float.IsFinite(amount) || amount<0 || amount>100000 || advanced && amount/Divisor>100000) return default;
        return (WorkshopQuote.Round(amount),advanced ? WorkshopQuote.Round(amount/Divisor) : 0);
    }
}

internal sealed record WorkshopQuote(int Known,int Rescued,Rates? Rates,bool CanEnhance,ForgeCost Rune,
    ForgeCost Legendary,GemProgression Progress,ForgeCost[] Essences,float? Salvage,bool Space,string Issue,GemEntry[] Gems,string EnhancementIssue="")
{
    public static bool IsGem(ForgeAction action) => action is ForgeAction.Socket or ForgeAction.Extract or ForgeAction.Improve or ForgeAction.Recycle;
    internal static int Round(float value) => checked((int)(value+.5f));
    public static string Craftsmen(int mask) => EnhancementText.Craftsmen(mask);
    public int ReferralCraftsmen(ForgeGear row) => row.Inspection==EnhancementInspection.UnqualifiedPayment &&
        row.Slots is >=1 and <=5 && row.Unlocked>=0 && row.Unlocked<row.Slots && row.Base>=1 && row.Base+row.Slots<=255
            ? Rescued & row.Workshops : 0;

    public string Reason(ForgeGear row, ForgeAction action)
    {
        if (action==ForgeAction.Enhance)
        {
            string inspection=row.Inspection switch
            {
                EnhancementInspection.Existing or EnhancementInspection.UnqualifiedPayment => "",
                EnhancementInspection.WrongLocation => EnhancementText.SlotLocation,
                EnhancementInspection.MissingLevel => EnhancementText.MissingLevel,
                EnhancementInspection.MissingTrack => EnhancementText.MissingTrack,
                EnhancementInspection.UnclearDefinition => EnhancementText.UnclearDefinition,
                EnhancementInspection.NoCraftsman => EnhancementText.NoCraftsman,
                _ => EnhancementText.Refreshing,
            };
            if (inspection.Length>0) return inspection;
            if (row.Slots is <1 or >5 || row.Level<1 || row.Base<1 || row.Unlocked<0 || row.Base+row.Slots>255)
                return "This equipment cannot be enhanced.";
            if (row.Unlocked>=row.Slots) return EnhancementText.AllUnlocked;
            if (row.Workshops==0) return EnhancementText.NoCraftsman;
            if ((Rescued & row.Workshops)==0)
                return (Known & row.Workshops)!=row.Workshops ? "Waiting for survivor progress." :
                    EnhancementText.Rescue(row.Workshops);
            if (row.Inspection==EnhancementInspection.UnqualifiedPayment)
                return EnhancementText.Obtain(ReferralCraftsmen(row));
            if (!CanEnhance) return "Enhancements require companion 0.4.0 and the host upgrade service.";
            if (Rates==null) return EnhancementIssue.Length>0 ? EnhancementIssue : "The host’s enhancement prices are unavailable.";
            if (Enhance(row,row.Unlocked+1).Length==0) return "This enhancement has no supported Rune price.";
            return "";
        }
        if (!IsGem(action) || row.Loose && action is not (ForgeAction.Improve or ForgeAction.Recycle))
            return "Select compatible equipment.";
        if (Issue.Length>0) return Issue;
        if (Progress.Lock.Length>0) return Progress.Lock;
        if (!row.Loose && !row.HasSocket) return "This equipment has no gemstone socket.";
        if (!row.Loose && !row.SocketRead) return "Waiting for socket information.";
        if (action==ForgeAction.Socket)
        {
            if (row.Gem!=0) return "Extract the current gem first.";
            if (Gems.Length==0) return "Bring a loose gem or store one in an eligible Magic Chest.";
        }
        else if (row.Gem==0) return "This socket is empty.";
        if (row.Gem!=0 && row.GemLevel<=0) return "Waiting for the gemstone level.";
        if (action==ForgeAction.Improve && row.GemLimit<=0) return "Waiting for gemstone limits.";
        if (action==ForgeAction.Improve && row.GemLevel>=row.GemLimit) return "This gem has reached its maximum level.";
        if (action is ForgeAction.Improve or ForgeAction.Recycle)
        {
            var reason=Progress.OverLimit(row.GemLevel+(action==ForgeAction.Improve ? 1 : 0));
            if (reason.Length>0) return reason;
        }
        if (action is ForgeAction.Extract or ForgeAction.Recycle && !Space) return "Free a slot in your backpack.";
        if (action==ForgeAction.Recycle)
        {
            if (!Salvage.HasValue) return "The host could not verify the recycling return. Your gem is safe.";
            if (Yield(row.GemLevel)<1) return "This gem returns no Essence at the host’s current recycling rate.";
        }
        if (action==ForgeAction.Improve && !StepAllowed(row.GemLevel))
            return Salvage.HasValue ? "The host’s recycling rate conflicts with this upgrade price." :
                "The host must verify the recycling rate before offering gem upgrades.";
        return "";
    }

    public ForgeCost[] Enhance(ForgeGear row,int target)
    {
        if (row.Inspection!=EnhancementInspection.Existing || Rates==null || target<=row.Unlocked || target>row.Slots || row.Slots>5) return [];
        int normal=0,advanced=0;
        for(int i=row.Unlocked;i<target;i++)
        {
            var step=Rates.Price(row.Group,row.Base+i,i,row.Rarity==ItemRarity.Legendary);
            if(step.Normal<1) return [];
            normal+=step.Normal;
            advanced+=step.Legendary;
        }
        var first=(Rune with { Needed=normal }).Discount(Progress.EnhancementDiscount);
        return advanced==0 ? [first] : [first,(Legendary with {Needed=advanced}).Discount(Progress.EnhancementDiscount)];
    }

    public string InsertionIssue(int index)
    {
        if ((uint)index>=Gems.Length) return "Choose a loose gem.";
        if (Progress.FreeInsertion && !Space) return "Free one backpack slot for the native insertion.";
        var gem=Gems[index];
        if (gem.Level<1 || gem.Level>gem.Limit) return "Gem level unavailable or outside its native range.";
        return Progress.OverLimit(gem.Level);
    }

    public int Selection(bool affordable,bool inventoryOnly=false)
    {
        int possible=-1;
        for (int i=0;i<Gems.Length;i++)
        {
            if (inventoryOnly && Gems[i].Stored || InsertionIssue(i).Length>0) continue;
            if (possible<0) possible=i;
            if (!affordable || Progress.FreeInsertion || InsertionCost(i).Enough) return i;
        }
        return affordable ? -1 : possible;
    }

    public ForgeCost Material(int level) => Essences[GemProgression.Region(level)];
    private static float Growth(int level,int cap) => 100f/cap*level+100f*.03f*level;
    public int Yield(int level) => Salvage is float factor
        ? Round(Round(Growth(level,Progress.Profile(level,ForgeAction.Recycle).Cap))*factor) : 0;

    public int Maximum(ForgeGear row)
    {
        int cap=Math.Min(row.GemLimit,Progress.Effective);
        int level=row.GemLevel;
        while (level<cap && StepAllowed(level)) level++;
        return level;
    }

    public int AffordableTarget(ForgeGear row)
    {
        var remaining=Essences.GroupBy(c=>c.Item).ToDictionary(g=>g.Key,g=>g.First().Held);
        int level=row.GemLevel;
        int cap=Maximum(row);
        while (level<cap)
        {
            var cost=UpgradeStep(level);
            if (cost.Item==0 || !remaining.TryGetValue(cost.Item,out int funds) || funds<cost.Needed) break;
            remaining[cost.Item]=funds-cost.Needed;
            level++;
        }
        return level;
    }

    private bool StepAllowed(int level)
    {
        // A player can also recycle at a vanilla forge using the customized recovery rate.
        if (!Salvage.HasValue) return false;
        int credit=Material(level).Item==Material(level+1).Item ? Yield(level) : 0;
        return Yield(level+1)-credit<=UpgradeStep(level).Needed;
    }

    public ForgeCost UpgradeStep(int level)
    {
        var forge=Progress.Profile(level,ForgeAction.Improve);
        float raw=Growth(level,forge.Cap);
        return Material(level+1) with {Needed=Math.Max(1,Round(raw*forge.Modifier)),
            Standard=Progress.UpgradeDiscount==0 ? 0 : Round(raw)};
    }

    public ForgeCost[] UpgradeCosts(ForgeGear row,int target)
    {
        if (target<=row.GemLevel || target>Maximum(row)) return [];
        return Enumerable.Range(row.GemLevel,target-row.GemLevel).Select(UpgradeStep).GroupBy(c=>c.Item)
            .Select(g=>g.First() with { Needed=g.Sum(c=>c.Needed),Standard=g.Sum(c=>c.Standard) }).ToArray();
    }
    private ForgeCost InsertionCost(int index)
    {
        var gem=Gems[index];
        return Material(gem.Level) with {Needed=60-Progress.Profile(gem.Level,ForgeAction.Socket).Cap};
    }

    public ForgeCost[] Price(ForgeGear row,ForgeAction action,int target)
    {
        if(action==ForgeAction.Enhance) return Enhance(row,target);
        if(action==ForgeAction.Socket && !Progress.FreeInsertion && InsertionIssue(target).Length==0)
            return [InsertionCost(target)];
        return action==ForgeAction.Improve ? UpgradeCosts(row,target==0 ? row.GemLevel+1 : target) : [];
    }

    public bool Payable(ForgeGear row,ForgeAction action,int target)
    {
        if (Reason(row,action)!="") return false;
        if (action==ForgeAction.Socket)
        {
            if (InsertionIssue(target)!="") return false;
            if (Progress.FreeInsertion) return true;
        }
        if (action is ForgeAction.Extract or ForgeAction.Recycle) return target==0;
        var costs=Price(row,action,target);
        return costs.Length>0 && costs.All(cost=>cost.Enough && cost.Needed is >0 and <=100000);
    }
}

internal static class WorkshopNumbers
{
    public static double Number(string name,object? value) => value switch
    {
        double n=>n, float n=>n, long n=>n, int n=>n, uint n=>n, ulong n=>n,
        _=>throw new InvalidCastException($"{name} expected a number, received {value?.GetType().Name??"no value"}.")
    };

    public static float Checked(string name,double value) => double.IsFinite(value) && value is >=0 and <=100000
        ? (float)value : throw new ArgumentException($"{name} expected a finite nonnegative number in range.");

    public static int Whole(string name,double value,int max) => value>=0 && value<=max && value==Math.Truncate(value)
        ? (int)value : throw new ArgumentException($"{name} expected a whole number from 0 to {max}.");
}

internal sealed class GemUpgradeReceipt
{
    private readonly int _start, _target;
    private readonly string _name;

    public GemUpgradeReceipt(int start,int target,string name)
    {
        _start=Level=start;
        _target=target;
        _name=name;
    }

    private readonly Dictionary<uint,(int Count,string Material)> _paid = [];
    public int Level { get; private set; }

    public bool Record(int before,int after,uint material,int quantity,ForgeCost expected)
    {
        if (before!=Level || after!=Level+1 || after>_target || material!=expected.Item || quantity!=expected.Needed)
            return false;
        _paid[material]=(_paid.GetValueOrDefault(material).Count+quantity,expected.Name);
        Level=after;
        return true;
    }

    public string Summary(string stop)
    {
        if (Level==_start) return stop;
        string total=string.Join(", ",_paid.Values.Select(p=>$"{p.Count} {p.Material}"));
        return $"{_name} {_start} to {Level}. {Level-_start}/{_target-_start} complete. Paid {total}."+
            (stop.Length>0 ? $" Stopped: {stop}" : "");
    }
}
