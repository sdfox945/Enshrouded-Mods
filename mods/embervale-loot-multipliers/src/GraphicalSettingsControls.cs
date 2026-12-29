using System.Globalization;
using Kiln;

namespace Embervale.LootMultipliers;

#pragma warning disable KILNX033 // Supported layout, color scopes and input members.
public sealed partial class EmbervaleLootMultipliersMod
{
    private sealed record EditorButton(string Label, Action Press, bool Disabled = false, bool Primary = false);
    private readonly record struct StepperSize(float Button, float Choice, float Gap)
    {
        public float Width => 2 * (Button + Gap) + Choice;
    }

    private readonly record struct EditorRowItem(int Row, float X, float Width);
    private float U(float units) => units * _editorScale.Unit;
    private float EditorPaddingX => MathF.Round(U(8));
    private float EditorPaddingY => Math.Max(2, MathF.Round(U(4)));
    private float EditorGap => Math.Max(4, MathF.Round(U(7)));
    private float EditorInset => Math.Max(3, MathF.Round(U(6)));
    private float ControlHeight(UiDraw ui) => MathF.Ceiling(ui.Cursor.FontSize + 2 * EditorPaddingY);

    private float ButtonWidth(UiDraw ui, string label)
    {
        int mark = label.IndexOf("##", StringComparison.Ordinal);
        string visible = mark < 0 ? label : label[..mark];
        return MathF.Ceiling(ui.MeasureText(visible).Width + 2 * EditorPaddingX + 2);
    }

    private static EditorRowItem[] PlanEditorRow(float width, float gap, float[] itemWidths, bool rightAligned)
    {
        var positions = new EditorRowItem[itemWidths.Length];
        float cursor = 0;
        int row = 0, first = 0;
        for (int index = 0; index < itemWidths.Length; index++)
        {
            float item = Math.Min(width, Math.Max(1, itemWidths[index]));
            if (cursor > 0 && cursor + item > width)
            {
                Align(first, index, cursor - gap);
                first = index;
                row++;
                cursor = 0;
            }
            positions[index] = new(row, cursor, item);
            cursor += item + gap;
        }
        Align(first, positions.Length, cursor - gap);
        return positions;

        void Align(int from, int to, float used)
        {
            if (!rightAligned) return;
            float offset = Math.Max(0, width - used);
            for (int index = from; index < to; index++)
                positions[index] = positions[index] with { X = positions[index].X + offset };
        }
    }

    private bool EditorAction(UiDraw ui, string label, bool disabled = false, bool primary = false,
        float width = 0, bool repeat = false)
    {
        float height = ControlHeight(ui);
        float actual = Math.Max(1, Math.Min(width > 0 ? width : ButtonWidth(ui, label), ui.Cursor.AvailWidth));
        if (disabled)
        {
            var at = ui.Cursor;
            ui.DrawRect(UiLayer.Window, at.ScreenX, at.ScreenY, at.ScreenX + actual, at.ScreenY + height,
                new Color(43, 47, 63), 3 * _editorScale.Unit, 0);
            ui.DrawRect(UiLayer.Window, at.ScreenX, at.ScreenY, at.ScreenX + actual, at.ScreenY + height,
                new Color(82, 85, 104), 3 * _editorScale.Unit, 1);
            string shown = label.Split("##", StringSplitOptions.None)[0];
            var measured = ui.MeasureText(shown);
            ui.DrawText(UiLayer.Window, at.ScreenX + Math.Max(EditorPaddingX, (actual - measured.Width) / 2),
                at.ScreenY + Math.Max(0, (height - measured.Height) / 2), shown, EditorMuted, 0, 0);
            using (ui.PushVar(UiStyleVar.ItemSpacing, EditorGap, 0))
                ui.Selectable("##disabled-" + label, false, actual, height, UiSelectableFlags.Disabled);
            ui.Spacing();
            return false;
        }
        if (primary)
        {
            using var normal = ui.PushColor(UiColorSlot.Button, new Color(97, 78, 48));
            using var over = ui.PushColor(UiColorSlot.ButtonHovered, new Color(119, 95, 56));
            using var pressed = ui.PushColor(UiColorSlot.ButtonActive, new Color(142, 111, 64));
            return ui.Button(label, actual, height);
        }
        return repeat ? ui.RepeatButton(label, actual, height) : ui.Button(label, actual, height);
    }

    private void EditorActions(UiDraw ui, EditorButton[] actions, EditorRowItem[] positions)
    {
        var at = ui.Cursor;
        float stride = ControlHeight(ui) + EditorGap;
        for (int index = 0; index < positions.Length; index++)
        {
            var slot = positions[index];
            var action = actions[index];
            ui.SetCursor(at.X + slot.X, at.Y + slot.Row * stride);
            if (EditorAction(ui, action.Label, action.Disabled, action.Primary, slot.Width)) action.Press();
        }
    }

    private EditorRowItem[] EditorActionPositions(UiDraw ui, float width, bool alignRight, params string[] names) =>
        PlanEditorRow(Math.Max(1, width - EditorInset), EditorGap, names.Select(name => ButtonWidth(ui, name)).ToArray(), alignRight);

    private float ComboWidth(UiDraw ui, IReadOnlyList<string> choices, float minimum = 0)
    {
        float widest = choices.Count > 0 ? choices.Max(choice => ui.MeasureText(choice).Width) : 0;
        return MathF.Ceiling(Math.Max(minimum, widest + ControlHeight(ui) + 2 * EditorPaddingX + 4));
    }

    private StepperSize QuantitySize(UiDraw ui, string[] choices)
    {
        return new(Math.Max(ControlHeight(ui), Math.Max(ButtonWidth(ui, "-"), ButtonWidth(ui, "+"))),
            ComboWidth(ui, choices, U(57)), Math.Max(3, U(4)));
    }

    private bool DrawEditorCombo(UiDraw ui, string label, ref int selected, string[] choices, bool local = false)
    {
        if (choices.Length == 0) return false;
        EditorHelp(ui, label);
        int index = selected;
        float width = Math.Max(1, Math.Min(ui.Cursor.AvailWidth - EditorInset, ComboWidth(ui, choices, U(175))));
        ui.NextItemWidth(width);
        if (!ui.Combo("##" + label, ref index, choices) || (!local && EditorBusy) || index < 0 || index >= choices.Length)
            return false;
        selected = index;
        return true;
    }

    private void DrawEditorSteps(UiDraw ui, string key, int value, int min, int max, string[] choices, Action<int> update)
    {
        using var id = ui.Id(key);
        var box = ui.Cursor;
        var size = QuantitySize(ui, choices);
        bool steppers = size.Width + EditorInset <= box.AvailWidth;
        if (steppers)
        {
            if (EditorAction(ui, "-##decrease", value <= min || EditorBusy, width: size.Button, repeat: true))
                update(value - 1);
            ui.Tooltip(value > min ? "Decrease" : $"Minimum {min}");
            ui.SetCursor(box.X + size.Button + size.Gap, box.Y);
        }

        int index = value - min;
        ui.NextItemWidth(Math.Max(1, Math.Min(size.Choice, ui.Cursor.AvailWidth - EditorInset)));
        if (ui.Combo("##quantity", ref index, choices) && !EditorBusy && index >= 0 && index < choices.Length)
            update(index + min);
        if (steppers)
        {
            ui.SetCursor(box.X + size.Button + size.Choice + 2 * size.Gap, box.Y);
            if (EditorAction(ui, "+##increase", value >= max || EditorBusy, width: size.Button, repeat: true))
                update(value + 1);
            ui.Tooltip(value < max ? "Increase" : $"Maximum {max}");
        }
    }

    private float PercentageWidth(UiDraw ui) =>
        Math.Max(U(130), ui.MeasureText("200%").Width + 2 * ControlHeight(ui) + 2 * EditorPaddingX);

    private void DrawEditorNumber(UiDraw ui, EditorDraft draft, string key, object current,
        int min, int max, string unit, Action<object> update)
    {
        using var id = ui.Id(key);
        if (unit == "%" && current is int percentage)
        {
            float percentMark = ui.MeasureText("%").Width + EditorGap;
            float width = Math.Max(1, Math.Min(PercentageWidth(ui) - percentMark,
                ui.Cursor.AvailWidth - percentMark - EditorInset));
            ui.NextItemWidth(width);
            if (ui.Slider("##percent", ref percentage, min, max) && !EditorBusy)
            {
                draft.Invalid.Remove(key);
                update(Math.Clamp(percentage, min, max));
            }
            _editorTextActive |= ui.ItemActive;
            ui.Tooltip($"{min}-{max}%. Ctrl-click to type, or adjust with keyboard or controller.");
            ui.SameLine(0, EditorGap);
            ui.Text(EditorMuted, "%");
            return;
        }

        string display = Convert.ToString(current, CultureInfo.InvariantCulture) ?? "";
        string text = draft.Invalid.GetValueOrDefault(key) ?? display;
        float units = unit.Length > 0 ? ui.MeasureText(unit).Width + EditorGap : 0;
        float desired = Math.Max(U(79), ui.MeasureText(display).Width + 2 * EditorPaddingX);
        ui.NextItemWidth(Math.Max(1, Math.Min(desired, ui.Cursor.AvailWidth - units - EditorInset)));
        using (ui.PushColor(UiColorSlot.Text, draft.Invalid.ContainsKey(key) ? EditorWarning : EditorCream))
            if (ui.InputText("##value", ref text, current is int ? 6 : 16) && !EditorBusy)
            {
                if (TryEditorNumber(text, min, max, current is int, out var parsed))
                {
                    draft.Invalid.Remove(key);
                    update(parsed);
                }
                else draft.Invalid[key] = text;
            }
        _editorTextActive |= ui.ItemActive;
        ui.Tooltip($"{min}-{max}{unit}");
        if (unit.Length > 0) { ui.SameLine(0, EditorGap); ui.Text(EditorMuted, unit); }
    }

    private static void EditorHelp(UiDraw ui, string text)
    {
        using var tone = ui.PushColor(UiColorSlot.Text, EditorMuted);
        ui.TextWrapped(text);
    }

    private void EditorSection(UiDraw ui, string id, Action contents, float width = 0, float height = 0)
    {
        using var color = ui.PushColor(UiColorSlot.ChildBg, EditorSlate);
        using var padding = ui.PushVar(UiStyleVar.WindowPadding, U(12), U(10));
        var flags = UiChildFlags.Border | UiChildFlags.NavFlattened;
        if (height <= 0) flags |= UiChildFlags.AutoHeight;
        bool visible = ui.BeginChild(id, width, height, flags, StaticRegion);
        if (visible) contents();
        ui.EndChild();
    }
}
#pragma warning restore KILNX033
