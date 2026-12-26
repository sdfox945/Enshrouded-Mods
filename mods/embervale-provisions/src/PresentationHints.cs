namespace EmbervaleProvisions;

internal readonly record struct Shortcut(string Key, string Action)
{
    public bool Visible => !string.IsNullOrEmpty(Key);
    public float Cap => Math.Max(26, Key.Length * 9 + 16);
    public float Width => Visible ? Cap + 12 + Action.Length * 8.8f + 6 : 0;
}
internal sealed partial class Presentation
{
    private long _now;
    private Shortcut CancelHint => new(ShowPad ? "B" : "Esc", "Cancel");
    private Shortcut BackHint => new(ShowPad ? "B" : "Esc", "Back");
    private Shortcut SelectHint => new(ShowPad ? "A" : "Enter", "Select");
    private Shortcut PageHint => new(ShowPad ? "LB/RB" : "PgUp/Dn", "Page");
    public string WheelKey { get; set; } = "";
    public bool WheelButtonAt(System.Numerics.Vector2 location)
    {
        if (!Radial) return false;
        foreach (var control in Controls) if (control.Bounds.Contains(location)) return true;
        return false;
    }

    private void Hints(Box area, Shortcut first, Shortcut second = default, Shortcut third = default,
        Shortcut fourth = default, Shortcut fifth = default, bool backdrop = false)
    {
        float used = first.Width + second.Width + third.Width + fourth.Width + fifth.Width;
        int count = (first.Visible ? 1 : 0) + (second.Visible ? 1 : 0) + (third.Visible ? 1 : 0) + (fourth.Visible ? 1 : 0) + (fifth.Visible ? 1 : 0);
        if (count == 0) return;
        float factor = Math.Min(1f, (area.W - 16) / (used + 18 * (count - 1)));
        float width = (used + 18 * (count - 1)) * factor;
        float x = area.Center.X - width * .5f;
        if (backdrop) _canvas.Frame(new(x - 10, area.Y, width + 20, area.H), 0x101221cf, 9);
        void DrawHint(Shortcut hint)
        {
            if (!hint.Visible) return;
            var cap = new Box(x, area.Center.Y - 12, hint.Cap * factor, 24);
            Border(cap, 0x383747ff, 0xa39b91ff, 1, 4);
            Text(cap.Inset(1), hint.Key, 15, White, true);
            _canvas.Text(new(cap.Right + 7 * factor, area.Center.Y - 13, (hint.Width - hint.Cap - 7) * factor, 26), hint.Action, 16, Muted, false);
            x += (hint.Width + 18) * factor;
        }
        DrawHint(first); DrawHint(second); DrawHint(third); DrawHint(fourth); DrawHint(fifth);
    }
    private void TransferHints(Box area)
    {
        if (ShowPad) Hints(area, new("X", "Move Stack"));
        else Hints(area, new("Shift + Click", "Stack"), new("Ctrl + Click", "One"), new("Right Click", "Actions"));
    }
    internal static Shortcut ActivationHint(Activation mode, bool pad, string key) =>
        mode == Activation.HoldAndRelease ? (string.IsNullOrEmpty(key) ? default : new(key, "Release")) :
            new(pad ? "A" : "Click", "Select");
    internal const uint Sage = 0xacd5b4ff, Amber = 0xf2bf78ff, MissingColor = 0xeaa096ff;
    internal readonly record struct Availability(string Text, uint Color);
    private static readonly string[] MissingLabels = Enumerable.Range(0, Policy.MaxFavorites + 1).Select(n => $"{n} missing").ToArray();
    private static readonly string[] ActiveLabels = Enumerable.Range(0, Policy.MaxFavorites + 1).Select(n => $"{n} active").ToArray();
    public Availability StatusFor(MealSlot slot, View v)
    {
        if (slot.List.Length == 0) return new("Empty", Muted);
        if (Busy) return new("Pending", Light);
        if (!v.Armed || !v.NativeArmed || !v.CanSave || v.CanImport) return new("Unavailable", MissingColor);
        if (slot.Missing > 0 && v.Storage != ReserveState.Ready) return new("Check bag", Amber);
        if (slot.Missing == slot.List.Length) return new("Missing", MissingColor);
        if (slot.Missing > 0) return new(MissingLabels[slot.Missing], Amber);
        if (slot.Active > 0) return new(ActiveLabels[slot.Active], Amber);
        if (slot.Unknown) return new("Check effects", Amber);
        return new("Ready", Sage);
    }
}
