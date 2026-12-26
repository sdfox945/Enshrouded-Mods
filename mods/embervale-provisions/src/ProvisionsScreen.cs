using System.Numerics;
using Kiln;

namespace EmbervaleProvisions;

#pragma warning disable KILNX033 // Stock .26 input context and key claims.
internal sealed partial class ProvisionsScreen : IDisposable
{
    private readonly Func<Request, bool> _send;
    private readonly Action _cancelRead;
    private readonly ModConfig<Preferences> _preferences;
    private readonly UiScreen _panel;
    private readonly UiTheme _theme;
    private readonly List<KeyBinding> _keys = [];
    private readonly GameSurface _surface = new();
    private readonly ScreenRequests _requests = new();
    private readonly InputOwner _input = new();
    private readonly Gestures _gesture = new();
    private readonly Aim _aim = new();
    private readonly BoardStick _boardStick = new();
    private KeyChord _displayChord;
    private Presentation _model = new();
    private volatile DisplayOptions _settings;
    private View? _incoming;
    private uint _world;
    private EntityId _actor;
    private bool _captured, _focusName, _right, _suppress, _stickReady;
    private int _source;
    private readonly int[] _released = new int[7];
    private int _missingHold;
    private PadButtons _held;
    private Vector2? _previous;
    private long _lastDraw, _noticeUntil, _pendingSince;
    private readonly ReserveRefresh _sync = new();
    public void StorageChanged(long ticket) => _sync.Signal(ticket);
    private Activation _mode;
    private Operation? _direct;
    private string _notice = "";
    private uint? _icon;
    private bool _background;
    private sealed record Intent(int Id, Panel Page, Operation? Direct, uint Session, EntityId Actor);
    private Intent? _intent;
    private bool SameWorld => Client.InGame && Client.HasLocalPlayer && Client.LocalPlayer == _actor &&
        _world != 0 && Client.ClientWorldSession == _world;
    private static bool Playing => Ui.Screens.Current is { Hud: HudScreen.InGame, PopupOpen: false, IsPaused: false };
    private float Zoom => _settings.Zoom(_model.Page);

    public ProvisionsScreen(Func<Request, bool> send, Action cancelRead, ModConfig<Preferences> preferences)
    {
        _send = send;
        _cancelRead = cancelRead;
        _preferences = preferences;
        _settings = preferences.Value.Snapshot();
        _preferences.Changed += SettingsChanged;
        _theme = Ui.Themes.Define("provisions", new UiThemeSpec
        {
            Background = 0,
            Rounding = 0,
            Colors = { [UiColorSlot.WindowBg] = new Color(0, 0, 0, 0), [UiColorSlot.Border] = new Color(0, 0, 0, 0) },
            Vars = { [UiStyleVar.WindowPadding] = (0, 0) }
        });
#pragma warning disable KILN150 // This transparent display-sized surface owns input while the custom wheel is visible.
        _panel = Ui.Screen("Embervale Provisions", Draw, new UiScreenOptions
        {
            FullScreen = true,
            Theme = _theme,
            DimBackground = false,
            TitleBar = false,
            CloseButton = false,
            CloseOnEscape = false
        });
#pragma warning restore KILN150
        _panel.Closed += Closed;

        Bind("open", "Ctrl+F7", Panel.Wheel, "Provisions wheel");
        Bind("bag", "Ctrl+F8", Panel.Bag, "Provisions Bag");
        Bind("meal-wheel", "None", Panel.MealWheel, "Meal wheel");
        Bind("favorites", "None", Panel.Meals, "Apply favorites", Operation.Apply);
        Bind("repeat", "None", Panel.Meals, "Repeat last meal", Operation.Repeat);
        Bind("meals", "None", Panel.Meals, "Manage favorites and meals");
        Ui.Frame += Frame;
        Client.Tick += UpdateLabels;
    }
    private void SettingsChanged(ConfigChangedEvent _) => _settings = _preferences.Value.Snapshot();
    private void Bind(string key, string chord, Panel page, string label, Operation? direct = null)
    {
        int id = _keys.Count + 1;
        var binding = KeyBindings.Register("embervale-provisions." + key, chord, () =>
        {
            if (_input.Editing || !Client.InGame || !Client.HasLocalPlayer || !Playing) return;
            if (Volatile.Read(ref _source) == 0) Interlocked.Exchange(ref _released[id], 0);
            Interlocked.CompareExchange(ref _intent, new Intent(id, page, direct, Client.ClientWorldSession, Client.LocalPlayer), null);
        }, label);
        if (page is Panel.Wheel or Panel.MealWheel)
            binding.OnRelease = () => Interlocked.Exchange(ref _released[id], 1);
        _keys.Add(binding);
    }

    public void Receive(View reply)
    {
        if (_requests.Expects(reply.Sequence)) Interlocked.CompareExchange(ref _incoming, reply, null);
    }

    // DrawScreens runs before Ui.Frame. Drain the same receipt once even after closing the screen.
    private void Frame(UiDraw ui)
    {
        var intent = Volatile.Read(ref _intent) == null ? null : Interlocked.Exchange(ref _intent, null);
        if (intent == null && _world == 0) return;
        long now = Environment.TickCount64;
        if (_world != 0 && !SameWorld)
        {
            _panel.Close();
            _direct = null; _requests.Reset(); _cancelRead();
            Volatile.Write(ref _catalog, null);
            Interlocked.Exchange(ref _lookup, null);
            _used = null;
            ReleaseScreen();
            Interlocked.Exchange(ref _incoming, null);
            return;
        }
        if (!_panel.IsOpen && _requests.Waiting)
        {
            if (_direct != null && (ui.MenuOpen || ui.Capturing || !Playing))
            {
                _direct = null;
                _requests.Hide();
                _cancelRead();
                Notice("Meal cancelled");
            }
            else Update(now);
        }
        if (intent != null && intent.Session != 0 && Client.ClientWorldSession == intent.Session &&
            intent.Actor == Client.LocalPlayer && Playing && !ui.MenuOpen && !UiWidgets.Input.TextActive)
        {
            if (_panel.IsOpen)
            {
                if (intent.Id == _source && (_mode == Activation.ToggleAndSelect || !_model.Radial)) _panel.Close();
            }
            else if (!_requests.Waiting && !ui.Capturing && Ui.OpenScreens.Count == 0 && _input.Available)
                Open(intent);
        }
        if (_world == 0) return;
        if (!_panel.IsOpen && !_requests.Waiting && _noticeUntil <= now)
        {
            ReleaseScreen();
            return;
        }
        if (_noticeUntil > now && Playing && !ui.MenuOpen)
            _surface.Notify(ui, _notice, _settings, _icon, _panel.IsOpen ? _model.Page : null);
        else if (_requests.Committed && now - _pendingSince > 550 && Playing && !ui.MenuOpen)
            _surface.Notify(ui, "Using provisions...", _settings, _icon, _panel.IsOpen ? _model.Page : null);
    }

    private void ReleaseScreen()
    {
        _world = 0;
        _actor = default;
        _notice = "";
        _noticeUntil = 0;
        _icon = null;
        _surface.Reset();
        _model.Release();
        _used = null;
        Interlocked.Exchange(ref _lookup, null);
        _sync.Reset();
    }

    private void Open(Intent intent)
    {
        _world = intent.Session;
        _actor = intent.Actor;
        _direct = intent.Direct;
        _model = new Presentation { Page = intent.Page, Origin = intent.Page, Options = _settings };
        _mode = _model.Radial ? _settings.Mode : Activation.ToggleAndSelect;
        _source = intent.Id;
        _missingHold = 0;
        _noticeUntil = _lastDraw = 0;
        _sync.Reset();
        _icon = null;
        _previous = null;
        _captured = _stickReady = false;
        _held = PadButtons.None;
        ResetInput();
        if (!_direct.HasValue)
        {
            _input.Enter();
            _panel.Open();
            if (!_panel.IsOpen) { _input.Leave(); return; }
        }
        Send(Operation.Read);
    }
    public void RingLayer(RenderFrameEvent frame)
    {
        if (_world == 0) return;
        bool open = _panel.IsOpen;
        if (!open && _noticeUntil > Environment.TickCount64 && SameWorld && Playing) _surface.NoticeArt(frame);
        if (open && _model.Radial && _model.View != null && SameWorld)
            _surface.RingLayer(frame, Zoom, _model.Sector, _settings.WheelOpacity);
    }
    private void Closed()
    {
        _input.Leave();
        _model.CloseBoard(false);
        _surface.Reset();
        _source = 0;
        _sync.Reset();
        _aim.Cancel();
        _model.Drag.Clear();
        _requests.Hide();
        if (!_requests.Committed)
        {
            _cancelRead();
            Interlocked.Exchange(ref _incoming, null);
        }
    }
    public void Dispose()
    {
        Ui.Frame -= Frame;
        Client.Tick -= UpdateLabels;
        _preferences.Changed -= SettingsChanged;
        foreach (var key in _keys) key.Dispose();
        _panel.Close();
        _panel.Closed -= Closed;
        _input.Dispose();
        _panel.Dispose();
        _surface.Dispose();
        _theme.Dispose();
    }

    private void Notice(string text, bool success = false)
    {
        _notice = text;
        _noticeUntil = string.IsNullOrEmpty(text) || success && !_settings.Success ? 0 :
            Environment.TickCount64 + (success ? 2300 : 5600);
    }
    private bool Send(Operation action, int row = -1, int target = -1, int count = 1, string name = "", string newName = "", bool background = false)
    {
        if (!SameWorld || !_requests.TryBegin(action, Environment.TickCount64, out long sequence)) return false;
        _background = background;
        _pendingSince = Environment.TickCount64;
        if (action != Operation.Read)
        {
            _noticeUntil = 0;
            _icon = row >= 0 ? _model.View!.Items[row].Id : null;
        }
        // Only idle reconciliation may reuse a displayed snapshot. Explicit refresh
        // also re-queries labels that another mod may have changed in this world.
        bool force = action == Operation.Read && !background;
        if (force && _model.View != null)
        {
            Volatile.Write(ref _catalog, null);
            _used = null;
        }
        var request = new Request(sequence, force ? 0 : _model.View?.Ticket ?? 0, action, row, target, count, name, newName);
        if (_send(request)) return true;
        _requests.Reset(); _direct = null;
        _model.View = null;
        _model.Status = "Provisions unavailable. Check both mod versions.";
        Notice(_model.Status);
        return false;
    }

    private void Update(long now)
    {
        var reply = Volatile.Read(ref _incoming) == null ? null : Interlocked.Exchange(ref _incoming, null);
        if (reply != null && _requests.Complete(reply.Sequence, reply.Ticket, now))
        {
            bool visible = _panel.IsOpen;
            if (_direct is { } op)
            {
                _direct = null;
                if (reply.Ticket != 0 && reply.Armed && reply.NativeArmed && reply.CanSave && !reply.CanImport && Playing && Ui.OpenScreens.Count == 0 && !UiWidgets.Input.TextActive)
                {
                    _model.View = reply;
                    Send(op);
                }
                else Notice("Meal unavailable. Check your character and storage.");
                return;
            }
            if (!visible || !_background && reply.Notice.Length > 0) Notice(reply.Notice, reply.Consumed);
            if (!visible) { _aim.Settle(); return; }
            if (reply.BaseTicket != 0)
            {
                if (!_background || _requests.Action != Operation.Read || reply.Resolve(_model.View) is not { } current)
                {
                    _requests.Reset();
                    _model.View = null;
                    _model.Status = "Refreshing provisions...";
                    _sync.Observe(ReserveState.Waiting, now);
                    _model.Busy = false;
                    return;
                }
                _model.View = current;
                _model.Received = now;
            }
            else if (reply.Ticket == 0)
            {
                _model.View = null;
                _model.Status = reply.Notice;
            }
            else
            {
                _model.Accept(Localize(reply), now);
                if (reply.CanImport) _model.Change(Panel.Recover);
                if (!_background || _model.Radial) ResetInput();
            }
            _sync.Observe(reply.Storage, now);
        }
        if (_requests.Expire(now))
        {
            _direct = null;
            _model.View = null;
            _model.Status = "No reply. Check inventory and effects before retrying.";
            Notice(_model.Status);
        }
        bool browsing = _model.Page is Panel.Bag or Panel.Meals || _model.Radial &&
            _mode == Activation.ToggleAndSelect && _model.Sector < 0;
        if (_panel.IsOpen && !_requests.Waiting && _model.Drag.Source == null && (browsing || _model.View == null || _model.Radial && _model.Sector < 0))
        {
            if (_sync.Due(_model.View, now, browsing)) Send(Operation.Read, background: true);
        }
        _model.Busy = _requests.Waiting;
    }

    private void ResetInput()
    {
        _gesture.Reset();
        _boardStick.Reset();
        _aim.Open(null, _model.Pad);
        _model.Drag.Clear();
        _model.Sector = -1;
        _suppress = _right = true;
        _input.Editing = _model.Page == Panel.Name;
    }
    private void Draw(UiDraw ui)
    {
        try
        {
            long now = Environment.TickCount64;
            if (_input.Interrupted || !SameWorld || !Playing || ui.MenuOpen ||
                PlayerStates.Available && PlayerStates.Read(_actor)?.Is(PlayerStateId.Dead) == true ||
                Ui.OpenScreens.LastOrDefault() != _panel || (_captured && !ui.Capturing) ||
                (_lastDraw != 0 && now - _lastDraw > 1800) || (!_input.Editing && UiWidgets.Input.TextActive && !_suppress))
            {
                _panel.Close();
                return;
            }
            _lastDraw = now;
            _captured |= ui.Capturing;
            if (_model.Options != _settings)
            {
                _model.Options = _settings;
                ResetInput();
            }
            Update(now);
            if (_model.View is { } shown && Volatile.Read(ref _catalog) is { } updated && updated != _used &&
                updated.World == _world && updated.Language == Ui.Screens.Current.LanguageId)
                _model.View = Localize(shown);
            var before = _model.Page;
            Input(ui, new Viewport(ui.Width, ui.Height, Zoom), now);
            if (before != _model.Page && _panel.IsOpen) ResetInput();
        }
        catch { _panel.Close(); throw; }
    }

    private void Input(UiDraw ui, Viewport port, long now)
    {
        var m = _model;
        var pad = PadInput.Available ? PadInput.Read(_input.Controller) : default;
        var buttons = pad.Connected ? pad.Buttons : PadButtons.None;
        var edge = _suppress ? PadButtons.None : buttons & ~_held;
        _held = buttons;
        bool Pressed(UiKey key) => ui.KeyPressed(key, claim: true);
        var pointer = ui.Pointer;
        bool moved = pointer is { } point && _previous is { } old && Vector2.DistanceSquared(point, old) > 1;
        _previous = pointer;
        var stick = pad.Connected ? new Vector2(pad.LeftStick.X, -pad.LeftStick.Y) : Vector2.Zero;
        if (stick.Length() < .2f) _stickReady = true;
        bool tilt = _stickReady && stick.Length() >= _settings.Threshold;
        bool left = ui.ButtonHeld(), right = ui.ButtonHeld(UiMouseButton.Right);
        bool context = right && !_right;
        _right = right;
        bool typing = m.Page == Panel.Name && !m.TypingBoard;
        bool enter = !typing && Pressed(UiKey.Enter);
        bool previousPad = m.Pad;
        bool down = left || enter || buttons.HasFlag(PadButtons.A);
        bool pressed = _gesture.Edge(down, edge != 0 || tilt, moved || left || right || enter);
        m.Pad = _gesture.Controller;
        m.KeyHeld = down;
        if (m.Radial && _source > 0)
        {
            var binding = _keys[_source - 1];
            var chord = m.ShowPad ? binding.PadKey : binding.KeyboardKey;
            if (!chord.Equals(_displayChord) || m.WheelKey.Length == 0 && !chord.IsNone)
            {
                _displayChord = chord;
                m.WheelKey = chord.IsNone ? "" : chord.ToString().Replace("Pad:", "");
            }
        }
        m.Pointer = pointer is { } p && !m.Pad ? port.Local(p) : new(-1, -1);
        if (previousPad != m.Pad || pointer == null || pointer is { } pos && !float.IsFinite(pos.X + pos.Y)) m.Drag.Clear();
        if (moved && !m.Pad) m.Focus = -1;
        bool hold = _source != 0 && _mode != Activation.ToggleAndSelect && m.Radial;
        bool release = hold && Interlocked.Exchange(ref _released[_source], 0) == 1;
        if (hold && !release && !_keys[_source - 1].IsDown)
        {
            // Ownership loss may clear a binding without generating a release.
            if (++_missingHold > 1) _panel.Close();
            return;
        }
        bool back = Pressed(UiKey.Escape) || (edge & (PadButtons.B | PadButtons.Back)) != 0;
        int wheel = _input.TakeWheel();
        if (back) { Back(); return; }
        if (_suppress && !down && !right) _suppress = false;
        if (_suppress || !_captured || m.Busy || m.View == null)
        {
            if (release) { _panel.Close(); return; }
            _surface.Paint(ui, m, port, now);
            if (_captured && !m.Busy && pressed && m.View == null)
            {
                if (left && m.Controls.Any(c => c.Kind == Command.Close && c.Bounds.Contains(m.Pointer))) _panel.Close();
                else if (!left || m.Controls.Any(c => c.Kind == Command.Refresh && c.Bounds.Contains(m.Pointer))) Send(Operation.Read);
            }
            return;
        }

        if (m.TypingBoard && m.Focus < 0 && m.Pad) m.Focus = Presentation.Digits.Length + 1;
        if (m.Page == Panel.Amount && m.Current != null)
        {
            int change = wheel + (edge.HasFlag(PadButtons.RB) ? 1 : edge.HasFlag(PadButtons.LB) ? -1 : 0);
            m.Amount = Math.Clamp(m.Amount + change, 1, m.Current.Count);
        }
        else if (!typing && !m.TypingBoard && m.Drag.Source == null)
        {
            int step = Pressed(UiKey.PageUp) || edge.HasFlag(PadButtons.LB) ? -1 :
                Pressed(UiKey.PageDown) || edge.HasFlag(PadButtons.RB) ? 1 : 0;
            if (step != 0)
            {
                m.StepPage(step);
                ResetInput();
                if (release) _panel.Close();
                return;
            }
        }
        int dx = !typing && Pressed(UiKey.Left) || edge.HasFlag(PadButtons.Left) ? -1 :
            !typing && Pressed(UiKey.Right) || edge.HasFlag(PadButtons.Right) ? 1 : 0;
        int dy = !typing && Pressed(UiKey.Up) || edge.HasFlag(PadButtons.Up) ? -1 :
            !typing && Pressed(UiKey.Down) || edge.HasFlag(PadButtons.Down) ? 1 : 0;
        bool cycle = !typing && (Pressed(UiKey.Tab) || !m.TypingBoard && edge.HasFlag(PadButtons.Y));
        if (m.TypingBoard)
        {
            var quick = edge.HasFlag(PadButtons.X) || Pressed(UiKey.Backspace) ? Command.Erase :
                edge.HasFlag(PadButtons.Y) ? Command.Letter :
                edge.HasFlag(PadButtons.LB) ? Command.ChangeCase : Command.None;
            if (quick != Command.None)
            {
                m.EditBoard(quick, Presentation.Letters.Length - 1);
                _surface.Paint(ui, m, port, now);
                return;
            }
            if (pad.Connected)
            {
                var nav = _boardStick.Step(stick, now, m.Options.Threshold);
                if (dx == 0 && dy == 0 && m.Pad) { dx = (int)nav.X; dy = (int)nav.Y; }
            }
            else _boardStick.Reset();
        }

        if (m.Radial)
        {
            if (edge.HasFlag(PadButtons.X)) { m.Change(Panel.Bag); return; }
            if (cycle) { if (release) _panel.Close(); else Act(new(default, Command.Switch)); return; }
            m.Sector = _aim.Sample(m.Pad, pointer.HasValue ? port.Local(pointer.Value) : null,
                pad.Connected ? stick : null, dx != 0 ? dx : dy, _settings.Threshold);
        }

        _surface.Paint(ui, m, port, now);
        if (typing)
        {
            string beforeName = m.Name;
            bool submitted = GameSurface.EditName(ui, port, m, _focusName);
            if (beforeName != m.Name)
            {
                m.Pad = false;
                m.Focus = -1;
                _gesture.Edge(false, false, true);
            }
            _focusName = false;
            if (submitted) { SaveName(); return; }
            if (edge.HasFlag(PadButtons.Y) || edge.HasFlag(PadButtons.A) && m.Focus < 0)
            { Act(new(default, Command.Board)); return; }
            if (edge.HasFlag(PadButtons.X)) { SaveName(); return; }
        }
        if (m.Page == Panel.Amount)
        {
            var b = port.Project(Presentation.Slider);
            ui.SetCursor(b.X, b.Y);
            ui.NextItemWidth(b.W);
            ui.Slider("##provisionsAmount", ref m.Amount, 1, m.Current!.Count);
            m.Amount = Math.Clamp(m.Amount, 1, m.Current.Count);
        }
        int index = left || context ? m.Hit(m.Pointer) : m.Focus;
        Control hit = (uint)index < m.Controls.Count ? m.Controls[index] : default;
        if (m.Radial)
        {
            if ((!m.Pad || moved || left) && pointer is { } mouse && m.WheelButtonAt(port.Local(mouse)))
            {
                m.Sector = -1;
                _aim.Open(m.Pointer, false);
                if (release) { _panel.Close(); return; }
                if (pressed && left && !m.Pad && hit.Kind != Command.None) Act(hit);
                return;
            }
            int row = m.WheelPage * 8 + m.Sector;
            if (!release && (context || edge.HasFlag(PadButtons.RightStick) || Pressed(UiKey.R)) &&
                m.Page == Panel.Wheel && m.Sector >= 0 && row < m.View.Items.Length)
            {
                m.Selected = row;
                m.Replace();
                if (m.Status.Length > 0) Notice(m.Status);
                return;
            }
            bool valid = m.Sector >= 0 && m.View.Armed && m.View.NativeArmed &&
                (m.Page == Panel.Wheel ? row < m.View.Items.Length :
                    m.Meal(m.Sector) is { } ready && ready.List.Length > ready.Missing && m.View.CanSave);
            if (_aim.Submit(_mode, release, pressed, valid))
            {
                if (m.Page == Panel.MealWheel)
                {
                    var meal = m.Meal(m.Sector)!;
                    Commit(meal.Action, name: meal.Recipe >= 0 ? meal.Name : "");
                }
                else Use(row);
            }
            else if (release) _panel.Close();
            return;
        }

        if (m.TypingBoard && pressed && left && Presentation.BoardField.Contains(m.Pointer)) { CloseBoard(true); return; }
        if (m.Drag.Source != null)
        {
            if (right || m.Pad || pointer == null) { m.Drag.Clear(); return; }
            m.Drag.Track(m.Pointer);
            if (!left)
            {
                bool click = !m.Drag.Active;
                int source = Layout.Find(m.Drag.Source, m.View.Items);
                int drop = m.Drag.Release(m.View, m.Pointer);
                if (drop >= 0) Transfer(drop, m.View.Items[drop].Count);
                else if (click && source >= 0)
                {
                    int at = m.Hit(m.Pointer);
                    if (at >= 0 && m.Controls[at].Kind == Command.Row && m.Controls[at].Index == source)
                        m.Selected = source;
                }
            }
            return;
        }
        if (m.Page == Panel.Bag)
        {
            if (edge.HasFlag(PadButtons.X))
            {
                int chosen = hit.Kind == Command.Row ? hit.Index : m.Selected;
                if (chosen >= 0) Transfer(chosen, m.View.Items[chosen].Count);
                return;
            }
            if (hit.Kind == Command.Row && (context || pressed && left))
            {
                int row = hit.Index;
                if (context) { m.Selected = row; m.Popup(Panel.Context); }
                else if (ui.HeldMods.HasFlag(KeyMods.Ctrl)) Transfer(row, 1);
                else if (ui.HeldMods.HasFlag(KeyMods.Shift)) Transfer(row, m.View.Items[row].Count);
                else m.Drag.Begin(m.View, row, m.Pointer);
                return;
            }
        }
        if (cycle && m.Controls.Count > 0) { m.Focus = (m.Focus + 1) % m.Controls.Count; return; }
        if (dx != 0 || dy != 0)
        {
            if (m.Focus < 0)
            {
                m.Focus = m.Controls.FindIndex(c => c.Kind == Command.Row && (m.Selected < 0 || c.Index == m.Selected));
                if (m.Focus < 0) m.Focus = m.Controls.FindIndex(c => c.Kind is not (Command.Close or Command.Cancel));
            }
            else m.Focus = m.TypingBoard ? m.NextKey(dx, dy) : Layout.Next(m.Controls, m.Focus, new Vector2(dx, dy));
            return;
        }
        if (pressed && hit.Kind != Command.None) Act(hit);
    }

    private void Back()
    {
        var m = _model;
        if (m.TypingBoard) { CloseBoard(false); return; }
        if (m.Drag.Source != null) { m.Drag.Clear(); return; }
        if (m.Page == Panel.Overwrite && !m.EditExisting)
        { m.Change(Panel.Name); _focusName = true; return; }
        if (m.Radial || m.Page is Panel.Bag or Panel.Meals or Panel.Recover || m.View == null || m.Busy ||
            m.Origin is Panel.Wheel or Panel.MealWheel && _mode != Activation.ToggleAndSelect)
        { _panel.Close(); return; }
        m.Return();
    }
    private void Transfer(int row, int amount)
    {
        var m = _model;
        var item = m.View!.Items[row];
        if (m.View.Storage != ReserveState.Ready)
        { Notice("Bag transfers are disabled. Check the storage status."); return; }
        if (!ReserveAccess.CanMove(m.View, item))
        { Notice(item.Hotbar ? "Move off the hotbar first" : "Equip your Provisions Bag first"); return; }
        if (m.Page != Panel.Bag) m.Return();
        m.Selected = row;
        Send(item.Reserve ? Operation.Withdraw : Operation.Deposit, row, count: amount);
    }
    private void Use(int row)
    {
        var m = _model;
        m.Selected = row;
        var item = m.Current!;
        if (!m.View!.NativeArmed || !m.View.Armed) { Notice("Eating unavailable"); ResetInput(); return; }
        if (item.MatchingEffect.Seconds != EffectTime.Absent)
        {
            if (Presentation.CanReplace(m.View, item)) m.Replace();
            else { Notice("Check active effects. Replacement unavailable."); if (m.Radial && _mode != Activation.ToggleAndSelect) _panel.Close(); else ResetInput(); }
        }
        else if (m.Radial && m.Options.Review) m.Popup(Panel.Quick);
        else Commit(Operation.Use, row);
    }
    private void Commit(Operation action, int row = -1, int target = -1, string name = "")
    {
        var m = _model;
        if (!m.Radial && m.Page is not (Panel.Bag or Panel.Meals)) m.Return();
        bool hide = m.Radial && _mode != Activation.ToggleAndSelect;
        if (Send(action, row, target, name: name) && hide) _panel.Close();
        else ResetInput();
    }
    private void CloseBoard(bool apply)
    {
        _model.CloseBoard(apply);
        _focusName = true;
        ResetInput();
    }
    private void SaveName(bool overwrite = false)
    {
        var m = _model;
        if (!Policy.ValidName(m.Name)) { Notice("Use 1 to 32 characters without # or control characters."); return; }
        string old = m.Renaming ? m.View!.Loadouts[m.Recipe] : "";
        if (m.Name == old) { m.Return(); return; }
        if (!overwrite && m.View!.Loadouts.Contains(m.Name)) { m.Popup(Panel.Overwrite); return; }
        if (m.Renaming) Send(overwrite ? Operation.RenameOverwrite : Operation.RenameLoadout, name: old, newName: m.Name);
        else Send(overwrite ? Operation.Overwrite : Operation.SaveLoadout, name: m.Name);
        m.Return();
    }
    private void Act(Control button)
    {
        var m = _model;
        var v = m.View!;
        string recipe = m.Recipe >= 0 && m.Recipe < v.Loadouts.Length ? v.Loadouts[m.Recipe] : "";
        int row = m.Selected;
        m.Status = "";
        switch (button.Kind)
        {
            case Command.Back: case Command.Cancel: Back(); break;
            case Command.Close: _panel.Close(); break;
            case Command.Refresh: Send(Operation.Read); break;
            case Command.Bag: m.Change(Panel.Bag); break;
            case Command.Meals: m.Change(Panel.Meals); break;
            case Command.Prev: m.StepPage(-1); ResetInput(); break;
            case Command.Next: m.StepPage(1); ResetInput(); break;
            case Command.Switch: m.Change(m.Page == Panel.Wheel ? Panel.MealWheel : Panel.Wheel); break;
            case Command.Row: m.Selected = button.Index; break;
            case Command.Use: Use(row); break;
            case Command.Transfer:
                if (m.Current!.Count == 1) Transfer(row, 1);
                else { m.Amount = m.Current.Count; m.Popup(Panel.Amount); }
                break;
            case Command.Half: m.Amount = Math.Max(1, m.Current!.Count / 2); break;
            case Command.Decrease: m.Amount = Math.Max(1, m.Amount - 1); break;
            case Command.Increase: m.Amount = Math.Min(m.Current!.Count, m.Amount + 1); break;
            case Command.All: m.Amount = m.Current!.Count; break;
            case Command.Move: Transfer(row, m.Amount); break;
            case Command.Favorite: if (m.Page == Panel.Context) m.Return(); Send(Operation.Favorite, row); break;
            case Command.RemoveStar: Send(Operation.Favorite, target: button.Index); break;
            case Command.Replace: m.Replace(); if (m.Status.Length > 0) Notice(m.Status); break;
            case Command.Target: m.Target = button.Index; m.Popup(Panel.Confirm); break;
            case Command.Dismiss: if (m.Target >= 0) Commit(Operation.Replace, row, m.Target); break;
            case Command.Apply: Send(Operation.Apply); break;
            case Command.Repeat: Send(Operation.Repeat); break;
            case Command.Recipe: m.Recipe = button.Index; break;
            case Command.Save:
            case Command.Rename:
                m.Renaming = button.Kind == Command.Rename;
                m.Name = m.Renaming ? recipe : m.Suggest();
                m.EditExisting = false;
                m.Popup(Panel.Name);
                _focusName = true;
                if (m.Pad) Act(new(default, Command.Board));
                break;
            case Command.Board: m.OpenBoard(); ResetInput(); break;
            case Command.Letter:
            case Command.ChangeCase:
            case Command.Erase: m.EditBoard(button.Kind, button.Index); break;
            case Command.Done: CloseBoard(true); break;
            case Command.SaveName: SaveName(); break;
            case Command.Edit:
                m.EditExisting = true; m.Renaming = false; m.Name = recipe;
                m.Popup(Panel.Overwrite); break;
            case Command.Overwrite: SaveName(true); break;
            case Command.Delete: m.Popup(Panel.Delete); break;
            case Command.ConfirmDelete: Send(Operation.DeleteLoadout, name: recipe); m.Change(Panel.Meals); break;
            case Command.Run: Send(Operation.RunLoadout, name: recipe); break;
            case Command.Import: Send(Operation.ImportLegacy); break;
        }
    }
}
#pragma warning restore KILNX033
