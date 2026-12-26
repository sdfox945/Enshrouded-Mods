using System.Numerics;

namespace EmbervaleProvisions;

internal readonly record struct Box(float X, float Y, float W, float H)
{
    public float Right => X + W;
    public float Bottom => Y + H;
    public Vector2 Center => new(X + W / 2, Y + H / 2);
    public bool Contains(Vector2 p) => p.X >= X && p.X < Right && p.Y >= Y && p.Y < Bottom;
    public Box Inset(float amount) => new(X + amount, Y + amount, W - 2 * amount, H - 2 * amount);
    public static Box Around(Vector2 center, float size) => new(center.X - size / 2, center.Y - size / 2, size, size);
}

internal readonly record struct Viewport(float Width, float Height, float Zoom)
{
    public float Scale => MathF.Min(Width / 1600, Height / 900) * Zoom;
    public Vector2 Project(Vector2 p) => (p - new Vector2(800, 450)) * Scale + new Vector2(Width / 2, Height / 2);
    public Vector2 Local(Vector2 p) => (p - new Vector2(Width / 2, Height / 2)) / Scale + new Vector2(800, 450);
    public Box Project(Box b)
    {
        var origin = Project(new Vector2(b.X, b.Y));
        return new(origin.X, origin.Y, b.W * Scale, b.H * Scale);
    }
}

internal static class Layout
{
    public static readonly Vector2 Center = new(800, 414);
    public const float Inner = 124, Radius = 200, Outer = 267, Step = MathF.Tau / 8;
    public static Vector2 Ray(float segment, float radius) =>
        Center + new Vector2(MathF.Sin(segment * Step), -MathF.Cos(segment * Step)) * radius;

    public static int Sector(Vector2 offset, int last, bool analog, float engage = .46f)
    {
        float length = offset.Length();
        if (!float.IsFinite(length) || (analog ? length < (last < 0 ? engage : engage * (.32f / .46f)) : length < Inner || length > Outer))
            return -1;
        float turn = MathF.Atan2(offset.X, -offset.Y) / Step;
        if (last >= 0 && MathF.Abs(MathF.IEEERemainder(turn - last, 8)) < .57f)
            return last;
        return ((int)MathF.Floor(turn + .5f) + 8) % 8;
    }

    public static Box Cell(int index, bool reserve) =>
        new((reserve ? 821 : 59) + 122 * (index % 6), 202 + 115 * (index / 6), 110, 106);

    public static int Find(ItemRow? previous, ItemRow[] rows)
    {
        if (previous is null || previous.Identity == 0) return -1;
        for (int i = 0; i < rows.Length; i++)
        {
            var x = rows[i];
            if (x.Identity == previous.Identity && x.Id == previous.Id && x.Count == previous.Count &&
                x.Index == previous.Index && x.Reserve == previous.Reserve && x.Hotbar == previous.Hotbar)
                return i;
        }
        return -1;
    }

    public static int Next(IReadOnlyList<Control> controls, int start, Vector2 direction)
    {
        if (controls.Count == 0) return -1;
        if (start < 0 || start >= controls.Count) return 0;
        float best = float.MaxValue;
        int target = start;
        for (int i = 0; i < controls.Count; i++)
        {
            var delta = controls[i].Bounds.Center - controls[start].Bounds.Center;
            float along = Vector2.Dot(direction, delta);
            if (along <= 3) continue;
            float cross = MathF.Abs(delta.X * direction.Y - delta.Y * direction.X);
            float score = along + 2.3f * cross;
            if (score < best) { target = i; best = score; }
        }
        return target;
    }
}

internal enum Panel { Wheel, Quick, Bag, Meals, Replace, Confirm, Amount, Name, Delete, Recover, MealWheel, Overwrite, Context }
internal enum Command
{
    None, Row, Back, Close, Bag, Meals, Prev, Next, Refresh, Use, Transfer, Favorite,
    Replace, Target, Dismiss, Decrease, Increase, All, Move, Cancel, Apply, Repeat, Recipe,
    Save, Edit, Rename, Delete, Run, RemoveStar, Letter, Erase, SaveName, ConfirmDelete, Import, Switch, Half, Board, Overwrite, Choose, ChangeCase, Done
}
internal readonly record struct Control(Box Bounds, Command Kind, int Index = -1);

// A screen opens disarmed. A button carried through opening or a device switch must be released.
internal sealed class Gestures
{
    public bool Controller { get; private set; }
    private bool _armed;
    public void Reset() => _armed = false;
    public bool Edge(bool down, bool padActivity, bool pointerActivity)
    {
        bool pad = padActivity || Controller && !pointerActivity;
        if (Controller != pad) { Controller = pad; Reset(); }
        bool fire = _armed && down;
        _armed = !down;
        return fire;
    }
}

internal interface Surface
{
    void Frame(Box bounds, uint color, float rounding = 0, float stroke = 0);
    void Text(Box bounds, string value, float size, uint color, bool center = true, bool bold = false);
    void Icon(Box bounds, uint item);
    void Favorite(Box bounds) { }
    void Counter(Box bounds, string value, float size, uint color) => Text(bounds, value, size, color);
    void Draft(Box bounds, string value, float size, bool caret) { }
}

internal interface RingSurface
{
    void Disk(Vector2 center, float radius, uint color);
    void Line(Vector2 a, Vector2 b, float width, uint color);
    void Triangle(Vector2 a, Vector2 b, Vector2 c, uint color);
}

internal static class Ring
{
    // Virtual coordinates only. The surface still projects each line through the
    // active viewport, so zoom, opacity and focus never require invalidation.
    private static readonly (Vector2 A, Vector2 B)[] Arcs = BuildArcs();
    private static (Vector2, Vector2)[] BuildArcs()
    {
        var arcs = new (Vector2, Vector2)[8 * 24];
        for (int i = 0; i < 8; i++)
        for (int k = 0; k < 12; k++)
        {
            float edge = i - .49f + k * .98f / 12;
            float end = edge + .98f / 12;
            int j = i * 24 + k * 2;
            arcs[j] = (Layout.Ray(edge, 267), Layout.Ray(end, 267));
            arcs[j + 1] = (Layout.Ray(edge, 125), Layout.Ray(end, 125));
        }
        return arcs;
    }

    public static void Draw(RingSurface surface, int selected, int opacity = 70)
    {
        var c = Layout.Center;
        surface.Disk(c, 271, 0x13132300u | (uint)(opacity * 255 / 100));
        surface.Disk(c, 117, 0x090b19ab);
        for (int i = 0; i < 8; i++)
        {
            bool lit = i == selected;
            if (lit)
            {
                var focus = Layout.Ray(i, Layout.Radius);
                for (int r = 68; r >= 18; r -= 8) surface.Disk(focus, r, 0xffac4026);
            }
            for (int k = 0; k < 12; k++)
            {
                int j = i * 24 + k * 2;
                surface.Line(Arcs[j].A, Arcs[j].B, lit ? 3 : 1.4f, lit ? 0xffd384ff : 0xc4995a99);
                surface.Line(Arcs[j + 1].A, Arcs[j + 1].B, 1.4f, lit ? 0xffce78ff : 0xa5835477);
            }
            surface.Line(Layout.Ray(i + .5f, 130), Layout.Ray(i + .5f, 262), 1.4f, 0xc89c6680);
            if (lit) surface.Triangle(Layout.Ray(i, 116), Layout.Ray(i - .077f, 130), Layout.Ray(i + .077f, 130),
                lit ? 0xffdf8eff : 0xbc9856cc);
        }
    }
}
