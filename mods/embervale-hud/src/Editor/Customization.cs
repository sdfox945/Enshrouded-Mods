using Kiln;
using System.Globalization;

namespace EmbervaleHud;

internal sealed partial class PanelEditor
{
    private Skin Style=>_perPanel?Design.Appearance(_selected):
        _groupStyle?Design.For(_selected)?.Override??Design.Theme:Design.Theme;
    private void StyleChange(Skin value,bool preset=false)
    {
        var t=value.Identify();
        if(_groupStyle&&Design.For(_selected) is {} g)Change(Design.Replace(g,g with {Override=t}));
        else Change(_perPanel?Design.Set(_selected,Design[_selected] with {Override=t}):Design with {Theme=t});
    }
    private void Swatch(Field key, string label, uint value)
    {
        if (!Row()) return;
        _p.Box(20, _y + 4, 36, 26, Tint(value), 5);
        _p.Box(20, _y + 4, 36, 26, Border, 5, 1);
        _p.Text(68, _y + 6, label, 17, Ink);
        if (Button(280, _y, 134, "Edit RGB")) Ask(key, label, value.ToString("X6", CultureInfo.InvariantCulture));
    }
    private void Appearance()
    {
        if (Row())
        {
            if (Button(18, _y, 195, "All panels", !_perPanel&&!_groupStyle)) _perPanel=_groupStyle=false;
            if (Button(219, _y, 195, "Selected panel", _perPanel)){_groupStyle=false;_perPanel=true;}
        }
        var c = Design[_selected];
        var group=Design.For(_selected);
        if(group==null)_groupStyle=false;
        var t=Style;
        Section(t.Modified?"Modified • "+t.Name:t.Name,_groupStyle?"Editing group":c.Override!=null?"Panel override":
            group?.Override!=null?"Group override":"Inherits global");
        if(_perPanel&&Row()&&Button(18,_y,396,group?.Override==null?"Inherit global theme":"Inherit group style",enabled:c.Override!=null))
            Change(Design.Set(_selected,c with {Override=null}));
        if(_groupStyle&&group!=null&&Row()&&Button(18,_y,396,"Inherit global theme",enabled:group.Override!=null))
            Change(Design.Replace(group,group with {Override=null}));
        for (int i = 0; i < 6; i += 2)
        {
            if (!Row()) continue;
            for (int j = 0; j < 2; j++)
            {
                var skin = Skin.Themes[i + j];
                float x = 18 + 201 * j;
                if (Button(x, _y, 195, skin.Name, skin==t)) StyleChange(skin, true);
                _p.Box(x + 7, _y + 7, 4, 20, Tint(skin.Accent), 2);
            }
        }
        if (Switch("High contrast", t.Contrast)) StyleChange(t with { Contrast = !t.Contrast });
        Number(Field.Background, "Background", t.Background, 0, 100, 5, true);
        Number(Field.Foreground, "Foreground", t.Foreground, 30, 100, 5, true);
        Number(Field.TextSize, "Text size", t.TextSize, 75, 125, 5, true);
        Number(Field.IconSize, "Icon size", t.IconSize, 60, 150, 5, true);
        int face = Triple("Default", "Game", "Game bold", (int)t.Font);
        if (face >= 0) StyleChange(t with { Font = (UiFont)face });
        if(Row())
        {
            if(Button(18,_y,195,"Embervale Minimal",t.Name==Skin.Themes[6].Name))StyleChange(Skin.Themes[6],true);
            if(Button(219,_y,195,"Embervale RPG",t.Name==Skin.Themes[7].Name))StyleChange(Skin.Themes[7],true);
        }
        if (!_prefs.Advanced) { Section("ADVANCED", "Colors and borders"); return; }
        Section("PALETTE", t.Contrast ? "Contrast enforced" : "RGB hex");
        Swatch(Field.Back, "Background", t.Back);
        Swatch(Field.Front, "Foreground", t.Front);
        Swatch(Field.Accent, "Accent", t.Accent);
        Swatch(Field.Text, "Text", t.Text);
        Swatch(Field.Health, "Health", t.Health);
        Swatch(Field.Stamina, "Stamina", t.Stamina);
        Swatch(Field.Mana, "Mana", t.Mana);
        Number(Field.Border, "Border width", t.Border, 0, 4);
        Number(Field.Radius, "Corner radius", t.Radius, 0, 18);
        Number(Field.Spacing, "Spacing", t.Spacing, 4, 20);
    }
    private bool _backup;
    private void Profiles()
    {
        var lib = _draft.Book;
        int index = lib.Active == null ? -1 : lib.Find(lib.Active);
        if (_filesMode)
        {
            if (Row() && Button(18, _y, 396, "Back to profiles")) _filesMode = false;
            Section("IMPORT A COPY", "Exchange folder");
            if (_files.Length == 0) Section("No layouts found", "Add a .json file");
            foreach (var name in _files)
            {
                if (!Row() || !Button(18, _y, 396, name)) continue;
                try
                {
                    var input = _store.Import(name);
                    string title = input.Name;
                    for (int n = 1; lib.Find(title) >= 0 || Presets.BuiltIn(title); n++)
                        title = input.Name[..Math.Min(26, input.Name.Length)] + " " + n;
                    Book(lib.Add(title, input.Design));
                    _filesMode = false;
                    _scroll = 0;
                    Notify("Imported draft. Apply to keep.");
                }
                catch (Exception ex) when (LayoutStore.Expected(ex)) { Notify("Invalid file or no free profile slot"); }
                return;
            }
            return;
        }
        Section(_dirty?"PREVIEW • UNSAVED":"ACTIVE PROFILE", lib.Active ?? "Custom layout");
        for (int i = 0; i < 8; i += 2)
        {
            if (!Row()) continue;
            if(i==6)
            {
                if(Button(18,_y,100,"Detailed",lib.Active=="Detailed"))Use(Presets.All[6]);
                for(int f=0;f<3;f++)
                {
                    var entry=Presets.All[f+7];
                    if(Button(122+f*98,_y,95,f==0?"Embervale":f==1?"Minimal":"RPG",lib.Active==entry.Name))Use(entry);
                }
                continue;
            }
            for (int j = 0; j < 2 && i + j < Presets.All.Length; j++)
            {
                var preset = Presets.All[i + j];
                if (Button(18 + 201 * j, _y, 195, i+j==1?"Split • legacy":i+j==7?"Embervale":preset.Name, lib.Active == preset.Name)) Use(preset);
            }
        }
        Section("MY PROFILES", "Apply saves all edits");
        if (Row())
        {
            if (Button(18, _y, 195, "Create new")) Ask(Field.New, "New profile from Classic", "");
            if (Button(219, _y, 195, "Save as new")) Ask(Field.SaveAs, "Save current layout as", "");
        }
        if (Row())
        {
            if (Button(18, _y, 128, "Rename", enabled: index >= 0)) Ask(Field.Rename, "Rename profile", lib.Active!);
            if (Button(152, _y, 128, "Duplicate", enabled: lib.Active != null)) Ask(Field.Duplicate, "Duplicate layout", "");
            if (Button(286, _y, 128, "Delete", enabled: index >= 0)) Ask(Field.Delete, "Delete this profile?", lib.Active!);
        }
        if (Row())
        {
            if (Button(18, _y, 195, "Import copy"))
            {
                try { _files = _store.Files(); _filesMode = true; _scroll = 0; }
                catch (Exception ex) when (LayoutStore.Expected(ex)) { Notify("Cannot open Exchange folder"); }
            }
            if (Button(219, _y, 195, "Export draft"))
            {
                try { Notify("Exchange / " + _store.Export(lib.Active ?? "Layout", Design)); }
                catch (Exception ex) when (LayoutStore.Expected(ex)) { Notify("Could not export layout"); }
            }
        }
        if (Row() && Button(18, _y, 396, "Preview previous layout and profiles", enabled: _backup))
        {
            try { Book(_store.Previous()); Notify("Prior library in preview. Apply to restore."); }
            catch (Exception ex) when (LayoutStore.Expected(ex)) { Notify("Previous layout is unavailable"); }
        }
        foreach (var profile in lib.Saved)
            if (Row() && Button(18, _y, 396, profile.Name, lib.Active == profile.Name)) Use(profile);
    }
    private void NumberChange(Field f, int n)
    {
        var d = Design;
        switch (f)
        {
            case Field.X:
            case Field.Y:
                var r = _board.Bounds(d, _selected);
                Change(_board.Move(d, _selected, f == Field.X ? n : r.X, f == Field.Y ? n : r.Y)); break;
            case Field.Scale: Change(_board.Resize(d, _selected, n * .01f)); break;
            case Field.Opacity: Change(d.Set(_selected, d[_selected] with { Opacity = n })); break;
            case Field.Gap: if (d.For(_selected) is { } g) Change(_board.Arrange(d, g with { Gap = n })); break;
            case Field.Expiring:SetTimers((d[_selected].Timers??EffectOptions.Default) with {Seconds=n});break;
            case Field.EffectRows:SetTimers((d[_selected].Timers??EffectOptions.Default) with {Rows=n});break;
            case Field.Lifetime:SetFight((d[_selected].Combat??CombatOptions.Default) with {Persistence=n});break;
            case Field.FightRows:SetFight((d[_selected].Combat??CombatOptions.Default) with {Rows=n});break;
            case Field.Warn:Change(d.Set(_selected,d[_selected] with {Warning=n}));break;
            case Field.Weight: _prefs=_prefs with {Weight=n};break;
            case Field.Grid: _prefs = _prefs with { GridSize = n }; break;
            case Field.Alpha: _prefs = _prefs with { GridAlpha = n }; break;
            case Field.Distance: _prefs = _prefs with { Distance = n }; break;
            case Field.Nudge: _prefs = _prefs with { Nudge = n }; break;
            case Field.Zoom: _prefs = _prefs with { Zoom = n }; break;
            case Field.TextSize: StyleChange(Style with { TextSize = n }); break;
            case Field.IconSize: StyleChange(Style with { IconSize = n }); break;
            case Field.Background: StyleChange(Style with { Background = n }); break;
            case Field.Foreground: StyleChange(Style with { Foreground = n }); break;
            case Field.Border: StyleChange(Style with { Border = n }); break;
            case Field.Radius: StyleChange(Style with { Radius = n }); break;
            case Field.Spacing: StyleChange(Style with { Spacing = n }); break;
        }
    }
    private Field _field;
    private string _hint = "";
    private int _min, _max;
    private bool _invalid;
    private static readonly string[] Keys = "1234567890ABCDEFGHIJKLMNOPQRSTUVWXYZ".Select(c => c.ToString()).ToArray();
    private void Ask(Field f, string title, string value, int min = 0, int max = 0)
    {
        _fieldId="##embervale-"+f;
        _field = f; _fieldTitle = title; _value = value; _min = min; _max = max;
        _focusField = _dialog = _replace = true; _invalid = false;
        _hint = f switch
        {
            Field.Reset => "Restores both samples and clears grouping.",
            Field.Delete => value,
            Field.Rename=>"Current name: "+value,
            Field.Filter=>"Leave blank to show all effects",
            Field.Search => "Leave blank to show all panels",
            >= Field.Back => "Six hex digits, for example 69E5CA",
            >= Field.X => "Enter a whole number from " + min + " to " + max,
            _ => "Unique name, up to 32 characters"
        };
        if(f==Field.Rename||f>=Field.X)
        {
            if(f>=Field.X)_hint+="   /   "+value;
            _value="";
        }
    }
    private void Confirm()
    {
        var lib = _draft.Book;
        var name = _value.Trim();
        try
        {
            switch (_field)
            {
                case Field.Filter:
                    if(name.Length>32||name.Any(char.IsControl))throw new InvalidDataException();
                    SetTimers((Design[_selected].Timers??EffectOptions.Default) with {Match=name});break;
                case Field.GroupName:JoinSelection(name);break;
                case Field.Search: _search = name; _category = 0; _scroll = 0; break;
                case Field.Reset: Set(new(lib.Edit(Presets.All[0].Design), false)); break;
                case Field.Delete: Book(lib.Delete(lib.Find(lib.Active!))); break;
                case Field.New: Set(new(lib.Add(name, Presets.All[0].Design), false)); break;
                case Field.Rename: Book(lib.Rename(lib.Find(lib.Active!), name));Notify("Renamed in draft • Apply to save"); break;
                case Field.Duplicate: case Field.SaveAs: Book(lib.Add(name, Design)); break;
                case >= Field.Back:
                    if (name.Length != 6 || !uint.TryParse(name, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb))
                        throw new InvalidDataException();
                    if(_field>=Field.Fine)
                    {
                        _prefs=_field switch {
                            Field.Fine=>_prefs with {Fine=rgb},Field.Major=>_prefs with {Major=rgb},
                            Field.Center=>_prefs with {Center=rgb},_=>_prefs with {Snap=rgb}};
                        break;
                    }
                    StyleChange(_field switch
                    {
                        Field.Back => Style with { Back = rgb },
                        Field.Front => Style with { Front = rgb },
                        Field.Accent => Style with { Accent = rgb },
                        Field.Health => Style with { Health = rgb },
                        Field.Stamina => Style with { Stamina = rgb },
                        Field.Mana => Style with { Mana = rgb },
                        _ => Style with { Text = rgb }
                    });
                    break;
                default:
                    if (!int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < _min || n > _max)
                        throw new InvalidDataException();
                    NumberChange(_field, n);
                    break;
            }
            _dialog = false;
        }
        catch (InvalidDataException) { _invalid = true; }
    }

    private string _fieldId="";
    private static readonly uint[] Palette=[0xffffff,0x9bbacf,0x253e4e,0x101821,0x000000,0xffdd84,0xeb9751,0xf3646d,0x89cf83,0x5dffdd,0x71b5ff,0xbd98fa];
    private void Dialog(UiDraw ui, bool press)
    {
        bool check = _field is Field.Delete or Field.Reset;
        bool rgb = _field >= Field.Back, numeric = _field >= Field.X && !rgb;
        int rows = check ? 0 : numeric ? 1 : rgb ? 3 : 4;
        float height = check ? 180 : 250 + rows * 44;
        float z = Math.Min(1.45f * _unit, _z), left = (ui.Width - 530 * z) / 2, top = (ui.Height - height * z) / 2;
        _p = new(ui, left, top, z);
        _click = press;
        var shade = new Paint(ui, 0, 0, 1);
        shade.Box(0, 0, ui.Width, ui.Height, new(3, 10, 18, 178));
        _p.Box(0, 0, 530, height, Slate, 14);
        _p.Box(0, 0, 530, height, Border, 14, 1);
        _p.Text(24, 19, _fieldTitle, 22, Ink);
        _p.Fit(24, 58, _hint, 17, _invalid ? Gold : Soft, 475);
        bool submit = false;
        if (!check)
        {
            _p.Box(24, 92, 482, 42, Well, 6);
            if (_padActive) _p.Fit(36, 100, _value, 20, Mint, 451);
            else
            {
                ui.SetCursor(left + 24 * z, top + 92 * z);
                if (_focusField) ui.FocusKeyboardHere();
                var old = _value;
                submit = ui.TextField(_fieldId, ref _value, 132, UiTextFieldFlags.EnterReturns, 482 * z, 42 * z);
                if (old != _value) { _replace = false; _invalid = false; }
            }
            for (int i = 0; i < (numeric ? 10 : rgb ? 16 : 36); i++)
                if (Button(24 + i % 10 * 49, 147 + i / 10 * 44, 41, Keys[i]) && (_replace || _value.Length < 32))
                {
                    _value = (_replace ? "" : _value) + Keys[i];
                    _replace = false;
                }
            if(rgb)
            {
                for(int j=0;j<Palette.Length;j++)
                {
                    float x=24+j*40;
                    _p.Box(x,236,35,32,Tint(Palette[j]),5);
                    if(_click&&Inside(_p.Bounds(x,236,35,32)))
                    {
                        _value=Palette[j].ToString("X6",CultureInfo.InvariantCulture);
                        _replace=true;_click=false;
                    }
                }
                if(_value.Length==6&&uint.TryParse(_value,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out uint sample))
                    _p.Box(456,16,48,32,Tint(sample),5);
            }
            float y = 147 + rows * 44;
            if (Button(24, y, 151, "Clear")) { _value = ""; _replace = true; _focusField=true; return; }
            if (Button(189, y, 151, "Space", enabled: !numeric && !rgb && _value.Length < 32)) _value += " ";
            if (Button(354, y, 151, "Backspace", enabled: _value.Length > 0)) { _value = _value[..^1]; _replace = false; }
            if (_invalid) _p.Text(24, 77, "Check the value or profile name", 12, Gold);
        }
        _focusField = false;
        if (Button(24, height - 55, 220, "Back", h: 38)) _dialog = false;
        if (Button(253, height - 55, 252, check ? "Confirm" : "Done", primary: true, h: 38) || submit) Confirm();
    }
}
