namespace EmbervaleReforged;

internal enum EnhancementInspection
{
    Existing,
    Refreshing,
    UnclearDefinition,
    MissingTrack,
    MissingLevel,
    WrongLocation,
    NoCraftsman,
    UnqualifiedPayment,
}

internal sealed record NativeWorkshopFilter(int Mask,uint Categories,uint WeaponTypes,uint Alignments)
{
    private static bool Contains(uint mask,long value) => value is >=0 and <32 && (mask & (1u<<(int)value))!=0;

    public bool Matches(NativeEquipmentDefinition item) => Contains(Categories,item.Category) &&
        (!item.Weapon || item.WeaponType is { } type && Contains(WeaponTypes,type)) &&
        (item.Unaligned || Contains(Alignments,item.Alignment));
}

internal sealed record NativeEquipmentDefinition(long Category,bool Weapon,long? WeaponType,long Alignment,
    bool Unaligned,int PerkMask)
{
    public int Craftsmen(IEnumerable<NativeWorkshopFilter> workshops) => PerkMask==0 ? 0 :
        workshops.Where(w=>w.Matches(this)).Aggregate(0,(mask,w)=>mask|w.Mask);

    public EnhancementInspection Inspect(bool backpack,bool hasLevel,bool hasTrack,int level,int slots,int unlocked,
        int livePerks,int? craftsmen)
    {
        if (!backpack) return EnhancementInspection.WrongLocation;
        if (!hasLevel) return EnhancementInspection.MissingLevel;
        if (!hasTrack || slots is <1 or >5 || unlocked<0 || unlocked>slots)
            return EnhancementInspection.MissingTrack;
        if (level-unlocked<1 || level-unlocked+slots>255) return EnhancementInspection.MissingLevel;
        int required=(1<<slots)-1;
        if ((PerkMask & livePerks & required)!=required) return EnhancementInspection.MissingTrack;
        if (craftsmen==null) return EnhancementInspection.Refreshing;
        return craftsmen==0 ? EnhancementInspection.NoCraftsman : EnhancementInspection.UnqualifiedPayment;
    }
}
