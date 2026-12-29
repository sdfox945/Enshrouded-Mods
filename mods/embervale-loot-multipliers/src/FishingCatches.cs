using Kiln;

namespace Embervale.LootMultipliers;

public sealed partial class EmbervaleLootMultipliersMod
{
    private const string FishingMultiplierPath = "fishingCatchMultiplier";
    private readonly record struct PendingCatch(uint Handle, ItemId Fish, int Before);
    private readonly Dictionary<EntityId, PendingCatch> _pendingCatches = [];
    private IDisposable? _fishingStates;

    private static bool IsFishingSetting(string path) => path.Equals(FishingMultiplierPath, StringComparison.OrdinalIgnoreCase);

    private void ConfigureFishingCatches()
    {
        var settings = _lootConfig.Value;
        if (settings.FishingCatchMultiplier == 1 && !settings.LogDropQuantities)
        {
            StopFishingCatches();
            return;
        }
        _fishingStates ??= Events.On<PlayerStateChangedEvent>(OnFishingState);
    }

    private void StopFishingCatches()
    {
        _fishingStates?.Dispose();
        _fishingStates = null;
        _pendingCatches.Clear();
    }

    [Subscribe]
    private void ClearFishingCatches(ServerStoppingEvent _) => _pendingCatches.Clear();

    [Subscribe]
    private void ForgetFishingPlayer(PlayerLeftEvent e) => _pendingCatches.Remove(e.Player.Entity);

    private void OnFishingState(PlayerStateChangedEvent e)
    {
        if (!e.Entered || e.Source != PlayerStateSource.Fishing ||
            (Client.Available && Client.IsClient && !Client.IsHosting))
            return;
        var player = e.Player;
        switch (e.State)
        {
            case PlayerStateId.FishingWaitForPlayerInteraction:
                RecordFishingCatch(player);
                break;
            case PlayerStateId.FishingIdle:
                if (_pendingCatches.Remove(player.Entity, out var pending) && pending.Handle == player.Handle)
                    FinishFishingCatch(player.Entity, pending);
                break;
            case PlayerStateId.FishingWaitForDiscardFish:
            case PlayerStateId.FishingEmergencyExit:
                _pendingCatches.Remove(player.Entity);
                break;
        }
    }

    private void RecordFishingCatch(Player player)
    {
        _pendingCatches.Remove(player.Entity);
        if (!Ecs.Available || !Ecs.TryGet(player.Entity, out Ecs.NetworkFishing fishing))
            return;
        var fish = new ItemId(fishing.selectedFishable.value);
        if (fish.Value == 0 || !IsWholeFish(Items.Get(fish)?.Name) ||
            ReadFishCount(player.Entity, fish) is not { } before)
            return;
        _pendingCatches[player.Entity] = new(player.Handle, fish, before);
    }

    private void FinishFishingCatch(EntityId player, PendingCatch pending)
    {
        // The game commits the kept fish before returning to Idle. The keep input may already have cleared.
        if (ReadFishCount(player, pending.Fish) is not { } after)
            return;
        var settings = _lootConfig.Value;
        if (!KeptFish(pending.Before, after))
        {
            if (settings.LogDropQuantities || (settings.FishingCatchMultiplier > 1 && after > pending.Before))
                Log.Info($"Fishing keep unconfirmed | item {pending.Fish} | inventory {pending.Before} to {after}");
            return;
        }
        var info = Items.Get(pending.Fish);
        _ = DeliverExtraFish(player, pending.Fish, info?.DisplayName ?? pending.Fish.ToString(),
            settings.FishingCatchMultiplier - 1, settings.LogDropQuantities);
    }

    private static int? ReadFishCount(EntityId player, ItemId fish) =>
        Capabilities.Is("kiln.items") && Items.Read(player) is { Initialized: true } inventory
            ? inventory.Slots.Where(slot => slot.Item == fish).Sum(slot => slot.Count)
            : null;

    private static bool KeptFish(int before, int after) => after - before == 1;

    private async Task DeliverExtraFish(EntityId player, ItemId item, string name, int extra, bool debug)
    {
        int given = 0;
        if (extra > 0 && Items.Available)
        {
            try
            {
                var result = await Items.Give(player, item, extra, options: GiveOptions.Notify);
                given = result.Done;
                if (result.Status is not (ItemsStatus.Done or ItemsStatus.Partial or ItemsStatus.NoRoom))
                    Log.Warn($"Fishing bonus could not be delivered. {result.Reason}");
            }
            catch (Exception error)
            {
                Log.Warn($"Fishing bonus delivery ended without a receipt. {error.Message}");
                return;
            }
        }
        if (debug || extra > 0)
            Log.Info($"Fishing catch | {name} | kept 1, bonus {given}/{extra}, total {1 + given}");
    }

    private static bool IsWholeFish(string? itemName) => itemName is not null
        && itemName.StartsWith("_Food_raw_", StringComparison.OrdinalIgnoreCase)
        && itemName.Contains("_fish_", StringComparison.OrdinalIgnoreCase);
}
