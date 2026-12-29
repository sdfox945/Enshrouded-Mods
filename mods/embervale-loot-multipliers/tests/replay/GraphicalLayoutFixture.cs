using System.Reflection;
using System.Text.Json;

internal static class GraphicalLayoutFixture
{
    public static void Run(object mod, string serverPath)
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        const BindingFlags shared = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        var editor = mod.GetType();
        Type TypeFor(string name) => editor.Assembly.GetType("Embervale.LootMultipliers." + name, true)!;
        var preferences = TypeFor("EditorAppearance");
        var scaleType = TypeFor("EditorScale");
        var geometry = TypeFor("EditorWindow");
        var resolve = scaleType.GetMethod("Resolve", shared)!;
        var fit = geometry.GetMethod("Fit", shared)!;
        var plan = editor.GetMethod("PlanEditorRow", shared)!;
        var sidebar = editor.GetMethod("EditorSidebarFits", shared)!;
        var content = editor.GetMethod("EditorBodyHeight", shared)!;
        var artwork = editor.GetMethod("FitEditorArtwork", shared)!;
        float Number(object item, string key) => (float)item.GetType().GetProperty(key)!.GetValue(item)!;
        object Preferences(bool follow, int size, int text = 100, bool edge = false)
        {
            var options = Activator.CreateInstance(preferences)!;
            preferences.GetProperty("FollowKiln")!.SetValue(options, follow);
            preferences.GetProperty("InterfacePercent")!.SetValue(options, size);
            preferences.GetProperty("TextPercent")!.SetValue(options, text);
            if (edge)
            {
                preferences.GetProperty("Width")!.SetValue(options, 0.98f);
                preferences.GetProperty("Height")!.SetValue(options, 0.98f);
                preferences.GetProperty("CenterX")!.SetValue(options, 0.99f);
                preferences.GetProperty("CenterY")!.SetValue(options, 0.01f);
            }
            return options;
        }

        float Unit(float global, object prefs) => Number(resolve.Invoke(null, [1f, global, 1f, prefs, 1f])!, "Unit");
        Require(Unit(.75f, Preferences(true, 125)) == .75f && Unit(.75f, Preferences(false, 100)) == 1 &&
            Unit(.75f, Preferences(false, 125)) == 1.25f, "custom replaces global scale while Follow Kiln uses it");
        var text = resolve.Invoke(null, [1f, .75f, 1.2f, Preferences(false, 100, 120), 1f])!;
        Require(Math.Abs(Number(text, "Text") - 30.24f) < .01f, "text adjustment is relative to Kiln text size");

        int cases = 0;
        foreach (var (displayW, displayH) in new[] { (1280f, 720f), (1920f, 1080f), (2560f, 1440f), (3840f, 2160f), (3440f, 1440f) })
            foreach (float kiln in new[] { .75f, 1f, 1.25f })
                foreach (float kilnText in new[] { .8f, 1f, 1.2f, 1.4f })
                    foreach (int choice in new[] { 0, 75, 100, 125, 150 })
                        foreach (int localText in new[] { 80, 100, 140 })
                        {
                            var options = Preferences(choice == 0, choice == 0 ? 100 : choice, localText, edge: true);
                            var resolved = resolve.Invoke(null, [Math.Min(displayW / 1920, displayH / 1080), kiln, kilnText, options, 1f])!;
                            float unit = Number(resolved, "Unit"), font = Number(resolved, "Text");
                            var box = fit.Invoke(null, [displayW, displayH, 395 * unit, 430 * unit, options])!;
                            float w = Number(box, "Width"), h = Number(box, "Height");
                            float x = Number(box, "X") * displayW, y = Number(box, "Y") * displayH;
                            Require(x - w / 2 >= 0 && y - h / 2 >= 0 && x + w / 2 <= displayW && y + h / 2 <= displayH,
                                "restored geometry fits even at a viewport edge and maximum size");

                            float pad = MathF.Round(8 * unit) + 2;
                            float gap = Math.Max(4, MathF.Round(7 * unit));
                            float inset = Math.Max(3, MathF.Round(6 * unit));
                            float control = font + 2 * Math.Max(2, MathF.Round(4 * unit));
                            float width = w - 4 * pad;
                            bool showRail = (bool)sidebar.Invoke(null, [width, font * 10, 395 * unit, font])!;
                            float widthAfterRail = width - (showRail ? font * 10 + gap : 0);
                            Require(widthAfterRail > font * 7, "compact navigation leaves room for editing");
                            float[] labels = [4.7f * font + 2 * pad, 3.5f * font + 2 * pad, 8.7f * font + 2 * pad];
                            var slots = (Array)plan.Invoke(null, [width, gap, labels, true])!;
                            var lastRow = -1;
                            float end = 0;
                            foreach (var item in slots)
                            {
                                int row = (int)item!.GetType().GetProperty("Row")!.GetValue(item)!;
                                float left = Number(item, "X"), right = left + Number(item, "Width");
                                if (row != lastRow) end = 0;
                                Require(left >= end - .01f && right <= width + .01f, "footer hit regions stay inside their allocated row");
                                end = right;
                                lastRow = row;
                            }
                            float reserved = (lastRow + 1) * (control + gap) + font + inset + gap;
                            float afterHeader = h - 3 * (control + gap) - 2 * inset;
                            float body = (float)content.Invoke(null, [afterHeader, reserved, gap, inset])!;
                            Require(body > control && body + reserved + gap <= afterHeader, "fixed actions keep a separate body budget");
                            cases++;
                        }
        var narrow = (Array)plan.Invoke(null, [145f, 7f, new[] { 72f, 67f, 113f }, true])!;
        Require((int)narrow.GetValue(2)!.GetType().GetProperty("Row")!.GetValue(narrow.GetValue(2))! == 2,
            "narrow footer wraps instead of letting Apply overflow");
        var (imageW, imageH) = ((float, float))artwork.Invoke(null, [2100f, 101f, 1000f / 220])!;
        Require(Math.Abs(imageW / imageH - 1000f / 220) < .001f, "banner preserves its source aspect ratio");

        var localPath = Path.Combine(Path.GetDirectoryName(serverPath)!, "synthetic-elm-appearance.json");
        string serverBefore = File.ReadAllText(serverPath);
        editor.GetField("_appearancePath", instance)!.SetValue(mod, localPath);
        editor.GetMethod("SetEditorAppearance", instance)!.Invoke(mod, [Preferences(false, 210, 12)]);
        using (var appearance = JsonDocument.Parse(File.ReadAllText(localPath)))
        {
            Require(appearance.RootElement.GetProperty("interfacePercent").GetInt32() == 150 &&
                appearance.RootElement.GetProperty("textPercent").GetInt32() == 80, "persisted appearance clamps its ranges");
        }
        editor.GetMethod("RestoreEditorAppearance", instance)!.Invoke(mod, null);
        Require(File.ReadAllText(localPath).Contains("\"followKiln\": true") && serverBefore == File.ReadAllText(serverPath),
            "appearance reset changes only the client-local preference file");
        Console.WriteLine($"PASS {cases} display and scale combinations, measured row packing, viewport bounds, aspect ratio, independent preferences and reset");
    }

    private static void Require(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
    }
}
