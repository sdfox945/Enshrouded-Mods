using System.Numerics;
using EmbervaleProvisions;

internal static class Refinements
{
    private sealed class Capture : Surface
    {
        public List<(Box b, string value, uint color)> Labels = new();
        public List<Box> Stars = new();
        public string? DraftText;
        public bool Caret;
        public void Text(Box b, string value, float size, uint color, bool center, bool bold) => Labels.Add((b, value, color));
        public void Icon(Box b, uint id) { }
        public void Frame(Box b, uint c, float r, float stroke) { }
        public void Favorite(Box b) => Stars.Add(b);
        public void Draft(Box b, string value, float size, bool caret) { DraftText = value; Caret = caret; }
        public int Instances(string value) => Labels.Count(x => x.value == value);
    }

    internal static void Run(Action<string, bool> check)
    {
        var v = Preview.Example(5, 3, true);
        var m = new Presentation();
        m.Accept(v, 0);
        Capture Render(long time = 100)
        {
            var c = new Capture(); m.Draw(c, time); return c;
        }
        foreach (var page in Enum.GetValues<Panel>())
        {
            m.Change(page); m.Selected = 1; m.Target = 0; m.Recipe = 0;
            foreach (bool pad in new[] { false, true })
            {
                m.Pad = pad;
                var frame = Render();
                foreach (var control in m.Controls)
                {
                    var label = frame.Labels.FirstOrDefault(x => control.Bounds.Contains(x.b.Center)).value;
                    if (label != null && new[] { "Tab ", "Esc ", "Enter ", "A  ", "X  ", "Y  ", "B  ", "LB  " }.Any(label.StartsWith))
                        throw new Exception("shortcut embedded in " + label);
                }
                check($"clean controls {page} controller={pad}", m.Controls.Count > 0);
                check($"one cancel and select hint per screen {page} pad={pad}",
                    frame.Instances(pad ? "B" : "Esc") == 1 && frame.Instances(pad ? "A" : "Enter") <= 1);
                if (!m.Radial) continue;
                check($"switch key separate {page} controller={pad}", frame.Instances(pad ? "Y" : "Tab") == 1 &&
                    frame.Instances("Switch Wheel") == 1 && frame.Instances("Manage Meals") == 1 &&
                    frame.Instances("Provisions Bag") == 1 && frame.Instances(page == Panel.Wheel ? "Meals" : "Provisions") == 1);
                foreach (var button in m.Controls)
                {
                    var aim = new Aim(); aim.Open(Layout.Center, false);
                    aim.Sample(false, Layout.Ray(0, Layout.Radius), null, 0, .46f);
                    check($"navigation blocks release {page} {button.Kind} {pad}",
                        m.WheelButtonAt(button.Bounds.Center) && !aim.Submit(Activation.HoldAndRelease, true, false, !m.WheelButtonAt(button.Bounds.Center)));
                }
            }
        }
        m.Change(Panel.Wheel); m.Sector = 0; m.Pad = false;
        m.WheelKey = "Alt+F9"; var rebound = Render();
        check("rebound wheel key reflected", rebound.Instances("Alt+F9") == 1 && rebound.Instances("Ctrl+F7") == 0);
        m.Pad = true; m.WheelKey = "RB";
        check("pad binding and prompt", Render().Instances("RB") == 1 && Render().Instances("Y") == 1);
        m.Options = new(Hints: Prompts.Keyboard);
        check("keyboard override", Render().Instances("Tab") == 1);
        m.Options = new(Hints: Prompts.Controller); m.Pad = false;
        check("controller override", Render().Instances("Y") == 1);
        m.Options = new();
        check("wheel favorite art", Render().Stars.Count > 0);
        m.Change(Panel.Bag); m.Selected = 0;
        check("favorite art in bag and action strip", Render().Stars.Count > v.Favorites.Length);
        m.Change(Panel.Meals);
        check("favorite art in meals", Render().Stars.Count == v.Favorites.Length);
        m.Change(Panel.Amount); m.Selected = 0; m.Options = new(Global: 125, Dialog: 150);
        Render();
        check("high scale quantity still offers move", m.Controls.Any(c => c.Kind == Command.Move) && !m.Controls.Any(c => c.Kind is Command.Use or Command.Row));
        m.Options = new();
        var entries = new uint[] { v.Items[0].Id, v.Items[2].Id, v.Items[3].Id, v.Items[4].Id, 11, 12, 13, 14 };
        for (int n = 1; n <= 8; n++)
        {
            var ids = entries.Take(n).ToArray();
            m.Accept(v with { Favorites = ids.Select(id => new FavoriteRow(id, "Test", 123)).ToArray(), Repeat = ids, Loadouts = ["Trial"], Ingredients = [ids] }, 0);
            m.Change(Panel.MealWheel); m.Sector = 2;
            var frame = Render();
            check($"icons for {n} entries independent of units", m.MealsList.All(slot => slot.Shown == Math.Min(3, n) && slot.Extra == Math.Max(0, n - 3)) &&
                (n <= 3 ? !frame.Labels.Any(x => x.value.StartsWith('+')) : frame.Instances("+" + (n - 3)) == 3));
            var status = m.StatusFor(m.Meal(2)!, v);
            check($"availability {n}", n <= 4 ? status.Text == "Ready" && status.Color == Presentation.Sage :
                status.Text.Contains("missing") && status.Color == Presentation.Amber);
        }
        var all = m.Meal(0)!;
        check("empty", m.StatusFor(all with { List = [] }, v).Text == "Empty");
        check("depleted", m.StatusFor(all with { Missing = 8 }, v).Color == Presentation.MissingColor);
        check("no readiness claim when locked", m.StatusFor(all, v with { Armed = false }).Text == "Unavailable");
        check("unknown effects", m.StatusFor(all with { Missing = 0, Unknown = true }, v).Text != "Ready");
        check("active type", m.StatusFor(all with { Missing = 0, Active = 1 }, v).Text == "1 active");
        m.Busy = true;
        check("pending", m.StatusFor(all, v).Text == "Pending");
        m.Busy = false;
        m.Accept(v, 0); m.Change(Panel.Name); m.Name = "Test Name"; m.Pad = true; m.OpenBoard();
        Render();
        check("QWERTY and numeric ordering", Presentation.Letters.StartsWith("1234567890QWERTYUIOPASDFGHJKLZXCVBNM") &&
            m.Controls[m.Focus].Index == Presentation.Digits.Length);
        check("one Space bar", m.Controls.Count(c => c.Index == Presentation.Letters.Length - 1) == 1);
        var seen = new HashSet<int> { m.Focus }; var queue = new Queue<int>(seen);
        while (queue.TryDequeue(out int from))
        {
            m.Focus = from;
            foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
            {
                var to = m.NextKey(dx, dy);
                if (seen.Add(to)) queue.Enqueue(to);
            }
        }
        check("every key reachable by D-pad", seen.Count == m.Controls.Count);
        var stick = new BoardStick();
        check("carried tilt ignored", stick.Step(Vector2.UnitX, 0, .46f) == default);
        stick.Step(default, 1, .46f);
        check("first tilt", stick.Step(Vector2.UnitX, 10, .46f) == Vector2.UnitX);
        check("delay and repeat", stick.Step(Vector2.UnitX, 100, .46f) == default && stick.Step(Vector2.UnitX, 400, .46f) == Vector2.UnitX);
        stick.Reset();
        check("no carried tilt after switching", stick.Step(Vector2.UnitX, 900, .46f) == default);
        foreach (string sample in new[] { "", "a", "Test Name", "MY FAV", "Combat", "Mage Build", "Exploration", "Meal 1", "III", "WWW", "Aa3.,-", new string('W', 32) })
        {
            m.Name = sample;
            var c = Render(200);
            check($"exact text and independent caret {sample}", c.Caret && c.DraftText == sample && !Render(805).Caret);
            m.EditBoard(Command.Letter, Presentation.Letters.Length - 1);
            check($"only intentional space {sample}", Render(1240).DraftText == (sample.Length < 32 ? sample + " " : sample));
            m.EditBoard(Command.ChangeCase);
            check($"case never alters draft {sample}", m.Name == (sample.Length < 32 ? sample + " " : sample));
            m.EditBoard(Command.Erase);
            check($"backspace {sample}", m.Name == (sample.Length < 32 ? sample : sample[..31]));
        }
        m.Name = "A" + char.ConvertFromUtf32(0x1F372); m.EditBoard(Command.Erase);
        check("erase complete surrogate", m.Name == "A");
        m.CloseBoard(false);
        check("board cancel restores original without leaving parent", m.Name == "Test Name" && m.Page == Panel.Name && !m.TypingBoard);
        m.Name = "Mage"; m.OpenBoard(); m.EditBoard(Command.ChangeCase); m.EditBoard(Command.Letter, Presentation.Letters.IndexOf('A'));
        m.Pad = false; Render(); m.Pad = true; Render(); m.CloseBoard(true);
        check("commit draft only", m.Name == "Magea" && m.Page == Panel.Name && v.Loadouts[0] == "Trail breakfast");
        foreach (var (w, h) in new[] { (1920, 1080), (2560, 1440), (3840, 2160), (3440, 1440), (5120, 1440) })
            foreach (var opt in new[] { new DisplayOptions(), new(Global: 75, Dialog: 50, Text: 130), new(Global: 125, Dialog: 150, Text: 85), new(Global: 75, Dialog: 50, Text: 85), new(Global: 125, Dialog: 150, Text: 130) })
            {
                m.Options = opt;
                var port = new Viewport(w, h, opt.Zoom(Panel.Name));
                foreach (float dpi in new[] { 1, 1.25f, 2 })
                {
                    var field = NameMetrics.For(Presentation.Field, port, opt.Text, dpi);
                    if (Math.Abs(field.FontUnits * dpi - field.Pixels) > .01 || Math.Abs(field.PaddingY(field.Pixels) * 2 + field.Pixels - field.Inner.H) > .01)
                        throw new Exception("field alignment");
                    if (w == 3840 && opt == new DisplayOptions() && Math.Abs(field.Pixels - 36) > .01f) throw new Exception("4K default");
                }
                m.OpenBoard(); Render();
                check($"projection {w} text={opt.Text} dialog={opt.Dialog}", m.Controls.All(c =>
                {
                    var b = port.Project(c.Bounds); return b.X >= 0 && b.Right <= w && b.Y >= 0 && b.Bottom <= h && c.Bounds.Contains(port.Local(b.Center));
                }));
                m.CloseBoard(true);
            }
        for (int i = 0; i < 100; i++)
            foreach (var page in Enum.GetValues<Panel>())
            {
                m.Change(page); m.Selected = 1; m.Target = 0; m.Recipe = 0;
                if (page == Panel.Name) m.OpenBoard();
                Render();
                m.CloseBoard(false);
                if (m.TypingBoard) throw new Exception("lingering keyboard");
            }
        check("100 cycles of all panels", true);
    }
}
