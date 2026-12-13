namespace EmbervaleCultivation;

internal static class PreferenceMigration
{
    internal const string LegacyId = "planting-grid";

    internal static bool CopyLayout(string configDirectory, string modId)
    {
        var source = Path.Combine(configDirectory, $"{LegacyId}-client.json");
        var destination = Path.Combine(configDirectory, $"{modId}-client.json");
        if (File.Exists(destination) || !File.Exists(source))
            return false;

        var temporary = $"{destination}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.Copy(source, temporary);
            File.Move(temporary, destination);
            return true;
        }
        catch (IOException) when (File.Exists(destination))
        {
            return false;
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
