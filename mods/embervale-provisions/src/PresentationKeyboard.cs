using System.Numerics;

namespace EmbervaleProvisions;

internal readonly record struct NameMetrics(Box Inner, float Pixels, float FontUnits, float PaddingX)
{
    public float PaddingY(float lineHeight) => MathF.Max(0, (Inner.H - lineHeight) * .5f);
    public static NameMetrics For(Box field, Viewport port, int textPercent, float uiScale)
    {
        var inner = port.Project(field.Inset(4));
        float pixels = Math.Min(inner.H * .92f, Math.Max(13, Presentation.NameSize * port.Scale * textPercent / 100f));
        return new(inner, pixels, pixels / (uiScale > 0 ? uiScale : 1), 10 * port.Scale);
    }
}

// One step per deflection, then a bounded repeat. Diagonals use the dominant axis.
internal sealed class BoardStick
{
    private bool _neutral;
    private long _next;
    private Vector2 _direction;
    public void Reset() { _neutral = false; _direction = default; }
    public Vector2 Step(Vector2 stick, long now, float engage)
    {
        if (stick.Length() < engage * .7f) { _neutral = true; _direction = default; }
        if (!_neutral || stick.Length() < engage) return default;
        var next = MathF.Abs(stick.X) > MathF.Abs(stick.Y) ?
            new Vector2(MathF.Sign(stick.X), 0) : new Vector2(0, MathF.Sign(stick.Y));
        bool repeat = next == _direction;
        if (repeat && now < _next) return default;
        _direction = next;
        _next = now + (repeat ? 145 : 360);
        return next;
    }
}

internal sealed partial class Presentation
{
    public const int NameSize = 20;
    public static readonly Box Field = new(473, 428, 654, 48), BoardField = new(431, 263, 738, 46);
    public const string Digits = "1234567890", TopRow = "QWERTYUIOP", MiddleRow = "ASDFGHJKL", BottomRow = "ZXCVBNM,.-";
    public const string Letters = Digits + TopRow + MiddleRow + BottomRow + " ";
    private static readonly string[] UpperKeys = Letters.Select(c => c.ToString()).ToArray();
    private static readonly string[] LowerKeys = Letters.Select(c => char.ToLowerInvariant(c).ToString()).ToArray();
    public bool TypingBoard => _boardStart != null;
    public bool KeyHeld { get; set; }
    private string? _boardStart;
    private string? _blinkText;
    private long _blinkStart;
    private int _countLength = -1;
    private string _counter = "";
    public void OpenBoard()
    {
        if (TypingBoard) return;
        _boardStart = Name;
        _blinkText = null;
        Upper = true;
        Focus = Pad ? Digits.Length + 1 : -1; // Q, after the numbers and Backspace.
    }
    public void CloseBoard(bool accept)
    {
        if (_boardStart == null) return;
        if (!accept) Name = _boardStart;
        _boardStart = null;
        Focus = -1;
        Controls.Clear();
    }
    public void EditBoard(Command action, int index = -1)
    {
        if (!TypingBoard) return;
        switch (action)
        {
            case Command.ChangeCase: Upper = !Upper; break;
            case Command.Erase when Name.Length > 0:
                Name = Name[..^(char.IsSurrogatePair(Name, Math.Max(0, Name.Length - 2)) ? 2 : 1)];
                break;
            case Command.Letter when (uint)index < Letters.Length && Name.Length < 32:
                Name += (Upper ? UpperKeys : LowerKeys)[index];
                break;
        }
    }
    // Follow an adjacent row first. Prefer a key whose width includes the old center.
    public int NextKey(int dx, int dy)
    {
        if ((uint)Focus >= Controls.Count) return 0;
        var origin = Controls[Focus].Bounds.Center;
        int result = Focus;
        float best = float.MaxValue;
        for (int i = 0; i < Controls.Count; i++)
        {
            var b = Controls[i].Bounds;
            var offset = b.Center - origin;
            float score;
            if (dy == 0)
            {
                if (Math.Abs(offset.Y) > 1 || dx * offset.X <= 0) continue;
                score = Math.Abs(offset.X);
            }
            else
            {
                if (dy * offset.Y <= 0) continue;
                float gap = Math.Max(0, Math.Abs(offset.X) - b.W / 2);
                score = Math.Abs(offset.Y) * 100 + gap + Math.Abs(offset.X) * .01f;
            }
            if (score < best) { result = i; best = score; }
        }
        return result;
    }

    private void LabelField(Box box)
    {
        var line = new Box(box.X, box.Y - 35, box.W, 31);
        _canvas.Text(line, "Meal name", NameSize, Muted, false);
        if (_countLength != Name.Length) { _countLength = Name.Length; _counter = $"{Name.Length} / 32"; }
        _canvas.Counter(line, _counter, NameSize, Policy.ValidName(Name) || Name.Length == 0 ? Light : MissingColor);
        Border(box, 0x0d1120ff, Light, 2, 7);
    }
    private void NameIcons(View v, float center, float y, float step)
    {
        var ingredients = Renaming && (uint)Recipe < v.Loadouts.Length ? v.Ingredients?[Recipe] : null;
        int count = ingredients?.Length ?? v.Favorites.Length;
        for (int i = 0; i < count; i++)
            _canvas.Icon(new(center + (i - count * .5f) * step + 2, y, step - 4, step - 4), ingredients?[i] ?? v.Favorites[i].Id);
    }
    private void NameDialog(View v)
    {
        string heading = Renaming ? "Rename Meal" : "Save Meal Loadout";
        if (!TypingBoard)
        {
            Border(new(427, 259, 746, 382), Ink, Gold, 2, 15);
            Text(new(463, 275, 674, 52), heading, 31, Light, true);
            NameIcons(v, 800, 329, 62);
            LabelField(Field);
            string primary = Renaming ? "Rename" : "Save";
            Hints(new(468, 489, 664, 43), CancelHint, ShowPad ? new("Y", "Keyboard") : default, new(ShowPad ? "X" : "Enter", primary));
            Button(new(469, 557, 181, 53), "Cancel", Command.Cancel);
            Button(new(665, 557, 270, 53), "On-screen Keyboard", Command.Board);
            Button(new(950, 557, 181, 53), primary, Command.SaveName, enabled: Policy.ValidName(Name), primary: true);
            return;
        }

        Border(new(402, 168, 796, 564), Ink, Gold, 2, 15);
        _canvas.Text(new(431, 181, 414, 44), heading, 28, Light, false, true);
        NameIcons(v, 1017, 184, 37);
        LabelField(BoardField);
        if (_blinkText != Name) { _blinkText = Name; _blinkStart = _now; }
        _canvas.Draft(BoardField, Name, NameSize, (_now - _blinkStart) % 1000 < 550);
        int key = 0;
        void Row(float x, float y, int length)
        {
            for (int i = 0; i < length; i++, key++)
                Button(new(x + i * 61, y, 55, 44), (Upper ? UpperKeys : LowerKeys)[key], Command.Letter, key);
        }
        Row(431, 331, Digits.Length);
        Button(new(1041, 331, 128, 44), "Backspace", Command.Erase, special: true);
        Row(498, 384, TopRow.Length);
        Row(518, 437, MiddleRow.Length);
        Button(new(431, 490, 112, 44), "Shift", Command.ChangeCase, active: Upper, special: true);
        Row(554, 490, BottomRow.Length);

        Hints(new(425, 560, 750, 44), ShowPad ? new("X", "Erase") : new("Backspace", "Erase"),
            ShowPad ? new("Y", "Space") : new("Tab", "Cycle"), ShowPad ? new("LB", "Shift") : new("Arrows", "Move"),
            ShowPad ? new("A", "Select") : new("Enter", "Select"), CancelHint);
        Button(new(431, 642, 148, 54), "Cancel", Command.Cancel);
        Button(new(595, 642, 410, 54), "Space", Command.Letter, Letters.Length - 1, special: true);
        Button(new(1021, 642, 148, 54), "Use Name", Command.Done, primary: true);
    }
}
