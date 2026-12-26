using System.Numerics;
using EmbervaleProvisions;
using Kiln;

internal static class Milestone
{
    public static void Run(Action<string, bool> test)
    {
        const Activation release = Activation.HoldAndRelease, click = Activation.HoldAndClick, toggle = Activation.ToggleAndSelect;
        var aim = new Aim();
        var center = Layout.Center;
        var up = Layout.Ray(0, Layout.Radius);
        int Mouse(Vector2? p, int step = 0) => aim.Sample(false, p, null, step, .46f);
        int Stick(Vector2? p, int step = 0) => aim.Sample(true, null, p, step, .46f);
        test("idle hotkey does nothing", !aim.Submit(release, true, false, true));
        aim.Open(up, false);
        test("tap on stationary icon", Mouse(up) == -1 && !aim.Submit(release, true, false, true) && aim.State == Phase.Cancelled);
        aim.Open(center, false);
        test("hotkey released in neutral", Mouse(up) == 0 && Mouse(center) == -1 && !aim.Submit(release, true, false, true));
        aim.Open(center, false);
        test("empty sector", Mouse(up) == 0 && !aim.Submit(release, true, false, false));
        foreach (var mode in new[] { release, click, toggle })
        {
            aim.Open(center, false);
            test("intent after open " + mode, Mouse(up) == 0 && aim.State == Phase.Armed);
            if (mode == toggle) test("toggle ignores release", !aim.Submit(toggle, true, false, true));
            test("one activation " + mode, aim.Submit(mode, mode == release, true, true));
            test("duplicate click and release suppressed " + mode, !aim.Submit(mode, true, true, true));
            aim.Settle();
            test("settled " + mode, aim.State == Phase.Settled && !aim.Submit(mode, true, true, true));
        }
        aim.Open(center, false); Mouse(up);
        test("hold click unconfirmed cancels", !aim.Submit(click, true, false, true) && aim.State == Phase.Cancelled);
        foreach (string reason in new[] { "Escape", "Back", "focus loss", "owner lost" })
        {
            aim.Open(center, false); Mouse(up); aim.Cancel();
            test(reason + " consumes nothing", !aim.Submit(release, true, true, true));
        }
        aim.Open(center, false);
        test("pointer loss clears", Mouse(up) == 0 && Mouse(null) == -1 && Mouse(up) == -1);
        test("pad switch must rest", Stick(Vector2.UnitX) == -1 && Stick(Vector2.Zero) == -1);
        test("analog engagement", Stick(Vector2.UnitX * .45f) == -1 && Stick(Vector2.UnitX * .5f) == 2);
        test("analog hysteresis", Stick(Vector2.UnitX * .34f) == 2);
        test("low frame rate dead zone clears on final sample", Stick(Vector2.Zero) == -1 && !aim.Submit(release, true, false, true));
        aim.Open(null, true);
        test("d-pad explicit step", Stick(Vector2.Zero, 1) == 0 && Stick(Vector2.Zero, 1) == 1 && Stick(Vector2.Zero) == 1);
        test("lost pad clears", Stick(null) == -1);
        test("pad to cursor resets", Mouse(up) == -1);
        aim.Open(up, false);
        test("stationary after paging", Mouse(up) == -1);
        var v = Preview.Example(5, 3, true);
        var m = new Presentation();
        m.Accept(v, 0);
        foreach (var origin in new[] { Panel.Wheel, Panel.Bag, Panel.Meals, Panel.MealWheel })
        {
            m.Change(origin); m.Selected = 0;
            m.Popup(Panel.Quick);
            var rows = v.Items.ToArray();
            rows[0] = rows[0] with { Count = 2, Identity = 301 };
            m.Accept(v with { Items = rows, Notice = "Consumed" }, 4);
            test("M1.5.1 redirect fixed " + origin, m.Page == origin && m.Current == null);
            m.Selected = 1; m.Replace();
            test("matching category skips target chooser " + origin, m.Page == Panel.Confirm && m.Target == 0);
            m.Return();
            test("replacement return " + origin, m.Page == origin);
            m.Accept(v with { Items = [] }, 9);
            test("depletion does not navigate " + origin, m.Page == origin && m.Selected == -1);
            m.Accept(v, 10);
        }
        m.Change(Panel.Wheel); m.Selected = 0;
        m.Accept(v with { Buffs = [v.Buffs[0], new(5, "Liquid", 421, true)] }, 15);
        m.Replace();
        test("multiple effects require decision", m.Page == Panel.Replace && m.Target == -1);
        m.Accept(v with { Buffs = [v.Buffs[0] with { Dismissible = false }] }, 18);
        m.Replace();
        test("permission disabled", m.Page == Panel.Wheel && m.Target == -1);
        foreach (var op in new[] { Operation.Use, Operation.Replace, Operation.RunLoadout, Operation.Withdraw, Operation.Apply })
        {
            var queue = new HostMailbox<Request>();
            var clock = new ScreenRequests();
            clock.TryBegin(Operation.Read, 0, out var read);
            queue.Submit(new(read, 0, Operation.Read), Operation.Read);
            queue.CancelRead();
            test("disposable read " + op, queue.Take() == null);
            clock.Complete(read, v.Ticket, 1);
            clock.TryBegin(op, 2, out var id);
            var cmd = new Request(id, v.Ticket, op);
            queue.Submit(cmd, op);
            clock.Hide(); queue.CancelRead();
            test("solo and hosted queued write survives close " + op, clock.Committed && queue.Take() == cmd && queue.Take() == null);
            test("no concurrent action " + op, !clock.TryBegin(op, 3, out _));
            test("late outcome once " + op, clock.Complete(id, 99, 40) && !clock.Complete(id, 99, 41) && !clock.Waiting);
        }
        test("session epoch or actor cannot cross", !HostMailbox<Request>.Current(1, 2, 1, 1, true) &&
            !HostMailbox<Request>.Current(1, 1, 1, 2, true) && !HostMailbox<Request>.Current(1, 1, 1, 1, false));
        var drag = new PaneDrag();
        var src = Layout.Cell(0, false).Center;
        var dst = Layout.Cell(0, true).Center;
        drag.Begin(v, 0, src); drag.Track(src + Vector2.One);
        test("click threshold", !drag.Active);
        test("drag release to other pane once", drag.Release(v, dst) == 0 && drag.Release(v, dst) == -1);
        drag.Begin(v, 0, src);
        test("stale view", drag.Release(v with { Ticket = 901 }, dst) == -1);
        drag.Begin(v, 0, src);
        test("outside drag", drag.Release(v, Vector2.Zero) == -1);
        drag.Begin(v, 0, src);
        test("same pane", drag.Release(v, Layout.Cell(2, false).Center) == -1);
        drag.Begin(v, 0, src);
        test("equipment lost", drag.Release(v with { CanDeposit = false }, dst) == -1);
        drag.Begin(v, 5, dst);
        test("unequipped withdrawal", drag.Release(v with { CanDeposit = false }, src) == 5);
        foreach (var state in new[] { ReserveState.Failed, ReserveState.Waiting, ReserveState.Unavailable, ReserveState.Recovery })
        {
            drag.Begin(v, 5, dst);
            var pending = v with { Storage = state };
            var stream = new NetWriter(); pending.Encode(stream); var reader = new NetReader(stream.WrittenSpan);
            test("storage barrier " + state, View.Decode(ref reader).Storage == state && drag.Release(pending, src) == -1);
        }
        var book = new MealBook { Favorites = [v.Items[1].Id], LastComplete = [45] };
        test("save", book.Edit(Operation.SaveLoadout, "Breakfast", "", out _));
        book.Favorites = [v.Items[2].Id];
        test("no silent overwrite", !book.Edit(Operation.SaveLoadout, "Breakfast", "", out _) && book.Loadouts["Breakfast"][0] != book.Favorites[0]);
        test("explicit update", book.Edit(Operation.Overwrite, "Breakfast", "", out _) && book.Loadouts["Breakfast"][0] == book.Favorites[0]);
        test("rename", book.Edit(Operation.RenameLoadout, "Breakfast", "Lunch", out _));
        test("delete", book.Edit(Operation.DeleteLoadout, "Lunch", "", out _) && book.Loadouts.Count == 0);
        for (int i = 0; i < 10; i++) book.Edit(Operation.SaveLoadout, $"Meal {i}", "", out _);
        m.Change(Panel.MealWheel); m.Accept(v with { Loadouts = book.Loadouts.Keys.ToArray(), Ingredients = book.Loadouts.Values.ToArray() }, 20);
        test("more than six retained", book.Valid() && m.MealPages == 2 && m.Suggest() == "Meal 10");
        m.StepPage(1);
        test("six slots + favorites and repeat", m.Meal(0)!.Action == Operation.Apply && m.Meal(1)!.Action == Operation.Repeat && m.Meal(2)!.Name == "Meal 6");
        m.Accept(v with { Items = [] }, 22);
        test("missing favorite retained", m.Meal(0)!.Missing == 2 && m.View!.Favorites.Length == 2);
        m.Accept(v, 23);
        test("restocked by ID, counts both inventories", m.Meal(0)!.Missing == 0 && m.Stock[v.Items[0].Id] == 4 && m.Meal(1)!.Active == 1);
        test("UTF16 and UTF8 limits", Policy.ValidName(new string('界', 32)) && !Policy.ValidName("abc\ud800") && !Policy.ValidName(new string('z', 33)));
        test("preference defaults", new Preferences().Snapshot() == new DisplayOptions());
        var legacy = Preferences.Upgrade("{ /* hold */ \"holdToInspect\": true,\"wheelScale\": 0.82,}")!.Snapshot();
        test("upgrade retains scale and review", legacy.Mode == release && legacy.Review && legacy.Wheel == 82);
        test("legacy toggle", Preferences.Upgrade("{\"holdToInspect\":false}")!.Snapshot() is { Mode: toggle, Review: true });
        test("migration once", Preferences.Upgrade("{\"holdToInspect\":true,\"layout\":{}}") == null);
        var lost = Policy.AfterDismissal("Mushroom", Outcome.Canceled, "", true);
        test("negative replacement trace with Honey 2 to 2",
            lost.Contains("Dismissed Mushroom") && lost.Contains("Not consumed") && lost.Contains("backpack")
            && !Policy.CanReturn(Outcome.Canceled, true, true, true, true));
        test("uncertain debit after dismissal never reports a refund",
            !Policy.AfterDismissal("Liquid", Outcome.Partial, "Effect unverified.", false).Contains("Not consumed"));
        var rng = new Random(149);
        for (int i = 0; i < 10000; i++)
        {
            int a = rng.Next(1, 300), b = rng.Next(0, 300), n = rng.Next(1, a + 1);
            if (!Policy.Conserved(a, b, a - n, b + n, n) || Policy.Conserved(a, b, a - n, b + n + 1, n)) throw new Exception("item totals");
        }
        test("10000 deterministic split and merge conservation trials", true);
        foreach (var (w, h) in new[] { (1920, 1080), (2560, 1440), (3840, 2160), (3440, 1440), (5120, 1440) })
        {
            foreach (var opt in new[] { new DisplayOptions(), new(75, 50, 50, 50, 50, 85), new(125, 150, 150, 150, 150, 130), new(100, 70, 130, 85, 75, 130) })
                foreach (var page in Enum.GetValues<Panel>())
                {
                    var model = new Presentation { Options = opt, Page = page, Selected = 0, Recipe = 0, Target = 0 };
                    model.Accept(v, 100);
                    model.Page = page; model.Selected = 0; model.Target = 0; model.Recipe = 0;
                    model.Draw(new Preview(), 101);
                    var port = new Viewport(w, h, opt.Zoom(page));
                    foreach (var c in model.Controls)
                    {
                        var box = port.Project(c.Bounds);
                        if (box.X < 0 || box.Y < 0 || box.Right > w || box.Bottom > h || !c.Bounds.Contains(port.Local(box.Center))) throw new Exception($"{page} {c.Kind} {box}");
                    }
                }
            test($"all projected controls and hit tests {w}x{h}", true);
        }
    }
}
