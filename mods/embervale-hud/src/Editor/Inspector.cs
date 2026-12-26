using Kiln;
using System.Numerics;

namespace EmbervaleHud;

internal sealed partial class PanelEditor
{
    private enum Field
    {
        Search, Filter, GroupName, New, SaveAs, Duplicate, Rename, Delete, Reset,
        X, Y, Scale, Opacity, Gap, Lifetime, FightRows, Warn, Expiring, EffectRows, Weight, Grid, Alpha, Distance, Nudge, Zoom,
        TextSize, IconSize, Background, Foreground, Border, Radius, Spacing,
        Back, Front, Accent, Health, Stamina, Mana, Text, Fine, Major, Center, Snap
    }
    private static readonly string[] Tabs = ["Layout", "Style", "Group", "Profiles", "View"];
    private static readonly string?[] Numbers = new string?[8193];
    private static string Numeric(int value) => Numbers[value] ??= value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    private static readonly string[] AnchorsShort = ["Top left", "Top", "Top right", "Left", "Center", "Right", "Bottom left", "Bottom", "Bottom right"];
    private const float Width = 448, RowSize = 42, Start = 132;
    private float _z, _height;
    private Paint _p;
    private bool _click;
    private float _y;
    private bool _enabled;
    private void Locate(UiDraw ui)
    {
        _z = Math.Min(ui.Width / 480f, Math.Min(ui.Height / 550f, _unit * _prefs.Zoom / 100f));
        _slots = Math.Clamp((int)((ui.Height / _z - 298) / RowSize), 6, 18);
        _height = _prefs.Collapsed ? 58 : Start + _slots * RowSize + 140;
        float w = Width * _z, h = _height * _z;
        float x = _prefs.Dock switch
        {
            DockSide2B.Left => 16 * _z,
            DockSide2B.Right => ui.Width - w - 16 * _z,
            _ => _prefs.X * (ui.Width - w)
        };
        float y = _prefs.Dock == DockSide2B.Floating ? _prefs.Y * (ui.Height - h) : (ui.Height - h) / 2;
        _dock = new(x, y, w, h);
    }

    private bool Button(float x, float y, float w, string label, bool active = false, bool primary = false, float h = 34, bool enabled = true)
    {
        bool hot = enabled && Inside(_p.Bounds(x, y, w, h)) && _drag == Drag.None;
        if(hot)Hint(label);
        Color fill = primary ? Gold : active ? new(31, 74, 76) : hot ? new(47, 70, 85) : new(31, 49, 64);
        _p.Box(x, y, w, h, enabled ? fill : Well, 6);
        if (active || hot) _p.Box(x + .5f, y + .5f, w - 1, h - 1, hot ? Ink : Mint, 6, 1.3f);
        _p.Fit(x + 6, y + (h - 17) / 2 - 1, label, 17, !enabled ? Border : primary ? Ocean : active ? Mint : Ink, w - 12, true);
        if (!_click || !hot) return false;
        _click = false;
        return true;
    }
    private bool Row()
    {
        int row = _rows++ - _scroll;
        _y = Start + row * RowSize;
        return row >= 0 && row < _slots;
    }
    private void Section(string name, string detail = "")
    {
        if (!Row()) return;
        _p.Fit(20, _y + 9, name, 15, Mint, 204);
        if (detail.Length > 0) _p.Fit(236, _y + 9, detail, 15, Soft, 178, true);
        _p.Box(20, _y + 35, 396, 1, Border);
    }
    private bool Switch(string name, bool on)
    {
        if (!Row()) return false;
        _p.Fit(20, _y + 7, name, 17, Ink, 292);
        return Button(320, _y, 94, on ? "On" : "Off", on);
    }
    private int Triple(string a, string b, string c, int active, bool enabled = true)
    {
        if (!Row()) return -1;
        if (Button(18, _y, 128, a, active == 0, enabled: enabled)) return 0;
        if (Button(152, _y, 128, b, active == 1, enabled: enabled)) return 1;
        if (Button(286, _y, 128, c, active == 2, enabled: enabled)) return 2;
        return -1;
    }
    private void Number(Field field, string label, int value, int lo, int hi, int step = 1, bool pct = false, bool enabled = true)
    {
        if (!Row()) return;
        value = Math.Clamp(value, lo, hi);
        _p.Text(20, _y + 6, label, 17, enabled ? Ink : Soft);
        if (Button(218, _y, 44, "-", enabled: enabled && value > lo)) NumberChange(field, Math.Max(lo, value - step));
        if (Button(268, _y, 96, pct ? Percents[value] : Numeric(value), enabled: enabled)) Ask(field, label, Numeric(value), lo, hi);
        if (Button(370, _y, 44, "+", enabled: enabled && value < hi)) NumberChange(field, Math.Min(hi, value + step));
    }

    private void Inspector(UiDraw ui, bool press)
    {
        _click = press;
        _tip=null;
        Status();
        _p = new(ui, _dock.X, _dock.Y, _z);
        _p.Box(3, 7, Width, _height, new(0, 0, 0, 88), 17);
        _p.Box(0, 0, Width, _height, Slate, 14);
        _p.Box(0, 0, Width, _height, Border, 14, 1);
        for (int n = 0; n < 3; n++) _p.Box(18, 22 + n * 5, 15, 2, Soft, 1);
        _p.Text(46,16,"Embervale",20,Gold);
        _p.Fit(47,37,"PREVIEW",11,Soft,96);
        if (Button(164, 12, 96, _prefs.Advanced ? "Advanced" : "Simple", _prefs.Advanced))
        { _prefs = _prefs with { Advanced = !_prefs.Advanced }; _scroll = 0; }
        if (Button(266, 12, 36, "L", _prefs.Dock == DockSide2B.Left)) _prefs = _prefs with { Dock = DockSide2B.Left };
        if (Button(307, 12, 36, "R", _prefs.Dock == DockSide2B.Right)) _prefs = _prefs with { Dock = DockSide2B.Right };
        if (Button(348, 12, 36, _prefs.Collapsed ? "+" : "-")) _prefs = _prefs with { Collapsed = !_prefs.Collapsed };
        if (Button(389, 12, 47, "Hide")) _tools = false;
        if (_click && Inside(_p.Bounds(0, 0, 160, 56)))
        {
            _drag = Drag.Inspector;
            _grab = _pointer - new Vector2(_dock.X, _dock.Y);
            _click = false;
        }
        if (_height == 58) return;
        for (int i = 0; i < Tabs.Length; i++)
            if (Button(16 + i * 84, 60, 80, Tabs[i], i == (int)_page)) Tab((Page)i);
        bool restricted=_selected is 7 or >=10 and <=17 or >=21 and <=25 or >=32 and <=35 or >=41;
        _p.Fit(20,103,Selected.Title,16,Gold,215);
        if(restricted||_selected==0)_tip="Sample • server controls details";
        if(Design.Hidden(_selected))_tip="Hidden • preview only";
        _p.Fit(232, 103, Design.For(_selected)?.Name??"Independent", 15, Soft, 116, true);
        _p.Text(360, 103, Design.Locked(_selected) ? "Locked" : "Free", 15, Design.Locked(_selected) ? Gold : Soft);
        _rows = 0;
        _enabled = !Design.Locked(_selected);
        switch (_page)
        {
            case Page.Layout: Geometry(); break;
            case Page.Theme: Appearance(); break;
            case Page.Group: Grouping(); break;
            case Page.Profiles: Profiles(); break;
            case Page.View: ViewOptions(); break;
        }
        if (!_screen.IsOpen) return;
        _scroll = Math.Clamp(_scroll, 0, _scrollMax);
        float foot = Start + RowSize * _slots;
        if (_scrollMax > 0)
        {
            if (Button(420, Start, 23, "^", h: 26)) _scroll = Math.Max(0, _scroll - 2);
            if (Button(420, foot - 34, 23, "v", h: 26)) _scroll = Math.Min(_scrollMax, _scroll + 2);
            float track = foot - Start - 72, thumb = Math.Max(36, track * _slots / _rows), ty = Start + 32 + (track - thumb) * _scroll / _scrollMax;
            _p.Box(428, Start + 32, 6, track, Well, 4);
            _p.Box(427, ty, 8, thumb, Soft, 4);
            if (_click && Inside(_p.Bounds(418, Start + 32, 27, track)))
            {
                _thumbGrab = Inside(_p.Bounds(418, ty, 27, thumb)) ? (_pointer.Y - _dock.Y) / _z - ty : thumb * .5f;
                _drag = Drag.Scroll;
                _click = false;
            }
            if (_drag == Drag.Scroll) _scroll = Math.Clamp((int)Math.Round(((_pointer.Y - _dock.Y) / _z - Start - 32 - _thumbGrab) * _scrollMax / (track - thumb)), 0, _scrollMax);
        }
        _p.Box(18, foot, 412, 1, Border);
        if (_notice != null && Environment.TickCount64 < _until) _p.Fit(18, foot + 8, _notice, 16, Gold, 308, true);
        else if (_overlap) _p.Text(18, foot + 8, "Check overlap in marked area", 16, Gold, 308);
        else _p.Fit(18, foot + 8, _tip??_status, 16, _dirty?Gold:Soft, 309);
        if (Button(337, foot + 4, 90, Design.Live?"Live on":_draft.Samples ? "Trial on" : "Trial off", Design.Live||_draft.Samples, h: 27, enabled: _master))
        {
            if(Design.Live)Set(new(_draft.Book.Edit(Design with {Live=false}),false));
            else Set(_draft with { Samples = !_draft.Samples });
        }
        if (Button(18, foot + 39, 91, "Undo", enabled: _undo.Count > 0)) Undo(false);
        if (Button(115, foot + 39, 91, "Redo", enabled: _redo.Count > 0)) Undo(true);
        if (Button(212, foot + 39, 214, "Reset layout")) Ask(Field.Reset, "Reset current layout?", "");
        if (Button(18, foot + 83, 178, "Cancel", h: 40)) { _screen.Close(); return; }
        if (Button(202, foot + 83, 224, _dirty?"Apply changes":"Apply", primary: true, h: 40)) Apply();
    }

    private void Geometry()
    {
        var d = Design;
        var c = d[_selected];
        if(_pageStart>=Element.Count)_pageStart=0;
        if(Row())
        {
            if(Button(18,_y,230,_search.Length==0?"Search HUD elements":_search))Ask(Field.Search,"Search HUD elements",_search);
            if(Button(254,_y,160,"Next panels  >")){_pageStart=(_pageStart+2)%Element.Count;_category=0;_search="";}
        }
        int category = Triple("All", "Vitals", "Progress", _category);
        if (category >= 0) _category = category;
        int matches = 0;
        for(int i=0;i<Element.Count;i++)
        {
            if(_category==0 && _search=="" && (i<_pageStart||i>=_pageStart+2))continue;
            if(_category>0 && Element.All[i].Category!=_category)continue;
            if (!Item(i).Title.Contains(_search, StringComparison.OrdinalIgnoreCase) &&
                !Element.All[i].Keywords.Contains(_search, StringComparison.OrdinalIgnoreCase)) continue;
            matches++;
            if (!Row()) continue;
            if (Button(18, _y, 232, Item(i).Title, i == _selected)) _selected = i;
            if (Button(256, _y, 80, d[i].Show==ShowMode.Never?"Never":d[i].Position.Hidden ? "Hidden" : "Visible", !d[i].Position.Hidden))
                Change(d[i].Show==ShowMode.Never?d.Set(i,d[i] with {Show=ShowMode.Always,Position=d[i].Position with {Hidden=false}}):d.At(i, d[i].Position with { Hidden = !d[i].Position.Hidden }));
            if (Button(342, _y, 72, d[i].Locked ? "Locked" : "Free", d[i].Locked))
                Change(d.Set(i, d[i] with { Locked = !d[i].Locked }));
        }
        if (matches == 0 && Row() && Button(18, _y, 396, "No results   /   Clear filters")) { _category = 0; _search = ""; }
        Section(d.For(_selected) == null ? "PANEL ANCHOR" : "GROUP ANCHOR", Anchors[(int)c.Position.Anchor]);
        for (int i = 0; i < 9; i += 3)
        {
            int result = Triple(AnchorsShort[i], AnchorsShort[i + 1], AnchorsShort[i + 2], (int)c.Position.Anchor - i, _enabled);
            if (result >= 0) Change(_board.Anchor(d, _selected, (HudAnchor)(i + result)));
        }
        Position();
        Number(Field.Scale, "Scale", (int)Math.Round(100 * c.Position.Scale), 60, 180, 5, true, _enabled);
        Number(Field.Opacity, "Opacity", c.Opacity, 20, 100, 5, true);
        if (Switch("Snap to guides", _prefs.Guides)) _prefs = _prefs with { Guides = !_prefs.Guides };
        if (Switch("Snap to fine grid", _prefs.GridSnap)) _prefs = _prefs with { GridSnap = !_prefs.GridSnap };
        if (Row())
        {
            if (Button(18, _y, 195, "Recover selected"))
            {
                var solo = d.Detach(1UL<<_selected);
                solo = solo.Set(_selected, c with { Locked = false, Show=ShowMode.Always, Position = c.Position with { Hidden = false } });
                Change(_board.Anchor(solo, _selected, HudAnchor.Center));
                Notify("Recovered and unlinked selection");
            }
            if (Button(219, _y, 195, "Reset selected")) Change(d.Detach(1UL<<_selected).Set(_selected, Presets.All[0].Design[_selected]));
        }
        if (!_prefs.Advanced) Section("ADVANCED", "Exact X and Y inputs");
        PanelOptions(d,c);
    }
    private void Position()
    {
        if (!_prefs.Advanced) return;
        var r = _board.Bounds(Design, _selected);
        bool single = Design.For(_selected) == null;
        Number(Field.X, single ? "Panel X" : "Group X", (int)Math.Round(r.X), 0, Math.Clamp((int)(_board.Width - r.Width), 0, 8192), 1, false, _enabled);
        Number(Field.Y, single ? "Panel Y" : "Group Y", (int)Math.Round(r.Y), 0, Math.Max(0, (int)(_board.Height - r.Height)), 1, false, _enabled);
    }
    private void Grouping()
    {
        var d = Design;
        if(_picking){Membership();return;}
        var g=d.For(_selected);
        Section("PANEL GROUP",g?.Name??"Independent");
        for(int i=0;i<Element.Count;i++)
        {
            if(g==null?(i/2!=_selected/2):!g.Has(i))continue;
            if(!Row())continue;
            if(Button(18,_y,251,Item(i).Title,i==_selected))_selected=i;
            if(Button(275,_y,139,d[i].Position.Hidden?"Hidden":"Visible",!d[i].Position.Hidden))
                Change(d.At(i,d[i].Position with {Hidden=!d[i].Position.Hidden}));
        }
        bool pair=_selected<2&&d.For(0)==null&&d.For(1)==null&&d.GroupCount==0;
        if(Row()&&Button(18,_y,396,g!=null?"Ungroup in place":pair?"Group both in place":"Choose members"))
        {
            if(g!=null || pair)Change(_board.Link(d,_selected));else PickMembers(null);
        }
        if(g==null){GroupTools(d,null);return;}
        if(Switch("Show group",!g.Hidden))Change(d.Replace(g,g with {Hidden=!g.Hidden}));
        if(Switch("Lock group",g.Locked))Change(d.Replace(g,g with {Locked=!g.Locked}));
        Section("ARRANGEMENT", _enabled ? "Drag either to move" : "Unlock both to edit");
        int direction = Triple("Free", "Horizontal", "Vertical", (int)g.Direction, _enabled);
        if (direction >= 0) Change(_board.Arrange(d, g with { Direction = (Arrangement)direction }));
        if (g.Direction != Arrangement.Free)
        {
            int align = Triple("Start", "Middle", "End", (int)g.Align, _enabled);
            if (align >= 0) Change(_board.Arrange(d, g with { Align = (Alignment)align }));
            Number(Field.Gap, "Spacing", g.Gap, 0, 240, 4, false, _enabled);
            if (_enabled && Switch("Reverse order", g.Reverse)) Change(_board.Arrange(d, g with { Reverse = !g.Reverse }));
        }
        Position();
        GroupTools(d,g);
    }
    private void ViewOptions()
    {
        Section("CANVAS", "Game through menus");
        int mode = Triple("Grid", "Game", "Game + grid", (int)_prefs.Background);
        if (mode >= 0) _prefs = _prefs with { Background = (Backdrop)mode };
        Number(Field.Alpha, "Grid opacity", _prefs.GridAlpha, 0, 100, 5, true);
        if (Switch("Snap to fine grid", _prefs.GridSnap)) _prefs = _prefs with { GridSnap = !_prefs.GridSnap };
        if (Switch("Snap to guides", _prefs.Guides)) _prefs = _prefs with { Guides = !_prefs.Guides };
        Number(Field.Grid, "Grid spacing", _prefs.GridSize, 8, 160, 4);
        Number(Field.Distance, "Snap distance", _prefs.Distance, 1, 40);
        Number(Field.Nudge, "Arrow key step", _prefs.Nudge, 1, 100);
        Section("INSPECTOR", "Saved separately");
        Number(Field.Zoom, "Tool scale", _prefs.Zoom, 75, 140, 5, true);
        if (Switch("Keyboard hints", _prefs.Hints)) _prefs = _prefs with { Hints = !_prefs.Hints };
        if (Switch("Safe area guide", _prefs.SafeArea)) _prefs = _prefs with { SafeArea = !_prefs.SafeArea };
        if (Switch("Minimap estimate", _prefs.MapGuide)) _prefs = _prefs with { MapGuide = !_prefs.MapGuide };
        if (Switch("Native HUD outlines", _prefs.NativeGuide)) _prefs = _prefs with { NativeGuide = !_prefs.NativeGuide };
        GridStyle();
        if (Row() && Button(18, _y, 396, "Restore editor preferences")) _prefs = new();
    }
}
