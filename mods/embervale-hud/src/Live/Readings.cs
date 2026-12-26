using Kiln;
namespace EmbervaleHud;
internal static class Demand
{
    internal static ulong Bit(Slot id)=>1UL<<(int)id;
    internal static bool Has(this ulong mask,Slot id)=>(mask&Bit(id))!=0;
    internal static ulong Range(Slot lo,Slot hi)=>(Bit(hi)<<1)-Bit(lo);
    internal static readonly ulong Gear=Range(Slot.Held,Slot.Feet);
    internal static readonly ulong Progression=Range(Slot.Experience,Slot.Progress);
    internal static readonly ulong Inventory=Range(Slot.Arrows,Slot.Pack);
    internal static readonly ulong Vital=Range(Slot.Health,Slot.Mana);
    internal static readonly ulong Effects=Range(Slot.Food,Slot.Penalties);
    internal static readonly ulong Survival=Range(Slot.Shroud,Slot.Environment);
    internal static readonly ulong Inspect=Range(Slot.Crop,Slot.Taming);
    internal static readonly ulong Combat=Range(Slot.Target,Slot.Opponents);
    internal static readonly ulong Personal=Combat|Effects|Gear|Bit(Slot.Points)|Bit(Slot.Receipts);
    internal static ulong Visible(Layout view)
    {
        ulong mask=0;
        for(int i=0;i<Element.Count;i++)
            if(!view.Hidden(i))mask|=1UL<<i;
        return mask;
    }
    internal static ulong Expand(ulong mask)
    {
        if(mask.Has(Slot.Resources))mask|=Vital;
        if(mask.Has(Slot.Character))mask|=Range(Slot.Experience,Slot.Points);
        if(mask.Has(Slot.Progress))mask|=Range(Slot.Experience,Slot.Level);
        return mask;
    }
}
internal static class InventoryReadings
{
    internal static Readout? Capacity(InventoryContents? inventory)
    {
        if(inventory is not {IsPlayer:true,Initialized:true})return null;
        int total=0,used=0;
        for(int i=0;i<inventory.Slots.Count;i++)
        {
            var slot=inventory.Slots[i];
            if(slot.Category!=InventoryCategory.Generic)continue;
            total++;
            if(!slot.IsEmpty)used++;
        }
        if(total<=0 || inventory.GenericSlots>total)return null;
        return new Readout("Backpack",$"{used} / {total}   •   {total-used} free",(float)used/total,true){Compact=$"{used} / {total}",Free=$"{total-used} free",Percent=$"{(float)used/total:P0}"};
    }
    internal static Readout? Selection(PlayerItem selected,InventoryContents? inventory,string type)
    {
        if(selected.IsNone)return null;
        string name=selected.DisplayName;
        if(inventory is not {IsPlayer:true,Initialized:true})return new(type,name);
        long count=0;
        for(int i=0;i<inventory.Slots.Count;i++)
        {
            var slot=inventory.Slots[i];
            if(!slot.IsEmpty&&slot.Item.Value==selected.Id)count+=slot.Count;
        }
        // Count actual stacks of the selected item. An item count is not a cast count.
        return new Readout(type+" • "+name,$"{count:N0} held"){Item=selected.Id};
    }
}
