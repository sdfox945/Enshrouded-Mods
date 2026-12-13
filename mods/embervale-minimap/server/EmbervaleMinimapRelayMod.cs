// SPDX-License-Identifier: MIT
using Kiln;

namespace EmbervaleMinimap;

public sealed class EmbervaleMinimapRelayMod : Mod
{
    private MinimapRoster? _roster;
    private WorldLootChestRelay? _chestRelay;
    private QuestMarkers? _questMarkers;
    private ExplorationRelay? _exploration;
    public override void OnLoad()
    {
        if (Network.Available)
        {
            _roster = new(Context);
            _chestRelay = new(Context);
            _questMarkers = new(Context);
            _exploration = new(Context);
        }
        else Log.Warn("The optional minimap relay needs Kiln's network service.");
    }
    public override void OnUnload()
    {
        _exploration?.Dispose();
        _chestRelay?.Dispose();
        _questMarkers?.Dispose();
        _roster?.Dispose();
    }
}
