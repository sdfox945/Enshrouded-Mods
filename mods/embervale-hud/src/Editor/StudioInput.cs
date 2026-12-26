using System.Numerics;
using System.Diagnostics;
using Kiln;

namespace EmbervaleHud;

internal sealed partial class PanelEditor
{
    private enum Drag { None, Move, Resize, Inspector, Scroll }
    private enum Page { Layout, Theme, Group, Profiles, View }
    private Page _page;
    private Drag _drag;
    private EditState? _gesture;
    private Vector2 _pointer, _grab, _padPos, _lastMouse, _downAt;
    private bool _padActive, _padReady, _perPanel;
    private PadButtons _prior;
    private long _lastPad;
    private int _wheel, _shortcut, _scroll, _rows, _slots;
    private float _unit, _guideX, _guideY, _thumbGrab;
    private UiRect _dock;
    private volatile bool _dialog;
    private string _search = "";

    private int _category;
    private bool _filesMode;
    private string[] _files = [];
    private string _value = "";
    private string _fieldTitle = "";
    private bool _focusField;
    private bool _replace;
    private int _scrollMax => Math.Max(0, _rows - _slots);

    private void ResetInput()
    {
        _shown=null;_priorGroup=null;_dialog = false; _padActive = _padReady = false; _perPanel = false; _groupStyle=false; _picking=false; _members=0; _pageStart=0;
        _drag = Drag.None; _gesture = null; _search = ""; _category = 0;
        _filesMode = false; _files = []; _page = Page.Layout; _scroll = _rows = 0;
        _wheel = _shortcut = 0; _focusField = false; _replace = false; _value = "";
    }

    private bool OnKey(KeyPress k)
    {
        if (!k.Down || !k.Captured || _dialog || k.TextInput) return false;
        if (k.VirtualKey is 0x100 or 0x101)
        {
            Interlocked.Add(ref _wheel, k.VirtualKey == 0x100 ? -2 : 2);
            return true;
        }
        if ((k.Mods & KeyMods.Ctrl) != 0 && k.VirtualKey is 0x5A or 0x59)
        {
            Interlocked.Exchange(ref _shortcut, k.VirtualKey == 0x59 || (k.Mods & KeyMods.Shift) != 0 ? 2 : 1);
            return true;
        }
        return false;
    }

    private void Tab(Page page)
    {
        _page = page;
        _picking=false;
        _groupStyle=false;
        _scroll = 0;
        _filesMode = false;
    }

    // The virtual cursor is local to the captured screen. No injected inputs or permanent binding.
    private void ReadPad(UiDraw ui, ref Vector2? mouse, ref bool held)
    {
        HandlePad(ui, PadInput.Read(), ref mouse, ref held);
    }
    private void HandlePad(UiDraw ui, PadState state, ref Vector2? mouse, ref bool held)
    {
        if (!state.Connected) { _padReady = _padActive = false; return; }
        if (mouse is { } pt && Vector2.DistanceSquared(pt, _lastMouse) > 4) { _lastMouse = pt; _padActive = false; }
        long now = Stopwatch.GetTimestamp();
        float dt = _padReady ? Math.Min(.05f, (float)Stopwatch.GetElapsedTime(_lastPad, now).TotalSeconds) : 0;
        _lastPad = now;
        var pressed = _padReady ? state.Buttons & ~_prior : PadButtons.None;
        _padReady = true; _prior = state.Buttons;
        if (state.LeftStick.LengthSquared() > .04f || pressed != PadButtons.None)
        {
            if (!_padActive) _padPos = mouse ?? new Vector2(ui.Width / 2, ui.Height / 2);
            _padActive = true;
        }
        if (!_padActive) return;
        if ((pressed & PadButtons.B) != 0) { _screen.Close(); return; }
        if (state.LeftStick.LengthSquared() > .04f)
            _padPos += new Vector2(state.LeftStick.X, -state.LeftStick.Y) * (ui.Height * dt * .94f);
        _padPos = Vector2.Clamp(_padPos, Vector2.Zero, new(ui.Width - 1, ui.Height - 1));
        if (!_dialog && _drag == Drag.None)
        {
            if ((pressed & PadButtons.LB) != 0) Tab((Page)(((int)_page + 4) % 5));
            if ((pressed & PadButtons.RB) != 0) Tab((Page)(((int)_page + 1) % 5));
            if ((pressed & PadButtons.X) != 0) CyclePanel();
            if ((pressed & PadButtons.Y) != 0) Undo((state.Buttons & PadButtons.LT) != 0);
            if ((pressed & PadButtons.Up) != 0) _scroll = Math.Max(0, _scroll - 2);
            if ((pressed & PadButtons.Down) != 0) _scroll = Math.Min(_scrollMax, _scroll + 2);
            if ((pressed & PadButtons.Back) != 0) _tools = !_tools;
        }
        mouse = _padPos;
        held = state.IsDown(PadButtons.A);
    }

    private bool Inside(UiRect r) => _pointer.X >= r.X && _pointer.Y >= r.Y && _pointer.X < r.X + r.Width && _pointer.Y < r.Y + r.Height;

    private void Process(UiDraw ui, HudArrangement edit, Vector2? pointer, bool press, bool held)
    {
        _board = Board.Of(ui.Width, ui.Height);
        _unit = Math.Min(ui.Width / 1600f, ui.Height / 900f);
        _pointer = pointer ?? new(-100, -100);
        _guideX = _guideY = -1;
        if (!held || pointer == null)
        {
            if (_gesture != null && _draft != _gesture) Push(_gesture);
            _gesture = null;
            _drag = Drag.None;
        }
        if (!_dialog && _drag == Drag.None)
        {
            var action = Interlocked.Exchange(ref _shortcut, 0);
            if (action != 0) Undo(action == 2);
            if (ui.KeyPressed(UiKey.Tab, claim: true)) CyclePanel();
            if (ui.KeyPressed(UiKey.F, claim: true)) _tools = !_tools;
            if (ui.KeyPressed(UiKey.Enter, claim: true)) { Apply(); return; }
            if (ui.KeyPressed(UiKey.PageDown, true, true)) _scroll = Math.Min(_scrollMax, _scroll + Math.Max(1, _slots - 1));
            if (ui.KeyPressed(UiKey.PageUp, true, true)) _scroll = Math.Max(0, _scroll - _slots + 1);
            int dx = (ui.KeyPressed(UiKey.Right, true, true) ? 1 : 0) - (ui.KeyPressed(UiKey.Left, true, true) ? 1 : 0);
            int dy = (ui.KeyPressed(UiKey.Down, true, true) ? 1 : 0) - (ui.KeyPressed(UiKey.Up, true, true) ? 1 : 0);
            if (dx != 0 || dy != 0)
            {
                var box = _board.Bounds(Design, _selected);
                Change(_board.Move(Design, _selected, box.X + dx * _prefs.Nudge, box.Y + dy * _prefs.Nudge));
            }
        }
        if (!_screen.IsOpen) return;
        if(_picking&&_priorGroup!=null&&Design.For(_priorGroup.First)!=_priorGroup)_picking=false;
        Locate(ui);
        var wheel = Interlocked.Exchange(ref _wheel, 0);
        if (!_dialog && _tools && Inside(_dock)) _scroll = Math.Clamp(_scroll + wheel, 0, _scrollMax);
        Canvas(ui);
        for(int i=0;i<Element.Count;i++)
            if(i!=_selected && !Design.Hidden(i))Card(ui,Design,i,true,false);
        Card(ui, Design, _selected, true, true);
        bool grab = _drag is Drag.Move or Drag.Resize;
        bool toolClick = _tools && !grab && Inside(_dock);
        if (_tools && !grab) Inspector(ui, press && !_dialog);
        if (!_screen.IsOpen) return;
        if (_dialog)
        {
            Dialog(ui, press && !_focusField);
        }
        else
        {
            if (press && !toolClick && !_tools && Inside(_pull)) { _tools = true; return; }
            if (press && !toolClick && _drag == Drag.None && (!_tools || !Inside(_dock)))
                GrabPanel();
            if (held && _gesture != null && (_gesture != _draft || Vector2.DistanceSquared(_downAt, _pointer) > _unit * _unit)) DragPanel();
            if (_drag == Drag.Inspector && held)
                _prefs = _prefs with
                {
                    Dock = DockSide2B.Floating,
                    X = Math.Clamp((_pointer.X - _grab.X) / Math.Max(1, ui.Width - _dock.Width), 0, 1),
                    Y = Math.Clamp((_pointer.Y - _grab.Y) / Math.Max(1, ui.Height - _dock.Height), 0, 1)
                };
            if (_drag is Drag.Move or Drag.Resize) Guides(ui);
        }
        if (_padActive)
        {
            var cursor = new Paint(ui, _pointer.X, _pointer.Y, _unit, 100, UiLayer.Foreground);
            cursor.Box(-9, -9, 18, 18, Well, 9);
            cursor.Box(-8, -8, 16, 16, Gold, 8, 2);
            cursor.Box(-2, -2, 4, 4, Gold, 2);
        }
    }

    private void CyclePanel()
    {
        for(int n=1;n<=Element.Count;n++)
        {
            int i=(_selected+n)%Element.Count;
            if(i>=2 && Design.Hidden(i))continue;
            _selected=i;
            _pageStart=i/2*2;
            break;
        }
    }

    private float SnapAxis(Layout d,UiRect rect,float value,bool x,out float guide)
    {
        var size=x?rect.Width:rect.Height;
        var width=x?_board.Width:_board.Height;
        float result=Board.Snap(value,size,width,_prefs,0,0,out guide);
        if(!_prefs.Guides)return result;
        float best=guide<0?float.MaxValue:Math.Abs(result-value);
        for(int i=0;i<Element.Count;i++)
        {
            if(i==_selected||d.Hidden(i)||d.For(_selected)?.Has(i)==true)continue;
            var peer=_board.Box(i,d[i].Position);
            var candidate=Board.Snap(value,size,width,_prefs,x?peer.X:peer.Y,x?peer.Width:peer.Height,out var line);
            if(line<0||Math.Abs(candidate-value)>=best)continue;
            result=candidate;guide=line;best=Math.Abs(candidate-value);
        }
        return result;
    }

    private void GrabPanel()
    {
        bool Corner(UiRect r) => Math.Abs(_pointer.X - r.X - r.Width) < 14 * _unit && Math.Abs(_pointer.Y - r.Y - r.Height) < 14 * _unit;
        if (!Inside(Selected.Rect) && !Corner(Selected.Rect))
        {
            int target=-1;
            for(int i=Element.Count-1;i>=0;i--)
                if(!Design.Hidden(i)&&Inside(Item(i).Rect)){target=i;break;}
            if(target<0)return;
            _selected=target;
        }
        if (Design.Locked(_selected)) { Notify("Unlock to move or resize"); return; }
        var r = Selected.Rect;
        if (r.Width <= 0) return;
        _downAt = _pointer;
        _gesture = _draft;
        _drag = Corner(r) ? Drag.Resize : Drag.Move;
        var bounds = _board.Bounds(Design, _selected);
        _grab = _pointer / _board.Unit - (_drag == Drag.Resize ?
            new Vector2((r.X + r.Width) / _board.Unit, (r.Y + r.Height) / _board.Unit) : new Vector2(bounds.X, bounds.Y));
    }

    private void DragPanel()
    {
        var d = _gesture!.Book.Current;
        var start = _board.Box(_selected, d[_selected].Position);
        var p = _pointer / _board.Unit - _grab;
        Layout next;
        if (_drag == Drag.Resize)
        {
            float scale = d[_selected].Position.Scale;
            float ratio = Vector2.Dot(p - new Vector2(start.X, start.Y), new(start.Width, start.Height)) /
                (start.Width * start.Width + start.Height * start.Height);
            next = _board.Resize(d, _selected, MathF.Round(scale * ratio * 100) / 100, true);
        }
        else
        {
            var rect = _board.Bounds(d, _selected);
            float x=SnapAxis(d,rect,p.X,true,out _guideX);
            float y=SnapAxis(d,rect,p.Y,false,out _guideY);
            next = _board.Move(d, _selected, x, y);
        }
        if (next != Design) Set(_gesture with { Book = _gesture.Book.Edit(next) }, false);
    }
}
