using Kiln;

namespace DurabilityMultiplier;

public sealed partial class DurabilityMultiplierMod : Mod
{
    private const ulong ReceivedScanDelaySteps = 4;
    private const ulong JoinScanDelaySteps = 25;
    private const ulong ScanIntervalWithoutReceiveEvents = 25;
    private const ulong FallbackScanIntervalSteps = 125;

    private ModConfig<DurabilitySettings> _settings = null!;
    private InstanceKey<DurabilityBaseline> _baseline = null!;
    private readonly HashSet<string> _reported = [];
    private readonly Dictionary<EntityId, ulong> _pendingScans = [];
    private ulong _nextFallbackScan;
    private double _lastScannedMultiplier;
    private bool _scanning;
    private bool _unloading;

    public override void OnLoad()
    {
        _settings = Config.Register<DurabilitySettings>();
        _baseline = InstanceData.Key<DurabilityBaseline>("baseline");
        Context.Tick.Post += OnTick;
        Log.Info($"Durability multiplier is {_settings.Value.DurabilityMultiplier:G}x.");
    }

    public override void OnUnload()
    {
        _unloading = true;
        Context.Tick.Post -= OnTick;
    }

    [Subscribe]
    private void OnItemsReceived(ItemsReceivedEvent received) =>
        QueueReceivedInventory(received.Player, received.Item, received.Step);

    private void QueueReceivedInventory(EntityId holder, ItemId item, ulong step)
    {
        // Coalesce a batch into one scan after newly minted gear has had time to initialize.
        if (IsEligible(item))
            _pendingScans.TryAdd(holder, step + ReceivedScanDelaySteps);
    }

    [Subscribe]
    private void OnPlayerJoined(PlayerJoinedEvent joined) => QueueJoinScan(joined.Player.Entity, joined.Step);

    private void QueueJoinScan(EntityId holder, ulong step)
    {
        // Give Kiln time to restore the player's saved item data before we read the original maximum.
        _pendingScans[holder] = step + JoinScanDelaySteps;
    }

    [Subscribe]
    private void OnPlayerLeft(PlayerLeftEvent left) => _pendingScans.Remove(left.Player.Entity);

    private void OnTick(in TickInfo tick)
    {
        if (_scanning)
            return;

        var step = tick.Step;
        var multiplier = _settings.Value.DurabilityMultiplier;
        var scanEveryone = step >= _nextFallbackScan || multiplier != _lastScannedMultiplier;
        if (!scanEveryone && !_pendingScans.Values.Any(due => due <= step))
            return;

        if (!Capabilities.Is("items.read") || !Capabilities.Is("items.instances")
            || !Capabilities.Is("items.gear.read") || !Capabilities.Is("items.gear.write")
            || !Capabilities.Is("items.gear.durability") || !Capabilities.Is("saves.instance_data"))
            return;

        if (scanEveryone)
        {
            _nextFallbackScan = step + (Items.ReceivedEventsAvailable
                ? FallbackScanIntervalSteps
                : ScanIntervalWithoutReceiveEvents);
            _lastScannedMultiplier = multiplier;
        }

        _ = ScanPlayers(step, scanEveryone);
    }

    private async Task ScanPlayers(ulong step, bool scanEveryone)
    {
        _scanning = true;
        try
        {
            var ready = TakeReadyScans(step);
            foreach (var player in Players.All)
            {
                if (_unloading)
                    break;
                if (player.InGame && !_pendingScans.ContainsKey(player.Entity)
                    && (scanEveryone || ready.Contains(player.Entity)))
                    await ApplyInventory(player.Entity);
            }
        }
        catch (Exception error) when (!_unloading)
        {
            ReportOnce(error.Message);
        }
        catch (Exception) when (_unloading)
        {
            // Kiln can cancel an already scheduled write during mod retirement.
        }
        finally
        {
            _scanning = false;
        }
    }

    private HashSet<EntityId> TakeReadyScans(ulong step)
    {
        var ready = _pendingScans.Where(scan => scan.Value <= step).Select(scan => scan.Key).ToHashSet();
        foreach (var holder in ready)
            _pendingScans.Remove(holder);
        return ready;
    }

    private async Task ApplyInventory(EntityId holder)
    {
        var inventory = Items.Read(holder);
        if (inventory is not { Initialized: true })
            return;

        foreach (var slot in inventory.Slots)
        {
            if (_unloading)
                return;
            if (!slot.Ref.IsNone && IsEligible(slot.Item))
                await ApplyItem(slot.Ref);
        }
    }

    private async Task ApplyItem(ItemInstanceRef item)
    {
        var multiplier = _settings.Value.DurabilityMultiplier;
        if (!double.IsFinite(multiplier) || multiplier < 1)
            return;

        item.TryGet(_baseline, out var baseline);
        if (baseline is null && multiplier == 1)
            return;

        if (Items.GearOf(item) is not { DurabilityMax: > 0 } gear)
            return;

        var currentMax = gear.DurabilityMax.Value;
        var keptMax = Items.ValuesOf(item)?.KeptDurabilityMax;
        if (keptMax.HasValue && keptMax != baseline?.AppliedMax)
            return;

        // Wait for Kiln's saved override to be reflected in the item before changing it.
        if (keptMax.HasValue && currentMax != keptMax.Value)
            return;

        var hasOurOverride = baseline is not null && currentMax == baseline.AppliedMax;
        if (hasOurOverride && (multiplier == 1 || gear.Level != baseline!.Level || gear.Rarity != baseline.Rarity))
        {
            var reset = await Items.SetDurabilityMax(item, null);
            if (reset.Ok && !_unloading && item.IsAlive)
                item.Remove(_baseline);
            else if (!reset.Ok)
                ReportRefusal(reset);
            return;
        }

        if (multiplier == 1)
        {
            if (baseline is not null)
                item.Remove(_baseline);
            return;
        }

        var originalMax = hasOurOverride ? baseline!.OriginalMax : currentMax;
        var target = (int)Math.Clamp(Math.Round(originalMax * multiplier, MidpointRounding.AwayFromZero), 1, 1_000_000);
        if (target == currentMax)
            return;

        var changed = await Items.SetDurabilityMax(item, target);
        if (!changed.Ok)
        {
            ReportRefusal(changed);
            return;
        }

        if (!_unloading && item.IsAlive)
        {
            // A new item can finish native initialization between the read and the queued write.
            var beforeWrite = changed.Before ?? gear;
            if (!hasOurOverride && beforeWrite.DurabilityMax is > 0)
                originalMax = beforeWrite.DurabilityMax.Value;
            item.Set(_baseline, new DurabilityBaseline(originalMax, target, beforeWrite.Level, beforeWrite.Rarity));
        }
        if (!changed.Kept)
            ReportOnce("Kiln could not persist a durability override. It lasts until the game recomputes that item's maximum.");
    }

    private static bool IsEligible(ItemId id) =>
        Items.Get(id)?.Category is ItemCategory.Weapons or ItemCategory.Tools
            or ItemCategory.BuildTools or ItemCategory.FishingRod;

    private void ReportRefusal(GearResult result)
    {
        if (result.Status is not (GearStatus.Stale or GearStatus.NotGear))
            ReportOnce($"Durability write {result.Status}: {result.Reason}");
    }

    private void ReportOnce(string message)
    {
        if (_reported.Add(message))
            Log.Warn(message);
    }

    public sealed record DurabilityBaseline(int OriginalMax, int AppliedMax, int Level, ItemRarity Rarity)
    {
        public DurabilityBaseline() : this(0, 0, 0, default) { }
    }
}

public sealed class DurabilitySettings
{
    [Comment("Maximum durability multiplier for durable weapons and tools. Use 1 to restore normal durability.")]
    [Range(1, 100)]
    public double DurabilityMultiplier { get; set; } = 2;
}
