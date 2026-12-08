using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace DurabilityMultiplier;

public sealed partial class DurabilityMultiplierMod
{
    private static readonly string[] LabGear =
    [
        "Tool_T0_Axe_Stone_Grassland",
        "Tool_T0_Pickaxe_Stone_Grassland",
        "Weapon_T1_1H_Sword_Craft",
        "Weapon_T1_2H_Bow_02"
    ];

    [KilnTest(TimeoutSeconds = 20)]
    public async Task ReceivedItemsAndJoinsScheduleInventoryScans(TestContext context)
    {
        Assert.True(Items.ReceivedEventsAvailable);
        Assert.True(Events.HasSubscribers<ItemsReceivedEvent>());
        Assert.True(Events.HasSubscribers<PlayerJoinedEvent>());
        var scheduler = new DurabilityMultiplierMod();
        var eligible = Items.Lookup(LabGear[0])!.Id;
        var material = Items.Lookup("Material_T1_Wood_Logs")!.Id;
        var joining = new EntityId(1);
        var receiving = new EntityId(2);
        var gathering = new EntityId(3);
        const ulong joinStep = 100;

        scheduler.QueueJoinScan(joining, joinStep);
        scheduler.QueueReceivedInventory(joining, eligible, joinStep + 1);
        scheduler.QueueReceivedInventory(receiving, eligible, joinStep + 1);
        scheduler.QueueReceivedInventory(receiving, eligible, joinStep + 2);
        scheduler.QueueReceivedInventory(gathering, material, joinStep + 1);

        var receivedScan = joinStep + 1 + ReceivedScanDelaySteps;
        Assert.Equal(0, scheduler.TakeReadyScans(receivedScan - 1).Count);
        Assert.Equal(receiving, scheduler.TakeReadyScans(receivedScan).Single());
        Assert.Equal(0, scheduler.TakeReadyScans(joinStep + JoinScanDelaySteps - 1).Count);
        Assert.Equal(joining, scheduler.TakeReadyScans(joinStep + JoinScanDelaySteps).Single());
        Assert.Equal(0, scheduler.TakeReadyScans(joinStep + JoinScanDelaySteps + 1).Count);

        var nextFallback = _nextFallbackScan;
        await context.Until(() => _nextFallbackScan > nextFallback, TimeSpan.FromSeconds(12),
            "a fallback scan without a receipt or join");
    }

    [KilnTest(TimeoutSeconds = 30)]
    public async Task ExistingAndNewGearUseConfiguredMultiplier(TestContext context)
    {
        var chest = await Spawn.Entity("Prop_Decoration_T1_Storage_24", new WorldPosition(100, 200, 100));
        Assert.False(chest.IsNone);
        var originalMultiplier = _settings.Value.DurabilityMultiplier;
        try
        {
            await context.Until(() => Items.Read(chest)?.Initialized == true, TimeSpan.FromSeconds(5));
            var existing = await GiveLabGear(chest, context);
            SetLabMultiplier(2);
            await ApplyInventory(chest);
            CheckLabGear(existing, 2);

            var acquired = await GiveLabGear(chest, context);
            CheckLabGear(acquired, 1);
            await ApplyInventory(chest);
            CheckLabGear(existing.Concat(acquired), 2);

            SetLabMultiplier(1.5);
            await ApplyInventory(chest);
            CheckLabGear(existing.Concat(acquired), 1.5);
            await ApplyInventory(chest);
            CheckLabGear(existing.Concat(acquired), 1.5);

            SetLabMultiplier(1);
            await ApplyInventory(chest);
            await context.Ticks(3);
            CheckLabGear(existing.Concat(acquired), 1);
            foreach (var (item, _, _) in existing.Concat(acquired))
                Assert.Null(Items.ValuesOf(item)?.KeptDurabilityMax);
        }
        finally
        {
            SetLabMultiplier(originalMultiplier);
            Spawn.Destroy(chest);
        }
    }

    [KilnTest(TimeoutSeconds = 35)]
    public async Task WearAndRepairKeepTheBoostedMaximum(TestContext context)
    {
        Assert.True(Capabilities.Is("items.costs.wear"), "Native wear fixtures require items.costs.wear.");
        Assert.True(Capabilities.Is("items.gear.read") && Capabilities.Is("items.gear.write"));
        var spawned = Spawn.TryEntity("Prop_Decoration_T1_Storage_24", new WorldPosition(100, 200, 100));
        Assert.True(spawned.Ok, spawned.Reason);
        var holder = spawned.Entity;
        var originalMultiplier = _settings.Value.DurabilityMultiplier;
        const int initialWear = 7;
        const int boostedWear = 3;
        const int multiplier = 3;
        try
        {
            await context.Until(() => Items.Read(holder.Id)?.Initialized == true, TimeSpan.FromSeconds(5));
            var gear = await GiveLabGear(holder.Id, context);
            foreach (var (item, _, _) in gear)
                await WearLabGear(holder, item, initialWear);

            SetLabMultiplier(multiplier);
            await ApplyInventory(holder.Id);

            foreach (var (item, originalMax, name) in gear)
            {
                var boosted = Items.GearOf(item)!;
                var boostedMax = originalMax * multiplier;
                Assert.Equal(boostedMax, boosted.DurabilityMax);
                var expectedCurrent = (originalMax - initialWear) * multiplier;
                Assert.InRange(boosted.Durability!.Value, expectedCurrent - 1, expectedCurrent + 1);

                var wornCurrent = await WearLabGear(holder, item, boostedWear);
                await ApplyInventory(holder.Id);
                var stillWorn = Items.GearOf(item)!;
                Assert.Equal(wornCurrent, stillWorn.Durability);
                Assert.Equal(boostedMax, stillWorn.DurabilityMax);

                var repaired = await Items.SetDurabilityMax(item, boostedMax,
                    new GearWriteOptions { Durability = DurabilityRule.Repair });
                Assert.True(repaired.Ok, repaired.Reason);
                var after = Items.GearOf(item)!;
                Assert.Equal(boostedMax, after.DurabilityMax);
                Assert.Equal(boostedMax, after.Durability);
                Log.Info($"Lab {name}: repaired from {wornCurrent}/{boostedMax} to {after.Durability}/{after.DurabilityMax}.");
            }
        }
        finally
        {
            SetLabMultiplier(originalMultiplier);
            Spawn.Destroy(holder.Id);
        }
    }

    private static async Task<int> WearLabGear(EntityRef holder, ItemInstanceRef item, int amount)
    {
        if (!Capabilities.Is("items.costs.wear"))
            throw new InvalidOperationException("The game's wear debit is unavailable.");

        var slot = Items.Read(holder.Id)!.Slots.Single(candidate => candidate.Ref == item);
        var before = Items.GearOf(item)!.Durability!.Value;
        var receipt = await ItemCosts.Wear(ItemSelection.Of(holder, slot), amount, Guid.NewGuid());
        Assert.True(receipt.Committed, receipt.Reason);
        var expected = before - amount;
        Assert.Equal(expected, Items.GearOf(item)!.Durability);
        return expected;
    }

    private void SetLabMultiplier(double value)
    {
        Assert.True(Config.Find("durability-multiplier")!.TrySet("durabilityMultiplier", value, out var error), error);
        Assert.Equal(value, _settings.Value.DurabilityMultiplier);
    }

    private static async Task<List<(ItemInstanceRef Item, int Max, string Name)>> GiveLabGear(
        EntityId holder, TestContext context)
    {
        var result = new List<(ItemInstanceRef, int, string)>();
        foreach (var name in LabGear)
        {
            var give = await Items.Give(holder, name);
            Assert.True(give.Done == 1, $"{name}: {give.Status} {give.Message}");
            var item = give.Changes.Single().Ref;
            Assert.False(item.IsNone, name);
            await context.Ticks(4);
            await context.Until(() => Items.GearOf(item)?.DurabilityMax > 0, TimeSpan.FromSeconds(4), name);
            result.Add((item, Items.GearOf(item)!.DurabilityMax!.Value, name));
        }
        return result;
    }

    private void CheckLabGear(IEnumerable<(ItemInstanceRef Item, int Max, string Name)> gear, double multiplier)
    {
        foreach (var (item, max, name) in gear)
        {
            var current = Items.GearOf(item);
            var expected = (int)Math.Round(max * multiplier, MidpointRounding.AwayFromZero);
            Assert.True(current?.DurabilityMax == expected, $"{name}: {max} × {multiplier} expected {expected}, got {current?.DurabilityMax}");
            Assert.Equal(expected, current!.Durability);
            Log.Info($"Lab {name}: {max} × {multiplier} = {current.DurabilityMax}, current {current.Durability}.");
        }
    }
}
