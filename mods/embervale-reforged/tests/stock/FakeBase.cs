// Minimal test double for the actual storage adapter. No game world or network required.
namespace Kiln;

internal enum ItemRarity { Common, Uncommon, Rare, Epic, Legendary }
internal readonly record struct EntityId(uint Value) { public bool IsNone => Value==0; }
internal readonly record struct ItemId(uint Value);
internal readonly record struct EntityRef(EntityId Id,ulong Serial)
{
    public static EntityRef Of(EntityId owner) => new(owner,owner.Value+1000);
}
internal sealed record ItemInstanceRef(EntityRef Entity);
internal sealed record GearState(ItemInstanceRef Item, ItemId Type,int Level,int Enhancements,int Unlocked);
internal sealed record InventoryContents(params Slot[] Slots) { public bool Initialized {get;set;}=true; }
internal sealed record Slot(ItemId Item,int Count, EntityId ItemEntity=default)
{
    public bool IsEmpty => Count==0;
}
internal sealed record Info(ItemId Id,string Name,bool IsGear=false) { public string DisplayName=>Name; }
internal enum PlayerPermissions { AccessInventories }
internal sealed record Player(EntityId Entity,ulong SteamId,bool PermissionsKnown=true,bool Access=true)
{
    public bool Can(PlayerPermissions permission)=>Access && permission==PlayerPermissions.AccessInventories;
}
internal static class Players
{
    public static Player? Find(EntityId id)=>id.Value==8 ? new(id,999) : null;
}
internal sealed class KilnUnavailableException : Exception;
internal readonly record struct BaseId(Guid Value);
internal sealed record BaseInfo(BaseId Id);
internal sealed record Members(ulong Owner) { public bool Has(ulong steamId)=>Owner==steamId; }
internal static class BaseMembers
{
    public static bool Available=true;
    public static Members? Membership;
    public static Members? Of(BaseInfo home)=>Membership;
}
internal static class Bases
{
    public static bool Available=true;
    public static BaseInfo Home=new(new(Guid.NewGuid())), Other=new(new(Guid.NewGuid()));
    public static EntityId[] NativeOrder=[new(3),new(4),new(5),new(3),new(8)];
    public static BaseInfo? Of(EntityId id)=>id.Value switch {1 or 2 or 3 or 4 or 5 or 6 or 7 =>Home,9=>Other,_=>null};
    public static EntityId[] Storage(BaseId id)=>id==Home.Id ? NativeOrder : [new(9)];
}
internal static class Items
{
    public static readonly Dictionary<uint,InventoryContents> All=new();
    public static Info? Lookup(string name)=>new(new(name switch { "Material_T4_Iron_Bar"=>11,"Material_T4_Fognest_Ressource"=>12,"Material_T1_Token_WeaponUpgrade_Rune01"=>13,_=>14 }),name);
    public static InventoryContents? Read(EntityId id)=>All.GetValueOrDefault(id.Value);
}
