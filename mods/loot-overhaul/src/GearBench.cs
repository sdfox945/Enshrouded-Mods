using Kiln;

namespace LootOverhaul;

#pragma warning disable KILNX033 // The level stepper uses Kiln's experimental UI kit.

public sealed partial class LootOverhaulMod
{
    private readonly UiKit _gearBenchKit = new();
    private UiWindow? _window;
    private ForgeView? _view;
    private int _selected;
    private int _target;
    private ForgeAction _action = ForgeAction.Rarity;
    private bool _confirm;
    private long _pendingUntil;
    private string _networkStatus = "";

    private void RegisterForgeWindow() => _window = Ui.Window("Ember Crucible · Gear Bench", DrawGearBench,
        new UiWindowOptions { StartOpen = false, Width = 650, Height = 458, Style = UiStyle.Game });

    private void ReceiveForgeView(ForgeView view)
    {
        if (!Client.Available || !Client.IsClient)
            return;
        Client.Post(() =>
        {
            _view = view;
            _selected = view.Selected;
            _confirm = false;
            _pendingUntil = 0;
            _networkStatus = "";
            ResetTarget();
            if (view.Open)
            {
                _action = ForgeAction.Rarity;
                _window?.Show();
            }
        });
    }

    private void ResetTarget()
    {
        _target = _view is { } view && _selected >= 0 && _selected < view.Gear.Length
            ? view.Gear[_selected].LevelCap
            : 0;
    }

    private void DrawGearBench(UiDraw ui)
    {
        if (_view is not { } view)
            return;
        if (view.Token == Guid.Empty)
        {
            ui.TextWrapped(view.Status);
            return;
        }

        ui.Text($"Character level {view.Character}    Flame Strength {view.Flame}");
        ui.Separator();
        if (ui.BeginChild("crucible-gear", 218, 345))
        {
            ui.Text("Carried gear");
            for (var index = 0; index < view.Gear.Length; index++)
            {
                var item = view.Gear[index];
                var marker = index == _selected ? "› " : "";
                if (!ui.Button($"{marker}{item.Name}\n{item.Rarity}  ·  Lv {item.Level}##crucible-{index}", 206, 42))
                    continue;
                _selected = index;
                _confirm = false;
                ResetTarget();
            }
        }
        ui.EndChild();
        ui.SameLine();
        if (ui.BeginChild("crucible-detail", 0, 345))
        {
            if (_selected >= 0 && _selected < view.Gear.Length)
                DrawSelected(ui, view, view.Gear[_selected]);
            else
                ui.TextWrapped("Your character is carrying no eligible gear.");
        }
        ui.EndChild();
    }

    private void DrawSelected(UiDraw ui, ForgeView view, ForgeGear item)
    {
        ui.TextWrapped(item.Name);
        ui.Text($"{item.Rarity}   Level {item.Level}");
        ui.Separator();
        if (ui.Button(_action == ForgeAction.Rarity ? "› Upgrade Rarity" : "Upgrade Rarity"))
            SelectAction(ForgeAction.Rarity);
        ui.SameLine();
        if (ui.Button(_action == ForgeAction.Reforge ? "› Reforge Level" : "Reforge Level"))
            SelectAction(ForgeAction.Reforge);
        ui.Separator();

        if (_action == ForgeAction.Rarity)
        {
            if (item.CanUpgrade)
            {
                ui.Text($"{item.Rarity} → {(ItemRarity)((int)item.Rarity + 1)}");
                ui.TextWrapped("Unlock the new enhancement slot at a workbench.");
                foreach (var cost in item.Costs)
                    ui.TextWrapped($"{cost.Name}   {cost.Needed} needed · {cost.Held} held");
                if (item.Costs.All(cost => cost.Held >= cost.Needed))
                    DrawPurchase(ui, view, "Upgrade rarity");
                else
                    ui.TextDisabled("You are missing materials.");
            }
            else
                ui.TextWrapped("This item has no available rarity upgrade.");
        }
        else if (item.LevelCap > item.Level)
        {
            ui.Text($"Target level   ·   Limit {item.LevelCap}");
            var kit = _gearBenchKit.Begin(ui);
            var position = ui.Cursor;
            long target = _target;
            if (kit.Stepper("crucible-target-level", position.ScreenX, position.ScreenY, ref target,
                item.Level + 1, item.LevelCap, new UiStepperOptions { Compact = true, Step = 1, Tip = "Target reforge level" }))
            {
                _target = (int)target;
                _confirm = false;
            }
            ui.SetCursor(position.X, position.Y + kit.LastStepper.Height + kit.U(6));
            ui.TextWrapped("Keeps the item's rarity, unlocked enhancements, and gem socket.");
            var levels = _target - item.Level;
            ui.TextWrapped($"Iron Bars   {levels} needed · {view.Iron} held");
            ui.TextWrapped($"Runes   {levels * 4} needed · {view.Runes} held");
            if (view.Iron >= levels && view.Runes >= levels * 4)
                DrawPurchase(ui, view, $"Reforge to level {_target}");
            else
                ui.TextDisabled("You are missing materials.");
        }
        else
        {
            ui.TextWrapped(item.ReforgeReason);
        }

        var status = _networkStatus.Length != 0 ? _networkStatus : view.Status;
        if (status.Length != 0)
        {
            ui.Separator();
            ui.TextWrapped(status);
        }
    }

    private void SelectAction(ForgeAction action)
    {
        if (_action == action) return;
        _action = action;
        _confirm = false;
        ResetTarget();
    }

    private void DrawPurchase(UiDraw ui, ForgeView view, string action)
    {
        if (_pendingUntil > Environment.TickCount64)
        {
            ui.TextDisabled("Waiting for the forge…");
            return;
        }
        if (_pendingUntil != 0)
        {
            ui.TextWrapped("The forge has not replied. Check your gear and reopen the station.");
            return;
        }

        if (!_confirm)
        {
            if (ui.Button(action)) _confirm = true;
            return;
        }

        var send = ui.Button("Confirm");
        ui.SameLine();
        if (ui.Button("Cancel")) _confirm = false;
        if (!send) return;

        _confirm = false;
        _pendingUntil = Environment.TickCount64 + 20_000;
        var request = new ForgeRequest(view.Token, _selected, _action, _target);
        Client.Post(() =>
        {
            if (Client.IsHosting)
                _ = ExecuteRequest(Client.LocalPlayer, request);
            else if (_channel?.SendToServer(request) != true)
            {
                _pendingUntil = 0;
                _networkStatus = "The server did not receive the forge request.";
            }
        });
    }
}

#pragma warning restore KILNX033
