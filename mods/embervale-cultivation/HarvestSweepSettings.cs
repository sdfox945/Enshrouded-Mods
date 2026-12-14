using System.Globalization;
using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private const string SaveHarvestSweepButton = "save-harvest-sweep";
    private static readonly string SweepBounds = FormattableString.Invariant(
        $"Reach {HarvestSweepDimensions.MinReach}–{HarvestSweepDimensions.MaxReach} m in whole metres. Total width {HarvestSweepDimensions.MinWidth:g}–{HarvestSweepDimensions.MaxWidth:g} m in {HarvestSweepDimensions.WidthStep:g} m steps.");

    private HarvestSweepDimensions CurrentHarvestDimensions(HarvestSweepTier tier) =>
        _worldSettings?.Value.ReadSweep(tier).Bounded(tier) ?? HarvestSweepDimensions.Default(tier);

    private static string SweepField(HarvestSweepTier tier, string dimension) => $"sweep-{(int)tier}-{dimension}";

    private IEnumerable<ServerRow> HarvestSweepSettingsRows()
    {
        yield return new ServerTextRow { Id = "sweep-heading", Style = ServerTextStyle.Heading, Text = "Harvest Sweep" };
        yield return new ServerTextRow { Id = "sweep-help", Text = $"{SweepBounds} Changes apply to the next cast." };

        var fields = new List<string>(HarvestTiers.Length * 2);
        foreach (var tier in HarvestTiers)
        {
            var dimensions = CurrentHarvestDimensions(tier.Tier);
            var reach = SweepField(tier.Tier, "reach");
            var width = SweepField(tier.Tier, "width");
            fields.Add(reach);
            fields.Add(width);
            yield return new ServerFieldRow
            {
                Id = reach, Label = $"Tier {tier.Tier} reach (m)", Kind = ServerFieldKind.Text,
                Value = dimensions.Reach.ToString(CultureInfo.InvariantCulture), MaxBytes = 8
            };
            yield return new ServerFieldRow
            {
                Id = width, Label = $"Tier {tier.Tier} total width (m)", Kind = ServerFieldKind.Text,
                Value = dimensions.Width.ToString("0.#", CultureInfo.InvariantCulture), MaxBytes = 8
            };
        }

        yield return new ServerButtonRow { Id = SaveHarvestSweepButton, Label = "Save Harvest Sweep settings", Sends = fields };
    }

    private ServerUiReply SaveHarvestSweepSettings(ServerUiSubmit submit)
    {
        if (_worldSettings is not { FilePath.Length: > 0 } config)
            return ServerUiReply.Refuse("The world's settings are unavailable. Try again after the world finishes loading.");

        var settings = config.Value;
        var changes = new List<(HarvestSweepTier Tier, HarvestSweepDimensions Before, HarvestSweepDimensions After)>(HarvestTiers.Length);
        foreach (var tier in HarvestTiers)
        {
            var dimensions = HarvestSweepDimensions.Parse(submit.Text(SweepField(tier.Tier, "reach")),
                submit.Text(SweepField(tier.Tier, "width")));
            if (dimensions is not { } valid)
                return ServerUiReply.Refuse($"Check Tier {tier.Tier}. {SweepBounds}");

            changes.Add((tier.Tier, settings.ReadSweep(tier.Tier), valid));
        }

        // Validate all fields first, then write one file so changing multiple tiers is a single save.
        foreach (var change in changes)
            settings.SetSweep(change.Tier, change.After);
        config.Save();
        if (config.LastWriteError is { } error)
        {
            foreach (var change in changes)
                settings.SetSweep(change.Tier, change.Before);
            config.Save();
            return ServerUiReply.Refuse($"Could not save Harvest Sweep settings. {error}");
        }

        Log.Info("Harvest Sweep dimensions saved: " + string.Join(", ", changes.Select(change =>
            FormattableString.Invariant($"tier {change.Tier} {change.After.Reach} × {change.After.Width:0.#} m"))));
        return ServerUiReply.Done("Harvest Sweep settings saved. They apply to the next cast.");
    }
}
