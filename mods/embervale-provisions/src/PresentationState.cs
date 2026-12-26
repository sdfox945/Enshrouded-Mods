using System.Numerics;
namespace EmbervaleProvisions;

internal sealed record DisplayOptions(int Global = 100, float Wheel = 80, int Inventory = 85, int Meals = 85,
    int Dialog = 75, int Text = 100, int Tooltip = 100, int Notice = 100, int WheelOpacity = 70, int InventoryOpacity = 95,
    Activation Mode = Activation.HoldAndRelease, bool Review = false, bool Success = true,
    Prompts Hints = Prompts.Automatic, float Threshold = .46f)
{
    public float Zoom(Panel page) => page switch
    {
        Panel.Wheel or Panel.MealWheel => Math.Min(1.22f, Global * Wheel / 10000f),
        Panel.Bag => Math.Min(.96f, Global * Inventory / 10000f),
        Panel.Meals => Math.Min(.96f, Global * Meals / 10000f),
        Panel.Name or Panel.Replace or Panel.Recover => Math.Min(1.29f, Global * Dialog / 10000f),
        _ => Math.Min(1.7f, Global * Dialog / 10000f)
    };
}

internal enum Phase { Idle, Opening, Armed, Submitted, Cancelled, Settled }

internal sealed class Aim
{
    public Phase State { get; private set; }
    public int Sector { get; private set; } = -1;
    private Vector2? _origin;
    private bool _stickReady, _digital, _pad;
    public void Open(Vector2? pointer, bool pad)
    {
        _origin = pointer;
        _digital = _stickReady = false;
        _pad = pad;
        Sector = -1;
        State = Phase.Opening;
    }

    // Called with the current sample even on a release frame. Never reuse a lost analog signal.
    public int Sample(bool pad, Vector2? pointer, Vector2? stick, int step, float threshold)
    {
        if (State is not (Phase.Opening or Phase.Armed)) return -1;
        if (pad != _pad) Open(pointer, pad);
        if (step != 0)
        {
            _origin = pointer;
            _digital = true;
            Sector = Sector < 0 ? (step > 0 ? 0 : 7) : (Sector + step + 8) % 8;
        }
        else if (pad)
        {
            if (stick is not { } v) { Open(pointer, pad); return -1; }
            if (v.Length() < threshold * .69f) _stickReady = true;
            if (_stickReady && v.Length() >= threshold) _digital = false;
            if (!_digital) Sector = _stickReady ? Layout.Sector(v, Sector, true, threshold) : -1;
        }
        else if (pointer is { } p)
        {
            _origin ??= p;
            if (Vector2.DistanceSquared(p, _origin.Value) > 16)
            {
                _digital = false;
                _origin = p;
                State = Phase.Armed;
            }
            if (!_digital && State == Phase.Armed) Sector = Layout.Sector(p - Layout.Center, Sector, false);
        }
        else if (!_digital || _origin.HasValue) { Open(null, pad); return -1; }
        if (Sector >= 0) State = Phase.Armed;
        return Sector;
    }

    public bool Submit(Activation mode, bool released, bool confirm, bool valid)
    {
        if (State is not (Phase.Opening or Phase.Armed)) return false;
        bool activate = mode == Activation.HoldAndRelease ? released : confirm;
        if (activate && valid && Sector >= 0 && State == Phase.Armed) { State = Phase.Submitted; return true; }
        if (released && mode != Activation.ToggleAndSelect) Cancel();
        return false;
    }
    public void Cancel() { State = Phase.Cancelled; Sector = -1; }
    public void Settle() { State = Phase.Settled; Sector = -1; }
}

internal sealed class PaneDrag
{
    public ItemRow? Source { get; private set; }
    public bool Active { get; private set; }
    private Vector2 _from;
    private long _ticket;
    public void Begin(View v, int row, Vector2 point)
    {
        Clear();
        if ((uint)row >= v.Items.Length) return;
        (_ticket, Source, _from) = (v.Ticket, v.Items[row], point);
    }
    public void Track(Vector2 p) => Active |= Source != null && Vector2.DistanceSquared(_from, p) >= 64;
    public static Box Pane(bool reserve) => new(reserve ? 809 : 47, 136, 744, 537);
    public bool CanDrop(View v, Vector2 p) => Active && Source is { } s && _ticket == v.Ticket &&
        ReserveAccess.CanMove(v, s) &&
        Pane(!s.Reserve).Contains(p) && Layout.Find(s, v.Items) >= 0;
    public int Release(View v, Vector2 p)
    {
        Track(p);
        int row = CanDrop(v, p) ? Layout.Find(Source, v.Items) : -1;
        Clear();
        return row;
    }
    public void Clear() { Source = null; Active = false; }
}

internal sealed record MealSlot(string Name, uint[] List, int Missing, int Active, Operation Action, int Recipe, bool Unknown = false)
{
    public const int IconLimit = 3;
    public int Shown => Math.Min(IconLimit, List.Length);
    public int Extra => List.Length - Shown;
}
internal sealed partial class Presentation
{
    public DisplayOptions Options = new();
    public bool Radial => Page is Panel.Wheel or Panel.MealWheel;
    public Panel Origin = Panel.Wheel;
    public int Target = -1, MealPage, EffectPage;
    public bool Upper = true, EditExisting = false;
    public readonly PaneDrag Drag = new();
    public bool ShowPad => Options.Hints == Prompts.Controller || Options.Hints == Prompts.Automatic && Pad;
    public int MealPages => Math.Max(1, ((View?.Loadouts.Length ?? 0) + 5) / 6);
    public int PageCount => Page == Panel.MealWheel ? MealPages : Pages;
    public readonly Dictionary<uint, int> Stock = [];
    public readonly HashSet<uint> Active = [];
    private readonly HashSet<uint> _unknown = [];
    public MealSlot[] MealsList = [];
    public MealSlot? Meal(int segment)
    {
        int slot = segment + (segment >= 2 ? 6 * MealPage : 0);
        return (uint)slot < MealsList.Length ? MealsList[slot] : null;
    }
    private void Index(View v)
    {
        Stock.Clear(); Active.Clear(); _unknown.Clear();
        foreach (var x in v.Items)
        {
            Stock[x.Id] = Stock.GetValueOrDefault(x.Id) + x.Count;
            if (x.MatchingEffect.Seconds >= 0) Active.Add(x.Id);
            if (x.MatchingEffect.Seconds == EffectTime.Unknown) _unknown.Add(x.Id);
        }
        var favorites = new uint[v.Favorites.Length];
        for (int i = 0; i < favorites.Length; i++) favorites[i] = v.Favorites[i].Id;
        MealsList = new MealSlot[v.Loadouts.Length + 2];
        MealsList[0] = Slot("Apply Favorites", favorites, Operation.Apply);
        MealsList[1] = Slot("Repeat Last Meal", v.Repeat, Operation.Repeat);
        for (int i = 0; i < v.Loadouts.Length; i++)
            MealsList[i + 2] = Slot(v.Loadouts[i], v.Ingredients?[i] ?? [], Operation.RunLoadout, i);
        MealPage = Math.Clamp(MealPage, 0, MealPages - 1);
    }
    private MealSlot Slot(string name, uint[] ids, Operation action, int index = -1)
    {
        int missing = 0, active = 0;
        bool unknown = false;
        foreach (var id in ids)
        {
            if (!Stock.ContainsKey(id)) missing++;
            if (Active.Contains(id)) active++;
            unknown |= _unknown.Contains(id);
        }
        return new(name, ids, missing, active, action, index, unknown);
    }

    public int Hit(Vector2 point)
    {
        for (int i = 0; i < Controls.Count; i++)
            if (Controls[i].Bounds.Contains(point)) return i;
        return -1;
    }
    public void Release()
    {
        View = null;
        Drag.Clear();
        Controls.Clear();
        Stock.Clear(); Active.Clear(); _unknown.Clear();
        MealsList = [];
        CloseBoard(false);
        Name = Status = "";
        _blinkText = null;
        _detailRow = null;
        _detailName = _detailEffect = "";
        Array.Clear(_wheelRows);
        _canvas = null!;
    }

    public void Popup(Panel next)
    {
        if (Radial || Page is Panel.Bag or Panel.Meals) Origin = Page;
        Change(next);
    }
    public void Return() => Change(Origin);
    public string Suggest()
    {
        int i = 1;
        while (View!.Loadouts.Contains($"Meal {i}")) i++;
        return $"Meal {i}";
    }
    public static bool Eligible(ItemRow item, BuffRow buff) => ReplacementCheck.Offered(item, buff);
    public static bool CanReplace(View v, ItemRow item)
    {
        foreach (var buff in v.Buffs)
            if (Eligible(item, buff)) return true;
        return false;
    }

    public void Replace()
    {
        if (Current is not { } item || View is not { } v) return;
        int first = Array.FindIndex(v.Buffs, b => Eligible(item, b));
        if (first < 0) { Status = "No eligible effect or replacement disabled"; return; }
        Target = first == Array.FindLastIndex(v.Buffs, b => Eligible(item, b)) ? first : -1;
        EffectPage = 0;
        Popup(Target < 0 ? Panel.Replace : Panel.Confirm);
    }
}
