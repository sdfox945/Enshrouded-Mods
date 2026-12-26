using Kiln;

namespace EmbervaleHud;

// No production fallback. The test manager preflights directory and file identities
// and provisions both markers before it starts either participant.
internal static class ExperimentalProfile
{
    internal const string Id = "embervale-hud";
    internal const string Access = "access";
    internal const string Marker = "embervale-hud-independent-v1";
    internal const string RootVariable = "EMBERVALE_HUD_WIP_ROOT";

    internal static void Verify(string? root, string config, Func<string> data)
    {
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
            throw new InvalidOperationException("Embervale HUD requires an isolated test profile.");

        void Check(string path, string expected)
        {
            var dir = new DirectoryInfo(path);
            if (!dir.Exists || !string.Equals(dir.FullName, Path.GetFullPath(expected), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Wrong HUD test directory.");
            for (var item = dir; item != null; item = item.Parent)
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Aliased HUD test directory.");
            var marker = new FileInfo(Path.Combine(path, "." + Marker));
            if (!marker.Exists || marker.Length > 64 || (marker.Attributes & FileAttributes.ReparsePoint) != 0 ||
                File.ReadAllText(marker.FullName).Trim() != Marker)
                throw new InvalidOperationException("Missing private HUD profile marker.");
        }

        Check(config, Path.Combine(root, "config"));
        string modData = Path.Combine(root, "data", Id);
        Check(modData, modData);
        Check(data(), modData);
        RejectRedirectedFile(Path.Combine(config, $"{Id}-{Access}-server.json"));
        foreach (var side in new[] { "client", "server" })
            RejectRedirectedFile(Path.Combine(config, $"{Id}-{side}.json"));
    }

    private static void RejectRedirectedFile(string path)
    {
        var file = new FileInfo(path);
        if (file.Exists && file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidOperationException("Aliased Embervale HUD configuration.");
    }

    internal static ModConfig<T> Register<T>(ConfigKind kind) where T : class, new() =>
        Config.Register<T>(kind);
}
