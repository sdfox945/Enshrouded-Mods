using Kiln;

namespace EmbervaleReforged;

public sealed partial class EmbervaleReforgedMod
{
    private static readonly uint[] WorkshopIds = [BlacksmithWorkshop,2216351573,3362288633];
    private NativeWorkshopFilter[]? _nativeWorkshops;
    private Dictionary<Guid,long>? _nativeWeaponTypes;
    private readonly Dictionary<ItemId,NativeEquipmentDefinition> _nativeDefinitions = [];
    private long _workshopRetry;
    private readonly HashSet<(uint Type,EnhancementInspection State,int Workshops)> _reportedNativeGear = [];

    [Subscribe]
    private void RefreshNativeWorkshops(ContentChangedEvent _) => ResetNativeWorkshops();

    private void ResetNativeWorkshops()
    {
        _nativeWorkshops=null;
        _nativeWeaponTypes=null;
        _nativeDefinitions.Clear();
        _enhancementTexts.Clear();
        _enhancementRefs.Clear();
        _workshopRetry=0;
    }

    private NativeWorkshopFilter[]? NativeWorkshops()
    {
        if (_nativeWorkshops!=null) return _nativeWorkshops;
        if (Environment.TickCount64<_workshopRetry) return null;
        _workshopRetry=Environment.TickCount64+5000;
        var resources=ReflectedResources.All("keen::WorkshopRegistryResource").Take(2).ToArray();
        if (resources.Length!=1) return null;
        var registry=resources[0];
        var filters=new List<NativeWorkshopFilter>();
        foreach (string section in new[]{"npcs","workshops"})
        {
            int count=registry.Count(section);
            if (count is <0 or >128) return null;
            for (int i=0;i<count;i++)
            {
                string path=$"{section}[{i}]";
                int index=Array.IndexOf(WorkshopIds,registry.Get<uint>(path+".workshopId.value"));
                if (index<0) continue;
                uint categories=registry.Get<uint>(path+".upgradeItemCategories");
                if (categories==0) continue;
                filters.Add(new(1<<index,categories,registry.Get<uint>(path+".upgradeWeaponTypes"),
                    registry.Get<uint>(path+".upgradeItemClassAlignments")));
            }
        }
        return filters.Count==3 && filters.Select(f=>f.Mask).Distinct().Count()==3 ? _nativeWorkshops=filters.ToArray() : null;
    }

    private long? NativeWeaponType(Guid reference)
    {
        if (reference==Guid.Empty) return null;
        if (_nativeWeaponTypes==null)
        {
            var resources=ReflectedResources.All("keen::ItemRegistryResource").Take(2).ToArray();
            if (resources.Length!=1) return null;
            var registry=resources[0];
            int count=registry.Count("weaponCategories");
            if (count is <1 or >128) return null;
            var types=new Dictionary<Guid,long>();
            for (int i=0;i<count;i++)
            {
                string path=$"weaponCategories[{i}]";
                if (registry[path+".guid"] is not Guid id || id==Guid.Empty ||
                    !types.TryAdd(id,registry.Get<long>(path+".weaponCategory.categoryType"))) return null;
            }
            _nativeWeaponTypes=types;
        }
        return _nativeWeaponTypes.TryGetValue(reference,out long type) ? type : null;
    }

    private static bool CanInspectNativeEquipment(long category) => category is
        (long)ItemCategory.Equipment or (long)ItemCategory.Weapons or (long)ItemCategory.Tools or
        (long)ItemCategory.BuildTools or (long)ItemCategory.Ammunition;

    private NativeEquipmentDefinition? ReadNativeDefinition(ContentEntry entry)
    {
        if (_nativeDefinitions.TryGetValue(new ItemId(entry.Id),out var cached)) return cached;
        var category=entry.Get("category");
        var alignment=entry.Get("itemClassAlignment");
        if (category.Name==null || alignment.Name==null) return null;
        if (AuthoredPerkRefs(entry) is not { } refs) return null;
        int defined=0;
        for (int i=0;i<refs.Length;i++) if (refs[i]!=null) defined|=1<<i;
        bool weapon=category.Name=="Weapons";
        var definition=new NativeEquipmentDefinition(category.Integer,weapon,
            weapon ? NativeWeaponType(entry.Get("weaponCategoryReference").Guid) : null,
            alignment.Integer,alignment.Name=="None",defined);
        if (_nativeDefinitions.Count<512 && (!weapon || definition.WeaponType.HasValue))
            _nativeDefinitions.Add(new ItemId(entry.Id),definition);
        return definition;
    }

    private GearRow? InspectNativeEquipment(InventorySlot slot,ItemInfo? info,GearState? state)
    {
        bool knownGear=slot.IsGear || info?.IsGear==true || state?.HasEnhancementSlots==true;
        bool equipped=slot.IsEquipped || state?.IsEquipped==true || slot.Category==InventoryCategory.Equipment;
        bool backpack=!equipped && slot.Category==InventoryCategory.Generic && !slot.Slot.IsNone;
        EnhancementInspection inspection=EnhancementInspection.Refreshing;
        var rarity=state?.Rarity??slot.Rarity??info?.Rarity;
        string slotName=SlotName(info);
        int workshops=0;
        try
        {
            if (Content.Ready && Content.Items.Get(slot.Item) is { } entry)
            {
                if (ReadNativeDefinition(entry) is { } definition)
                {
                    if (!CanInspectNativeEquipment(definition.Category) || entry.Get("maxStackSize").Integer!=1)
                        return null;
                    if (definition.PerkMask==0 && !knownGear) return null;
                    if (slotName.Length==0) slotName=entry.Get("equipment.slot").Name??"";
                    if (!rarity.HasValue && entry.Get("rarity").Integer is >=0 and <=4 and var nativeRarity)
                        rarity=(ItemRarity)nativeRarity;
                    int? match=NativeWorkshops() is { } filters ? definition.Craftsmen(filters) : null;
                    workshops=match??0;
                    bool hasLevel=World.ComponentSize(slot.ItemEntity,"Level")>0;
                    bool hasTrack=World.ComponentSize(slot.ItemEntity,"PerkContainerNew")>0;
                    int livePerks=0;
                    if (state!=null)
                        foreach (var perk in state.Perks)
                            if (perk.Index is >=0 and <5 && perk.Perk is { } value && !string.Equals(value.Value,"none",StringComparison.OrdinalIgnoreCase))
                                livePerks |= 1<<perk.Index;
                    if (state!=null || !backpack || !hasLevel || !hasTrack)
                        inspection=definition.Inspect(backpack,hasLevel,hasTrack && (state?.HasEnhancementSlots??true),
                            state?.Level??0,state?.Enhancements??0,state?.Unlocked??0,livePerks,match);
                }
                else inspection=EnhancementInspection.UnclearDefinition;
            }
            else if (!knownGear) return null;
        }
        catch (Exception error) when (PriceReadFailed(error) || error is InvalidDataException or NotSupportedException)
        {
            if (!knownGear) return null;
        }

        if (rarity==null) return null;
        var (group,kind)=ForgeRules.Category(slotName);
        var key=new GearKey(slot.ItemEntity.Value,slot.Ref.Entity.Serial,slot.Item.Value);
        var (perks,refs,unlocked)=ReadEnhancementTrack(state);
        var gear=new ForgeGear(key,slot.DisplayName,kind,group,equipped,rarity.Value,state?.Level??slot.Level,
            state?.Enhancements??0,state?.Unlocked??0,unlocked,state?.Durability,state?.DurabilityMax,false,0,null,0,
            "This equipment is available for enhancement inspection only.",[],0,"This equipment cannot be reforged.","",
            Perks:perks,Inspectable:false,Workshops:workshops,Inspection:inspection,PerkRefs:refs);
        return new(slot.IsGear ? state : null,slot.Slot,slot.MoveMark,null,gear,false);
    }

    private void ReportNativeInspection(ForgeGear item)
    {
        if (_reportedNativeGear.Count<64 && _reportedNativeGear.Add((item.Key.Type,item.Inspection,item.Workshops)))
            Log.Debug($"Enhancement type {item.Key.Type:X8}: {item.Group}, {item.Inspection}, craftsman mask {item.Workshops}. No payment path for unqualified equipment.");
    }
}
