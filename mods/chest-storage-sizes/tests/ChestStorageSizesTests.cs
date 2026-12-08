using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace ChestStorageSizes;

public sealed class ChestStorageSizesTests
{
    [KilnTest]
    public async Task GameInitializesAllChestCapacities(TestContext test)
    {
        await test.Until(() => Lifecycle.IsServerRunning, TimeSpan.FromSeconds(30), "server world");
        if (!Spawn.Available || !Items.Available)
            throw new InvalidOperationException("The lab needs Kiln Spawn and Items.");

        await test.Until(() => Items.Lookup("Material_T1_Wood_Logs") is not null,
            TimeSpan.FromSeconds(10), "item catalog");
        var config = Config.Find("chest-storage-sizes")!;
        var wood = Items.Lookup("Material_T1_Wood_Logs")!;
        var index = 0;
        foreach (var chest in ChestStorageSizesMod.Chests)
        {
            var expected = (int)config.Get(chest.Key)!;
            var spawned = Spawn.TryEntity(chest.Resource, new WorldPosition(2 * index++, 100, 0));
            Assert.True(spawned.Ok, $"{chest.Key}: {spawned.Reason}");
            var entity = spawned.Entity.Id;
            try
            {
                await test.Until(() => Items.Read(entity)?.Initialized == true,
                    TimeSpan.FromSeconds(3), $"{chest.Key} inventory setup");
                var inventory = Items.Read(entity)!;
                Assert.Equal(expected, inventory.GenericSlots, $"{chest.Key} generic slots");
                Assert.Equal(expected, inventory.AvailableSlots, $"{chest.Key} available slots");
                Assert.Equal(expected, inventory.FreeSlots(), $"{chest.Key} usable slots");
                var lastSlot = inventory.Slots[^1].Slot;
                var deposit = await Items.Give(entity, wood.Id, slot: lastSlot);
                Assert.Equal(1, deposit.Done, $"{chest.Key} last slot: {deposit.Message}");
                Assert.Equal(wood.Id, Items.Read(entity)!.Slots[^1].Item, $"{chest.Key} last slot contents");
                test.Log.Info($"{chest.Key}: {inventory.AvailableSlots} slots");
            }
            finally
            {
                Assert.True(Spawn.Destroy(entity), $"Failed to clean up {chest.Key}");
            }
        }
    }
}

// Run WriteSavedChests at small=48 and enormousMagic=128, then restart at small=64 and run ReadSavedChests.
public sealed class ChestStorageSaveTests
{
    private static readonly (string Key, string ItemName, WorldPosition Position, int Slot, int LoadedSize)[] Probes =
    [
        ("small", "Prop_Storage_24_T1_Box", new(3024, 903, 1552), 47, 64),
        ("enormousMagic", "Prop_Storage_72_T6_Magic", new(3028, 903, 1552), 127, 128),
    ];

    [KilnTest]
    public async Task WriteSavedChests(TestContext test)
    {
        if (!Build.Available || !Items.Available || !Saves.Available || !Bases.Available)
            throw new InvalidOperationException("The lab needs Kiln Build, Items, Saves and Bases.");

        await test.Until(() => Items.Lookup("Material_T1_Wood_Logs") is not null,
            TimeSpan.FromSeconds(10), "item catalog");
        await LoadProbeArea();
        Build.PlaceProp("Home_Base_FlameAltar", new WorldPosition(3024, 903, 1555),
            options: new BuildOptions { Flags = BuildFlags.AllowAltars });
        await test.Until(() => Probes.All(probe => Bases.At(probe.Position) is not null),
            TimeSpan.FromSeconds(5), "probe base");
        foreach (var probe in Probes)
        {
            var template = ChestStorageSizesMod.Chests.Single(chest => chest.Key == probe.Key).Resource;
            var itemId = Items.Lookup(probe.ItemName)!.Id.Value;
            var entity = Build.PlaceProp(template, probe.Position, itemId: itemId,
                options: new BuildOptions { Flags = BuildFlags.InBases });
            await test.Until(() => Items.Read(entity)?.Initialized == true,
                TimeSpan.FromSeconds(3), $"{probe.Key} inventory setup");
            var inventory = Items.Read(entity)!;
            Assert.Equal(probe.Slot + 1, inventory.AvailableSlots, probe.Key);
            var wood = Items.Lookup("Material_T1_Wood_Logs")!.Id;
            var deposit = await Items.Give(entity, wood, 3, slot: inventory.Slots[probe.Slot].Slot);
            Assert.Equal(3, deposit.Done, deposit.Message);
            test.Log.Info($"{probe.Key}: placed prop flags {Build.Prop(entity)?.Flags}");
        }

        var saved = await Saves.Request();
        Assert.True(saved.Ok, saved.Error ?? "Could not save the probe chests");
    }

    [KilnTest]
    public async Task ReadSavedChests(TestContext test)
    {
        if (!Build.Available || !Items.Available)
            throw new InvalidOperationException("The lab needs Kiln Build and Items.");

        await test.Until(() => Items.Lookup("Material_T1_Wood_Logs") is not null,
            TimeSpan.FromSeconds(10), "item catalog");
        await LoadProbeArea();
        foreach (var probe in Probes)
        {
            var p = probe.Position;
            var template = ChestStorageSizesMod.Chests.Single(chest => chest.Key == probe.Key).Resource;
            var area = Build.BoxBetween(new WorldPosition(p.X - 1, p.Y - 1, p.Z - 1),
                new WorldPosition(p.X + 1, p.Y + 1, p.Z + 1));
            InventoryContents? inventory = null;
            await test.Until(() =>
            {
                var placed = Build.Props(area, PropFilter.All).SingleOrDefault(prop => prop.Template == template);
                inventory = placed is null ? null : Items.Read(placed.Entity);
                return inventory?.Initialized == true;
            }, TimeSpan.FromSeconds(5), $"saved {probe.Key} chest inventory");
            Assert.NotNull(inventory);
            Assert.Equal(probe.LoadedSize, inventory!.AvailableSlots, probe.Key);
            var wood = Items.Lookup("Material_T1_Wood_Logs")!.Id;
            Assert.Equal(wood, inventory.Slots[probe.Slot].Item, probe.Key);
            Assert.Equal(3, inventory.Slots[probe.Slot].Count, probe.Key);
        }
    }

    private static async Task LoadProbeArea()
    {
        var box = Build.BoxBetween(new WorldPosition(3023, 902, 1551), new WorldPosition(3029, 904, 1556));
        Assert.True(await Build.Load(box, TimeSpan.FromSeconds(8)), "Load the saved chest probe area");
    }
}
