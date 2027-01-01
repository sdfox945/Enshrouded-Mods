using Kiln;

namespace EmbervaleReforged;

internal enum ForgeAction { Rarity = 1, Reforge, Refresh, Close, Station, Enhance, Socket, Extract, Improve, Recycle, Recover }
internal enum GearGroup { All, Weapons, Armor, Shields, Rings, Other }
internal readonly record struct GearKey(uint Entity, ulong Serial, uint Type);
internal sealed record ForgeRefreshing(Guid Visit, Guid Token);
internal sealed record GemOrderProgress(Guid Token, Guid Visit, int Done, int Total);
internal sealed record ForgeRequest(Guid Token, int Row, ForgeAction Action, int Target, Guid Visit = default);
internal sealed record ForgeCost(uint Item, string Name, int Needed, int Held, int Stored = 0,int Standard = 0)
{
    public ForgeCost Discount(int percent) => percent==0 ? this :
        this with { Standard=Needed,Needed=CrucibleSettings.Reduced(Needed,percent) };
    public bool Enough => Item != 0 && Held >= Needed;
}

internal sealed record ForgeGear(GearKey Key, string Name, string Kind, GearGroup Group, bool Equipped,
    ItemRarity Rarity, int Level, int Slots, int Unlocked, int OpenMask, int? Durability, int? DurabilityMax,
    bool HasSocket, uint Gem, string? GemName, int GemLevel, string UpgradeReason, ForgeCost[] Costs,
    int LevelCap, string ReforgeReason, string Limit, bool PaymentBlocked = false, int FullLevel = 0, string[]? Perks = null, bool SocketRead = true,
    int NativeMax = 0, int AffordableCap = 0, int SafeCap = 0, bool Inspectable=true,
    string? RarityBlock=null, string? LevelBlock=null, bool Service=true, int Workshops=0, bool Loose=false, int GemLimit=0,
    EnhancementInspection Inspection=EnhancementInspection.Existing,string?[]? PerkRefs=null)
{
    public int Base => Level-Unlocked;
    public bool CanUpgrade => UpgradeReason.Length == 0 && Costs.Length > 0;
    public bool CanReforge => LevelCap > Level && ReforgeReason.Length == 0;
    public bool Can(ForgeAction action) => action==ForgeAction.Rarity ? CanUpgrade : action==ForgeAction.Reforge && CanReforge;
    public bool CompleteTrack => Slots is >=1 and <=5 && Unlocked==Slots &&
        Inspection is EnhancementInspection.Existing or EnhancementInspection.UnqualifiedPayment;
    public int? UpgradedFullLevel => Costs.Length>0 && FullLevel > 0 && FullLevel < 255 &&
        Slots is > 0 and < 5 && Level > Unlocked && FullLevel == Level - Unlocked + Slots
        ? Level - Unlocked + Slots + 1 : null;
}

internal sealed record ForgeView(Guid Token, Guid Previous, bool Open, string Status, int Character, int Flame,
    ForgeGear[] Gear, ForgeProgress? Progress, string Storage = "", bool Bridge = true,
    ForgeAction? Success = null, Guid Visit = default, string Issue = "", WorkshopQuote? Workshop=null, bool Refresh=false,float? GemCreep=null,
    Dictionary<string,EnhancementPerkText>? Perks=null)
{
    public EnhancementPerkText? Perk(ForgeGear item,int index) =>
        item.PerkRefs?.ElementAtOrDefault(index) is { } key && Perks?.GetValueOrDefault(key) is { } note ? note :
        EnhancementText.Clean(item.Perks?.ElementAtOrDefault(index)) is { } name ? new(name,null) : null;
    public static ForgeView Closed(Guid previous, string status) =>
        new(Guid.Empty, previous, false, status, 0, 0, [],null);

    public bool Remap(ForgeView next,ForgeRequest old,out ForgeRequest updated)
    {
        updated=old with {Token=next.Token};
        if (Visit!=next.Visit || old.Action!=ForgeAction.Enhance && Flame!=next.Flame ||
            old.Action is ForgeAction.Rarity or ForgeAction.Reforge && Character!=next.Character ||
            !WorkshopQuote.IsGem(old.Action) && Bridge!=next.Bridge ||
            Progress?.Tier!=next.Progress?.Tier || next.Issue.Length>0) return false;
        if (old.Action==ForgeAction.Station)
        {
            if (Progress==null || next.Progress==null || old.Target<1 ||
                old.Target>Progress.Tiers.Length || old.Target>next.Progress.Tiers.Length) return false;
            return Progress.Paid==next.Progress.Paid && Progress.Fusion==next.Progress.Fusion &&
                Progress.StationReason(old.Target,Flame)==next.Progress.StationReason(old.Target,Flame) &&
                ForgeRules.SamePrice(Progress.Tiers[old.Target-1].Costs,next.Progress.Tiers[old.Target-1].Costs) &&
                (next.Progress.Paid || next.Progress.Tiers[old.Target-1].Costs.All(c=>c.Enough));
        }
        if ((uint)old.Row>=Gear.Length) return false;
        var item=Gear[old.Row];
        int row=Array.FindIndex(next.Gear,g=>g.Key==item.Key);
        if (row<0) return false;
        var current=next.Gear[row];
        if (item.Level!=current.Level || item.Unlocked!=current.Unlocked || item.Slots!=current.Slots ||
            item.GemLevel!=current.GemLevel || item.Gem!=current.Gem || item.Rarity!=current.Rarity ||
            item.Equipped!=current.Equipped ||
            old.Action==ForgeAction.Rarity && item.UpgradeReason!=current.UpgradeReason ||
            old.Action==ForgeAction.Reforge && item.ReforgeReason!=current.ReforgeReason) return false;
        int target=old.Target;
        if (old.Action==ForgeAction.Socket)
        {
            if (Workshop==null || next.Workshop==null || (uint)target>=Workshop.Gems.Length) return false;
            var gem=Workshop.Gems[target];
            target=Array.FindIndex(next.Workshop.Gems,g=>g.Key==gem.Key && g.Level==gem.Level && g.Stored==gem.Stored);
            if (target<0) return false;
        }
        if (WorkshopQuote.IsGem(old.Action) || old.Action==ForgeAction.Enhance)
        {
            if (Workshop==null || next.Workshop==null || !next.Workshop.Payable(current,old.Action,target)) return false;
            if (old.Action==ForgeAction.Recycle && Workshop.Yield(item.GemLevel)!=next.Workshop.Yield(current.GemLevel))
                return false;
            if (old.Action==ForgeAction.Improve && Workshop.Progress!=next.Workshop.Progress) return false;
        }
        if (old.Action is ForgeAction.Rarity or ForgeAction.Reforge && !ForgeRules.Quoted(current,updated)) return false;
        if (!ForgeRules.SamePrice(Price(item,old.Action,old.Target),next.Price(current,old.Action,target))) return false;
        updated=updated with { Row=row,Target=target };
        return true;
    }

    public bool Eligible(ForgeGear item, ForgeAction action, bool affordableOnly, bool show=false, bool inventoryOnly=false)
    {
        if (item.Inspection!=EnhancementInspection.Existing)
            return action==ForgeAction.Enhance && Workshop!=null && !affordableOnly &&
                (show || Workshop.ReferralCraftsmen(item)!=0);
        if (item.Loose && (action is not (ForgeAction.Improve or ForgeAction.Recycle) ||
            inventoryOnly && Workshop?.Gems.Any(g=>g.Key==item.Key && g.Stored)==true)) return false;
        if (action==ForgeAction.Enhance || WorkshopQuote.IsGem(action))
        {
            if (Workshop==null) return false;
            if (Workshop.Reason(item,action)!="") return show && (item.Inspectable || item.HasSocket);
            if (action==ForgeAction.Socket && Workshop.Gems.Length>0)
                return Workshop.Selection(affordableOnly,inventoryOnly)>=0 || show && Workshop.Selection(false,inventoryOnly)<0;
            return !affordableOnly || Workshop.Payable(item,action,action==ForgeAction.Enhance ? item.Unlocked+1 : 0);
        }
        if (!item.Can(action)) return show && item.Inspectable;
        if (!affordableOnly) return true;
        return action==ForgeAction.Rarity ? !item.PaymentBlocked && item.Costs.All(c=>c.Enough) :
            item.AffordableCap>item.Level;
    }

    public ForgeCost[] Price(ForgeGear gear, ForgeAction action, int target) =>
        action==ForgeAction.Enhance || WorkshopQuote.IsGem(action) ? Workshop?.Price(gear,action,target) ?? [] :
        action==ForgeAction.Rarity ? gear.Costs :
        Progress?.Reforge(gear.Base,target-gear.Unlocked) ?? [];
}

internal static class ForgeRules
{
    public static (GearGroup Group, string Kind) Category(string slot) => slot switch
    {
        "Armour_Ring" => (GearGroup.Rings, "Ring"),
        "Shield" => (GearGroup.Shields, "Shield"),
        "MeleeWeapon" => (GearGroup.Weapons, "Melee weapon"),
        "MidRangeWeapon" => (GearGroup.Weapons, "Mid-range weapon"),
        "RangeWeapon" => (GearGroup.Weapons, "Ranged weapon"),
        "Armour_Head" => (GearGroup.Armor, "Head armor"),
        "Armour_UpperBody" => (GearGroup.Armor, "Chest armor"),
        "Armour_Arms" => (GearGroup.Armor, "Arm armor"),
        "Armour_LowerBody" => (GearGroup.Armor, "Leg armor"),
        "Armour_Feet" => (GearGroup.Armor, "Foot armor"),
        "Tool" or "Glider" or "Backpack" => (GearGroup.Other, slot),
        "HookShot" => (GearGroup.Other, "Grappling hook"),
        _ => (GearGroup.Other, "Equipment"),
    };

    public static string UpgradeReason(GearState state, bool available)
    {
        if (!available) return "Rarity upgrades are unavailable on this host.";
        if (state.Rarity == ItemRarity.Legendary) return "Already at Legendary rarity.";
        if (state.Enhancements != (int)state.Rarity+1) return "This piece has no matching enhancement track.";
        if (!state.HasEnhancementSlots || state.Rarity >= state.MaxRarity)
            return "This item has no further enhancement slots.";
        return "";
    }

    public static (int Cap,string Upgrade,string Reforge,string Detail,string RarityBlock,string LevelBlock) Evaluate(GearState item,GearGroup group,
        bool supported,ForgeProgress station,int character,int flame,bool service,bool bridge)
    {
        int level=item.BaseLevel;
        int native=item.TypeLevelMax;
        int cap=Math.Min(station.BaseLimit(character,flame),Math.Min(native,255-item.Unlocked));
        var upgrade=new List<string>();
        var reforge=new List<string>();
        string rarity=UpgradeReason(item,true);
        if (rarity.Length>0) upgrade.Add(rarity);
        upgrade.AddRange(station.Restrictions(level,character,flame));
        if (level>native && native>0) upgrade.Add("Above this item’s base level limit.");
        if (character<=0 || station.RequireFlame && flame<=0)
        {
            upgrade.Add("Waiting for progression data.");
            reforge.Add("Waiting for progression data.");
        }
        int start=reforge.Count;
        if (group==GearGroup.Armor) reforge.Add("Armor cannot be reforged.");
        else if (!supported) reforge.Add("This equipment type cannot be reforged.");
        if (level<1) reforge.Add("No base level.");
        else if (native<=item.TypeLevelMin) reforge.Add($"Fixed base level {level}.");
        else if (level>=native) reforge.Add($"This item stops at base level {native}.");
        if (level>=50) reforge.Add("Maximum Crucible level reached.");
        string levelBlock=string.Join(" ",reforge.Skip(start));
        if (level is >0 and <50) reforge.AddRange(station.Restrictions(level+1,character,flame));
        if (!service)
        {
            upgrade.Add("Upgrade service unavailable.");
            reforge.Add("Upgrade service unavailable.");
        }
        if (!bridge) reforge.Add("Install companion 0.4.0 on the host.");
        string detail=$"Gear Base Level Limit {cap} · {item.Unlocked} enhancement levels";
        return (cap,string.Join(" ",upgrade),string.Join(" ",reforge),detail,rarity,levelBlock);
    }

    public static bool SamePrice(ForgeCost[] previous,ForgeCost[] current) =>
        previous.Length==current.Length && previous.Zip(current).All(pair=>
            pair.First.Item==pair.Second.Item && pair.First.Needed==pair.Second.Needed && pair.First.Standard==pair.Second.Standard);

    public static bool SameGear(GearState expected, GearState current) =>
        current.Item == expected.Item && current.Type == expected.Type && current.Rarity == expected.Rarity &&
        current.Level == expected.Level && current.Unlocked == expected.Unlocked &&
        current.Enhancements == expected.Enhancements && current.HasSocket == expected.HasSocket &&
        current.HasEnhancementSlots == expected.HasEnhancementSlots && current.MaxRarity == expected.MaxRarity &&
        current.TypeLevelMin == expected.TypeLevelMin && current.TypeLevelMax == expected.TypeLevelMax &&
        current.Perks.SequenceEqual(expected.Perks);

    public static bool Quoted(ForgeGear gear, ForgeRequest request) => request.Action switch
    {
        ForgeAction.Rarity => gear.CanUpgrade && !gear.PaymentBlocked && gear.Costs.All(cost => cost.Enough),
        ForgeAction.Reforge => gear.CanReforge && request.Target > gear.Level && request.Target <= gear.LevelCap && request.Target <= gear.AffordableCap,
        _ => false
    };

    public static bool ValidRequest(ForgeRequest request, Guid token, int count, long expires, long now) =>
        request.Token != Guid.Empty && token == request.Token && now < expires &&
        request.Row >= 0 && request.Row < count && request.Action is ForgeAction.Rarity or ForgeAction.Reforge;
}
