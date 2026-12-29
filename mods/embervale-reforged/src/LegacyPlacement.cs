using Kiln;

namespace EmbervaleReforged;

public sealed partial class EmbervaleReforgedMod
{
    private void RegisterLegacyPlacement()
    {
        if (!Content.Available) return;
        using var stream = typeof(EmbervaleReforgedMod).Assembly.GetManifestResourceStream("CruciblePlacement.json")
            ?? throw new InvalidOperationException("Missing Crucible placement definitions.");
        using var reader = new StreamReader(stream);
        var rules = reader.ReadToEnd();

        // These reflected list paths become writable once the original item GUIDs are
        // registered. The content pack itself can load before those entries exist.
        Content.OnReady(_ =>
        {
            if (!Capabilities.Is("kiln.content")) return;
            var report = Content.Apply(rules, "Embervale Reforged placement collision");
            if (!report.Ok)
                Log.Warn($"Crucible placement fields could not be restored. {string.Join("; ", report.Errors)}");
            else
                Log.Info($"Restored Crucible placement fields ({report.Applied} changes).");
        });
    }
}
