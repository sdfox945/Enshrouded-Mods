namespace Embervale.RisingThreat;

internal enum SettingsSection { Overview, Enemies, Variation, Diagnostics }

internal sealed class SettingsDraft(ThreatSettings settings, ulong revision)
{
    public ThreatSettings Value { get; private set; } = settings;
    public ulong Revision { get; private set; } = revision;
    public SettingsSection Section { get; private set; }
    public long LastSeen { get; set; }

    public static bool CanEdit(bool online, bool localHost, bool permitted) => online && (localHost || permitted);

    public string? Put(ThreatSettings next)
    {
        var error = next.Validate();
        if (error is null) Value = next;
        return error;
    }

    public void Navigate(SettingsSection section) => Section = section;
    public void ResetDefaults() => Value = new();

    public void Cancel(ThreatSettings saved, ulong revision)
    {
        Section = SettingsSection.Overview;
        Update(saved, revision);
    }

    public void Update(ThreatSettings saved, ulong revision)
    {
        Value = saved;
        Revision = revision;
    }

    public string? Save(ThreatSettingsFile file)
    {
        var error = file.Save(Value, Revision);
        if (error is null) Update(file.Value, file.Revision);
        return error;
    }
}
