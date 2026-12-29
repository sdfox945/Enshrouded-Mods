using Kiln;

namespace EmbervaleReforged;

public sealed partial class EmbervaleReforgedMod
{
    private CrucibleSettingsFile _crucibleConfig = null!;
    private long _nextConfigRead;
    private bool _hostSettingsLoaded;
    private void RegisterCrucibleSettings()
    {
        _crucibleConfig = new(Path.Combine(Config.Directory, ModId + "-server.json"));
        if (Client.Available && Client.IsDedicatedServer)
        {
            RefreshCrucibleSettings(create: true);
            _hostSettingsLoaded = true;
        }
        Context.Tick.Pre += PollCrucibleSettings;
    }

    private void PollCrucibleSettings(in TickInfo tick)
    {
        if (!Client.Available || (!Client.IsDedicatedServer && !Client.IsHosting)) return;
        var now = Environment.TickCount64;
        if (now < _nextConfigRead)
            return;
        _nextConfigRead = now + 2000;
        if (_crucibleConfig.MaterialExists==null && Capabilities.Is("kiln.items") && Items.Status() is {Catalog:true})
            _crucibleConfig.MaterialExists=KnownMaterial;
        RefreshCrucibleSettings(create: !_hostSettingsLoaded);
        _hostSettingsLoaded = true;
    }

    private void RefreshCrucibleSettings(bool create = false)
    {
        var previousError = _crucibleConfig.LastError;
        _crucibleConfig.Load(create);
        if (_crucibleConfig.LastError is { } error && error != previousError)
            Log.Warn($"Could not read Crucible settings. {error}");
    }

}

