using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace BackpackUpgradeSizes;

public sealed class BackpackUpgradeSizesTests
{
    [KilnTest(TimeoutSeconds = 45)]
    public async Task TemplatesInitializeAtConfiguredCapacity(TestContext test)
    {
        await WaitForWorld(test);
        var wood = Items.Lookup("Material_T1_Wood_Logs")!.Id;
        foreach (var backpack in BackpackUpgradeSizesMod.Backpacks)
        {
            var expected = ConfiguredSlots(backpack.Key);
            var item = Items.Lookup(backpack.Name)!.Id;
            var tooltip = Content.TooltipValues(item).Single(row => row.LocaId == 496430443);
            Assert.Equal(expected, tooltip.Raw, $"{backpack.Key} tooltip");

            var spawn = Spawn.TryEntity(backpack.Template, new WorldPosition(0, 100, 0));
            Assert.True(spawn.Ok, $"{backpack.Key}: {spawn.Reason}");
            var entity = spawn.Entity.Id;
            try
            {
                await test.Until(() => Items.Read(entity)?.Initialized == true,
                    TimeSpan.FromSeconds(3), $"{backpack.Key} initialization");
                var inventory = Items.Read(entity)!;
                Assert.Equal(expected, inventory.GenericSlots, $"{backpack.Key} generic slots");
                Assert.Equal(expected, inventory.AvailableSlots, $"{backpack.Key} available slots");
                Assert.Equal(expected, inventory.FreeSlots(), $"{backpack.Key} usable slots");
                await PutWood(entity, inventory.Slots[^1].Slot, wood);
                Assert.Equal(1, Items.Read(entity)!.Slots[^1].Count, $"{backpack.Key} last slot");
                test.Log.Info($"{backpack.Key}: tooltip and {expected} usable slots");
            }
            finally
            {
                Spawn.Destroy(entity);
            }
        }
    }

    [KilnTest(TimeoutSeconds = 45)]
    public async Task EquippedBackpacksExposeAllSlots(TestContext test)
    {
        await WaitForWorld(test);
        var player = await SpawnPlayer(test);
        var baseline = GenericSlots(player).Length;
        var wood = Items.Lookup("Material_T1_Wood_Logs")!.Id;
        try
        {
            foreach (var backpack in BackpackUpgradeSizesMod.Backpacks)
            {
                var expected = ConfiguredSlots(backpack.Key);
                var equip = await GiveThenEquip(player, Items.Lookup(backpack.Name)!.Id);
                Assert.True(equip.Ok, $"{backpack.Key}: {equip.Reason}");
                await test.Until(() => GenericSlots(player).Length == baseline + expected,
                    TimeSpan.FromSeconds(3), $"{backpack.Key} equipped capacity");
                var last = GenericSlots(player)[^1].Slot;
                await PutWood(player, last, wood);
                Assert.Equal(1, GenericSlots(player)[^1].Count, $"{backpack.Key} equipped last slot");
                var take = await Items.Take(player, wood, 1, from: last, exactSlot: true);
                Assert.Equal(1, take.Done, take.Message);
                test.Log.Info($"{backpack.Key}: equipped adds {expected}, last slot accepts items");
            }
        }
        finally
        {
            Spawn.Destroy(player);
        }
    }

    [KilnTest(TimeoutSeconds = 45)]
    public Task SmallerSwapWithFullBackpack(TestContext test) => ProbeSmallerSwap(test, saturate: false);

    [KilnTest(TimeoutSeconds = 45)]
    public Task SmallerSwapWithFullStacks(TestContext test) => ProbeSmallerSwap(test, saturate: true);

    private static async Task ProbeSmallerSwap(TestContext test, bool saturate)
    {
        await WaitForWorld(test);
        var largeSize = ConfiguredSlots("large");
        var smallSize = ConfiguredSlots("small");
        Assert.True(largeSize > smallSize, "This test needs Large to have more slots than Small.");
        var player = await SpawnPlayer(test);
        var baseline = GenericSlots(player).Length;
        var small = Items.Lookup("Backpack_T1_NEW")!.Id;
        var large = Items.Lookup("Backpack_T3_NEW")!.Id;
        var wood = Items.Lookup("Material_T1_Wood_Logs")!;
        try
        {
            var equip = await GiveThenEquip(player, large);
            Assert.True(equip.Ok, $"Large backpack: {equip.Reason}");
            var largeEntity = Items.Read(player)!.Slots.Single(slot => slot.Item == large && slot.IsEquipped).ItemEntity;
            var slots = GenericSlots(player);
            Assert.Equal(baseline + largeSize, slots.Length, "Large backpack equipped");
            var give = await Items.Give(player, small, 1, slot: slots[0].Slot);
            Assert.Equal(1, give.Done, give.Message);
            var stackSize = saturate ? wood.MaxStack : 1;
            foreach (var empty in GenericSlots(player).Where(slot => slot.IsEmpty))
                await PutWood(player, empty.Slot, wood.Id, stackSize);

            Assert.Equal(0, GenericSlots(player).Count(slot => slot.IsEmpty), "Every generic slot filled");
            var before = Items.Read(player)!.Count(wood.Id);
            var swap = await Items.Equip(player, slots[0].Slot, EquipmentSlot.Backpack);
            await test.Ticks(3);
            var view = Items.Read(player)!;
            var visible = GenericSlots(player);
            test.Log.Info($"Full {largeSize} to {smallSize} swap at {stackSize} wood per stack: {swap.Status} {swap.Reason}, capacity {visible.Length}, wood {before} -> {view.Count(wood.Id)}");
            if (saturate)
            {
                Assert.True(!swap.Ok, "A smaller bag with no room for the overflow should be refused.");
                Assert.Equal(slots.Length, visible.Length, "Capacity after refused swap");
                Assert.Equal(before, view.Count(wood.Id), "Items after refused swap");
                Assert.True(view.Slots.Any(slot => slot.ItemEntity == largeEntity && slot.IsEquipped), "Original bag remains equipped");
                return;
            }

            Assert.True(swap.Ok, $"Smaller swap: {swap.Reason}");
            Assert.Equal(baseline + smallSize, visible.Length, "Capacity after smaller swap");
            Assert.Equal(before, visible.Where(slot => slot.Item == wood.Id).Sum(slot => slot.Count), "Items still accessible after swap");

            var originalBagSlot = view.Slots.Single(slot => slot.Item == large && slot.ItemEntity == largeEntity);
            var restore = await Items.Equip(player, originalBagSlot.Slot, EquipmentSlot.Backpack);
            Assert.True(restore.Ok, $"Re-equipping original backpack: {restore.Reason}");
            await test.Ticks(3);
            Assert.Equal(slots.Length, GenericSlots(player).Length, "Capacity after restoring large backpack");
            Assert.Equal(before, GenericSlots(player).Where(slot => slot.Item == wood.Id).Sum(slot => slot.Count),
                "Every test item is accessible after restoring large backpack");
        }
        finally
        {
            Spawn.Destroy(player);
        }
    }

    [KilnTest(TimeoutSeconds = 45)]
    public async Task PrepareBackpackForCharacterSave(TestContext test)
    {
        await WaitForWorld(test);
        var player = ConnectedLabPlayer();
        var large = Items.Lookup("Backpack_T3_NEW")!.Id;
        var wood = Items.Lookup("Material_T1_Wood_Logs")!.Id;
        Assert.True(!Items.Read(player)!.Slots.Any(slot => slot.IsEquipped && slot.Item == large),
            "Use a new lab character to prepare this test.");
        var equip = await GiveThenEquip(player, large);
        Assert.True(equip.Ok, $"Large backpack: {equip.Reason}");
        var slots = GenericSlots(player);
        await PutWood(player, slots[^1].Slot, wood, 17);
        ReportEquippedBackpack(test, player, large, wood);
    }

    [KilnTest(TimeoutSeconds = 45)]
    public async Task ObserveSavedCharacterBackpack(TestContext test)
    {
        await WaitForWorld(test);
        var player = ConnectedLabPlayer();
        ReportEquippedBackpack(test, player, Items.Lookup("Backpack_T3_NEW")!.Id,
            Items.Lookup("Material_T1_Wood_Logs")!.Id);
    }

    [KilnTest(TimeoutSeconds = 45)]
    public async Task EmptyOverflowAfterCharacterShrink(TestContext test)
    {
        await WaitForWorld(test);
        var player = ConnectedLabPlayer();
        var large = Items.Lookup("Backpack_T3_NEW")!.Id;
        var wood = Items.Lookup("Material_T1_Wood_Logs")!;
        ReportEquippedBackpack(test, player, large, wood.Id);

        const int baseGenericSlots = 40; // The game's 24 backpack slots plus its two action bars.
        var target = baseGenericSlots + ConfiguredSlots("large");
        var slots = GenericSlots(player);
        Assert.True(slots.Length > target, "Run after loading the full saved +128 backpack at a smaller size.");
        Assert.True(slots.Skip(target).All(slot => slot.Item == wood.Id && slot.Count == wood.MaxStack),
            "The original overflow stacks must all be intact before emptying them.");
        foreach (var slot in slots.Skip(target))
        {
            var take = await Items.TakeSlot(player, slot);
            Assert.Equal(slot.Count, take.Done, take.Message);
        }
        ReportEquippedBackpack(test, player, large, wood.Id);
        Assert.Equal(target * wood.MaxStack, Items.Read(player)!.Count(wood.Id), "Wood remaining in the configured slots");
    }

    [KilnTest(TimeoutSeconds = 45)]
    public async Task FillSavedCharacterBackpack(TestContext test)
    {
        await WaitForWorld(test);
        var player = ConnectedLabPlayer();
        var large = Items.Lookup("Backpack_T3_NEW")!.Id;
        var wood = Items.Lookup("Material_T1_Wood_Logs")!;
        ReportEquippedBackpack(test, player, large, wood.Id);
        foreach (var slot in GenericSlots(player).Where(slot => slot.IsEmpty || slot.Item == wood.Id))
        {
            if (slot.Count < wood.MaxStack)
                await PutWood(player, slot.Slot, wood.Id, wood.MaxStack - slot.Count);
        }
        Assert.Equal(0, GenericSlots(player).Count(slot => slot.IsEmpty), "Every generic slot filled");
        ReportEquippedBackpack(test, player, large, wood.Id);
    }

    private static EntityId ConnectedLabPlayer()
    {
        Assert.Equal(1, Players.All.Count, "Run this probe in a lab world with only its test character.");
        return Players.All[0].Entity;
    }

    private static void ReportEquippedBackpack(TestContext test, EntityId player, ItemId item, ItemId wood)
    {
        var inventory = Items.Read(player)!;
        var equipped = inventory.Slots.Single(slot => slot.Item == item && slot.IsEquipped);
        var backpack = Items.Read(equipped.ItemEntity)!;
        var visible = GenericSlots(player);
        var lastWood = Array.FindLastIndex(visible, slot => slot.Item == wood);
        test.Log.Info($"Saved-character probe: {backpack.AvailableSlots} available extra slots, {backpack.GenericSlots} backpack generic slots, {visible.Length} player generic slots, {inventory.Count(wood)} wood, last wood at generic index {lastWood}");
        Assert.Equal(ConfiguredSlots("large"), backpack.AvailableSlots, "Equipped backpack capacity");
    }

    private static async Task WaitForWorld(TestContext test)
    {
        await test.Until(() => Lifecycle.IsServerRunning, TimeSpan.FromSeconds(30), "server world");
        Assert.True(Items.Available && Spawn.Available && Capabilities.Is("items.equip"),
            "The lab needs inventories, equipment transactions, and entity spawning.");
        await test.Until(() => Items.Lookup("Backpack_T0") is not null,
            TimeSpan.FromSeconds(10), "item catalog");
    }

    private static async Task<EntityId> SpawnPlayer(TestContext test)
    {
        var spawn = Spawn.TryEntity("1_Player", new WorldPosition(0, 100, 0));
        Assert.True(spawn.Ok, $"Player spawn: {spawn.Reason}");
        var player = spawn.Entity.Id;
        await test.Until(() => Items.Read(player)?.Initialized == true, TimeSpan.FromSeconds(3), "player inventory");
        return player;
    }

    private static InventorySlot[] GenericSlots(EntityId owner) =>
        Items.Read(owner)!.Slots.Where(slot => slot.Category == InventoryCategory.Generic).ToArray();

    private static async Task<EquipResult> GiveThenEquip(EntityId player, ItemId item)
    {
        var destination = GenericSlots(player).First(slot => slot.IsEmpty).Slot;
        var give = await Items.Give(player, item, 1, slot: destination);
        Assert.Equal(1, give.Done, give.Message);
        return await Items.Equip(player, destination, EquipmentSlot.Backpack);
    }

    private static int ConfiguredSlots(string key)
    {
        var setting = key switch
        {
            "legacy-small" => "legacySmall",
            "legacy-medium" => "legacyMedium",
            "legacy-large" => "legacyLarge",
            _ => key,
        };
        return (int)Config.Find("backpack-upgrade-sizes")!.Get(setting)!;
    }

    private static async Task PutWood(EntityId owner, SlotId slot, ItemId wood, int amount = 1)
    {
        var give = await Items.Give(owner, wood, amount, slot: slot);
        Assert.Equal(amount, give.Done, give.Message);
    }
}
