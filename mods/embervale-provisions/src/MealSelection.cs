using Kiln;

namespace EmbervaleProvisions;

// The same ordered lists issued in a view. Ingredient arrays are replaced on edit,
// never mutated. Compare only what this particular action is about to use.
internal readonly record struct MealSelection(FavoriteRow[] Favorites, string[] Names, uint[][] Ingredients, uint[] Repeat)
{
    private bool SameFavorites(List<uint> entries)
    {
        if (Favorites.Length != entries.Count) return false;
        for (int i = 0; i < Favorites.Length; i++)
            if (Favorites[i].Id != entries[i]) return false;
        return true;
    }

    private bool SameMeal(MealBook book, string name)
    {
        int index = Array.IndexOf(Names, name);
        return index >= 0 && book.Loadouts.TryGetValue(name, out var entries) &&
            Ingredients[index].AsSpan().SequenceEqual(entries);
    }

    public bool Matches(MealBook book, Request request, bool selected)
    {
        if (request.Operation == Operation.Favorite)
        {
            // An invalid row must never fall back to removing a favorite by index.
            bool row = selected && request.Row >= 0 && request.Target == -1;
            bool remove = !selected && request.Row == -1 && (uint)request.Target < (uint)Favorites.Length;
            return (row || remove) && SameFavorites(book.Favorites);
        }
        if (request.Row != -1 || request.Target != -1) return false;
        return request.Operation switch
        {
            Operation.Apply => SameFavorites(book.Favorites),
            Operation.Repeat => book.LastComplete.SequenceEqual(Repeat),
            Operation.SaveLoadout => SameFavorites(book.Favorites) && !Names.Contains(request.Name),
            Operation.Overwrite => SameFavorites(book.Favorites) && SameMeal(book, request.Name),
            Operation.RunLoadout or Operation.DeleteLoadout => SameMeal(book, request.Name),
            Operation.RenameLoadout => SameMeal(book, request.Name) && !Names.Contains(request.NewName),
            Operation.RenameOverwrite => SameMeal(book, request.Name) && SameMeal(book, request.NewName),
            _ => false
        };
    }
}

internal static class ReplacementCheck
{
    public static bool Offered(ItemRow item, BuffRow buff) => buff.Dismissible &&
        (item.MatchingEffect.Seconds == EffectTime.Absent || item.ExpectedEffect == buff.Id);

    // Kiln removes by effect ID. Reject ambiguity, a refreshed timer, and a
    // different active effect that would prevent consuming the replacement.
    public static bool Matches(EntityBuff shown, uint incoming, EntityBuff[] effects, long elapsedMs)
    {
        if (elapsedMs < 0 || shown.Slot != "Food" || shown.Remaining is not { Ticks: > 0 } remaining)
            return false;
        double expected = remaining.TotalMilliseconds - elapsedMs;
        if (expected <= 0) return false;
        bool found = false;
        foreach (var current in effects)
        {
            if (current.Id != shown.Id)
            {
                if (current.Id == incoming) return false;
                continue;
            }
            if (found || current.Slot != "Food" || current.Level != shown.Level ||
                current.Remaining is not { Ticks: > 0 } actual ||
                Math.Abs(expected - actual.TotalMilliseconds) > 1500) return false;
            found = true;
        }
        return found;
    }
}
