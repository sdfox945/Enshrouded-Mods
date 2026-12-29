using System.Globalization;
using Kiln;

namespace EmbervaleReforged;

#pragma warning disable KILNX033 // Kiln's custom Settings page and game-look widgets.
public sealed partial class EmbervaleReforgedMod
{
    private sealed record LocalCruciblePage(EntityId Player, ServerPage Page, string? Message);

    private readonly UiKit _localCrucibleKit = new();
    private IDisposable? _localCrucibleMenu;
    private volatile LocalCruciblePage? _localCruciblePage;
    private LocalCruciblePage? _drawnCruciblePage;
    private readonly Dictionary<string, string> _localCrucibleText = [];
    private readonly Dictionary<string, bool> _localCrucibleToggles = [];
    private int _localCrucibleSession;
    private int _localCruciblePending;

    private void RegisterLocalCrucibleMenu()
    {
        if (!Client.Available || !Client.IsClient || !Ui.Available)
            return;

        LoadBenchScale();
        _localCrucibleMenu = Ui.AddConfigPage(ModId, DrawLocalCrucibleSettings);
    }

    private void InvalidateLocalCruciblePage()
    {
        Interlocked.Increment(ref _localCrucibleSession);
        _localCruciblePage = null;
        Interlocked.Exchange(ref _localCruciblePending, 0);
    }

    private void DrawLocalCrucibleSettings(UiDraw ui)
    {
        DrawBenchScale(ui);
        var player = Client.LocalPlayer;
        if (!Client.IsHosting || player.IsNone)
        {
            ui.TextWrapped("Open your world to edit local Crucible settings. Dedicated server admins can open Embervale Reforged from the Server tab.");
            return;
        }

        var state = _localCruciblePage;
        if (state is null || state.Player != player)
        {
            RequestLocalCruciblePage(player);
            ui.TextDisabled("Loading Crucible settings…");
            return;
        }
        if (!ReferenceEquals(_drawnCruciblePage, state))
        {
            _localCrucibleText.Clear();
            _localCrucibleToggles.Clear();
            foreach (var row in state.Page.Rows)
            {
                if (row is ServerFieldRow field) _localCrucibleText[field.Id] = field.Value ?? "";
                if (row is ServerToggleRow toggle) _localCrucibleToggles[toggle.Id] = toggle.Value;
            }
            _drawnCruciblePage = state;
        }
        var kit = _localCrucibleKit.Begin(ui);
        float left = ui.Cursor.ScreenX + kit.U(10);
        bool pending = Volatile.Read(ref _localCruciblePending) != 0;
        using var scope = ui.Id(ModId);

        ui.Separator();
        kit.At(left, ui.Cursor.ScreenY);
        if (state.Message is { Length: > 0 } message)
            ui.TextWrapped(message);

        foreach (var row in state.Page.Rows)
        {
            kit.At(left, ui.Cursor.ScreenY);
            switch (row)
            {
                case ServerTextRow text:
                    ui.TextWrapped(text.Text);
                    break;
                case ServerFieldRow field:
                    DrawCrucibleStepper(kit, field, pending);
                    break;
                case ServerToggleRow toggle:
                    var enabled = _localCrucibleToggles[toggle.Id];
                    if (ui.Toggle($"{toggle.Label}##crucible-{toggle.Id}", ref enabled, new UiWidgetOptions { Compact = true }))
                        _localCrucibleToggles[toggle.Id] = enabled;
                    break;
                case ServerTableRow table:
                    foreach (var cells in table.Rows)
                        ui.Text(string.Join(" · ", cells));
                    break;
                case ServerButtonRow button:
                    var kind = button.Label == "Apply" ? UiButtonKind.Primary : UiButtonKind.Secondary;
                    if (ui.ActionButton($"{button.Label}##crucible-{button.Id}", kind,
                        new UiWidgetOptions { Compact = true, Disabled = pending }))
                    {
                        var texts = button.Sends.Where(_localCrucibleText.ContainsKey).ToDictionary(id => id, id => _localCrucibleText[id]);
                        var toggles = button.Sends.Where(_localCrucibleToggles.ContainsKey).ToDictionary(id => id, id => _localCrucibleToggles[id]);
                        RequestLocalCruciblePage(player, new CrucibleSettingsInput(button.Id,
                            id => texts.GetValueOrDefault(id), id => toggles.TryGetValue(id, out var on) ? on : null));
                    }
                    break;
            }
        }
    }

    private void DrawCrucibleStepper(UiKit kit, ServerFieldRow field, bool disabled)
    {
        var (min,max,label,unit)=SettingBounds(field.Id);
        long value = Math.Clamp(ReadStepperValue(field.Id, min), min, max);
        var area = kit.ContentArea;
        var options = new UiStepperOptions { Compact = true, Step = 1, PlateWidth = 72, Text = $"{value}{unit}", Disabled = disabled };
        float labelWidth = kit.Measure(label, GameTextStyle.UiControl).Width + kit.U(16);
        float labelHeight = kit.U(42) * kit.TextGrow;
        bool wrap = area.Width < labelWidth + kit.StepperWidth(options.Text!, options);
        float x = wrap ? area.X : area.X + labelWidth;
        float y = wrap ? area.Y + labelHeight : area.Y;
        kit.Text(area.X, area.Y + kit.U(8), label, GameTextStyle.UiControl);
        kit.Stepper(field.Id, x, y, ref value, min, max, options);
        if (field.Id=="gemDiscount")
        {
            int prior=ReadStepperValue(field.Id,25);
            int[] optionsAllowed=[0,10,20,25,30,40];
            if (value>prior) value=optionsAllowed.First(n=>n>=value);
            else if (value<prior) value=optionsAllowed.Last(n=>n<=value);
        }
        _localCrucibleText[field.Id] = value.ToString(CultureInfo.InvariantCulture);
        kit.At(area.X, y + MathF.Max(labelHeight, kit.LastStepper.Height) + kit.U(8));
    }

    private int ReadStepperValue(string id, int fallback) =>
        int.TryParse(_localCrucibleText[id], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : fallback;

    private void RequestLocalCruciblePage(EntityId player, CrucibleSettingsInput? input = null)
    {
        if (Interlocked.CompareExchange(ref _localCruciblePending, 1, 0) != 0)
            return;
        var session = Volatile.Read(ref _localCrucibleSession);
        Context.Scheduler.Post(() =>
        {
            if (session != Volatile.Read(ref _localCrucibleSession))
                return;
            try
            {
                if (!Client.IsHosting || Client.LocalPlayer != player)
                    return;

                var reply = input is null ? ServerUiReply.Done() : HandleCrucibleSettings(input);
                _localCruciblePage = new(player, reply.Page ?? CrucibleHome(), reply.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _localCruciblePending, 0);
            }
        });
    }
}
#pragma warning restore KILNX033

