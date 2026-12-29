using System.Numerics;
using Kiln;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    private const float SlotPanelWidth = 160;
    private const float BackpackPanelWidth = 124;
    private const float DockClearance = 168;
    private UiWindow? _backpackSlot;
    private KeyBinding? _lanternKey;
    private readonly LanternGesture _lanternGesture = new();
    private uint _gestureSession;
    private KeyChord _gestureKey;
    private IDisposable? _slotClicks;
    private readonly record struct GridBounds(float Left, float Top, float Bottom)
    {
        // Highlight borders change the measured edges by a pixel or two.
        internal bool Near(GridBounds other) => Math.Abs(Left - other.Left) <= 3 &&
            Math.Abs(Top - other.Top) <= 3 && Math.Abs(Bottom - other.Bottom) <= 3;
    }
    private GridBounds _grid;
    private (GridBounds Grid, Vector2 Size, float Scale)? _dock;
    private ulong _dockFrame;
    private VisibleSlotsSnapshot? _backpackFrame;
    private bool _pointerWasDown;
    private bool _slotPressed;
    private bool _lightPressed;
    private Vector2? _pointerPress;
    private sealed record BackpackDrag(SlotId Source, ItemId Item, Vector2 Press);
    private BackpackDrag? _drag;

#pragma warning disable KILNX033
    private void RegisterLanternUi()
    {
        if (!Ui.Available)
            return;

        _lanternWindow = Ui.Window("Lantern slot", DrawLanternSlot, new UiWindowOptions
        {
            StartOpen = false,
            Width = SlotPanelWidth,
            AutoResize = true,
            Backdrop = false,
            ClassicLook = false,
        });
        KeyBindings.Register(ModId + ".slot", "Alt+L", () =>
        {
            if (!NativeClient && Client.InGame && CanReachServer && !Ui.MenuOpen && IsBackpackTab(Ui.Screens.Current))
                _lanternWindow.Toggle();
        }, "Toggle the Lantern window in Backpack");
        _lanternKey = KeyBindings.Register(ModId + ".toggle", "L", PressLanternKey,
            "Tap to toggle light, hold to place or recall", "Embervale Lanterns");
        _lanternKey.OnRelease = ReleaseLanternKey;
        Ui.Frame += UpdateLanternGesture;

        if (Capabilities.Is(Ui.Values.SlotsCapability))
        {
            // A normal inventory panel repositions from the current slot bounds,
            // which can include the cursor's dragged item. Verify the dock after
            // auto-sizing, but leave it still during the game's drag gesture.
            _backpackSlot = Ui.Window("Lantern", ui => DrawLanternSlot(ui, backpack: true), new UiWindowOptions
            {
                StartOpen = false,
                Interactive = false,
                AutoResize = true,
                Width = BackpackPanelWidth,
                TitleBar = false,
                Style = UiStyle.Game,
                Backdrop = false,
                ClassicLook = false,
            });
            Ui.Frame += PlaceBackpackSlot;
            if (Capabilities.Is(Ui.Inventory.ClickCapability))
                _slotClicks = Ui.Inventory.OnClick(new SlotClickOptions { Take = false }, ObserveBackpackPress);
        }
    }

    private void UnregisterLanternUi()
    {
        if (_lanternKey is not null)
        {
            Ui.Frame -= UpdateLanternGesture;
            _lanternKey.Dispose();
            _lanternGesture.Cancel();
        }
        if (_backpackSlot is not null)
            Ui.Frame -= PlaceBackpackSlot;
        _slotClicks?.Dispose();
        _backpackSlot?.Dispose();
        _lanternWindow?.Dispose();
    }

    private bool CanReachServer => Client.IsHosting || _channel?.ReachesServer == true;

    private bool LanternKeyInGameplay => Client.InGame && CanReachServer && !Ui.MenuOpen &&
        _lanternWindow?.Open != true && _fitWindow?.Open != true && _positionKey?.IsDown!=true &&
        Ui.Screens.Current is { Kind: ScreenKind.InGame, PopupOpen: false };

    private bool SameLanternGesture => _lanternKey is { } key && key.Key == _gestureKey &&
        _gestureSession == Client.ClientWorldSession && LanternKeyInGameplay;

    private void PressLanternKey()
    {
        if (_lanternKey is not { } binding || !LanternKeyInGameplay)
            return;
        // A wheel binding emits a press without a hold or release.
        if (!binding.IsDown)
        {
            _lanternGesture.Cancel();
            Request(GearAction.Toggle);
            return;
        }
        if (!SameLanternGesture)
            _lanternGesture.Cancel();
        _gestureSession = Client.ClientWorldSession;
        _gestureKey = binding.Key;
        _lanternGesture.Press(Environment.TickCount64);
    }

    private void ReleaseLanternKey()
    {
        if (!SameLanternGesture)
            _lanternGesture.Cancel();
        else if (_lanternGesture.Release(Environment.TickCount64) is { } action)
            Request(action);
    }



    private void UpdateLanternGesture(UiDraw ui)
    {

        if (!SameLanternGesture)
            _lanternGesture.Cancel();
        else if (_lanternKey!.IsDown && _lanternGesture.Held(Environment.TickCount64) is { } action)
            Request(action);
    }

    private void ObserveBackpackPress(SlotClick click)
    {
        if (NativeClient) return;
        Volatile.Write(ref _drag, null);
        if (!IsBackpackTab(click.Screen) || TierOf(click.Item) is null ||
            click.Holder != Client.LocalPlayer || click.Pointer is not { } press ||
            click.Slot.InventoryPage.IsNone || click.Slot.SlotIndex >= 8)
            return;
        Volatile.Write(ref _drag, new BackpackDrag(SlotId.Of(click.Slot.InventoryPage, click.Slot.SlotIndex), click.Item, press));
    }

    private static bool IsBackpackTab(GameScreen screen) => screen is
        { State: GameUiState.Play, Kind: ScreenKind.Inventory, Hud: HudScreen.Backpack, Crafting: null, PopupOpen: false };

    private static bool HasBackpackGrid(GameScreen screen, VisibleSlotsSnapshot frame, EntityId player) =>
        TryGrid(screen, frame, player, out _);

    private struct SlotRow
    {
        public float Y, Width, Left, Last, Bottom;
        public int Cells;
    }

    private static bool TryGrid(GameScreen screen, VisibleSlotsSnapshot frame, EntityId player, out GridBounds bounds)
    {
        bounds = default;
        if (!IsBackpackTab(screen) || !IsBackpackTab(frame.Screen) ||
            player.IsNone || frame.LocalPlayer != player || frame.PixelsPerUnit <= 0 ||
            (frame.TransformFlags & 8) == 0 ||
            (screen.Frame > frame.Frame && screen.Frame - frame.Frame > 1))
            return false;

        // Character can reuse the Backpack HUD id and draw many player-owned
        // equipment cells. Only use actual rows of the inventory for docking.
        Span<SlotRow> rows = stackalloc SlotRow[64];
        int count = 0;
        var vp = frame.ViewportPixels;
        float scale = frame.PixelsPerUnit;
        foreach (var slot in frame.Slots)
        {
            if (slot.Holder != player || slot.InventoryPage.IsNone)
                continue;
            var rect = slot.OuterPixels;
            if (rect is null && slot.OuterUi is { } u)
                rect = new UiRect(vp.X + u.X * scale, vp.Y + u.Y * scale, u.Width * scale, u.Height * scale);
            if (rect is not { Width: > 0, Height: > 0 } r)
                continue;
            int n = 0;
            while (n < count && (Math.Abs(rows[n].Y - r.Y) > r.Height * .15f ||
                Math.Abs(rows[n].Width - r.Width) > r.Width * .15f))
                n++;
            if (n == rows.Length)
                continue;
            if (n == count)
            {
                rows[count++] = new SlotRow { Y = r.Y, Width = r.Width, Left = r.X, Last = r.X,
                    Cells = 1, Bottom = r.Y + r.Height };
                continue;
            }
            ref var row = ref rows[n];
            if (Math.Abs(r.X - row.Last) < .65f * row.Width)
                continue;
            row.Last = r.X;
            row.Left = Math.Min(row.Left, r.X);
            row.Bottom = Math.Max(row.Bottom, r.Y + r.Height);
            row.Cells++;
        }

        // A dragged cell can leave a gap. Ignore isolated cursor and inspector draws.
        float left = float.PositiveInfinity, top = float.PositiveInfinity, bottom = 0;
        int fullRows = 0;
        foreach (var row in rows[..count])
        {
            if (row.Cells < 6)
                continue;
            fullRows++;
            left = Math.Min(left, row.Left);
            top = Math.Min(top, row.Y);
            bottom = Math.Max(bottom, row.Bottom);
        }
        if (fullRows < 2 || !float.IsFinite(left))
            return false;
        bounds = new GridBounds(MathF.Round(left), MathF.Round(top), MathF.Round(bottom));
        return true;
    }

    private VisibleSlotsSnapshot? BackpackFrame(UiDraw ui)
    {
        if (!Client.InGame || !CanReachServer || ui.MenuOpen)
            return _backpackFrame = null;
        var screen = Ui.Screens.Current;
        if (!IsBackpackTab(screen) || !Capabilities.Is(Ui.Values.SlotsCapability))
            return _backpackFrame = null;

        // Windows draw before Ui.Frame. Share the current slot copy between
        // draw and docking, but never use the cached dock position as proof of visibility.
        var player = Client.LocalPlayer;
        if (_backpackFrame is { } cached && cached.Frame == screen.Frame && cached.LocalPlayer == player &&
            (ulong)Environment.TickCount64 - cached.CaptureMs <= 1000)
            return cached;
        return _backpackFrame = Ui.Values.Slots() is { Ok: true, Snapshot: { } frame } &&
            TryGrid(screen, frame, player, out _grid) ? frame : null;
    }

    private void HideBackpackSlot()
    {
        _dock = null;
        _backpackSlot?.Hide();
        Volatile.Write(ref _drag, null);
        _pointerWasDown = _slotPressed = _lightPressed = false;
        _pointerPress = null;
    }

    private void PlaceBackpackSlot(UiDraw ui)
    {
        if (_backpackSlot is null)
            return;
        if (NativeClient || BackpackFrame(ui) is not { } frame)
        {
            _lanternWindow?.Hide();
            HideBackpackSlot();
            return;
        }
        if (_lanternWindow?.Open == true)
        {
            HideBackpackSlot();
            return;
        }

        if (ui.ButtonHeld())
            return;
        var size = new Vector2(ui.Width, ui.Height);
        var scale = UiGameLook.Scale.Scale;
        var viewport = frame.ViewportPixels;
        if (size.X <= 0 || size.Y <= 0)
            return;
        // Wait for two distinct game frames with the same geometry. Recheck
        // the bounds during tab slides even at an unchanged viewport size.
        var target = (_grid, size, scale);
        if (_dock is not { } previous || !previous.Grid.Near(_grid) || previous.Size != size || previous.Scale != scale)
        {
            HideBackpackSlot();
            _dock = target;
            _dockFrame = frame.Frame;
            return;
        }
        if (frame.Frame == _dockFrame)
            return;
        var (left, dockTop, bottom) = _grid;
        Vector2 position;
        var measured = _backpackSlot.Placement;
        var panelWidth = measured is { } last ? (last.Right - last.Left) * size.X : 0f;
        if (FitsBelow(viewport.Y + viewport.Height, bottom, scale))
            position = new(left, bottom + 16 * scale);
        else if (LeftDockX(left, viewport.X, scale, panelWidth) is { } x &&
            dockTop + DockClearance * scale <= viewport.Y + viewport.Height)
            position = new(x, dockTop);
        else
        {
            HideBackpackSlot();
            return;
        }
        // MoveTo is a one-shot request. A right pivot can use the temporary
        // width from the first auto-size pass. Pin the top left instead, then
        // reconcile with the actual rectangle after each draw until it fits.
        if (_backpackSlot.Open && measured is { } actual &&
            DockAligned(position, new Vector2(actual.Left * size.X, actual.Top * size.Y)))
            return;
        _backpackSlot.MoveTo(position.X / size.X, position.Y / size.Y, 0, 0);
        if (!_backpackSlot.Open)
            _backpackSlot.Show();
    }

    internal static bool FitsBelow(float viewportHeight, float slotBottom, float scale) =>
        viewportHeight > 0 && slotBottom > 0 && scale > 0 && slotBottom + DockClearance * scale <= viewportHeight;

    private static bool DockAligned(Vector2 target, Vector2 actual) =>
        Math.Abs(target.X - actual.X) <= 1.5f && Math.Abs(target.Y - actual.Y) <= 1.5f;

    private static float? LeftDockX(float gridLeft, float viewportLeft, float scale, float measuredWidth)
    {
        if (!float.IsFinite(gridLeft) || !float.IsFinite(scale) || scale <= 0)
            return null;
        // Ignore the tiny collapsed width before the slot tile and button draw.
        var width = float.IsFinite(measuredWidth) && measuredWidth >= 72 * scale
            ? measuredWidth : BackpackPanelWidth * scale;
        var x = gridLeft - 24 * scale - width;
        return x >= viewportLeft + 12 * scale ? x : null;
    }

    private void DrawLanternSlot(UiDraw ui) => DrawLanternSlot(ui, backpack: false);

    private void DrawLanternSlot(UiDraw ui, bool backpack)
    {
        if (NativeClient || BackpackFrame(ui) is not { } frame)
        {
            _lanternWindow?.Hide();
            HideBackpackSlot();
            return;
        }
        if (backpack && !ui.ButtonHeld() && _dock?.Grid.Near(_grid) != true)
        {
            HideBackpackSlot();
            return;
        }
        var player = frame.LocalPlayer;

        var entry = Array.Find(Volatile.Read(ref _clientEntries), entry => entry.Player == player);
        var tier = TierOf(entry.Item);
        if (tier is null && PlayerStorage.Client.Available)
            tier = TierOf(PlayerStorage.Client.Rows(FullStorageKey).FirstOrDefault(row => row.Count == 1).Item);
        var equipped = tier is not null;
        var placed = entry.Ground.HasValue;
        if (backpack || placed)
            ui.Text(placed ? "Placed" : "Lantern");
        var clickedSlot = ui.ItemSlotTile("lantern", tier is null ? null : Ui.ItemImage(tier.Item));
        var slot = ui.LastWidget;
        if (!backpack && clickedSlot && !placed)
            Request(equipped ? GearAction.Remove : GearAction.Equip);
        if (!backpack)
            ui.Tooltip(placed ? Controls(LanternBinding(),"Recall anywhere in this world.") :
                tier is null ? "Equip the highest-tier lantern in your backpack" : $"Return {tier.Name} to backpack");
        var lightAction = entry.Lit ? GearAction.Extinguish : GearAction.Light;
        UiWidgetState light = default;
        if (equipped || backpack)
        {
            // A default ActionButton is at least 170 units wide. Reserve the
            // same compact row when empty so equipping never widens the dock.
            var options = backpack ? new UiWidgetOptions { Width = 72, Compact = true, Disabled = !equipped } : default;
            var clickedLight = ui.ActionButton(entry.Lit ? "Off" : "On", options: options);
            light = ui.LastWidget;
            if (!backpack)
                ui.Tooltip(entry.Lit ? "Extinguish lantern" : "Light lantern");
            if (!backpack && clickedLight)
                Request(lightAction);
        }
        if (backpack)
            HandleBackpackPointer(ui, slot, light, equipped, placed, lightAction);
    }

    private void HandleBackpackPointer(UiDraw ui, UiWidgetState slot, UiWidgetState light, bool equipped, bool placed, GearAction lightAction)
    {
        var down = ui.ButtonHeld();
        var pointer = ui.Pointer;
        if (down && !_pointerWasDown)
        {
            _pointerPress = pointer;
            _slotPressed = pointer is { } p && Contains(slot, p);
            _lightPressed = equipped && pointer is { } q && Contains(light, q);
        }
        else if (!down && _pointerWasDown)
        {
            var drag = Interlocked.Exchange(ref _drag, null);
            if (!_slotPressed && !equipped && pointer is { } release && Contains(slot, release) &&
                drag is not null && _pointerPress is { } start &&
                Vector2.DistanceSquared(drag.Press, start) <= 64 &&
                Vector2.DistanceSquared(drag.Press, release) >= 36)
            {
                Request(GearAction.Equip, drag.Source, drag.Item);
            }
            else if (!Ui.Screens.Current.PopupOpen && pointer is { } click)
            {
                if (_slotPressed && !placed && Contains(slot, click))
                    Request(equipped ? GearAction.Remove : GearAction.Equip);
                else if (_lightPressed && equipped && Contains(light, click))
                    Request(lightAction);
            }
            _slotPressed = _lightPressed = false;
            _pointerPress = null;
        }
        _pointerWasDown = down;
    }

    private static bool Contains(UiWidgetState widget, Vector2 point) =>
        widget.Width > 0 && widget.Height > 0 && point.X >= widget.MinX && point.X <= widget.MaxX &&
        point.Y >= widget.MinY && point.Y <= widget.MaxY;
#pragma warning restore KILNX033
}
