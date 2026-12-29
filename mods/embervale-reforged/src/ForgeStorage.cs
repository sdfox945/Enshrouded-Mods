using Kiln;

namespace EmbervaleReforged;

public sealed partial class EmbervaleReforgedMod
{


    private static ForgeSource Source(EntityId entity, InventoryContents inventory, HashSet<uint> wanted)
    {
        var counts = new Dictionary<uint,int>();
        foreach (var slot in inventory.Slots)
        {
            if (slot.IsEmpty || !slot.ItemEntity.IsNone || !wanted.Contains(slot.Item.Value)) continue;
            uint id = slot.Item.Value;
            counts[id] = (int)Math.Min(int.MaxValue, (long)counts.GetValueOrDefault(id) + slot.Count);
        }
        return new(entity.Value, EntityRef.Of(entity).Serial, counts);
    }

    private static ForgeStock ReadStock(Player actor, EntityId station, InventoryContents bag,CrucibleSettings rules,
        Action<EntityId,InventoryContents>? inspect=null)
    {
        var wanted = new HashSet<uint> { CrucibleSettings.ForgeItem,2893592883,1528590138,1101501148,2835143812,1782638906,1323406480,3928746815,
            3561488499,3844432901,417655603,2135602472 };
        inspect?.Invoke(actor.Entity,bag);
        foreach (var name in rules.Materials())
            if (Items.Lookup(name) is { IsGear: false } info) wanted.Add(info.Id.Value);
        var player = Source(actor.Entity,bag,wanted);
        ForgeStock Backpack(string note) => new([player],note,Guid.Empty);
        if (!rules.AllowMagicChests) return Backpack("Backpack materials only.");
        const string unavailable = "Storage unavailable. Showing backpack only.";
        try
        {
            if (!Bases.Available) return Backpack(unavailable);
            var home = Bases.Of(station);
            if (home == null) return Backpack("Outside a base. Backpack only.");
            if (!BaseMembers.Available) return Backpack(unavailable);
            var membership = BaseMembers.Of(home);
            if (!ForgeStock.Access(actor.PermissionsKnown, actor.Can(PlayerPermissions.AccessInventories),
                Bases.Of(actor.Entity)?.Id == home.Id, membership == null || membership.Has(actor.SteamId)))
                return Backpack("No shared storage access. Backpack only.");

            var sources = new List<ForgeSource> { player };
            var seen = new HashSet<EntityId> { actor.Entity,station };
            bool missing = false;
            // The engine supplies the merged base's withdrawal list. Station outputs and ordinary
            // inventories are outside this list. Area deposit preferences do not govern withdrawals.
            foreach (var id in Bases.Storage(home.Id))
            {
                if (id.IsNone || !seen.Add(id) || Players.Find(id) != null) continue;
                if (Items.Read(id) is not { Initialized:true } inventory) { missing = true; continue; }
                inspect?.Invoke(id,inventory);
                var chest = Source(id,inventory,wanted);
                if (chest.Quantities.Count != 0) sources.Add(chest);
            }
            return new(sources,missing ? "Some storage is unavailable." : "",home.Id.Value);
        }
        catch (KilnUnavailableException) { return Backpack(unavailable); }
    }

    private static ForgeCost Cost(ForgeStock stock, string name, int need)
    {
        var item = Items.Lookup(name);
        return item is not { IsGear:false } ? new(0,"Unavailable material",need,0)
            : stock.Cost(item.Id.Value,item.DisplayName ?? item.Name,need);
    }

    private static ForgeCost[] RarityPrice(ForgeStock stock, CrucibleSettings rules, int level, ItemRarity from,int tier=0)
    {
        if (from>=ItemRarity.Legendary || level is <1 or >50) return [];
        var price=rules.Price(level,from);
        int discount=tier==11 ? rules.RarityDiscount : 0;
        return [Cost(stock,price.Metal,price.Count).Discount(discount),Cost(stock,price.Essence,price.Units).Discount(discount)];
    }
}
