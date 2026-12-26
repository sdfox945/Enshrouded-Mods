using Kiln;

namespace EmbervaleProvisions;

public sealed partial class EmbervaleProvisionsMod
{
    private sealed record Transfer(InventorySlot? Destination, InventorySlot? OldSource, bool Isolated, string Detail);

    private static InventorySlot? Destination(InventoryContents? target, InventorySlot source, int count, BarPages? bars = null)
    {
        if (target is not { Initialized: true } || Items.Get(source.Item) is not { } definition)
            return null;
        InventorySlot? empty = null;
        foreach (var slot in target.Slots)
        {
            if (!Policy.CanTarget(slot.Category == InventoryCategory.Generic, slot.IsEquipped, slot.Slot.Inventory.Value, bars)) continue;
            if (slot.IsEmpty)
            {
                if (empty is null && Policy.Fits(0, count, definition.MaxStack)) empty = slot;
            }
            else if (slot.Item == source.Item && IsProvision(slot) &&
                slot.ItemState == source.ItemState && slot.Level == source.Level && slot.Rarity == source.Rarity &&
                Policy.Fits(slot.Count, count, definition.MaxStack)) return slot;
        }
        return empty;
    }

    private async Task<Transfer> TransferItem(EntityId actor, Cell cell, int amount, bool deposit, CharacterKey key, int epoch, Storage state)
    {
        if (!Owns(actor, key, epoch) || !Items.CheckedMovesAvailable || !IsProvision(cell.Stack) ||
            cell.Reserve == deposit || amount < 1 || amount > cell.Stack.Count)
            return new(null, null, false, "That transfer is unavailable.");

        if (!Policy.CanTransfer(state.State == ReserveState.Ready, state.Paired, state.Equipped, deposit) ||
            state.Ready is not { Initialized: true } ready || state.Reserve is null)
            return new(null, null, false, deposit ? "Equip the Provisions Bag after your reserve has paired." : "Reserve is not paired.");

        var from = deposit ? ready : state.Reserve;
        var to = deposit ? state.Reserve : ready;
        if (ready.Entity != actor || !ExactSelection(state, cell))
            return new(null, null, false, "The source changed. Choose a fresh stack.");

        var bars = ReadBars(actor);
        if (!bars.Known)
            return new(null, null, false, "Backpack pages are unavailable. Reopen after your character loads.");
        if (deposit && !bars.Allows(cell.Stack.Slot.Inventory.Value))
            return new(null, null, false, "Move the stack off your hotbar into the backpack grid first.");
        var target = Destination(to, cell.Stack, amount, deposit ? null : bars);
        if (target is null)
            return new(null, null, false, deposit ? "Free a reserve slot or make room in a compatible stack." :
                "Make room in your backpack or move a smaller amount.");

        var result = await Items.MoveChecked(from.Entity, cell.Stack, to.Entity, amount, target);
        if (!result.Succeeded)
        {
            Log.Debug($"Checked move refused ({result.Status}).");
            return new(null, null, false, $"Move refused. {Label(result.Message ?? result.Status.ToString())}");
        }
        if (!Owns(actor, key, epoch))
            return new(null, null, false, "The transfer returned after the character left. Reopen to reconcile.");

        var after = Inspect(actor);
        if (!after.Paired || after.Reserve?.Entity != state.Reserve.Entity || after.Ready?.Entity != actor)
            return new(null, null, false, "Storage changed after the move. Check both inventories.");
        var sourceNow = deposit ? after.Ready : after.Reserve;
        var targetNow = deposit ? after.Reserve : after.Ready;
        var destination = SlotIn(targetNow, target.Slot);
        var remaining = SlotIn(sourceNow, cell.Stack.Slot);
        if (sourceNow is not { Initialized: true } || targetNow is not { Initialized: true } || destination is null || destination.Item != cell.Stack.Item ||
            !IsProvision(destination) || remaining is null ||
            (amount == cell.Stack.Count ? !remaining.IsEmpty :
                remaining.Item != cell.Stack.Item || remaining.Count != cell.Stack.Count - amount) ||
            destination.Count != target.Count + amount ||
            !Policy.Conserved(from.Count(cell.Stack.Item), to.Count(cell.Stack.Item), sourceNow.Count(cell.Stack.Item),
                targetNow.Count(cell.Stack.Item), amount))
        {
            Log.Warn("Checked move completed with inconsistent observations. Verify both inventories.");
            return new(null, null, false, "The game reported a move. Refresh both inventories before taking another action.");
        }

        return new(destination, remaining, target.IsEmpty,
            "Moved " + amount + " × " + Label(cell.Stack.DisplayName) + (deposit ? " to Provisions Bag" : " to Backpack"));
    }

    private static bool ExactSelection(Storage state, Cell chosen)
    {
        var inventory = chosen.Reserve ? state.Reserve : state.Ready;
        return inventory is { Initialized: true } && inventory.Entity == chosen.Owner &&
            inventory.Slots.Contains(chosen.Stack) && (!chosen.Reserve || state.Paired);
    }

    private static InventorySlot? SlotIn(InventoryContents? inventory, SlotId slot)
    {
        if (inventory is { Initialized: true })
            foreach (var entry in inventory.Slots)
                if (entry.Slot == slot) return entry;
        return null;
    }
}
