using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using EmbervaleProvisions;

internal static class Regression
{
    internal static void Run(Action<string, bool> check, View wire)
    {
        var pages = new BarPages(6758, 6759);
        check("empty and compatible bar destinations excluded", !pages.Allows(6758) && !pages.Allows(6759));
        check("allow ordinary and expanded pages", pages.Allows(6760) && pages.Allows(9021));
        check("unresolved layout cannot stage", !new BarPages(0, 12).Allows(6760));
        check("capacity guard accepts full stack and exact merge", Policy.Fits(0, 100, 100) && Policy.Fits(99, 1, 100));
        check("capacity guard refuses overflow, invalid amounts and full stacks",
            !Policy.Fits(100, 1, 100) && !Policy.Fits(0, 0, 100) && !Policy.Fits(3, int.MaxValue, 100));
        check("bar and equipment filtered in both merge and empty search",
            !Policy.CanTarget(true, false, 6758, pages) && !Policy.CanTarget(true, true, 6760, pages) &&
            !Policy.CanTarget(false, false, 6759, null) && Policy.CanTarget(true, false, 6760, pages));
        check("reserve cells have no player bar exclusion", Policy.CanTarget(true, false, 6826, null));
        check("full backpack with only hotbar space refuses staging",
            !new uint[] { 6758, 6759 }.Any(page => Policy.CanTarget(true, false, page, pages)));
        var view = Preview.Example(25, 24, true);
        var model = new Presentation { Busy = false, Renaming = false };
        model.Accept(view, 10);
        model.Selected = 5;
        var current = model.Current!;
        var clock = new ScreenRequests();
        clock.TryBegin(Operation.Read, 0, out long read);
        clock.Complete(read, 4, 4);
        check("ten minutes browsing before a request", clock.TryBegin(Operation.Withdraw, 600004, out _));
        for (int i = 1; i <= 50; i++) model.Accept(view with { Ticket = i + 55 }, i * 60000L);
        check("selection survives harmless refreshes", model.Selected == 5 && model.Current == current);
        check("full reserve with paged pack", model.BackpackPages == 2 && model.Pages == 7);
        check("stable handle follows reorder", Layout.Find(current, view.Items.Reverse().ToArray()) == 43);
        foreach (var changed in new[] { current with { Id=15 }, current with { Count=27 }, current with { Identity=0 },
            current with { Index=9 }, current with { Hotbar=true }, current with {Reserve=true}})
            check("changed stack invalidated", Layout.Find(current, [changed]) == -1);
        check("depleted item loses focus", Layout.Find(current, []) == -1);
        model.Accept(view with { Items = [] }, 9999999);
        check("discard stale row after removal", model.Current is null && model.Focus < 0);
        var data = new Kiln.NetWriter();
        var example = view with { CanImport = true, Consumed = true };
        example.Encode(data);
        var reader = new Kiln.NetReader(data.WrittenSpan);
        var decoded = View.Decode(ref reader);
        check("wire preserves sparse cells, authority and loadout membership", decoded.Items.SequenceEqual(example.Items) &&
            decoded.Ingredients![0].SequenceEqual(view.Ingredients![0]) && decoded.CanImport && decoded.Consumed);
        check("previous reply cannot activate new world", !clock.Complete(read, 1, 600005));
        var random = new Random(157);
        for (int i = 0; i < 10000; i++)
        {
            int item = random.Next(1, 101), target = random.Next(0, 101), amount = random.Next(1, item + 1);
            if (!Policy.Conserved(item, target, item - amount, target + amount, amount) ||
                Policy.Conserved(item, target, item - amount, target + amount + 1, amount))
                throw new InvalidOperationException("conservation failed");
        }
        check("10000 randomized splits, merges and faulty destination quantities", true);
        var old = Enumerable.Range(0, 24).Select(i => new LegacyStack(i, (uint)i + 1, i + 3)).ToArray();
        var plan = new RecoveryPlan("a", old);
        for (int i = 0; i <= 24; i++)
        {
            var journal = JsonSerializer.Deserialize<RecoveryPlan>(JsonSerializer.Serialize(plan))!;
            check($"recovery after interruption at cell {i}", journal.Matches("a", old[i..], old[..i]));
        }
        check("empty recovery", new RecoveryPlan("a", []).Matches("a", [], []));
        check("character switch stops recovery", !plan.Matches("b", old, []));
        check("conflicting destination", !plan.Matches("a", old, [old[0]]));
        check("preserve changed quantity", !plan.Matches("a", old[1..], [old[0] with { Count = 5 }]));
        check("duplicate import cannot match", !plan.Matches("a", old, old));
        check("unsupported identity", !new RecoveryPlan("a", [new(0, 0, 2)]).Matches("a", [], [new(0, 0, 2)]));
        var book = new MealBook { Favorites = [1, 2], Loadouts = { ["Day"] = [1, 2] }, Imported = true };
        check("import marker survives restart", JsonSerializer.Deserialize<MealBook>(JsonSerializer.Serialize(book))!.Imported);
        check("depleted favorite retained", book.Valid() && book.Favorites.Contains(1u));
        book.Favorites.Add(1);
        check("duplicate favorites refused", !book.Valid());
        var gesture = new Gestures();
        for (int i = 0; i < 1000; i++)
        {
            gesture.Reset();
            if (gesture.Edge(true, false, true) || gesture.Edge(false, false, false) ||
                !gesture.Edge(true, false, true) || gesture.Edge(true, false, true) || gesture.Edge(true, true, false))
                throw new InvalidOperationException("gesture duplicated");
        }
        check("1000 openings, held input, fresh click and device changes", true);
        check("center and stick neutral", Layout.Sector(Vector2.Zero, 3, false) < 0 && Layout.Sector(new(.2f, 0), 2, true) < 0);
        for (int i = 0; i < 8; i++)
        {
            Vector2 Offset(float n) => Layout.Ray(n, 200) - Layout.Center;
            check($"wheel sector {i}", Layout.Sector(Offset(i), -1, false) == i &&
                Layout.Sector(Vector2.Normalize(Offset(i)), -1, true) == i);
            check($"boundary stability {i}", Layout.Sector(Offset(i + .54f), i, false) == i &&
                Layout.Sector(Offset(i + .61f), i, false) == (i + 1) % 8);
        }
        foreach (var (w, h) in new[] { (1920, 1080), (2560, 1440), (3840, 2160), (3440, 1440), (5120, 1440) })
            foreach (float zoom in new[] { .8f, 1f, 1.08f })
            {
                var port = new Viewport(w, h, zoom);
                var test = Layout.Ray(2, 200);
                check($"resolution {w}x{h} scale {zoom}", Vector2.Distance(port.Local(port.Project(test)), test) < .001f &&
                    port.Project(Layout.Ray(0, 267)).Y >= 0 && port.Project(new Vector2(800, 839)).Y < h);
            }
        var cells = Enumerable.Range(0, 48).Select(i => new Control(Layout.Cell(i % 24, i >= 24), Command.Row, i)).ToArray();
        check("grid crosses to reserve and returns", Layout.Next(cells, 5, Vector2.UnitX) == 24 && Layout.Next(cells, 24, -Vector2.UnitX) == 5);
        check("vertical grid focus", Layout.Next(cells, 3, Vector2.UnitY) == 9);
        model.Change(Panel.Bag);
        model.Accept(view, 0);
        var recorder = new Preview();
        model.Draw(recorder, 0);
        check("all 48 cells selectable", model.Controls.Count(c => c.Kind == Command.Row) == 48);
        model.Selected = 1;
        model.StepPage(1);
        check("page change clears pack selection", model.Selected == -1);
        var sample = Preview.Example(5, 3, true);
        model.Change(Panel.Bag);
        model.Accept(sample, 0);
        model.Selected = 0;
        bool Offers(Command command)
        {
            model.Draw(new Preview(), 70000);
            return model.Controls.Any(c => c.Kind == command);
        }
        check("backpack action still offered at 70 seconds", Offers(Command.Transfer) && Offers(Command.Use));
        var hot = sample.Items.ToArray();
        hot[0] = hot[0] with { Hotbar = true };
        model.Accept(sample with { Items = hot }, 70000);
        check("moving to hotbar invalidates old selection", model.Current == null);
        model.Selected = 0;
        check("hotbar usable yet not a transfer source", Offers(Command.Use) && !Offers(Command.Transfer));
        model.Accept(sample with { CanDeposit = false }, 70001);
        model.Selected = 0;
        check("bag off blocks deposit", !Offers(Command.Transfer));
        model.Selected = 5;
        check("bag off keeps withdrawal", Offers(Command.Transfer));
        model.Accept(sample, 0);
        model.Selected = 1;
        check("active category directs to guided replacement", !Offers(Command.Use) && Offers(Command.Replace));
        model.Popup(Panel.Replace);
        check("target choice has no implicit dismissal", Offers(Command.Target) && !Offers(Command.Dismiss));
        model.Replace();
        check("single server-eligible effect offers deliberate confirmation", model.Page == Panel.Confirm && Offers(Command.Dismiss));
        model.Accept(sample, 5);
        check("fresh view cancels obsolete confirmation", model.Page == Panel.Bag && !Offers(Command.Dismiss));
        model.Change(Panel.Quick);
        model.Selected = 0;
        check("review offers explicit use and cancel", Offers(Command.Use) && Offers(Command.Cancel));
        model.Accept(sample with { CanImport = true }, 10);
        if (model.View!.CanImport) model.Change(Panel.Recover);
        check("reader locks normal controls", Offers(Command.Import) && !Offers(Command.Use) && !Offers(Command.Transfer));
        model.Change(Panel.Bag);
        model.Selected = -1;
        model.Accept(sample with { Items = [sample.Items[5] with { Index = 23 }] }, 10);
        check("reserve cell 24 keeps its position through holes", Offers(Command.Row) &&
            model.Controls.Single(x => x.Kind == Command.Row).Bounds == Layout.Cell(23, true));
        model.Change(Panel.Meals);
        model.Accept(sample, 11);
        model.Recipe = 0;
        check("favorite and meal actions available", Offers(Command.Apply) && Offers(Command.Run) &&
            Offers(Command.Repeat) && Offers(Command.Rename) && Offers(Command.Delete) && Offers(Command.Edit));
        model.Accept(sample with { Favorites = [new FavoriteRow(1, "Missing", 0)], Repeat = [], Loadouts = [] }, 15);
        check("missing favorite is removable without consumption", !Offers(Command.Apply) &&
            !Offers(Command.Repeat) && Offers(Command.RemoveStar));
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < 10000; i++) model.Accept(view, i);
        Console.WriteLine($"10000 presentation snapshots (49 stacks): {watch.ElapsedMilliseconds} ms");
    }
}
