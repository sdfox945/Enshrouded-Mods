using Kiln;

namespace EmbervaleCultivation;

internal enum PlantingPanelKind { Preview, Pinned, Unavailable, Planting, Recovery, Verifying }
internal enum PanelIcon { None, Ready, Cross, Tick, Aim, Sprout, Retry, Pin, Hourglass, Stopwatch, Lock }
internal enum PanelTone { Ivory, Parchment, Gold, Mint, Amber, Coral, Blue }

internal readonly record struct PanelLabel(string Text, PanelTone Tone, PanelIcon Icon = PanelIcon.None, string? NearLimit = null);
internal readonly record struct PanelShortcut(string Keys, string Action, PanelTone Tone = PanelTone.Ivory, bool Enabled = true);

internal readonly record struct PlantingPanelStatus(
    PlantingPanelKind Kind, GridSettings Grid, bool SpacingKnown, int Delay, int RetryDelay, int Confirmed, int Planned,
    bool ScrollHeld, bool JumpDodgeHeld, bool Review, bool CanConfirm, bool MoveCloser, uint Item);

internal sealed record PlantingPanel(PlantingPanelStatus Status, string Heading, string Highlight,
    PanelLabel[] Labels, string? Note, PanelShortcut[] Shortcuts, string? Seedling = null)
{
    internal bool Active => Status.Kind is PlantingPanelKind.Planting or PlantingPanelKind.Recovery or PlantingPanelKind.Verifying;
    internal string Title { get; } = Heading.ToUpper(System.Globalization.CultureInfo.CurrentCulture);
    internal float Progress => Status.Planned <= 0 ? 0 : Math.Clamp((float)Status.Confirmed / Status.Planned, 0, 1);
    internal string Dimensions { get; } = Status.SpacingKnown ?
        $"{Status.Grid.Width:0.00} m × {Status.Grid.Depth:0.00} m" : "";
    internal string Spacing { get; } = Status.SpacingKnown
        ? Status.Grid.PlantSpacing == Status.Grid.RowSpacing
            ? $"{Status.Grid.PlantSpacing * GridSettings.SpacingUnit:0.00} m spacing"
            : $"{Status.Grid.PlantSpacing * GridSettings.SpacingUnit:0.00} × {Status.Grid.RowSpacing * GridSettings.SpacingUnit:0.00} m spacing"
        : "";
    internal string Delay { get; } = $"{Status.Delay} ms";

    internal static PlantingPanel Create(PlantingPanelStatus state, PanelLabel[] labels, string? note,
        int ready = 0, int? selected = null, string? seedling = null)
    {
        string grid = $"{state.Grid.Rows} rows × {state.Grid.Columns} plants";
        string capacity = $"{state.Grid.Count} total";
        string count = $"{Math.Clamp(state.Confirmed, 0, Math.Max(0, state.Planned))} / {Math.Max(0, state.Planned)}";
        PanelShortcut stop = new("G + Backspace", "Stop");
        if (state.Kind is PlantingPanelKind.Planting or PlantingPanelKind.Recovery or PlantingPanelKind.Verifying)
        {
            var footer = new List<PanelLabel>(3);
            string heading = string.IsNullOrWhiteSpace(seedling) ? "Planting grid" : $"Planting {seedling}";
            if (state.Kind == PlantingPanelKind.Recovery)
            {
                heading = "Filling gaps";
                footer.Add(new($"Retry delay {state.RetryDelay} ms", PanelTone.Amber));
            }
            if (state.Kind == PlantingPanelKind.Verifying)
            {
                heading = "Verifying grid";
                int remaining = Math.Max(0, state.Planned - state.Confirmed);
                if (state.MoveCloser && remaining > 0)
                    footer.Add(new($"Move closer to verify {remaining} {(remaining == 1 ? "spot" : "spots")}", PanelTone.Amber));
                else if (note is null)
                    footer.Add(new("Checking placements", PanelTone.Amber));
            }
            if (state.ScrollHeld)
                footer.Add(new("Scroll locked", PanelTone.Gold, PanelIcon.Lock));
            if (state.JumpDodgeHeld)
                footer.Add(new("Jump / dodge locked", PanelTone.Gold, PanelIcon.Lock));
            return new(state, heading, count, footer.ToArray(), note, [stop], seedling);
        }

        int? actionable = selected is int amount ? Math.Min(ready, amount) : null;
        bool enabled = state.CanConfirm && (state.Review || actionable != 0);
        if (state.Kind == PlantingPanelKind.Pinned)
        {
            string action = state.Review ? "Verify spots" : actionable is > 0
                ? $"Fill {actionable} {(actionable == 1 ? "gap" : "gaps")}" : "Fill gaps";
            return new(state, $"Grid pinned   |   {state.Grid.Rows} × {state.Grid.Columns}", capacity, labels, note,
                [new("G + Backspace", "Unlock grid"), new("G + Left Click", action, PanelTone.Mint, enabled)]);
        }

        return new(state, grid, capacity, labels, note,
            [new("G + Scroll", "Plants per row"), new("G + R", "Rotate grid"),
             new("G + Shift + Scroll", "Rows"),
             new("G + Left Click", actionable is > 0 && enabled ? $"Plant {actionable}" : "Plant grid", PanelTone.Mint, enabled)]);
    }
}
