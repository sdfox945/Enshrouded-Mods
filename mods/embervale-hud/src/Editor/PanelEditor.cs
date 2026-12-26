using System.Numerics;
using Kiln;

namespace EmbervaleHud;

internal sealed partial class PanelEditor : IDisposable
{
    private const string Title = "Embervale HUD Editor";
    private readonly PanelDraft[] _panels=Element.All.Select((e,i)=>new PanelDraft(e.Id,e.Title,408,e.Height,Element.Defaults[i].Position)).ToArray();
    internal PanelDraft Resources=>_panels[0];
    internal PanelDraft Character=>_panels[1];
    private bool _repair;
    private bool _dirty=>_draft.Book!=_applied||_draft.Samples!=_samples||_repair;
    private readonly UiScreen _screen;
    private readonly UiTheme _glass;
    private readonly MenuEntry? _main, _pause;
    private readonly object _gate = new();
    private readonly string _directory;
    private readonly LayoutStore _store;
    private readonly List<EditState> _undo = [], _redo = [];
    private ToolPrefs _prefs = new(), _savedPrefs = new();
    private Library? _applied;
    private EditState _draft = null!;
    private HudArrangement? _edit;
    private KeyListener? _keys;
    private bool _master, _samples, _disposed, _down, _tools = true;
    private volatile bool _listening;
    private int _selected;
    private ScreenKind _origin;
    private uint _world;
    private PanelDraft Item(int i) => _panels[i];
    private PanelDraft Selected => Item(_selected);
    private Layout Design => _draft.Book.Current;
    private Board _board;
    private string? _notice;
    private long _until;

    internal PanelEditor(string dataDirectory, bool master)
    {
        _master = master;
        _directory = dataDirectory;
        _store = new(dataDirectory);
        _glass = Ui.Themes.Define("embervale-hud-editor-glass", new UiThemeSpec
        {
            Base = UiStyle.Kiln,
            Background = 0,
            OfferToPlayer = false,
            Rounding = 0,
            Colors = new() { [UiColorSlot.WindowBg] = new Color(0, 0, 0, 0), [UiColorSlot.Border] = new Color(0, 0, 0, 0) }
        });
        _screen = Ui.Screen(Title, Draw, new UiScreenOptions
        {
            FullScreen = true,
            DimBackground = false,
            CloseOnEscape = true,
            TitleBar = false,
            CloseButton = false,
            Style = UiStyle.Kiln,
            Theme = _glass
        });
        _screen.Opened += Begin;
        _screen.Closed += Closed;
        (_main, _pause) = Ui.Menus.AddToBoth(Title, _screen.Open);
    }

    private PlayerFeed? _feed;
    internal void Attach(PlayerFeed feed)
    {
        _feed=feed;
        _savedPrefs=_prefs=_store.Preferences();
        _applied=_store.Load();
        SyncPreview();
    }
    private void Begin()
    {
        lock (_gate)
        {
            if (_disposed || _edit != null) return;
            try
            {
                if (!Hud.Available || Hud.IsArranging || !Array.TrueForAll(_panels,p=>p.Register()) ||
                   (_edit = Hud.BeginArrangement()) == null)
                {
                    Hud.Toast("Another editor is open or the HUD is unavailable.");
                    _screen.Close();
                    return;
                }
                var all = Hud.Panels;
                if (!Array.TrueForAll(_panels,p=>p.Bind(all))) { Abort(); return; }
                _world = Client.ClientWorldSession;
                _origin = Ui.Screens.Current.Kind;
                if (_applied == null)
                {
                    _savedPrefs = _prefs = _store.Preferences();
                    _applied = _store.Load();
                    if (_applied == null)
                    {
                        new PanelOpacity(_directory).Load(Resources, Character);
                        var legacy = new Layout(new(Resources.Layout, Resources.SavedAlpha, false, null),
                            new(Character.Layout, Character.SavedAlpha, false, null), Skin.Themes[1], null);
                        _applied = new(2, legacy.Valid() ? legacy : Presets.All[0].Design, null, []);
                    }
                }
                _draft = new(_applied, _samples);
                _repair=false;
                for(int i=0;i<Element.Count;i++)
                {
                    var desired=Design[i].Position with {Hidden=Design.Hidden(i)};
                    if(Item(i).Layout!=desired && (i<2 || Design[i]!=Element.Defaults[i]))_repair=true;
                }
                if (!Project(Design)) { Abort(); return; }
                _selected = 0;
                _tools = true;
                _down = true;
                _undo.Clear();
                _redo.Clear();
                ResetInput();
                _backup = _store.HasBackup;
                _keys = KeyInput.Listen(OnKey, KeyListenFlags.Mouse);
                _notice = null;
                if (_store.Warning != null) Notify(_store.Warning);
                else if(_repair)Notify("Book restored. Apply to sync geometry.");
                SyncPreview();
            }
            catch { _screen.Close(); throw; }
        }
    }

    private bool Project(Layout design,bool publishing=false)
    {
        if (_edit is not { IsActive: true } lease) return false;
        for (int i = 0; i < Element.Count; i++)
        {
            var p = design[i].Position with { Hidden = design.Hidden(i) };
            // Unused optional slots need no entry in Kiln's shared layout.
            // Their private visibility still gates registration and drawing.
            if(publishing&&i>=2 && design[i]==Element.Defaults[i] && design.For(i)==null)p=p with {Hidden=false};
            if (!Item(i).Stage(lease, p)) return false;
        }
        return true;
    }

    private void Abort()
    {
        _screen.Close();
        Hud.Toast("The panel changed. Reopen the editor.");
    }

    private void Apply()
    {
        if (_edit is not { IsActive: true } session || _applied == null || !Project(Design,true)) { Abort(); return; }
        if (!_store.Commit(_draft.Book, _applied, session.Apply))
        {
            _screen.Close();
            Hud.Toast(_store.Warning ?? "Apply failed. Kept previous layout.");
            return;
        }
        _edit = null;
        _samples = _draft.Samples;
        _applied = _draft.Book;
        _repair=false;
        foreach(var panel in _panels)panel.Finish(true);
        _screen.Close();
        Hud.Toast("Saved layout • "+(_applied.Active??"Custom layout"));
    }

    private void Closed()
    {
        lock (_gate)
        {
            _keys?.Dispose();
            _keys = null;
            _edit?.Dispose();
            _edit = null;
            foreach(var panel in _panels)panel.Finish(false);
            _undo.Clear(); _redo.Clear();
            ResetInput();
            if (_applied != null) _draft = new(_applied, _samples);
            SyncPreview();
            if (_prefs != _savedPrefs)
            {
                if (_store.Remember(_prefs)) _savedPrefs = _prefs;
                else if (!_disposed) Hud.Toast("Editor preferences are session-only.");
            }
        }
    }

    private void Notify(string text)
    {
        _notice = text;
        _until = Environment.TickCount64 + 3800;
    }
    private void Push(EditState state)
    {
        if (_undo.Count >= 64) _undo.RemoveAt(0);
        _undo.Add(state);
        _redo.Clear();
    }
    private void Set(EditState state, bool remember = true)
    {
        if (state == _draft) return;
        if (!Project(state.Book.Current)) { Abort(); return; }
        if (remember) Push(_draft);
        _notice = null;
        _draft = state;
    }
    private void Change(Layout design, bool remember = true)
    {
        if (design != Design) Set(_draft with { Book = _draft.Book.Edit(design) }, remember);
    }
    private void Book(Library value) => Set(_draft with { Book = value });
    private void Undo(bool redo)
    {
        var from = redo ? _redo : _undo;
        if (from.Count == 0) return;
        var next = from[^1];
        from.RemoveAt(from.Count - 1);
        (redo ? _undo : _redo).Add(_draft);
        Set(next, false);
    }
    private void Use(LayoutProfile profile)
    {
        Set(new(_draft.Book.Select(profile), profile.Name == "Classic" ? false : _draft.Samples));
        if(Design.Hidden(_selected))
        {
            for(int i=0;i<Element.Count;i++)if(!Design.Hidden(i)){_selected=i;_pageStart=i/2*2;break;}
        }
        Notify("Previewing " + profile.Name);
    }

    internal void SetMaster(bool enabled)
    {
        lock (_gate) { _master = enabled; SyncPreview(); }
    }
    private void SyncPreview()
    {
        bool active = false;
        if(!_disposed && !_muted && _edit==null && _master && _applied?.Current is {} d && (_samples || d.Live))
        {
            for(int i=0;i<Element.Count;i++)if(!d.Hidden(i))active=true;
            if(active)
                for(int i=0;i<Element.Count;i++)if((i<2||!d.Hidden(i))&&Item(i).Handle==null&&!Item(i).Register()){active=false;break;}
        }
        _feed?.Set(active?_applied!.Current:null);
        _eligibleItems=active&&(Demand.Visible(_applied!.Current)&(Demand.Gear|Demand.Bit(Slot.Arrows)|Demand.Bit(Slot.Spell)|Demand.Bit(Slot.Receipts)))!=0;
        if(!_eligibleItems)_icons.Reset();
        if(!active){Array.Clear(_motions);RestoreNative();}
        if (active != _listening)
        {
            if (active) Ui.Frame += Samples;
            else Ui.Frame -= Samples;
            _listening = active;
        }
        for(int i=0;i<Element.Count;i++)
        {
            var panel=Item(i);
            if(panel.Handle is {} handle)handle.Visible=active && !_applied!.Current.Hidden(i);
            if(_edit==null&&(!active||i>=2&&_applied!.Current.Hidden(i)))panel.Release();
        }
    }
    private readonly ItemArt _icons=new();
    internal void DrawItems(RenderFrameEvent frame)
    {
        if(_listening&&_eligibleItems)_icons.Render(frame);
    }
    private volatile bool _eligibleItems;
    internal UiImage? OverheadArt()=>_listening&&_applied?.Current.Theme.Name is "Embervale" or "Embervale RPG" or "Embervale Minimal"?_art.Loaded:null;
    private void Samples(UiDraw ui)
    {
        if(_applied?.Current is not {} view)return;
        var screen=Ui.Screens.Current;
        bool available=_listening&&!ui.Capturing&&!Ui.MenuOpen&&!Hud.IsArranging;
        bool show=available&&screen.Kind==ScreenKind.InGame;
        _feed?.Loot(available&&screen.Hud is HudScreen.ReadOnlyLootChest or HudScreen.StorageChest);
        _feed?.Show(show);
        if(!view.Hidden((int)Slot.Storage)||!view.Hidden((int)Slot.Station))
        {
            _feed?.OpenPanel(available?screen:default,view);
        }
        if(!show||screen.PopupOpen){RestoreNative();return;}
        UiRect? notice=Notice(ui,GameHudPart.Notifications),loot=Notice(ui,GameHudPart.Loot);
        if(_eligibleItems)_icons.Begin();
        ulong drawn=0;
        ulong rendering=_feed?.Rendering??0;
        while(rendering!=0)
        {
            int i=BitOperations.TrailingZeroCount(rendering);
            rendering&=rendering-1;
            if(view.Hidden(i)||Item(i).Handle is not {IsVisible:true})continue;
            var rect=Item(i).Rect;
            if(notice is {} n&&Overlap(rect,n)||loot is {} l&&Overlap(rect,l))continue;
            Card(ui,view,i,false,false);drawn|=1UL<<i;
        }
        if(_eligibleItems)_icons.Publish();
        Coexist(view,drawn,Environment.TickCount64);
    }
    internal void WorldChanged()
    {
        _revealAllowed=false;
        RestoreNative();_feed?.Reset();
        if (_screen.IsOpen) _screen.Close();
    }
    internal static bool InvalidContext(uint opened, uint current, ScreenKind from, ScreenKind to) =>
        opened != current || to is ScreenKind.Loading or ScreenKind.Cinematic or ScreenKind.Credits ||
        (from != ScreenKind.None && to != from);

    private void Draw(UiDraw ui)
    {
        lock (_gate)
        {
            if (!_screen.IsOpen || _disposed) return;
            if (_edit is not { IsActive: true } edit || !Array.TrueForAll(_panels,p=>p.Handle is {Available:true}) ||
               InvalidContext(_world, Client.ClientWorldSession, _origin, Ui.Screens.Current.Kind) || Ui.MenuOpen)
            {
                _screen.Close();
                return;
            }
            if (ui.Width <= 0 || ui.Height <= 0) return;
            try
            {
#if HUD_LAB
                using var paint=new HudDiagnostics.Section(ref HudDiagnostics.Editor);
#endif
                var mouse = ui.Pointer;
                var held = ui.ButtonHeld();
                ReadPad(ui, ref mouse, ref held);
                if (!_screen.IsOpen) return;
                bool press = held && !_down;
                _down = held;
                Process(ui, edit, mouse, press, held);
            }
            catch { _screen.Close(); throw; }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _screen.Close();
            Closed();
            _screen.Opened -= Begin;
            _screen.Closed -= Closed;
            _toggle?.Dispose();_reveal?.Dispose();
            _main?.Dispose(); _pause?.Dispose();
            _screen.Dispose();
            RestoreNative();_art.Dispose();
            _glass.Dispose();
        }
    }
}
