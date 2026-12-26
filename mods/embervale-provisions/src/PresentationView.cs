using System.Numerics;

namespace EmbervaleProvisions;

internal sealed partial class Presentation
{
    internal const uint BagArt = 0, EmptyArt = uint.MaxValue;
    internal const uint Ink = 0x161929fau, Pane = 0x292b40f8u, Gold = 0xe2ac5bffu,
        Light = 0xffe5acffu, White = 0xfff2daffu, Muted = 0xc1c1cdffu, Rim = 0x878091ffu;

    public Panel Page = Panel.Wheel;
    public int WheelPage, PackPage, Focus = -1, Sector = -1, Selected = -1, Recipe = -1;
    public int Amount = 1;
    public string Status = "", Name = "";
    public bool Pad, Busy, Renaming;
    public Vector2 Pointer = new(-1, -1);
    public View? View;
    public long Received;
    public readonly List<Control> Controls = new(70);
    public ItemRow? Current => View != null && (uint)Selected < (uint)View.Items.Length ? View.Items[Selected] : null;
    public int Pages => Math.Max(1, ((View?.Items.Length ?? 0) + 7) / 8);
    public int BackpackPages => Math.Max(1, (_ready + 23) / 24);
    private readonly int[] _slots = new int[24];
    private int _ready;
    private Surface _canvas = null!;
    private int _age;
    private static readonly string[] Counts = Enumerable.Range(0, 1000).Select(n => $"×{n}").ToArray();
    private static string Count(int n) => (uint)n < Counts.Length ? Counts[n] : $"×{n}";

    public void Change(Panel next)
    {
        Page = next;
        Drag.Clear();
        Focus = Sector = -1;
        Controls.Clear();
    }

    public void Accept(View data, long now)
    {
        var old = Current;
        string? recipe = Recipe >= 0 && View is { } previous && Recipe < previous.Loadouts.Length
            ? previous.Loadouts[Recipe] : null;
        View = data;
        Received = now;
        Status = data.Notice;
        Recipe = recipe is null ? -1 : Array.IndexOf(data.Loadouts, recipe);
        Selected = Layout.Find(old, data.Items);
        _ready = 0;
        Array.Fill(_slots, -1);
        for (int i = 0; i < data.Items.Length; i++)
        {
            var item = data.Items[i];
            if (!item.Reserve) _ready++;
            else if ((uint)item.Index < 24) _slots[item.Index] = i;
        }
        WheelPage = Math.Min(WheelPage, Pages - 1);
        PackPage = Math.Min(PackPage, BackpackPages - 1);
        Index(data);
        _headingPage = -1;
        if (Recipe >= 0 && Page == Panel.Meals) MealPage = Recipe / Policy.MealPage;
        Drag.Clear();
        if (Selected < 0 && old != null && Page is Panel.Replace or Panel.Confirm or Panel.Amount or Panel.Quick or Panel.Context)
            Return();
        if (Page is Panel.Replace or Panel.Confirm)
        {
            Target = -1;
            Return();
        }
        if (old != null && Selected < 0) Focus = -1;
        Sector = -1;
    }

    private void Text(Box box, string value, float size = 23, uint color = White, bool bold = false) =>
        _canvas.Text(box, value, size, color, true, bold);

    private void Border(Box b, uint fill = Pane, uint edge = Gold, float width = 1.5f, float rounding = 10)
    {
        _canvas.Frame(b, fill, rounding);
        _canvas.Frame(b, edge, rounding, width);
    }

    private bool Hot(Box b) => Focus >= 0 ? Controls.Count == Focus : b.Contains(Pointer);
    private void Button(Box b, string label, Command action, int index = -1, bool enabled = true, bool active = false, bool special = false, bool primary = false, float reserveRight = 0)
    {
        bool focused = enabled && Hot(b);
        if (enabled) Controls.Add(new(b, action, index));
        bool pressed = focused && KeyHeld;
        Border(b, pressed ? 0x987042ffu : focused ? 0x69503affu : active ? 0x575068ffu :
            primary && enabled ? 0x66482effu : special ? 0x343547ffu : 0x202335ffu,
            focused ? Light : enabled ? Gold : 0x555564ffu, focused ? 3 : 1.3f, 6);
        if (focused) _canvas.Frame(b.Inset(4), Gold, 4, 1);
        Text((b with { W = b.W - reserveRight }).Inset(6), label, special ? 19 : 22, enabled ? primary || active ? Light : White : 0x9999a8ffu, primary);
    }

    public void Draw(Surface canvas, long now)
    {
        _canvas = canvas;
        _now = now;
        _age = (int)Math.Clamp((now - Received) / 1000, 0, int.MaxValue);
        Controls.Clear();
        if (View is not { } v)
        {
            Border(new(530, 367, 540, 166));
            Text(new(550, 380, 500, 54), Status.Length == 0 ? "Looking for provisions…" : Status);
            Button(new(587, 456, 200, 49), "Refresh", Command.Refresh, enabled: !Busy);
            Button(new(813, 456, 200, 49), "Close", Command.Close);
            return;
        }
        if (Radial) Wheel(v);
        else if (Page == Panel.Bag) Inventory(v);
        else if (Page == Panel.Meals) Meals(v);
        else Dialog(v);
    }

    private static string Food(uint id) => id switch
    {
        0xc6a35bfeu => "Mushroom",
        0x4c958a05u => "Fruit",
        0x0a42a9f9u => "Vegetable",
        0xf9b364f6u => "Meat",
        0xa162c0d2u => "Liquid",
        0x2e02c35fu => "Sweet",
        0x2f0b243bu => "Fish",
        0x525d2bcbu => "Egg",
        0x680aa521u => "Night Plant",
        0x8ec2fe9eu => "Grain Product",
        0x99b72e4cu => "Herb",
        _ => "Provision"
    };

    private string Effect(ItemRow row)
    {
        int seconds = row.MatchingEffect.Seconds;
        if (seconds == EffectTime.Absent) return Food(row.ExpectedEffect) + "  ·  " + (row.Reserve ? "Bag" : row.Hotbar ? "Hotbar" : "Backpack");
        if (seconds <= 0) return "Check active effects";
        return seconds > _age ? $"Active  ·  {TimeSpan.FromSeconds(seconds - _age):g}" : "Refresh effects";
    }

    // Only the highlighted immutable row is retained. Refresh, localization
    // and stack changes replace the row; an active timer changes once a second.
    private ItemRow? _detailRow;
    private int _detailAge;
    private string _detailName = "", _detailEffect = "";
    private string _bagHeading = "", _packHeading = "Backpack";
    private int _headingPage = -1;
    private void Details(ItemRow item)
    {
        if (!ReferenceEquals(item, _detailRow))
        {
            _detailRow = item;
            _detailName = item.Name + "  " + Count(item.Count);
        }
        else if (item.MatchingEffect.Seconds <= 0 || _age == _detailAge) return;
        _detailAge = _age;
        _detailEffect = Effect(item) + (item.Benefits.Length > 0 ? "  ·  " + item.Benefits : "");
    }

    private bool Starred(View v, ItemRow row)
    {
        foreach (var f in v.Favorites) if (f.Id == row.Id) return true;
        return false;
    }
    private void Star(float x, float y)
    {
        _canvas.Frame(new(x - 2, y - 2, 26, 26), 0x100f1acf, 7);
        _canvas.Favorite(new(x, y, 22, 22));
    }

    private void Header(string title, View v)
    {
        Border(new(33, 35, 1534, 839), (Ink & 0xffffff00u) | (uint)(255 * Options.InventoryOpacity / 100), Gold, 1.6f, 16);
        _canvas.Icon(new(76, 49, 82, 82), BagArt);
        _canvas.Text(new(180, 52, 658, 68), title, 41, White, false, true);
        _canvas.Frame(new(856, 86, 585, 1.6f), Gold);
        _canvas.Frame(new(1141, 82, 10, 10), Light, 5);
        Button(new(1471, 60, 54, 54), "×", Command.Close);
        Button(new(66, 805, 172, 47), "Back", Command.Back);
        Button(new(1128, 805, 168, 47), "Refresh", Command.Refresh);
        Button(new(1314, 805, 216, 47), Page == Panel.Meals ? "Provisions Bag" : "Favorites & Meals",
            Page == Panel.Meals ? Command.Bag : Command.Meals);
        if (Page == Panel.Amount) return; // Only the foreground quantity dialog has active shortcuts.
        Hints(new(253, 805, 847, 47), BackHint, new(ShowPad ? "D-pad" : "Arrows", "Move"), SelectHint,
            new(ShowPad ? "Y" : "Tab", "Cycle"), (Page == Panel.Meals ? MealPages : BackpackPages) > 1 ? PageHint : default);
    }

    private void StoragePanel(float x, ReserveState state)
    {
        var (heading, detail, advice) = state switch
        {
            ReserveState.Initializing => ("Loading character storage",
                "Kiln is preparing storage for this character.", "This view will update when storage is ready."),
            ReserveState.Waiting => ("Waiting for Kiln",
                "Kiln is pairing storage with your character save.", "A new character may need its first world save."),
            ReserveState.Unverified => ("Character save mismatch",
                "Kiln could not verify this storage against your character save.",
                "Bag changes are disabled to protect your items."),
            ReserveState.Recovery => ("Read-only recovery",
                "Kiln has protected storage records that need review.", "Keep your backups and check the Kiln log."),
            ReserveState.Unavailable => ("Storage not ready",
                "Kiln has not made this reserve available yet.", "This view will update when storage is ready."),
            _ => ("Storage error",
                "Kiln could not provide a usable reserve.", "Check the Kiln log before trying again.")
        };
        Border(new(x + 35, 230, 674, 396), Ink, Rim, 1, 12);
        _canvas.Icon(new(x + 333, 254, 78, 78), BagArt);
        Text(new(x + 58, 344, 628, 52), heading, 29, Light, true);
        Text(new(x + 66, 403, 612, 77), detail, 23, White);
        Text(new(x + 66, 486, 612, 68), advice, 21, Muted);
        if (state == ReserveState.Unverified)
            Text(new(x + 65, 553, 614, 44), "Refresh checks status only. It cannot repair a mismatch.", 18, Amber);
    }

    private void Inventory(View v)
    {
        Header("EMBERVALE PROVISIONS", v);
        int hovered = -1;
        for (int side = 0; side < 2; side++)
        {
            bool reserve = side == 1;
            float x = 47 + 762 * side;
            Border(new(x, 136, 744, 537), (Pane & 0xffffff00u) | (uint)(255 * Options.InventoryOpacity / 100), 0xbf955affu, 1.3f);
            if (Drag.Active && Drag.Source is { } source && source.Reserve != reserve)
                _canvas.Frame(PaneDrag.Pane(reserve), Drag.CanDrop(v, Pointer) ? 0x80e1baffu : 0xd98565ffu, 10, 4);
            if (_headingPage != PackPage)
            {
                _headingPage = PackPage;
                _bagHeading = v.Storage == ReserveState.Ready
                    ? $"Provisions Bag   ·   {v.Used}/24   ·   {v.ReserveStatus}" : "Provisions Bag   ·   " + v.ReserveStatus;
                _packHeading = BackpackPages > 1 ? $"Backpack   ·   {PackPage + 1}/{BackpackPages}" : "Backpack";
            }
            string heading = reserve ? _bagHeading : _packHeading;
            Text(new(x + 88, 141, 568, 49), heading, 31, White, true);
            if (!reserve && BackpackPages > 1)
            {
                Button(new(x + 16, 145, 60, 39), "Prev", Command.Prev);
                Button(new(x + 668, 145, 60, 39), "Next", Command.Next);
            }
            _canvas.Frame(new(x + 20, 191, 704, 1), Gold);
            if (reserve && v.Storage != ReserveState.Ready)
            {
                StoragePanel(x, v.Storage);
                continue;
            }
            for (int i = 0; i < 24; i++)
            {
                int row = reserve ? _slots[i] : 24 * PackPage + i;
                var b = Layout.Cell(i, reserve);
                bool exists = row >= 0 && (reserve || row < _ready);
                bool hot = exists && Hot(b);
                bool selected = exists && row == Selected;
                Border(b, hot || selected ? 0x443849ffu : 0x171a2affu, hot || selected ? Light : 0x766f80ffu, hot || selected ? 3 : 1.5f, 6);
                if (!exists) { _canvas.Frame(b.Inset(4), 0x0e11218f, 5, 2); continue; }
                if (hot) hovered = row;
                Controls.Add(new(b, Command.Row, row));
                if (selected) _canvas.Frame(b.Inset(5), Gold, 5, 1.7f);
                var item = v.Items[row];
                _canvas.Icon(Box.Around(b.Center, 88), item.Id);
                _canvas.Frame(new(b.Right - 55, b.Bottom - 31, 53, 29), 0x090916dau, 5);
                Text(new(b.Right - 54, b.Bottom - 31, 51, 29), Count(item.Count), 21, White);
                if (Starred(v, item)) Star(b.X + 8, b.Y + 8);
            }
        }
        Border(new(47, 690, 1506, 101), 0x252639ffu);
        if (Drag.Active && Drag.Source is { } moving)
        {
            bool valid = Drag.CanDrop(v, Pointer);
            var ghost = new Vector2(Math.Clamp(Pointer.X, 54, 1546), Math.Clamp(Pointer.Y, 54, 846));
            Border(Box.Around(ghost, 86), Ink, valid ? Light : 0xd98565ffu);
            _canvas.Icon(Box.Around(ghost, 73), moving.Id);
            Text(new(80, 706, 1440, 64), valid ? "Release to auto-place stack in " + (moving.Reserve ? "Backpack" : "Provisions Bag")
                : "Drop on the opposite inventory to auto-place  ·  Release here to cancel", 25, Light);
        }
        else if (Current is { } rowItem && (!rowItem.Reserve || v.Storage == ReserveState.Ready)) Actions(v, rowItem);
        else if (hovered >= 0)
        {
            var hover = v.Items[hovered];
            _canvas.Icon(new(74, 696, 89, 89), hover.Id);
            Details(hover);
            _canvas.Text(new(183, 699, 705, 41), _detailName, 28, White, false, true);
            _canvas.Text(new(183, 743, 705, 39), Effect(hover), 21, Light, false);
            TransferHints(new(889, 710, 645, 60));
        }
        else
        {
            if (v.Storage != ReserveState.Ready || _ready + v.Used == 0)
                Text(new(80, 701, 1440, 74), v.Storage != ReserveState.Ready ? "Backpack only   ·   Bag transfers are disabled" :
                    "Collect provisions to fill your backpack.", 23);
            else
            {
                Text(new(80, 699, 1440, 37), ShowPad ? "Choose a stack for actions" : "Drag to the other inventory to auto-place", 20);
                TransferHints(new(80, 739, 1440, 40));
            }
        }
    }

    private void Actions(View v, ItemRow item)
    {
        _canvas.Icon(new(74, 696, 89, 89), item.Id);
        Details(item);
        _canvas.Text(new(183, 699, 419, 41), _detailName, 28, White, false, true);
        _canvas.Text(new(183, 743, 425, 39), _detailEffect, 19 * Options.Tooltip / 100f, Light, false);
        if (Starred(v, item)) Star(73, 698);
        bool replace = CanReplace(v, item);
        Button(new(622, 714, 142, 54), item.Category == "Drink" ? "Drink" : "Eat", Command.Use,
            enabled: v.Armed && v.NativeArmed && item.MatchingEffect.Seconds == EffectTime.Absent);
        Button(new(777, 714, 268, 54), v.Storage != ReserveState.Ready ? "Bag unavailable" : item.Reserve ? "To Backpack" : item.Hotbar ? "Move off hotbar first" :
            v.CanDeposit ? "Move to Bag" : "Equip bag first", Command.Transfer,
            enabled: ReserveAccess.CanMove(v, item));
        Button(new(1058, 714, 220, 54), Starred(v, item) ? "Unfavorite" : "Favorite", Command.Favorite,
            enabled: v.Armed && v.CanSave);
        Button(new(1291, 714, 247, 54), "Replace Buff...", Command.Replace, enabled: v.Armed && replace);
    }
}
