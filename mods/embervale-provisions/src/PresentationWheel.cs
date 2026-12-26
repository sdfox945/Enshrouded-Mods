using System.Numerics;
namespace EmbervaleProvisions;

internal sealed partial class Presentation
{
    private void Link(Box b, string label, Command command)
    {
        bool lit = Hot(b);
        Controls.Add(new(b, command));
        _canvas.Frame(b, lit ? 0x614631f8u : 0x121220ddu, 14);
        if (lit) _canvas.Frame(b, Light, 14, 2);
        Text(b.Inset(4), label, 18, lit ? Light : White);
    }
    // At most one immutable label per visible sector. A changed row, localization
    // or page replaces the corresponding entry on its first highlight.
    private readonly (ItemRow? Row, string Text)[] _wheelRows = new (ItemRow?, string)[8];
    private (int Page, int Total, string Text) _page;
    private void Wheel(View v)
    {
        bool meals = Page == Panel.MealWheel;
        int first = WheelPage * 8;
        bool canReplace = false;
        for (int i = 0; i < 8; i++)
        {
            var p = Layout.Ray(i, Layout.Radius);
            bool lit = Sector == i;
            var meal = meals ? Meal(i) : null;
            if (meals ? meal == null : first + i >= v.Items.Length)
            {
                _canvas.Frame(Box.Around(p, 12), 0xbca77c99, 6, 1.5f);
                continue;
            }
            if (meal != null)
            {
                int n = meal.Shown;
                for (int k = 0; k < n; k++)
                {
                    float offset = (k - (n - 1) * .5f) * 24 + (meal.Extra > 0 && i != 0 ? -11 : 0);
                    _canvas.Icon(Box.Around(p + new Vector2(offset, -21), n == 1 ? 43 : 34), meal.List[k]);
                }
                if (i == 0) Star(p.X - 66, p.Y - 34);
                if (meal.Extra > 0)
                {
                    var badge = new Box(p.X + (i == 0 ? 43 : 32), p.Y - 32, 28, 22);
                    Border(badge, Ink, Gold, 1, 6);
                    Text(badge, "+" + meal.Extra, 15, Light, true);
                }
                Text(new(p.X - 57, p.Y, 114, 26), i == 1 ? "Repeat Last" : meal.Name, 17, lit ? Light : White, true);
                var status = StatusFor(meal, v);
                Text(new(p.X - 53, p.Y + 26, 106, 22), status.Text, 16, status.Color);
                continue;
            }
            var item = v.Items[first + i];
            _canvas.Icon(Box.Around(p, lit ? 99 : 83), item.Id);
            Border(new(p.X + 7, p.Y + 24, 44, 23), Ink, lit ? Light : Rim, 1, 5);
            Text(new(p.X + 8, p.Y + 24, 42, 23), Count(item.Count), 17);
            if (Starred(v, item)) Star(p.X - 48, p.Y - 46);
            if (!v.NativeArmed || !v.Armed || item.MatchingEffect.Seconds != EffectTime.Absent)
            {
                _canvas.Frame(new(p.X - 55, p.Y + 24, 60, 23), Ink, 6);
                Text(new(p.X - 55, p.Y + 24, 60, 23), item.MatchingEffect.Seconds > 0 ? "Active" : "Locked", 15, Light);
            }
        }
        if (Sector >= 0 && !meals && first + Sector < v.Items.Length)
        {
            var item = v.Items[first + Sector];
            string action = !v.Armed || !v.NativeArmed ? "Unavailable" :
                item.MatchingEffect.Seconds != EffectTime.Absent ? CanReplace(v, item) ? "Replace..." : "Blocked" :
                Options.Review ? "Review" : item.Category == "Drink" ? "Drink" : "Eat";
            ref var label = ref _wheelRows[Sector];
            if (!ReferenceEquals(label.Row, item))
            {
                string source = item.Reserve ? "Bag" : item.Hotbar ? "Hotbar" : "Backpack";
                label = (item, $"{Food(item.ExpectedEffect)}  ·  {source}  {Count(item.Count)}");
            }
            Title(item.Name);
            Text(new(691, 383, 218, 25), label.Text, 18, Light);
            Text(new(693, 410, 214, 28), item.MatchingEffect.Seconds > 0 ? Effect(item) :
                Starred(v, item) ? "Favorite" : item.Category, 18, Muted);
            Text(new(703, 442, 194, 39), action, 20, Light, true);
            canReplace = item.MatchingEffect.Seconds == EffectTime.Absent && CanReplace(v, item);
            if (item.Benefits.Length > 0)
            {
                float width = Math.Clamp(item.Benefits.Length * 11, 200, 650);
                var b = new Box(800 - width / 2, 83, width, 47);
                _canvas.Frame(b, 0x101322eb, 9);
                Text(b.Inset(4), item.Benefits, 19 * Options.Tooltip / 100f);
            }
        }
        else if (meals && Sector >= 0 && Meal(Sector) is { } picked)
        {
            Title(picked.Name);
            for (int i = 0; i < picked.List.Length; i++)
            {
                int n = Math.Min(4, picked.List.Length - i / 4 * 4);
                float x = 800 + (i % 4 - (n - 1) * .5f) * 49;
                float y = (picked.List.Length > 4 ? 395 : 415) + i / 4 * 43;
                uint id = picked.List[i];
                _canvas.Icon(new(x - 21, y - 17, 32, 32), id);
                int count = Stock.GetValueOrDefault(id);
                _canvas.Frame(new(x - 5, y, 29, 18), Ink, 4);
                Text(new(x - 5, y, 29, 18), count > 0 ? Count(count) : v.Storage == ReserveState.Ready ? "0" : "-", 14, count == 0 ? MissingColor : Active.Contains(id) ? Amber : White);
            }
            var status = StatusFor(picked, v);
            Text(new(710, 457, 180, 32), status.Text == "Ready" ? "Apply" : status.Text, 18, status.Color);
        }
        else
        {
            Text(new(698, 360, 204, 48), meals ? "Meals" : "Provisions", 28, White, true);
            Text(new(697, 413, 206, 34), !meals && v.Items.Length == 0 ? v.Storage == ReserveState.Ready ? "No provisions" : v.ReserveStatus :
                ShowPad ? "Stick or D-pad" : "Point to select", 20, Light);

        }
        if (PageCount > 1)
        {
            Link(new(443, 393, 67, 42), "Prev", Command.Prev);
            Link(new(1090, 393, 67, 42), "Next", Command.Next);
            int page = (meals ? MealPage : WheelPage) + 1;
            if (_page.Page != page || _page.Total != PageCount)
                _page = (page, PageCount, $"{page} / {PageCount}");
            Text(new(436, 440, 81, 26), _page.Text, 17);
        }
        Link(new(529, 719, 157, 38), "Provisions Bag", Command.Bag);
        Link(new(706, 719, 188, 38), meals ? "Provisions" : "Meals", Command.Switch);
        Link(new(914, 719, 157, 38), "Manage Meals", Command.Meals);
        Hints(new(408, 687, 784, 28), new(ShowPad ? "Y" : "Tab", "Switch Wheel"), CancelHint,
            ShowPad ? new("X", "Bag") : default,
            canReplace ? new(ShowPad ? "RS" : "R", "Replace") : default,
            PageCount > 1 ? PageHint : default, backdrop: true);
        if (v.Armed && v.NativeArmed && Sector >= 0 && (meals ? v.CanSave && Meal(Sector) is { } slot && slot.List.Length > slot.Missing : first + Sector < v.Items.Length))
            Hints(new(708, 479, 184, 30), ActivationHint(Options.Mode, ShowPad, WheelKey));
    }
    private void Title(string name)
    {
        int split = -1;
        if (name.Length > 18)
        {
            int mid = name.Length / 2;
            int a = name.LastIndexOf(' ', mid), b = name.IndexOf(' ', mid);
            split = a > 0 && (b < 0 || mid - a <= b - mid) ? a : b;
        }
        if (split > 0)
        {
            Text(new(717, 329, 166, 25), name[..split], 19, White, true);
            Text(new(704, 354, 192, 26), name[(split + 1)..], 19, White, true);
        }
        else Text(new(706, 331, 188, 51), name, 24, White, true);
    }

}
