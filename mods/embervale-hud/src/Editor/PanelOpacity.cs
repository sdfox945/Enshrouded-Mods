using System.Text.Json;

namespace EmbervaleHud;

// Two bounded presentation preferences in this mod's per-profile data directory.
// There is no game state, server setting or shared Kiln layout in this file.
internal sealed class PanelOpacity(string directory)
{
    private readonly string _path = Path.Combine(directory, "panel-opacity-v1.json");

    private sealed record Values(int Version, int Resources, int Character);

    internal void Load(PanelDraft resources, PanelDraft character)
    {
        try
        {
            var file = new FileInfo(_path);
            if (!file.Exists) return;
            if (file.Length > 1024 || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException();
            var prefs = JsonSerializer.Deserialize<Values>(File.ReadAllBytes(_path));
            if (prefs is not { Version: 1, Resources: >= 20 and <= 100, Character: >= 20 and <= 100 })
                throw new InvalidDataException();
            resources.SavedAlpha = prefs.Resources;
            character.SavedAlpha = prefs.Character;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            // Legacy preferences are never overwritten. Keep defaults.
        }
    }

}
