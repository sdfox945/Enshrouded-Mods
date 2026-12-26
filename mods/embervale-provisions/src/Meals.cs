using Kiln;

namespace EmbervaleProvisions;

public sealed partial class EmbervaleProvisionsMod
{
    private async Task<string> Execute(EntityId actor, Visit visit, Request request, int epoch, Storage state)
    {
        var owner = visit.Owner;
        if (request.Operation == Operation.ImportLegacy)
            return await ImportLegacy(actor, owner, epoch);
        if (Mods.IsLoaded(LegacyId))
            return "Recovery mode. Finish the import and remove the M1 reader.";

        var cell = Pick(visit, request.Row);
        // TransferItem and Use validate their own sources, including internal callers.
        if (request.Row != -1 && (cell is null ||
            request.Operation is Operation.Replace or Operation.Favorite && !ExactSelection(state, cell)))
        {
            Invalidate(visit, "stack moved, replaced or quantity changed");
            return "That stack changed. Select it again.";
        }
        switch (request.Operation)
        {
            case Operation.Deposit when cell is not null:
            case Operation.Withdraw when cell is not null:
                return (await TransferItem(actor, cell, request.Count, request.Operation == Operation.Deposit, owner, epoch, state)).Detail;
            case Operation.Use when cell is not null:
                var result = await Use(actor, cell, owner, epoch, state);
                return RecordUse(actor, visit, epoch, result);
            case Operation.Replace when cell is not null:
                // Only the explicit confirmation sends Replace. No prepared intent
                // survives a view change or waits for another network round trip.
                if (visit.LastView is not { } issued || (uint)request.Target >= (uint)issued.Buffs.Length ||
                    !ReplacementCheck.Offered(issued.Items[request.Row], issued.Buffs[request.Target]))
                    return "Choose a current replacement target.";
                return await Replace(actor, visit, cell, request.Target, epoch, state);
        }

        if (visit.LastView is not { CanSave: true, Ingredients: { } ingredients } view || Book(owner) is not { } book)
            return "Character preferences are unavailable.";
        var shown = new MealSelection(view.Favorites, view.Loadouts, ingredients, view.Repeat);
        if (!shown.Matches(book, request, cell is not null))
            return "That meal or selection changed. Choose it again.";

        switch (request.Operation)
        {
            case Operation.Favorite:
                if (cell is null)
                    book.Favorites.RemoveAt(request.Target);
                else if (!book.Favorites.Remove(cell.Stack.Item.Value))
                {
                    if (book.Favorites.Count == Policy.MaxFavorites)
                        return "Remove a favorite before adding another.";
                    book.Favorites.Add(cell.Stack.Item.Value);
                }
                Save(owner, book);
                return "Favorites updated.";
            case Operation.SaveLoadout:
            case Operation.Overwrite:
            case Operation.DeleteLoadout:
            case Operation.RenameLoadout:
            case Operation.RenameOverwrite:
                if (!book.Edit(request.Operation, request.Name, request.NewName, out string message))
                    return message;
                Save(owner, book);
                return message;
            case Operation.Apply:
                return await PlanMeal(actor, visit, book.Favorites.ToArray(), book, epoch, state);
            case Operation.Repeat:
                return await PlanMeal(actor, visit, shown.Repeat, book, epoch, state);
            case Operation.RunLoadout:
                return await PlanMeal(actor, visit, book.Loadouts[request.Name], book, epoch, state);
            default:
                return "Select a current item or action.";
        }
    }

    private string RecordUse(EntityId actor, Visit visit, int epoch, UseResult result)
    {
        if (result.Food is not { } food || !Owns(actor, visit.Owner, epoch)) return result.Detail;
        visit.Consumed = SaveReceipt(visit.Owner, food);
        return visit.Consumed ? result.Detail : result.Detail + " Meal history could not be verified.";
    }

    // A persistence error after a verified debit cannot reverse the native action.
    private bool SaveReceipt(CharacterKey owner, RecordedFood food, MealBook? book = null, GuidedMeal? meal = null)
    {
        try
        {
            book ??= Book(owner);
            if (book is null) return false;
            if (meal is null) book.Record(food);
            else if (!meal.Confirm(food.Item, Outcome.Succeeded, food, book)) return false;
            Save(owner, book);
            return true;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or InvalidDataException or KilnUnavailableException)
        {
            Log.Warn("Consumption confirmed, but saving meal history failed.");
            return false;
        }
    }

    private static bool ReadyToEat(EntityId actor)
    {
        if (!PlayerStates.Available || Players.Find(actor) is not { IsInGameplayKnown: true, IsInGameplay: true } ||
            PlayerStates.Read(actor) is not { Action: null } state) return false;
        return !state.Is(PlayerStateId.Dead) && !state.Is(PlayerStateId.Spawning) &&
            !state.Is(PlayerStateId.Climbing) && !state.Is(PlayerStateId.Sitting) &&
            !state.Is(PlayerStateId.Sleeping) && !state.Is(PlayerStateId.Gliding) &&
            !state.Is(PlayerStateId.PlayingInstrument);
    }

    private async Task<string> Replace(EntityId actor, Visit visit, Cell food, int target, int epoch, Storage state)
    {
        if ((uint)target >= (uint)visit.Buffs.Length || !AllowedDismissal() || !ReadyToEat(actor))
            return "Dismissal is disabled or the character is not ready.";

        var shown = visit.Buffs[target];
        uint incoming = Catalog[food.Stack.Item.Value].Effect;
        bool StillMatches() => ReplacementCheck.Matches(shown, incoming, ReadBuffs(actor),
            Environment.TickCount64 - visit.SnapshotAt);
        if (!KnownEffects.Contains(shown.Id) || !StillMatches())
            return "The chosen buff changed. Choose a fresh target.";

        var next = food;
        if (food.Reserve)
        {
            // TransferItem checks capacity and confirms the actual destination before dismissal.
            var move = await TransferItem(actor, food, 1, false, visit.Owner, epoch, state);
            if (move.Destination is null) return move.Detail;
            next = new Cell(actor, move.Destination, false);
            if (!Owns(actor, visit.Owner, epoch) || !AllowedDismissal() || !ReadyToEat(actor) ||
                visit.Worn != _equipment?.Equipped(actor) ||
                Inspect(actor) is not { Paired: true, Reserve: { } reserve } staged ||
                reserve.Entity != food.Owner || !ExactSelection(staged, next) || !StillMatches())
                return "Replacement stopped before dismissal. Check the backpack.";
        }

        var removal = await Abilities.RemoveBuff(actor, shown.Id);
        if (!removal.Ok)
            return "Dismissal refused. Check your backpack.";
        await Context.Scheduler.NextTick();
        if (!Owns(actor, visit.Owner, epoch) || !Capabilities.Is("abilities.buff_list"))
            return "Dismissal unverified. Check your backpack and effects.";
        if (HasEffect(actor, shown.Id))
            return "The effect is still present. Check your backpack.";

        var current = Inspect(actor);
        if (visit.Worn != _equipment?.Equipped(actor) || !AllowedDismissal() ||
            food.Reserve && (!current.Paired || current.Reserve?.Entity != food.Owner))
            return $"Dismissed {shown.DisplayName}. Did not consume. Check your backpack before retrying.";
        // Use revalidates the exact stack, readiness and incoming category here.
        var result = await Use(actor, next, visit.Owner, epoch, current);
        var detail = RecordUse(actor, visit, epoch, result);
        return Policy.AfterDismissal(shown.DisplayName, result.Outcome, detail,
            result.Outcome != Outcome.Succeeded && Owns(actor, visit.Owner, epoch) && Same(next));
    }

    private async Task<string> PlanMeal(EntityId actor, Visit visit, uint[] requested, MealBook book, int epoch, Storage state)
    {
        if (requested.Length == 0)
            return "This meal has no saved provisions.";
        if (!NativeUseArmed) return "Eating is unavailable in this world.";

        // Book validation guarantees a bounded, unique plan. Keep its exact order and
        // the stacks from the original ticket, even while processing multiple items.
        var meal = new GuidedMeal(requested);
        int issues = 0;
        string? first = null;
        long deadline = Environment.TickCount64 + 52_000;
        bool needsRefresh = false;
        while (meal.Current is uint id)
        {
            if (needsRefresh)
            {
                // The item debit can be observed before its animation finishes.
                long idleLimit = Math.Min(deadline, Environment.TickCount64 + 3000);
                while (Owns(actor, visit.Owner, epoch) && PlayerStates.Read(actor)?.Action != null &&
                    Environment.TickCount64 < idleLimit)
                    await Context.Scheduler.NextTick();

                if (!Owns(actor, visit.Owner, epoch) || visit.Worn != _equipment?.Equipped(actor))
                    return Summary("Character or bag changed");
                state = Inspect(actor);
                needsRefresh = false;
                if ((state.Reserve?.Entity ?? default) != visit.ReserveOwner)
                    return Summary("Character or bag changed");
            }
            if (Environment.TickCount64 >= deadline || !ReadyToEat(actor))
                return Summary("Waiting for the character to finish an action");
            if (!Catalog.TryGetValue(id, out var definition))
                return Summary("Unknown ingredient");

            bool active = HasEffect(actor, definition.Effect);
            var cell = active ? null : Array.Find(visit.Items, c => c.Stack.Item.Value == id);
            if (cell is null)
            {
                first ??= ItemLabel(id) + (active ? " already active" :
                    state.Paired ? " missing" : " unavailable while the bag is inaccessible");
                issues++;
                meal.FinishItem(id, null);
                continue;
            }

            var result = await Use(actor, cell, visit.Owner, epoch, state);
            if (!Owns(actor, visit.Owner, epoch))
                return Summary("Character changed. Refresh to reconcile the last attempt.");
            if (result.Outcome != Outcome.Succeeded || result.Food is not { } food)
                return Summary($"{ItemLabel(id)} · {result.Detail}");

            // Persist each confirmed item. Include LastComplete in the final write
            // only when every requested ingredient succeeded.
            if (!SaveReceipt(visit.Owner, food, book, meal))
                return Summary("Meal stopped. Check inventory and history before retrying.");
            visit.Consumed = meal.FullyConfirmed;
            needsRefresh = true;
        }
        return Summary();

        string Summary(string? failure = null)
        {
            int extra = failure is null ? issues - 1 : issues;
            string result = $"{meal.Confirmed} of {requested.Length} consumed";
            return (failure ?? first) is { } detail
                ? $"{result} · {detail}" + (extra > 0 ? $" (+{extra})" : "")
                : result;
        }
    }
}
