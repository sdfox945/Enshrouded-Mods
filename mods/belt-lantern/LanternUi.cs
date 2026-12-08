using Kiln;

namespace BeltLantern;

public sealed partial class BeltLanternMod
{
    private const float SlotPanelWidth = 152;
    private const float DockClearance = 132; // One row, title, dock gap, and room for the inventory's footer.
    private long _checkDockAfter;
    private InventoryPanelSide? _dockSide;

    private void RegisterLanternUi()
    {
        if (!Ui.Available)
            return;

        _lanternWindow = Ui.Window("Lantern slot", DrawLanternSlot, new UiWindowOptions
        {
            StartOpen = false,
            Width = SlotPanelWidth,
            AutoResize = true,
        });
        KeyBindings.Register(ModId + ".slot", "Alt+L", () =>
        {
            if (Client.InGame && CanReachServer)
                _lanternWindow.Toggle();
        }, "Open the Lantern slot");
        KeyBindings.Register(ModId + ".toggle", "L", () =>
        {
            if (Client.InGame && CanReachServer && Ui.Screens.Current.Kind == ScreenKind.InGame)
                Request(GearAction.Toggle);
        }, "Toggle the equipped Belt Lantern", "Belt Lantern");

        if (Capabilities.Is(Ui.Inventory.PanelCapability))
        {
            _panel = DockPanel(InventoryPanelSide.Below);
            _leftPanel = DockPanel(InventoryPanelSide.Left);
        }
    }

    private IDisposable DockPanel(InventoryPanelSide side) =>
        Ui.Inventory.AddPanel(UiText.Of(("en", "Lantern")), (ui, _) => DrawLanternSlot(ui),
            new InventoryPanelOptions
            {
                Screens = InventoryScreens.Backpack,
                Style = UiStyle.Game,
                Side = side,
                Width = SlotPanelWidth,
                When = screen => DockSide(screen) == side,
            });

    private bool CanReachServer => Client.IsHosting || _channel?.ReachesServer == true;

    // Kiln 0.2.46 exposes the game scale and item cell through its game-look widget API.
#pragma warning disable KILNX033
    private InventoryPanelSide? DockSide(InventoryScreen screen)
    {
        if (!Client.InGame || !CanReachServer || _lanternWindow?.Open == true ||
            Ui.Screens.Current.PopupOpen || !Capabilities.Is(Ui.Values.SlotsCapability))
            return null;

        var now = Environment.TickCount64;
        if (now < _checkDockAfter)
            return _dockSide;

        _checkDockAfter = now + 80;
        _dockSide = null;
        if (Ui.Values.Slots() is not { Ok: true, Snapshot: { } frame } ||
            frame.Screen.Hud != screen.Hud || frame.PixelsPerUnit <= 0 || (frame.TransformFlags & 8) == 0)
            return null;

        // Work from game UI units with the same viewport mapping as Inventory.AddPanel.
        // Only choose a side Kiln can fit without clamping or docking on the inspector's side.
        var bottom = 0f;
        var left = float.PositiveInfinity;
        var top = float.PositiveInfinity;
        var playerTop = float.PositiveInfinity;
        foreach (var slot in frame.Slots)
        {
            if (slot.OuterUi is { } rect)
            {
                bottom = Math.Max(bottom, rect.Y + rect.Height);
                left = Math.Min(left, rect.X);
                top = Math.Min(top, rect.Y);
                if (!frame.LocalPlayer.IsNone && slot.Holder == frame.LocalPlayer)
                    playerTop = Math.Min(playerTop, rect.Y);
            }
        }
        var viewport = frame.ViewportPixels;
        var scale = UiGameLook.Scale.Scale;
        var pixels = frame.PixelsPerUnit;
        if (FitsBelow(viewport.Height, bottom * pixels, scale))
            _dockSide = InventoryPanelSide.Below;
        else if (float.IsFinite(left) && left * pixels >= (SlotPanelWidth + 24) * scale &&
            (float.IsFinite(playerTop) ? playerTop : top) * pixels + DockClearance * scale <= viewport.Height)
            _dockSide = InventoryPanelSide.Left;
        return _dockSide;
    }

    internal static bool FitsBelow(float viewportHeight, float slotBottom, float scale) =>
        viewportHeight > 0 && slotBottom > 0 && scale > 0 && slotBottom + DockClearance * scale <= viewportHeight;

    private void DrawLanternSlot(UiDraw ui)
    {
        var player = Client.LocalPlayer;
        if (!Client.InGame || player.IsNone || !CanReachServer)
        {
            _lanternWindow?.Hide();
            return;
        }

        var entry = Array.Find(Volatile.Read(ref _clientEntries), entry => entry.Player == player);
        var tier = TierOf(entry.Item);
        if (tier is null && PlayerStorage.Client.Available)
            tier = TierOf(PlayerStorage.Client.Rows(FullStorageKey).FirstOrDefault(row => row.Count == 1).Item);
        var equipped = tier is not null;
        if (ui.ItemSlotTile("lantern", tier is null ? null : Ui.ItemImage(tier.Item)))
            Request(equipped ? GearAction.Remove : GearAction.Equip);
        ui.Tooltip(tier is null ? "Equip the highest-tier lantern in your backpack" : $"Return {tier.Name} to backpack");
        ui.SameLine();
        if (equipped)
        {
            if (ui.Button(entry.Lit ? "Off" : "On"))
                Request(entry.Lit ? GearAction.Extinguish : GearAction.Light);
            ui.Tooltip(entry.Lit ? "Extinguish lantern" : "Light lantern");
        }
        else
        {
            ui.TextDisabled("Empty");
        }
    }
#pragma warning restore KILNX033
}
