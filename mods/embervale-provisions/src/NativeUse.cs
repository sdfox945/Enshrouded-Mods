using Kiln;

namespace EmbervaleProvisions;

public sealed partial class EmbervaleProvisionsMod
{
    private sealed class PendingUse(uint item, ulong slot)
    {
        public uint Item { get; } = item;
        public ulong Slot { get; } = slot;
        public long Trigger { get; set; }
        public int Debits { get; set; }
        public int Left { get; set; } = -1;
        public bool Conflict { get; set; }
        public bool Interrupted { get; set; }
        public bool Canceled { get; set; }
    }

    private sealed record UseResult(Outcome Outcome, string Detail, RecordedFood? Food = null);

    [Subscribe]
    private void OnConsuming(PlayerConsumeEvent e)
    {
        if (!_consumptions.TryGetValue(e.Player.Entity, out var run))
            return;
        if (e.Item.Id != run.Item || e.Action.Slot != run.Slot || e.Action.TriggerTime == 0 ||
            (run.Trigger != 0 && run.Trigger != e.Action.TriggerTime))
        {
            run.Conflict = true;
            return;
        }
        run.Trigger = e.Action.TriggerTime;
    }

    [Subscribe]
    private void OnConsumed(PlayerConsumedEvent e)
    {
        if (!_consumptions.TryGetValue(e.Player.Entity, out var run))
            return;
        if (e.Item.Id != run.Item || run.Trigger == 0)
        {
            run.Conflict = true;
            return;
        }
        run.Debits++;
        run.Left = e.Left;
    }

    [Subscribe]
    private void OnActionEnded(PlayerActionEndedEvent e)
    {
        if (_consumptions.TryGetValue(e.Player.Entity, out var run) && run.Trigger != 0 &&
            e.Action.TriggerTime == run.Trigger && e.Action.Slot == run.Slot)
            run.Canceled |= e.Canceled;
    }

    private async Task<UseResult> Use(EntityId actor, Cell pick, CharacterKey key, int epoch, Storage state)
    {
        if (!NativeUseArmed || !Owns(actor, key, epoch))
            return new(Outcome.Rejected, "Native use or its observation is unavailable.");
        if (!ReadyToEat(actor))
            return new(Outcome.Rejected, "Wait for your character to be ready.");
        if (!ExactSelection(state, pick) || !Catalog.TryGetValue(pick.Stack.Item.Value, out var provision))
            return new(Outcome.Rejected, "That provision is unavailable.");

        Transfer? staged = null;
        var cell = pick.Stack;
        if (pick.Reserve)
        {
            if (HasEffect(actor, provision.Effect))
                return new(Outcome.Rejected, "That effect type is already active.");
            var equipped = _equipment?.Equipped(actor);
            staged = await TransferItem(actor, pick, 1, false, key, epoch, state);
            if (staged.Destination is null)
                return new(Outcome.Rejected, staged.Detail);

            cell = staged.Destination;
            if (!Owns(actor, key, epoch) || !NativeUseArmed || !ReadyToEat(actor) ||
                _equipment?.Equipped(actor) != equipped)
                return new(Outcome.Unresolved, "Use stopped after staging. Check your backpack and character state.");
            state = Inspect(actor);
            if (!state.Paired || state.Reserve?.Entity != pick.Owner)
                return new(Outcome.Unresolved, "The bag changed. Check your backpack before trying again.");
        }

        var result = await ObserveUse(actor, cell, provision, key, epoch, state.Ready);
        // Only a known refusal is eligible. Prove both endpoints again after
        // the native action and never use a stale holder from a prior visit.
        if (result.Outcome == Outcome.Rejected && staged?.OldSource is { } old &&
            Owns(actor, key, epoch) && Inspect(actor) is { Equipped: true, Paired: true } storage &&
            Policy.CanReturn(result.Outcome, staged.Isolated, storage.Reserve?.Entity == pick.Owner && storage.Ready?.Entity == actor,
                SlotIn(storage.Ready, cell.Slot) == cell, old.IsEmpty && SlotIn(storage.Reserve, old.Slot) == old))
        {
            var returned = await Items.MoveChecked(actor, cell, pick.Owner, 1, old);
            if (returned.Succeeded && Owns(actor, key, epoch) &&
                Inspect(actor) is { Paired: true } refreshed && refreshed.Reserve?.Entity == pick.Owner &&
                SlotIn(refreshed.Ready, cell.Slot) is { IsEmpty: true } &&
                SlotIn(refreshed.Reserve, old.Slot) is { Count: 1 } restored && restored.Item == cell.Item)
                return result with { Detail = result.Detail + " The untouched item returned to your reserve." };
            return result with { Outcome = Outcome.Unresolved, Detail = result.Detail + " Check both inventories to locate the staged item." };
        }
        if (staged is not null && result.Outcome != Outcome.Succeeded)
        {
            var at = Owns(actor, key, epoch) && Live(actor, cell.Slot) is { } current &&
                current.Item == cell.Item && current.Count > 0;
            return result with
            {
                Detail = result.Detail + (at ? $" Inspect backpack slot {cell.Slot.Index + 1}." :
                " Check both inventories to reconcile the staged item.")
            };
        }
        return result;
    }

    private static bool HasEffect(EntityId actor, uint id)
    {
        foreach (var buff in Abilities.BuffsOf(actor))
            if (buff.Id == id) return true;
        return false;
    }

    private async Task<UseResult> ObserveUse(EntityId actor, InventorySlot cell, Provision provision, CharacterKey key, int epoch, InventoryContents? pre)
    {
        if (pre?.Entity != actor || SlotIn(pre, cell.Slot) != cell)
            return new(Outcome.Unresolved, "The backpack changed before use.");
        if (HasEffect(actor, provision.Effect))
            return new(Outcome.Rejected, "That effect type is already active.");
        int total = pre.Count(cell.Item);
        var run = new PendingUse(cell.Item.Value, cell.Slot.Value);
        if (!_consumptions.TryAdd(actor, run))
            return new(Outcome.Rejected, "Another use is running.");

        try
        {
            long started = Environment.TickCount64;
            ItemUseResult native = Abilities.UseItem(actor, cell.Slot);
            if (native != ItemUseResult.Started)
            {
                // The public contract gives known-refusal statuses. Record and check the pre-state before considering a return.
                var refused = Items.Read(actor);
                bool unmodified = SlotIn(refused, cell.Slot) == cell && refused?.Count(cell.Item) == total &&
                    !HasEffect(actor, provision.Effect);
                return unmodified ? new(Outcome.Rejected, native == ItemUseResult.NotReady ? "Character not ready. Nothing consumed." : "Cannot use this now. Nothing consumed.") :
                    new(Outcome.Unresolved, "Use unverified. Check your backpack.");
            }

            while (true)
            {
                await Context.Scheduler.NextTick();
                if (!Owns(actor, key, epoch))
                    return new(Outcome.Unresolved, "Character disconnected or world changed. Reconcile items and effects.");
                var current = Items.Read(actor);
                var liveCell = SlotIn(current, cell.Slot);
                int left = liveCell is { IsEmpty: true } ? 0 : liveCell?.Item == cell.Item ? liveCell.Count : -1;
                int matching = 0;
                TimeSpan? remaining = null;
                foreach (var buff in Abilities.BuffsOf(actor))
                {
                    if (buff.Id != provision.Effect) continue;
                    matching++;
                    if (buff.Slot == "Food") remaining = buff.Remaining;
                }
                bool expiry = Environment.TickCount64 - started >= 6500;
                int count = current?.Count(cell.Item) ?? -1;
                bool exact = Policy.MatchesObservedDebits(cell.Count, left, total, count, run.Left);
                bool newFoodEffect = matching == 1 && remaining is { Ticks: > 0 };
                run.Interrupted |= PlayerStates.Read(actor)?.Is(PlayerStateId.Dead) == true;
                var evidence = new ConsumptionEvidence(true, true, run.Conflict || matching > 1 ||
                    left < 0 || count < total - 1 || count > total,
                    run.Debits, exact, newFoodEffect, run.Canceled, run.Interrupted, expiry);
                var outcome = evidence.Classify();
                if (!expiry && outcome is Outcome.Started or Outcome.Debit or Outcome.Effect)
                    continue;

                if (outcome == Outcome.Succeeded)
                    return new(outcome, $"Consumed {cell.DisplayName}.", new(cell.Item.Value, provision.Effect,
                        (long)remaining!.Value.TotalMilliseconds, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
                if (outcome == Outcome.Partial && newFoodEffect && run.Debits == 0 && left == cell.Count &&
                    count == total)
                    return new(outcome, "Effect active without an item debit. Check Creative mode.");
                return new(outcome, outcome switch
                {
                    Outcome.Canceled => "Use cancelled. Check your backpack.",
                    Outcome.Interrupted => "Use interrupted. Check your backpack.",
                    Outcome.Partial when exact => "One item used. Effect unverified.",
                    _ => "Use unverified. Check backpack and effects."
                });
            }
        }
        finally
        {
            if (_consumptions.TryGetValue(actor, out var current) && ReferenceEquals(run, current))
                _consumptions.Remove(actor);
        }
    }
}
