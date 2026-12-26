namespace EmbervaleProvisions;

internal sealed partial class Presentation
{
    public static readonly Box Slider = new(555, 473, 490, 45);
    private void Meals(View v)
    {
        Header("FAVORITES & MEALS", v);
        Border(new(58, 146, 710, 631));
        Border(new(789, 146, 756, 631));
        Text(new(87, 157, 652, 54), "Favorites", 32, Light, true);
        for (int i = 0; i < 2; i++)
        {
            var status = StatusFor(MealsList[i], v);
            Text(new(i == 0 ? 84 : 402, 650, i == 0 ? 305 : 336, 32), status.Text, 18, status.Color);
        }
        if (v.Favorites.Length == 0) Text(new(83, 263, 660, 56), "Mark a provision as a favorite in your bag.");
        for (int i = 0; i < v.Favorites.Length; i++)
        {
            var f = v.Favorites[i];
            float y = 216 + i * 56;
            _canvas.Icon(new(87, y, 49, 49), f.Id);
            Star(70, y + 2);
            _canvas.Text(new(152, y, 384, 49), f.Name, 23, White, false);
            Text(new(523, y, 118, 49), f.Count > 0 ? Count(f.Count) : v.Storage == ReserveState.Ready ? "Missing" : "Unknown", 20, f.Count > 0 ? Light : MissingColor);
            Button(new(654, y + 3, 73, 42), "×", Command.RemoveStar, i, enabled: v.CanSave);
        }
        Button(new(84, 689, 305, 58), "Apply Favorites", Command.Apply, enabled: Array.Exists(v.Favorites, x => x.Count > 0) && v.NativeArmed);
        Button(new(402, 689, 336, 58), "Repeat Last Meal", Command.Repeat, enabled: v.Repeat.Length > 0 && v.NativeArmed);
        Text(new(814, 157, 705, 54), "Meal Loadouts", 32, Light, true);
        if (MealPages > 1)
        {
            Button(new(815, 160, 100, 40), "Prev", Command.Prev);
            Button(new(1415, 160, 100, 40), "Next", Command.Next);
        }
        for (int i = MealPage * 6; i < Math.Min(MealPage * 6 + 6, v.Loadouts.Length); i++)
        {
            float y = 216 + i % 6 * 55;
            var status = StatusFor(MealsList[i + 2], v);
            Button(new(815, y, 701, 46), v.Loadouts[i], Command.Recipe, i, active: Recipe == i, reserveRight: 161);
            Text(new(1354, y + 5, 147, 36), status.Text, 18, status.Color);
        }
        bool chosen = Recipe >= 0 && Recipe < v.Loadouts.Length;
        if (chosen && v.Ingredients is { } lists)
        {
            for (int i = 0; i < lists[Recipe].Length; i++)
            {
                uint id = lists[Recipe][i];
                bool found = Stock.ContainsKey(id);
                float x = 820 + i * 87;
                _canvas.Icon(new(x, 551, 62, 62), id);
                if (!found || Active.Contains(id)) Text(new(x - 6, 613, 77, 26), found ? "Active" : v.Storage == ReserveState.Ready ? "Missing" : "Unknown", 18, found ? Amber : MissingColor);
            }
        }
        else Text(new(817, 552, 691, 61), "Save your current favorites as a meal.", 22, Muted);
        Button(new(817, 647, 227, 47), "Eat Meal", Command.Run, enabled: chosen && v.NativeArmed);
        Button(new(1055, 647, 226, 47), "Rename", Command.Rename, enabled: chosen);
        Button(new(1292, 647, 224, 47), "Delete...", Command.Delete, enabled: chosen);
        Button(new(817, 704, 330, 50), "Save Favorites As...", Command.Save, enabled: v.CanSave && v.Favorites.Length > 0);
        Button(new(1158, 704, 358, 50), "Update with Favorites", Command.Edit, enabled: chosen && v.Favorites.Length > 0);
    }

    private void Dialog(View v)
    {
        if (Page == Panel.Name) { NameDialog(v); return; }
        if (Page == Panel.Amount && Options.Zoom(Page) <= .97f)
        {
            // Noninteractive underlay. Never leave the grid controls in the modal hit list.
            var oldPointer = Pointer;
            int oldFocus = Focus;
            Focus = -1;
            Pointer = new(-1, -1);
            Inventory(v);
            Pointer = oldPointer;
            Focus = oldFocus;
            Controls.Clear();
            _canvas.Frame(new(30, 35, 1540, 840), 0x070914aa, 16);
        }
        bool tall = Page == Panel.Replace;
        int top = tall ? 130 : 233;
        int bottom = 900 - top;
        Border(new(427, top, 746, bottom - top), Ink, Gold, 2, 16);
        Button(new(462, bottom - 78, 191, 52), "Cancel", Command.Cancel);
        if (Page != Panel.Amount)
            Hints(new(452, bottom - 132, 696, 40), CancelHint, SelectHint, new(ShowPad ? "D-pad" : "Arrows", "Move"));
        var title = new Box(461, top + 20, 678, 50);
        if (Page == Panel.Recover)
        {
            Text(title, "Recover M1 provisions", 31, Light, true);
            _canvas.Icon(new(751, 321, 98, 98), BagArt);
            Text(new(450, 426, 700, 60), "Unequip both bags. Import into an empty reserve only.");
            Text(new(450, 485, 700, 45), "Keep your backup until the import survives a restart.", 21, Muted);
            Button(new(734, 589, 390, 52), "Import reserve and meals", Command.Import);
            return;
        }
        if (Page is Panel.Delete or Panel.Overwrite)
        {
            bool delete = Page == Panel.Delete;
            Text(title, delete ? "Delete meal loadout?" : "Overwrite this meal?", 30, Light, true);
            Text(new(458, 357, 684, 75), delete ? v.Loadouts[Recipe] : Name, 32);
            Text(new(458, 432, 684, 62), delete ? "Your favorites will stay saved." : "This replaces the saved list of provisions.", 21, Muted);
            Button(new(832, 589, 301, 52), delete ? "Delete Meal" : "Overwrite", delete ? Command.ConfirmDelete : Command.Overwrite);
            return;
        }
        if (Current is not { } item) return;
        if (Page == Panel.Replace)
        {
            Text(title, "Choose an effect to replace", 31, Light, true);
            Text(new(464, 215, 672, 54), "Replace with " + item.Name, 25);
            int n = 0;
            for (int i = 0; i < v.Buffs.Length; i++)
            {
                var b = v.Buffs[i];
                if (!Eligible(item, b)) continue;
                int k = n++ - 8 * EffectPage;
                if (k < 0 || k >= 8) continue;
                Button(new(459 + k % 2 * 350, 289 + k / 2 * 81, 332, 64), $"{b.Name}   {TimeSpan.FromSeconds(Math.Max(0, b.Seconds - _age)):g}", Command.Target, i);
            }
            if (n > 8)
            {
                Button(new(730, 692, 166, 52), "Prev", Command.Prev);
                Button(new(933, 692, 191, 52), "Next", Command.Next);
            }
            return;
        }
        Text(title, item.Name, 31, Light, true);
        _canvas.Icon(new(470, 330, 105, 105), item.Id);
        if (Page == Panel.Amount)
        {
            Text(new(602, 322, 500, 50), item.Reserve ? "Move to Backpack" : "Move to Provisions Bag", 25, Light);
            Text(new(602, 375, 500, 49), $"{Amount} of {item.Count}", 27);
            Button(new(464, 467, 72, 50), "-", Command.Decrease, enabled: Amount > 1);
            Button(new(1064, 467, 72, 50), "+", Command.Increase, enabled: Amount < item.Count);
            Hints(new(457, 525, 686, 40), CancelHint, new(ShowPad ? "LB/RB" : "Scroll", "Adjust"), SelectHint);
            Button(new(668, 589, 123, 52), "Half", Command.Half);
            Button(new(805, 589, 110, 52), "All", Command.All);
            Button(new(929, 589, 204, 52), $"Move {Amount}", Command.Move);
            return;
        }
        bool confirm = Page == Panel.Confirm;
        string line = confirm && (uint)Target < v.Buffs.Length ?
            $"Replace {v.Buffs[Target].Name}   ·   {TimeSpan.FromSeconds(Math.Max(0, v.Buffs[Target].Seconds - _age)):g} remaining" :
            Effect(item) + "   ·   " + Count(item.Count);
        Text(new(592, 323, 538, 52), line, 24);
        Text(new(592, 377, 538, 56), item.Benefits, 21 * Options.Tooltip / 100f, Light);
        if (confirm)
        {
            Text(new(467, 449, 666, 69), "The old timer will be lost even if the new provision fails.", 23, Light);
            Button(new(824, 589, 309, 52), "Replace", Command.Dismiss, enabled: (uint)Target < v.Buffs.Length && Eligible(item, v.Buffs[Target]));
            return;
        }
        if (Page == Panel.Context)
        {
            Button(new(465, 460, 304, 55), item.Reserve ? "To Backpack" : "Move to Bag", Command.Transfer,
                enabled: ReserveAccess.CanMove(v, item));
            Button(new(799, 460, 334, 55), Starred(v, item) ? "Unfavorite" : "Favorite", Command.Favorite, enabled: v.CanSave);
        }
        bool free = item.MatchingEffect.Seconds == EffectTime.Absent;
        if (Page == Panel.Quick) Button(new(668, 589, 219, 52), "Manage Stack", Command.Bag);
        else if (free) Button(new(668, 589, 219, 52), "Replace Buff...", Command.Replace, enabled: CanReplace(v, item));
        Button(new(901, 589, 232, 52), free ? item.Category == "Drink" ? "Drink" : "Eat" : "Replace Buff...", Command.Use,
            enabled: v.Armed && v.NativeArmed && (free || CanReplace(v, item)));
    }

    public void StepPage(int direction)
    {
        if (Page == Panel.Wheel) WheelPage = (WheelPage + direction + Pages) % Pages;
        else if (Page is Panel.MealWheel or Panel.Meals)
        {
            MealPage = (MealPage + direction + MealPages) % MealPages;
            Recipe = -1;
        }
        else if (Page == Panel.Replace && Current is { } item)
        {
            int pages = Math.Max(1, (View!.Buffs.Count(b => Eligible(item, b)) + 7) / 8);
            EffectPage = (EffectPage + direction + pages) % pages;
        }
        else if (Page == Panel.Bag)
        {
            PackPage = (PackPage + direction + BackpackPages) % BackpackPages;
            if (Current is { Reserve: false }) Selected = -1;
        }
        Focus = Sector = -1;
    }
}
