using System.Numerics;
using Kiln;

namespace EmbervaleReforged;

#pragma warning disable KILNX033 // Game-look key claims and controller navigation.
public sealed partial class EmbervaleReforgedMod
{
    private UiScreen? _benchScreen;
    private UiTheme? _benchTheme;
    private readonly BenchState _bench = new();
    private readonly BenchDrawing _layout = new();
    private readonly GameBenchCanvas _canvas = new();
    private readonly record struct BenchMessage<T>(uint World,NetPeer? Peer,T Value)
    {
        public bool Current => World==Client.ClientWorldSession && Client.InGame &&
            (Peer==null ? Client.IsHosting : ReferenceEquals(Peer,Network.Server));
    }
    private readonly System.Collections.Concurrent.ConcurrentQueue<BenchMessage<ForgeView>> _incoming = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<BenchMessage<GemOrderProgress>> _incomingProgress=new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<BenchMessage<ForgeRefreshing>> _incomingRefreshing=new();
    private long _recoverAfter;
    private readonly GemReadoutCache _gemReadouts=new();
    private KeyListener? _keys, _wheelListener;
    private readonly BenchRepeat _repeat = new();
    private volatile bool _wheelActive;
    private volatile bool _benchOpen;
    private int _wheel, _padIndex, _focusLost;
    private bool _padMode, _focusVisible, _suppress, _mouseHeld, _stickReady;
    private PadButtons _heldButtons;
    private Vector2? _pointer;
    private long _refreshAfter;
    private uint _benchWorld;

    private void RegisterForgeWindow()
    {
        _benchTheme = Ui.Themes.Define("ember-bench", new UiThemeSpec
        {
            Background = 0, Rounding = 0,
            Colors = { [UiColorSlot.WindowBg] = new Color(0,0,0,0), [UiColorSlot.Border] = new Color(0,0,0,0) },
            Vars = { [UiStyleVar.WindowPadding] = (0,0) }
        });
#pragma warning disable KILN150 // The screen draws its own proportional frame in viewport pixels.
        _benchScreen = Ui.Screen("Ember Crucible · Gear Bench", DrawGearBench, new UiScreenOptions
        {
            Theme = _benchTheme, FullScreen = true, DimBackground = true, TitleBar = false,
            CloseButton = false, CloseOnEscape = false,
        });
#pragma warning restore KILN150
        _benchScreen.Closed += BenchClosed;
        _keys = KeyInput.Listen(OwnBenchInput, KeyListenFlags.Own | KeyListenFlags.Pad);
        // Wheel pulses have no release, so Kiln never offers them to an owning listener.
        _wheelListener = KeyInput.Listen(key =>
        {
            if (!_wheelActive || !key.Down || key.VirtualKey is not (0x100 or 0x101)) return false;
            // Repeat marks a partial notch. Kiln accumulates those and then delivers the whole step.
            if (!key.Repeat) Interlocked.Add(ref _wheel,key.VirtualKey==0x100 ? 1 : -1);
            return true;
        }, KeyListenFlags.Mouse);
        Ui.Frame += BenchFrame;
    }

    private bool OwnBenchInput(KeyPress key)
    {
        if (!_benchOpen) return false;
        if (key.Ended is KeyOwnEnd.Focus or KeyOwnEnd.Lost or KeyOwnEnd.World)
        {
            Interlocked.Exchange(ref _focusLost, 1);
            return false;
        }
        if (!key.Down || key.TextInput) return false;
        if (key.IsPad)
        {
            Volatile.Write(ref _padIndex, key.Controller);
            return true;
        }
        return key.VirtualKey is 0x45 or 0x51 or 0x46 or 0x20 or >= 0x30 and <= 0x39;
    }

    private void BenchClosed()
    {
        var closing=Interlocked.Exchange(ref _localForgeVisit,null);
        if (_benchOpen && _bench.View.Token!=Guid.Empty && _benchWorld==Client.ClientWorldSession && Client.InGame)
            SendBenchRequest(new(_bench.View.Token,0,ForgeAction.Close,0,_bench.View.Visit),closing);
        _wheelActive = false;
        _layout.Scroll.Release();
        _repeat.Reset();
        _benchOpen = false;
        _benchWorld = 0;
        _keys?.Disown();
        Interlocked.Exchange(ref _wheel, 0);
        _pointer = null;
        _bench.CancelReview();
    }

    private void DisposeGearBench()
    {
        if (_benchScreen == null) return;
        Ui.Frame -= BenchFrame;
        _benchOpen = false;
        BenchClosed();
        _benchScreen.Closed -= BenchClosed;
        _benchScreen.Dispose();
        _wheelListener?.Dispose();
        _keys?.Dispose();
        _benchTheme?.Dispose();
    }

    private void ReceiveForgeView(ForgeView view,NetPeer? peer=null) => ReceiveBench(_incoming,view,peer);

    private void ReceiveBench<T>(System.Collections.Concurrent.ConcurrentQueue<BenchMessage<T>> queue,T value,NetPeer? peer)
    {
        if (!Client.Available || !Client.IsClient) return;
        var message=new BenchMessage<T>(Client.ClientWorldSession,peer,value);
        if (message.Current) queue.Enqueue(message);
    }

    private void BenchFrame(UiDraw ui)
    {
        if (_benchWorld != 0 && (!Client.InGame || _benchWorld != Client.ClientWorldSession))
            _benchScreen?.Close();
        // A refresh can arrive in the same frame as its preceding quote. Preserve the token chain.
        while (_incoming.TryDequeue(out var message))
        {
            if (!message.Current) continue;
            var view=message.Value;
            bool lockInput=view.Open;
            bool hadPurchase=_bench.Waiting;
            if (!Client.InGame || (!view.Open && !_benchOpen) || !_bench.Accept(view)) continue;
            if (view.Token==Guid.Empty)
            {
                _benchScreen?.Close();
                if (hadPurchase && view.Status.Length>0 && Hud.Available) Hud.Toast(view.Status,ToastKind.Warning,6);
                continue;
            }
            if (_bench.Feedback is { } action) PlaySuccess(action);
            _refreshAfter = Environment.TickCount64 + 4000;
            if (view.Open)
            {
                _benchWorld = Client.ClientWorldSession;
                _localForgeVisit = new(_benchWorld,view.Visit);
                _benchOpen = true;
                _benchScreen?.Open();
                _focusVisible = _padMode;
            }
            _suppress |= lockInput;
        }
        while (_incomingProgress.TryDequeue(out var progress))
            if (progress.Current) _bench.UpdateProgress(progress.Value);
        while (_incomingRefreshing.TryDequeue(out var phase))
            if (phase.Current) _bench.BeginRefresh(phase.Value);
        // Keep the visit alive while reading, reviewing, or switching application focus.
        long now = Environment.TickCount64;
        if (_benchOpen && _bench.TimedOut(now) && now>=_recoverAfter)
        {
            _recoverAfter=now+4000;
            SendBenchRequest(new(_bench.View.Token,0,ForgeAction.Recover,0,_bench.View.Visit));
        }
        if (_benchOpen && !_bench.Waiting && now>=_refreshAfter)
        {
            _refreshAfter=now+4000;
            SendBenchRequest(new(_bench.View.Token,0,ForgeAction.Refresh,0,_bench.View.Visit));
        }
    }

    private void PlaySuccess(ForgeAction action)
    {
        try
        {
            // Game UI bus, built-in cues from client data 1326332. No sound files are distributed.
            var cue = action is ForgeAction.Rarity or ForgeAction.Enhance or ForgeAction.Improve ? "54689a2d-bca7-4714-849e-a7d764b6aac3"  // sfx_ui_upgrade_05
                                                : "56028234-761a-4d11-a46f-1a52ddfdfd73"; // sfx_ui_crafting_success
            if (Client.IsClient && !Client.IsDedicatedServer && Sound.Available) Sound.Play2D(SoundId.Of(cue),1,SoundScene.Ui);
        }
        catch (Exception ex) { Log.Warn($"Crucible success sound unavailable. {ex.Message}"); }
    }

    private void DrawGearBench(UiDraw ui)
    {
        if (ui.Width < 1 || ui.Height < 1) return;
        long now = Environment.TickCount64;
        _bench.Preferences(_purchasePreferences);
        if (Interlocked.Exchange(ref _sendFailed,null) is { } failed &&
            failed.Visit==_bench.View.Visit && failed.Token==_bench.View.Token)
            _bench.Failure("The host did not receive the request.");
        var port = BenchPort.Fit(ui.Width, ui.Height, _benchScale);
        var pad = PadInput.Available ? PadInput.Read(Volatile.Read(ref _padIndex)) : default;
        var held = pad.Connected ? pad.Buttons : PadButtons.None;
        var edge = held & ~_heldButtons;
        _heldButtons = held;
        var stick = pad.Connected ? new Vector2(pad.LeftStick.X, -pad.LeftStick.Y) : Vector2.Zero;
        if (stick.LengthSquared() < .09f) _stickReady = true;
        if (_stickReady && Math.Abs(stick.X)>.66f && Math.Abs(stick.X)>Math.Abs(stick.Y))
        {
            edge |= stick.X<0 ? PadButtons.Left : PadButtons.Right;
            _stickReady=false;
        }
        bool Key(UiKey key,bool repeat=false) => ui.KeyPressed(key,repeat,claim:true);
        bool left = ui.ButtonHeld();
        bool click = left && !_mouseHeld;
        _mouseHeld = left;
        var mouse = ui.Pointer;
        bool moved = mouse is { } at && _pointer is { } before && Vector2.DistanceSquared(at,before) > 1;
        _pointer = mouse;
        int wheel = Interlocked.Exchange(ref _wheel, 0);
        int digital = held.HasFlag(PadButtons.Up) ? -1 : held.HasFlag(PadButtons.Down) ? 1 : 0;
        bool list = _bench.Focus.Command is BenchCommand.Item or BenchCommand.Tier && !_bench.Reviewing;
        int padMove = _repeat.Vertical(digital,Math.Abs(stick.Y)>Math.Abs(stick.X) ? stick.Y : 0,now,list);
        bool mouseAction = moved || click || wheel!=0;
        if (mouseAction)
        {
            if (_padMode) _repeat.Reset();
            _padMode=false;
            _focusVisible=false;
            padMove=0;
        }
        if (padMove!=0) { _padMode=true; _focusVisible=true; }
        if (edge != 0) { _padMode = true; _focusVisible = true; }
        bool enter = Key(UiKey.Enter);
        bool back = Key(UiKey.Escape) || (edge & (PadButtons.B | PadButtons.Back)) != 0;
        bool active = ui.Capturing && !ui.MenuOpen && Ui.OpenScreens.LastOrDefault() == _benchScreen;
        _wheelActive = active;
        if (Interlocked.Exchange(ref _focusLost, 0) != 0 || !active)
        {
            _suppress = true;
            _repeat.Reset();
            _layout.Scroll.Release();
            if (_bench.Reviewing) _bench.CancelReview();
        }
        bool consumedBack=!_suppress && back;
        bool closeFromBack=consumedBack && !_bench.DismissSecondary();

        var cursor = mouse is { } point && !_focusVisible
            ? (point - new Vector2(port.X, port.Y)) / port.Unit : new Vector2(-1,-1);
        _canvas.Begin(ui, port);
        _layout.Draw(_canvas,port,_bench,cursor.X,cursor.Y,_focusVisible,_padMode,now,gemDetails:GemDetails);
        if (consumedBack)
        {
            if (closeFromBack) _benchScreen?.Close();
            return;
        }
        if (_suppress)
        {
            if (active && !left && held == PadButtons.None && !enter && !back && stick.LengthSquared() < .09f)
                _suppress = false;
            return;
        }
        if (wheel!=0 && !_bench.Reviewing && !_bench.Waiting && _bench.GemStatScrollLimit>0 &&
            _layout.GemInfoArea.Contains(cursor.X,cursor.Y))
        {
            _bench.ScrollGemStats(-wheel);
            return;
        }
        if (_layout.Scroll.Handle(_bench,cursor.X,cursor.Y,wheel,left,click)) return;
        if (click && _layout.Hover.Command == BenchCommand.Close) { _benchScreen?.Close(); return; }
        if (_bench.Waiting || _bench.View.Token == Guid.Empty) return;

        int dx = Key(UiKey.Left) || edge.HasFlag(PadButtons.Left) ? -1 :
                 Key(UiKey.Right) || edge.HasFlag(PadButtons.Right) ? 1 : 0;
        int keyboard = Key(UiKey.Up,list) ? -1 : Key(UiKey.Down,list) ? 1 : 0;
        int dy = keyboard!=0 ? keyboard : padMove;
        bool details = Key(UiKey.Tab) || edge.HasFlag(PadButtons.RightStick);
        int operation = Key(UiKey.Q) ? -1 : Key(UiKey.E) || edge.HasFlag(PadButtons.X) ? 1 : 0;
        bool toggle = operation!=0;
        bool filter = Key(UiKey.F) || edge.HasFlag(PadButtons.Y);
        bool show = edge.HasFlag(PadButtons.LeftStick) || filter && ui.HeldMods.HasFlag(KeyMods.Shift);
        int cycle = Key(UiKey.PageUp) || edge.HasFlag(PadButtons.LB) ? -1 :
                    Key(UiKey.PageDown) || edge.HasFlag(PadButtons.RB) ? 1 : 0;
        bool first = Key(UiKey.Home), last = Key(UiKey.End);
        if (show || details || enter || dx != 0 || dy != 0 || cycle != 0 || toggle || filter || first || last)
        {
            _focusVisible = true;
            if (edge==0 && (padMove==0 || keyboard!=0))
            {
                if (_padMode) _repeat.Reset();
                _padMode=false;
            }
        }
        if (details) { _bench.Inspect(1); return; }
        if (dx != 0 || dy != 0)
        {
            _bench.Move(dx,Math.Sign(dy));
            for (int i=1;dx==0 && i<Math.Abs(dy);i++) _bench.Move(0,Math.Sign(dy));
            return;
        }
        BenchControl action = default;
        if (click) action = _layout.Hover;
        else if (enter || edge.HasFlag(PadButtons.A)) action = _bench.Focus;
        else if (cycle != 0) action = new(BenchCommand.Category, ((int)_bench.Group + cycle + 6) % 6);
        else if (toggle)
        {
            var tabs=BenchState.Tabs;
            action=new(tabs[(_bench.Tab+operation+tabs.Length)%tabs.Length]);
        }
        else if (show) action=new(BenchCommand.Show);
        else if (filter) action = new(BenchCommand.Filter);
        else if (first || last) action = new(first ? BenchCommand.First : BenchCommand.Last);
        if (action.Command == BenchCommand.None) return;
        bool lt = pad.LeftTrigger > .25f, rt = pad.RightTrigger > .25f;
        int amount = ui.HeldMods.HasFlag(KeyMods.Ctrl) || lt && rt ? 100 :
            ui.HeldMods.HasFlag(KeyMods.Shift) || lt || rt ? 10 : 1;
        if ((action.Command==BenchCommand.InventoryOnly ||
            action.Command==BenchCommand.Context && _bench.Item==null &&
            _bench.EmptyGuide.Command==BenchCommand.InventoryOnly) && _bench.GemPage && !_bench.Reviewing)
        {
            Client.Post(()=>SavePurchasePreferences(p=>p with { InventoryOnly=!p.InventoryOnly }));
            return;
        }
        // Pointer down and A already use edges. Enter is claimed with repetition disabled.
        // The same activation is dispatched once against the controls drawn this frame.
        if (_bench.Activate(action,amount,now) is { } request) SendBenchRequest(request);
    }

    private GemReadout? GemDetails(uint type)
    {
        if (type==0 || !Client.InGame) return null;
        var world=Client.ClientWorldSession;
        string? language=Content.TextLanguage;
        var (cached,refresh)=_gemReadouts.Get(type,world,language,Environment.TickCount64);
        if (refresh is not { } ticket) return cached;
        Client.Post(()=>
        {
            if (!Client.InGame || Client.ClientWorldSession!=world || Content.TextLanguage!=language) return;
            var item=new ItemId(type);
            // These services become ready independently. Keep live statistic rows
            // even while the gem catalog or localized description is unavailable.
            var definition=Capabilities.Is("gems.read") ? ReadGemMetadata(()=>Gems.Get(item)) : null;
            var registry=ReadGemMetadata(()=>Items.Get(item));
            var native=ReadGemMetadata(()=>Items.Description(item));
            var stock=GemStatistics.Stock.GetValueOrDefault(type);
            Guid program=Guid.Empty;
            GemStatRow[] rows=[];
            if (Capabilities.Is("kiln.gamedata"))
            {
                var data=ReadGemMetadata(()=>Content.ItemData.Get(type));
                if (data!=null)
                {
                    program=ReadGemMetadata(()=>data.Get("equipment.program").Guid);
                    rows=ReadGemMetadata(()=>GemStatistics.ReadRows(data.GetJson("uiValues"),
                        tag=>ReadGemMetadata(()=>Content.TextIn(tag,language)),stock))??[];
                }
            }
            var culture=System.Globalization.CultureInfo.InvariantCulture;
            if (language!=null)
            {
                try { culture=System.Globalization.CultureInfo.GetCultureInfo(language); }
                catch (System.Globalization.CultureNotFoundException) { }
            }
            var proof=new GemEvidence(definition!=null,definition?.Program??Guid.Empty,definition?.FromMod??false,
                registry?.Guid??Guid.Empty,registry==null ? null : registry.Category==ItemCategory.WeaponGem,program);
            var resolved=GemDescriptionResolver.Resolve(type,proof,native,rows,definition?.Rarity??registry?.Rarity,culture);
            if (_gemReadouts.Complete(ticket,resolved,Environment.TickCount64))
            {
                var displayed=_bench.Item;
                int level=displayed?.Gem==type ? displayed.GemLevel :
                    _bench.View.Workshop?.Gems.FirstOrDefault(g=>g.Key.Type==type)?.Level??0;
                var dynamicText=level>0 && resolved.Source==GemTextSource.Stock &&
                    GemEffects.Dynamic(type,GemStatistics.Resolve(type,rows,level,_bench.View.GemCreep,culture))!=null;
                Log.Debug($"Gem {type} description: identity {resolved.Identity}, catalog {(definition==null ? "missing" : "available")}, program {(proof.Program==Guid.Empty ? "unknown" : "available")}, text {(resolved.RejectedText ? "placeholder rejected" : string.IsNullOrWhiteSpace(native) ? "missing" : "present")}, source {resolved.Source}, dynamic {dynamicText}.");
            }
        });
        return cached;
    }

    private static T? ReadGemMetadata<T>(Func<T> read)
    {
        try { return read(); }
        catch (Exception error) when (error is KilnUnavailableException or InvalidOperationException or KeyNotFoundException or ArgumentException)
        { return default; }
    }

}
#pragma warning restore KILNX033
