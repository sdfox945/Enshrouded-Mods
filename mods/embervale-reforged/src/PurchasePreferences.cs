using System.Text.Json.Nodes;

namespace EmbervaleReforged;

internal sealed record PurchasePreferences(int Mask=223,bool InventoryOnly=false)
{
    internal static readonly (ForgeAction Action,string Key,string Label)[] Options=[
        (ForgeAction.Enhance,"enhance","Equipment enhancements"),
        (ForgeAction.Rarity,"rarity","Rarity upgrades"),
        (ForgeAction.Reforge,"reforge","Level reforging"),
        (ForgeAction.Improve,"upgradeGem","Gem upgrades"),
        (ForgeAction.Socket,"insertGem","Gem insertion"),
        (ForgeAction.Extract,"extractGem","Gem extraction"),
        (ForgeAction.Recycle,"recycleGem","Gem recycling"),
        (ForgeAction.Station,"upgradeCrucible","Crucible upgrades")
    ];
    public static readonly PurchasePreferences Default=new();
    private static int Bit(ForgeAction action) => 1<<Array.FindIndex(Options,option=>option.Action==action);
    public bool Confirms(ForgeAction action,int target) =>
        action==ForgeAction.Station && target==11 || (Mask&Bit(action))!=0;
    public bool Optional(ForgeAction action) => (Mask&Bit(action))!=0;

    public PurchasePreferences With(ForgeAction action,bool enabled) =>
        this with { Mask=enabled ? Mask|Bit(action) : Mask&~Bit(action) };

    public static PurchasePreferences Read(JsonObject values)
    {
        var result=Default with { InventoryOnly=Flag(values["gemInventoryOnly"],false) };
        if (values["purchaseConfirmations"] is not JsonObject flags) return result;
        foreach (var option in Options)
            result=result.With(option.Action,Flag(flags[option.Key],result.Optional(option.Action)));
        return result;
    }

    public void Write(JsonObject values)
    {
        var flags=values["purchaseConfirmations"] as JsonObject;
        if (flags==null) values["purchaseConfirmations"]=flags=new JsonObject();
        foreach (var option in Options) flags[option.Key]=Optional(option.Action);
        values["gemInventoryOnly"]=InventoryOnly;
    }

    private static bool Flag(JsonNode? value,bool fallback) =>
        value is JsonValue flag && flag.TryGetValue<bool>(out bool enabled) ? enabled : fallback;
}
