using System.Text;
using System.Text.Json;
using EmbervaleProvisions;
using Kiln;

internal static class MealChecks
{
    private static MealSelection Snapshot(MealBook book)
    {
        var names = book.Loadouts.Keys.Order(StringComparer.Ordinal).ToArray();
        return new(book.Favorites.Select(id => new FavoriteRow(id, "food", 0)).ToArray(),
            names, names.Select(name => book.Loadouts[name]).ToArray(), book.LastComplete.ToArray());
    }

    public static void Run(Action<string, bool> check)
    {
        const string old = """
            {"Schema":1,"Favorites":[5,2],"Loadouts":{"Evening":[2,5]},"LastComplete":[5,2]}
            """;
        var book = JsonSerializer.Deserialize<MealBook>(old)!;
        check("legacy meal book keeps ID order and absent optional history", book.Valid() &&
            book.History.Count == 0 && book.Loadouts["Evening"].SequenceEqual([2u, 5u]) &&
            book.LastComplete.SequenceEqual([5u, 2u]) && !book.Imported);
        foreach (string json in new[]
        {
            """{"History":[null]}""", """{"LastComplete":[6,6]}""", """{"LastComplete":null}""",
            """{"Favorites":null}""", """{"Favorites":[1,1]}""", """{"History":null}""",
            """{"Loadouts":{"Dinner":[8,8]}}""", """{"Loadouts":{"Dinner":null}}""",
            """{"Loadouts":{"Dinner":[]}}""", """{"Loadouts":null}""", """{"Schema":999}"""
        })
        {
            var invalid = JsonSerializer.Deserialize<MealBook>(json)!;
            var original = JsonSerializer.Serialize(invalid);
            check("malformed book left untouched " + json, !invalid.Valid() && JsonSerializer.Serialize(invalid) == original);
        }

        check("maximum supplementary characters", Policy.ValidName(string.Concat(Enumerable.Repeat("🥣", 16))) &&
            !Policy.ValidName(string.Concat(Enumerable.Repeat("🥣", 16)) + "a"));
        check("meal validator preserves former name restrictions", SameNameRules());

        var full = new MealBook { Favorites = [41, 16, 4, 27, 10, 17, 20, 32] };
        for (int i = 0; i < Policy.MaxLoadouts; i++)
            if (!full.Edit(Operation.SaveLoadout, $"{i:d2}" + new string('界', 30), "", out _))
                throw new InvalidOperationException("Cannot fill meal book");
        var copy = JsonSerializer.Deserialize<MealBook>(JsonSerializer.Serialize(full))!;
        var last = Snapshot(copy);
        string name = last.Names[^1];
        check("all eight pages of maximum-length meal names retain order", last.Names.Length == 48 &&
            last.Names.Distinct().Count() == 48 && copy.Valid() &&
            last.Ingredients.All(ids => ids.SequenceEqual(full.Favorites)));
        check("full book refuses new key but keeps confirmed update", !copy.Edit(Operation.SaveLoadout, "Extra", "", out _) &&
            copy.Edit(Operation.Overwrite, name, "", out _));
        var run = new Request(1, 2, Operation.RunLoadout, Name: name);
        check("same ingredients after harmless refresh remain selected", last.Matches(copy, run, false));
        copy.Favorites.Reverse();
        check("stale favorite order blocks apply but unrelated named meal stays usable",
            !last.Matches(copy, new(1, 2, Operation.Apply), false) && last.Matches(copy, run, false));
        var remove = new Request(1, 2, Operation.Favorite, Target: 0);
        check("reordered favorites cannot remove another item", !last.Matches(copy, remove, false));
        var shown = Snapshot(copy);
        check("a depleted favorite can be removed by its issued position", shown.Matches(copy, remove, false));
        check("an invalid row cannot become a favorite removal",
            !shown.Matches(copy, remove with { Row = 123 }, false) &&
            !shown.Matches(copy, remove with { Row = 0 }, true) &&
            !shown.Matches(copy, remove with { Target = -1 }, false) &&
            !shown.Matches(copy, remove with { Target = int.MaxValue }, false));
        check("a selected stack can toggle its own favorite", shown.Matches(copy, remove with { Row = 1, Target = -1 }, true));
        copy.Edit(Operation.Overwrite, name, "", out _);
        check("overwritten meal rejects stale run, rename, delete and overwrite",
            !shown.Matches(copy, run, false) &&
            !shown.Matches(copy, run with { Operation = Operation.RenameLoadout, NewName = "New" }, false) &&
            !shown.Matches(copy, run with { Operation = Operation.DeleteLoadout }, false) &&
            !shown.Matches(copy, run with { Operation = Operation.Overwrite }, false));
        check("changed repeat selection is never silently rerouted", !shown.Matches(book, new(1, 2, Operation.Repeat), false));

        string source = shown.Names[0];
        var rename = new Request(1, 2, Operation.RenameOverwrite, Name: source, NewName: name);
        check("changed overwrite destination requires a new confirmation", !shown.Matches(copy, rename, false));
        check("rename collision cannot overwrite without approval", !copy.Edit(Operation.RenameLoadout, source, name, out _));
        check("explicit rename overwrite retains source ingredients", Snapshot(copy).Matches(copy, rename, false) &&
            copy.Edit(Operation.RenameOverwrite, source, name, out _) && !copy.Loadouts.ContainsKey(source) &&
            copy.Loadouts[name].SequenceEqual(full.Favorites));
        var beforeDelete = Snapshot(copy);
        copy.Edit(Operation.DeleteLoadout, name, "", out _);
        check("removed target cannot run under the old selection", !beforeDelete.Matches(copy, run, false));
        check("new name becomes occupied before save", !copy.Edit(Operation.SaveLoadout, beforeDelete.Names[1], "", out _));
        check("another character's source list survived editing and deletion",
            full.Loadouts.Count == Policy.MaxLoadouts && full.Favorites[0] == 41 && full.Valid());

        var confirmed = new RecordedFood(2, 14, 5000, 7);
        foreach (Outcome outcome in Enum.GetValues<Outcome>().Where(o => o != Outcome.Succeeded))
        {
            var meal = new GuidedMeal([2, 5]);
            check($"batch refuses non-final evidence {outcome}",
                !meal.Confirm(2, outcome, confirmed, book) && meal.Current is null &&
                !meal.FullyConfirmed && book.History.Count == 0 && book.LastComplete.SequenceEqual([5u, 2u]));
        }
        check("wrong or absent food receipt cannot advance history",
            !new GuidedMeal([2]).Confirm(2, Outcome.Succeeded, confirmed with { Item = 5 }, book) &&
            !new GuidedMeal([2]).Confirm(2, Outcome.Succeeded, null, book) && book.History.Count == 0);
        var batch = new GuidedMeal([2, 5]);
        check("out-of-order and duplicate completions do not write history",
            !batch.Confirm(5, Outcome.Succeeded, confirmed with { Item = 5 }, book) &&
            batch.Confirm(2, Outcome.Succeeded, confirmed, book) &&
            !batch.Confirm(2, Outcome.Succeeded, confirmed, book) && book.History.Count == 1);
        var checkpoint = JsonSerializer.Deserialize<MealBook>(JsonSerializer.Serialize(book))!;
        check("interrupted meal restart retains previous complete meal and verified debit",
            checkpoint.History.Single() == confirmed && checkpoint.LastComplete.SequenceEqual([5u, 2u]));
        check("final receipt records both the debit and the exact ordered meal",
            batch.Confirm(5, Outcome.Succeeded, confirmed with { Item = 5 }, book) &&
            book.LastComplete.SequenceEqual([2u, 5u]) && book.History.Count == 2);
        for (int i = 0; i < 64; i++) book.Record(confirmed with { ObservedAtMs = i });
        check("history keeps only the most recent 32 receipts", book.Valid() && book.History.Count == 32 &&
            book.History[0].ObservedAtMs == 32 && book.History[^1].ObservedAtMs == 63);

        var shownBuff = new EntityBuff(14, "Food", TimeSpan.FromSeconds(20), 2);
        var now = new EntityBuff(14, "Food", TimeSpan.FromSeconds(15), 2);
        var other = new EntityBuff(20, "Food", TimeSpan.FromSeconds(15), 2);
        var incoming = new ItemRow(2, "stew", "Food", 1, true, 14, new(15));
        var selected = new BuffRow(14, "Food", 15, true);
        check("server rejects a disabled or unrelated occupied replacement from the issued view",
            ReplacementCheck.Offered(incoming, selected) &&
            !ReplacementCheck.Offered(incoming, selected with { Dismissible = false }) &&
            !ReplacementCheck.Offered(incoming, selected with { Id = 20 }) &&
            ReplacementCheck.Offered(incoming with { MatchingEffect = new(EffectTime.Absent) }, selected with { Id = 20 }));
        check("single live replacement and same-category replacement allowed",
            ReplacementCheck.Matches(shownBuff, 20, [now], 5000) && ReplacementCheck.Matches(shownBuff, 14, [now, other], 5000));
        check("replacement refuses missing, ambiguous or already occupied category",
            !ReplacementCheck.Matches(shownBuff, 20, [], 5000) &&
            !ReplacementCheck.Matches(shownBuff, 20, [now, now], 5000) &&
            !ReplacementCheck.Matches(shownBuff, 20, [other, now], 5000));
        check("replacement refuses renewed, expired, unknown or changed effects",
            !ReplacementCheck.Matches(shownBuff, 20, [shownBuff], 5000) &&
            !ReplacementCheck.Matches(shownBuff, 20, [now], 20000) &&
            !ReplacementCheck.Matches(shownBuff, 20, [new(14, "Food", null, 2)], 5000) &&
            !ReplacementCheck.Matches(shownBuff, 20, [new(14, "Buff", now.Remaining, 2)], 5000) &&
            !ReplacementCheck.Matches(shownBuff, 20, [new(14, "Food", now.Remaining, 1)], 5000));
        check("seed 436, 2048 interrupted or completed meals across two books", Stress());
    }

    private static bool Stress()
    {
        var random = new Random(436);
        var books = new[] { new MealBook { LastComplete = [1] }, new MealBook { LastComplete = [2] } };
        for (int turn = 0; turn < 2048; turn++)
        {
            int actor = random.Next(2);
            var book = books[actor];
            string other = JsonSerializer.Serialize(books[1 - actor]);
            var history = book.History.ToList();
            var previous = book.LastComplete.ToArray();
            var ids = Enumerable.Range(1, random.Next(1, 9)).Select(i => (uint)(i + 100 * actor)).ToArray();
            random.Shuffle(ids);
            var batch = new GuidedMeal(ids);
            int successes = 0;
            foreach (uint id in ids)
            {
                int next = random.Next(8);
                if (next == 0)
                {
                    if (!batch.FinishItem(id, null)) return false;
                    continue;
                }
                if (next == 1)
                {
                    if (batch.Confirm(id, Outcome.Interrupted, null, book) || batch.Current != null) return false;
                    break;
                }
                var receipt = new RecordedFood(id, 14, 9000, turn);
                if (!batch.Confirm(id, Outcome.Succeeded, receipt, book) ||
                    batch.Confirm(id, Outcome.Succeeded, receipt, book)) return false;
                history.Add(receipt);
                successes++;
            }
            var reloaded = JsonSerializer.Deserialize<MealBook>(JsonSerializer.Serialize(book))!;
            if (!reloaded.Valid() || !reloaded.History.SequenceEqual(history.TakeLast(32)) ||
                !reloaded.LastComplete.SequenceEqual(successes == ids.Length ? ids : previous) ||
                successes != batch.Confirmed || other != JsonSerializer.Serialize(books[1 - actor])) return false;
            books[actor] = reloaded;
        }
        return true;
    }

    private static bool SameNameRules()
    {
        // Compare the dev.4 predicate over every UTF-16 code unit and a surrogate pair.
        static bool Before(string name) => !string.IsNullOrWhiteSpace(name) && name.Length is > 0 and <= 32 &&
            Encoding.UTF8.GetByteCount(name) <= 128 &&
            string.Concat(name.EnumerateRunes().Select(r => r.ToString())) == name &&
            name.All(c => !char.IsControl(c) && c != '#');
        for (int code = 0; code <= char.MaxValue; code++)
        {
            string candidate = "a" + (char)code + "z";
            if (Before(candidate) != Policy.ValidName(candidate)) return false;
        }
        foreach (string name in new[] { "", " ", "#", "☀️", "🐺🐺", "🦊\ud800", "\udcff", "\r\n", new string('界', 32) })
            if (Before(name) != Policy.ValidName(name)) return false;
        return true;
    }
}
