using System.Numerics;
using System.Text.Json;
using EmbervaleProvisions;

// Record the production layout commands. The offline renderer supplies fonts and stand-in food icons.
internal sealed class Preview : Surface, RingSurface
{
    private readonly List<object[]> _calls = [];
    public void Frame(Box b, uint c, float rounding, float stroke) =>
        _calls.Add(["box", b.X, b.Y, b.W, b.H, c, rounding, stroke]);
    public void Icon(Box b, uint id) => _calls.Add(["icon", b.X, b.Y, b.W, b.H, id]);
    public void Text(Box b, string value, float size, uint c, bool center, bool bold) =>
        _calls.Add(["text", b.X, b.Y, b.W, b.H, value, size, c, center, bold]);
    public void Favorite(Box b) => _calls.Add(["star", b.X, b.Y, b.W, b.H]);
    public void Counter(Box b, string value, float size, uint color) => _calls.Add(["counter", b.X, b.Y, b.W, b.H, value, size, color]);
    public void Draft(Box b, string value, float size, bool caret) => _calls.Add(["draft", b.X, b.Y, b.W, b.H, value, size, caret]);
    public void Disk(Vector2 p, float r, uint c) => _calls.Add(["disk", p.X, p.Y, r, c]);
    public void Line(Vector2 a, Vector2 b, float w, uint c) => _calls.Add(["line", a.X, a.Y, b.X, b.Y, w, c]);
    public void Triangle(Vector2 a, Vector2 b, Vector2 d, uint c) => _calls.Add(["tri", a.X, a.Y, b.X, b.Y, d.X, d.Y, c]);

    public static View Example(int ready, int bag, bool equipped)
    {
        uint[] ids = [0xcf65ebd7, 0x23d06ec5, 0xd32b42e1, 0x7c9f7632, 0x1a73be52];
        uint[] effects = [0x4c958a05, 0xc6a35bfe, 0x0a42a9f9, 0xf9b364f6, 0xa162c0d2];
        string[] names = ["Strawberry", "Penny Bun", "Forest Beet", "Grilled Lean Meat", "Goat Milk"];
        var rows = Enumerable.Range(0, ready + bag).Select(i =>
        {
            int k = (i + (i >= ready ? 3 : 0)) % 5;
            return new ItemRow(ids[k], names[k], k == 4 ? "Drink" : "Food", i == 0 ? 3 : 1, i >= ready, effects[k],
                new EffectTime(k == 1 ? 632 : EffectTime.Absent), i + 1, i >= ready ? i - ready : i);
        }).ToArray();
        return new(1, 2, "", equipped ? "Equipped" : "Withdraw only", bag, 24, equipped, true, true, rows,
            [new(effects[1], "Mushroom", 632, true)], [new(ids[0], names[0], 3), new(ids[2], names[2], 1)],
            ["Trail breakfast", "Diving"], [ids[0], ids[1]], true, [[ids[0], ids[1]], [ids[4]]]);
    }

    public static void Export(string folder)
    {
        Directory.CreateDirectory(folder);
        void Save(string name, Panel page, int ready = 5, int stored = 3, bool equipped = true, int sector = 0, bool pad = false, int wheelPage = 0)
        {
            var m = new Presentation();
            var fixture = Example(ready, stored, equipped);
            if (name.StartsWith("storage-", StringComparison.Ordinal))
            {
                var state = Enum.Parse<ReserveState>(name.Split('-')[1]);
                fixture = fixture with { Storage = state, ReserveStatus = ReserveAccess.Title(state) };
            }
            m.WheelKey = pad ? "RB" : "Ctrl+F7";
            if (name is "meal-wheel" or "meal-status" or "meals" or "name" or "rename" or "board" or "board-space" or "board-selected")
            {
                uint[] four = [fixture.Items[0].Id, fixture.Items[2].Id, fixture.Items[3].Id, fixture.Items[4].Id];
                fixture = fixture with
                {
                    Favorites = four.Select(id => new FavoriteRow(id, fixture.Items.First(f => f.Id == id).Name, fixture.Items.Where(f => f.Id == id).Sum(f => f.Count))).ToArray(),
                    Repeat = four,
                    Loadouts = ["MY FAV", "Caverns", "Exploration", "Diving", "Camp", "Trail"],
                    Ingredients = [four, [four[0], fixture.Items[1].Id], [four[2], four[0]], [four[3]], [four[2], four[3]], [.. four, fixture.Items[1].Id]]
                };
                if (name == "meal-status") fixture = fixture with { Items = fixture.Items.Where(r => r.Id != four[3]).ToArray() };
            }
            if (name == "name-small") m.Options = new(Global: 75, Dialog: 50, Text: 130);
            if (name == "board-large") m.Options = new(Global: 125, Dialog: 150, Text: 85);
            if (name == "amount-large") m.Options = new(Global: 125, Dialog: 150, Text: 130);
            if (name == "meal-missing") fixture = fixture with { Ingredients = [[0xcf65ebd7, 0x1a73be52], [0x23d06ec5]] };
            if (name == "wheel-drink") fixture.Items[4] = fixture.Items[4] with { Name = "Rooibos Tea", Benefits = "Base 0:40:00" };
            if (name == "wheel-localized") fixture.Items[0] = fixture.Items[0] with { Name = "Geröstetes Fleisch mit frischen Kräutern" };
            if (name == "inventory-min") m.Options = new(Global: 75, Inventory: 50, Text: 85);
            if (name == "wheel-large") m.Options = new(Global: 125, Wheel: 150, Text: 130);
            if (name == "inventory-max") m.Options = new(Global: 125, Inventory: 150, Text: 130);
            if (name == "wheel-localized") m.Options = new(Text: 130, Tooltip: 125, Wheel: 95);
            if (page == Panel.Confirm)
                fixture = fixture with { Notice = "Replace Mushroom with Strawberry?" };
            m.Accept(fixture, 0);
            m.Page = page;
            m.Pad = pad;
            m.Sector = sector;
            m.Selected = ready > 0 ? 0 : -1;
            if (name.StartsWith("storage-", StringComparison.Ordinal)) m.Selected = -1;
            m.WheelPage = wheelPage;
            m.Focus = pad ? name == "board-selected" ? 16 : 6 : -1;
            m.Recipe = 0;
            if (page == Panel.Confirm) { m.Status = ""; m.Target = 0; m.Selected = 1; }
            if (name == "inventory") m.Selected = -1;
            m.Name = name switch { "name-empty" => "", "board-space" => "Test Name ", "board-large" => new string('W', 32), _ => "Test Name" };
            m.Renaming = name == "rename";
            if (name.StartsWith("board", StringComparison.Ordinal)) m.OpenBoard();
            m.Amount = 2;
            var canvas = new Preview();
            if (m.Radial) Ring.Draw(canvas, sector, m.Options.WheelOpacity);
            m.Draw(canvas, 0);
            if (page == Panel.Name && !m.TypingBoard)
                canvas._calls.Add(["edit", Presentation.Field.X, Presentation.Field.Y, Presentation.Field.W, Presentation.Field.H, m.Name, Presentation.NameSize, true]);
            if (page == Panel.Amount)
            {
                var b = Presentation.Slider;
                canvas.Frame(new(b.X, b.Y + 16, b.W, 8), Presentation.Rim, 3, 0);
                canvas.Frame(new(b.X, b.Y + 16, b.W / 2, 8), Presentation.Gold, 3, 0);
                canvas.Frame(new(b.Center.X - 9, b.Y + 6, 18, 28), Presentation.Light, 3, 0);
            }
            if (name == "notice")
            {
                canvas._calls.Clear();
                canvas.Frame(new(644, 11, 312, 36), Presentation.Ink, 7, 0);
                canvas.Frame(new(644, 11, 312, 36), Presentation.Gold, 7, 1);
                canvas.Text(new(649, 12, 302, 33), "Consumed Grilled Lean Meat", 19, Presentation.White, true, false);
            }
            File.WriteAllText(Path.Combine(folder, name + ".json"), JsonSerializer.Serialize(new
            {
                zoom = name == "notice" ? 1 : m.Options.Zoom(page),
                text = m.Options.Text / 100f,
                calls = canvas._calls
            }));
        }
        Save("wheel", Panel.Wheel, sector: 3);
        Save("wheel-controller", Panel.Wheel, 11, 3, sector: 2, pad: true, wheelPage: 1);
        Save("wheel-empty", Panel.Wheel, 0, 0, false, -1);
        Save("inventory", Panel.Bag);
        Save("details", Panel.Quick);
        Save("full", Panel.Bag, 24, 24, pad: true);
        Save("empty", Panel.Bag, 4, 0, false);
        foreach (var state in Enum.GetValues<ReserveState>())
            if (state != ReserveState.Ready) Save("storage-" + state, Panel.Bag, 4, 0, false);
        Save("replacement", Panel.Confirm);
        Save("meals", Panel.Meals);
        Save("amount", Panel.Amount);
        Save("name", Panel.Name);
        Save("wheel-idle", Panel.Wheel, sector: -1);
        Save("wheel-conflict", Panel.Wheel, sector: 1);
        Save("wheel-drink", Panel.Wheel, sector: 4);
        Save("wheel-localized", Panel.Wheel);
        Save("meal-wheel", Panel.MealWheel, sector: 2);
        Save("meal-missing", Panel.MealWheel, ready: 2, stored: 0, sector: 2);
        Save("inventory-selected", Panel.Bag, 11, 7);
        Save("wheel-large", Panel.Wheel);
        Save("inventory-min", Panel.Bag, 11, 12);
        Save("inventory-max", Panel.Bag, 24, 24);
        Save("board", Panel.Name, pad: true);
        Save("notice", Panel.Wheel);
        Save("board-space", Panel.Name, pad: true);
        Save("board-selected", Panel.Name, pad: true);
        Save("board-large", Panel.Name);
        Save("rename", Panel.Name);
        Save("name-empty", Panel.Name);
        Save("name-small", Panel.Name);
        Save("meal-status", Panel.MealWheel, sector: 2);
        Save("amount-large", Panel.Amount);
        Save("delete", Panel.Delete);
        Save("overwrite", Panel.Overwrite);
        Save("context", Panel.Context);
        Save("choose", Panel.Replace);
        Save("recover", Panel.Recover);
    }
}
