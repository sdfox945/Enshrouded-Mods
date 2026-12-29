using System.Globalization;
using Kiln;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    private sealed class LightingWindow(ModConfig<LanternLightingConfig> config)
    {
        private static readonly (LanternRange Range, int Delta)[] Ranges =
        [
            (LanternRange.Shortest, -4), (LanternRange.Shorter, -2), (LanternRange.Standard, 0),
            (LanternRange.Longer, 2), (LanternRange.Longest, 4),
        ];

        // The key is chosen from the server's own list. Submits never specify a config path.
        private sealed record Lamp(string Key, int Radius)
        {
            public string Name => Tiers.Single(tier => tier.GlowName == Key + "-glow").Name;
            public string Distance(int delta) => Key == "camp"
                ? $"{Radius + delta - 2} m worn / {Radius + delta} m placed"
                : $"{Radius + delta} m";
        }

        private static readonly Lamp[] Lamps =
        [
            new("scrap", 5), new("copper", 8), new("globe", 11), new("camp", 14),
            new("shroud", 9), new("guardian", 10), new("wayfarer", 15), new("arcanist", 11),
        ];

        internal static string Detail(int index,LightTuning t)
        {
            var lamp=Lamps[index];
            string distance=lamp.Distance(Ranges.Single(r=>r.Range==t.Range).Delta);
            return FormattableString.Invariant($"{distance} · {t.Brightness:0.##}×");
        }

        internal ServerWindow Window => new()
        {
            Id = "lighting", Title = "Embervale Lanterns", Visible = CanEdit,
            Page = _ => Overview(),
            Submit = s => ValueTask.FromResult(Submit(s.Viewer, s.Button, s.Text)),
        };

        internal static bool CanEdit(ServerUiViewer viewer) => !viewer.Player.IsNone &&
            (viewer.Hosted || (Capabilities.Is("kiln.chat") && Commands.IsAdmin(CommandSource.ForPlayer(viewer.Player))));

        private LanternRange RangeOf(Lamp lamp) => config.Value.ForLantern(lamp.Key + "-glow").Range;
        private double BrightnessOf(Lamp lamp) => (double)config.Get(lamp.Key + "Brightness")!;
        private string Version(Lamp lamp) =>
            $"{lamp.Key}-{(int)RangeOf(lamp)}-{BitConverter.DoubleToInt64Bits(BrightnessOf(lamp)):x16}";

        private ServerPage Overview()
        {
            List<ServerRow> rows =
            [
                new ServerTextRow { Id = "intro", Text = "Choose a lantern to adjust its light for everyone. Changes apply immediately when saved." },
            ];
            foreach (var lamp in Lamps)
            {
                if (lamp.Key is "scrap" or "camp")
                    rows.Add(new ServerTextRow { Id = "group-" + lamp.Key, Style = ServerTextStyle.Heading,
                        Text = lamp.Key == "scrap" ? "Tiers I–III" : "Tier IV" });
                var radius = lamp.Distance(Ranges.Single(r => r.Range == RangeOf(lamp)).Delta);
                rows.Add(new ServerButtonRow
                {
                    Id = "open-" + lamp.Key,
                    Label = FormattableString.Invariant($"{lamp.Name} · {radius} · {BrightnessOf(lamp):0.##}×"),
                });
            }
            return new(rows);
        }

        private ServerPage Editor(Lamp lamp)
        {
            var version = Version(lamp);
            return new ServerPage([
                new ServerTextRow { Id = "name", Text = lamp.Name, Style = ServerTextStyle.Heading },
                new ServerChoiceRow
                {
                    Id = "radius", Label = "Light radius", Value = RangeOf(lamp).ToString(),
                    Options = Ranges.Select(r => new ServerChoice(r.Range.ToString(), lamp.Distance(r.Delta) +
                        (r.Range == LanternRange.Standard ? " (default)" : ""))).ToArray(),
                },
                // Kiln's Number field only accepts whole numbers.
                new ServerFieldRow
                {
                    Id = "brightness", Label = "Brightness multiplier", Kind = ServerFieldKind.Text,
                    Value = BrightnessOf(lamp).ToString("R", CultureInfo.InvariantCulture),
                    Hint = "0.25 to 3 in steps of 0.05. Default 1.", MaxBytes = 24,
                },
                new ServerTextRow { Id = "help", Style = ServerTextStyle.Muted,
                    Text = "Applies to equipped and placed lanterns for all players. No restart required." },
                new ServerButtonRow { Id = "save-" + version, Label = "Apply", Sends = ["radius", "brightness"] },
                new ServerButtonRow { Id = "reset-" + version, Label = "Restore defaults",
                    Confirm = $"Restore the default radius and brightness for {lamp.Name}?" },
                new ServerButtonRow { Id = "back", Label = "Back to all lanterns" },
            ]);
        }

        internal ServerUiReply Submit(ServerUiViewer viewer, string button, Func<string, string?> read)
        {
            if (!CanEdit(viewer))
                return ServerUiReply.Refuse("Only the host or a server admin can change lighting.");
            if (button == "back")
                return ServerUiReply.Done() with { Page = Overview() };

            foreach (var lamp in Lamps)
            {
                if (button == "open-" + lamp.Key)
                    return ServerUiReply.Done() with { Page = Editor(lamp) };
                bool reset = button.StartsWith("reset-" + lamp.Key + "-", StringComparison.Ordinal);
                if (!reset && !button.StartsWith("save-" + lamp.Key + "-", StringComparison.Ordinal))
                    continue;
                ServerUiReply Error(string message) => ServerUiReply.Refuse(message) with { Page = Editor(lamp) };
                if (button != (reset ? "reset-" : "save-") + Version(lamp))
                    return Error("Lighting changed while you were editing. Review the current values.");

                var range = LanternRange.Standard;
                var brightness = 1d;
                var oldRange = RangeOf(lamp);
                var oldBrightness = BrightnessOf(lamp);
                if (!reset)
                {
                    var selection = read("radius");
                    var choice = Array.FindIndex(Ranges, r => r.Range.ToString() == selection);
                    if (choice < 0)
                        return Error("Select a listed radius.");
                    range = Ranges[choice].Range;
                    // Allow a file-authored, non-step value to survive a radius-only edit.
                    var raw = read("brightness")?.Trim().Replace(',', '.');
                    if (!double.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out brightness)
                        || !double.IsFinite(brightness) || brightness is < 0.25 or > 3
                        || (brightness != oldBrightness && Math.Abs(brightness * 20 - Math.Round(brightness * 20)) > 1e-8))
                        return Error("Enter a multiplier from 0.25 to 3 in steps of 0.05.");
                }

                var rangeKey = lamp.Key + "Range";
                var brightnessKey = lamp.Key + "Brightness";
                if (range != oldRange && !config.TrySet(rangeKey, range, out var error))
                    return Error(error);
                if (brightness != oldBrightness && !config.TrySet(brightnessKey, brightness, out error))
                {
                    if (range != oldRange && !config.TrySet(rangeKey, oldRange, out _))
                        return Error("Only the radius changed. Check the server configuration.");
                    return Error(error);
                }
                if (!string.IsNullOrEmpty(config.LastWriteError))
                    return Error("Lighting changed in memory. Check the server log before restarting.");
                return ServerUiReply.Done($"{lamp.Name} lighting saved.") with { Page = Editor(lamp) };
            }
            return ServerUiReply.Refuse("Choose a lantern from the list.");
        }
    }
}
