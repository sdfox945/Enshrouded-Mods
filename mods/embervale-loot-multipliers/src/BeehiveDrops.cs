using Kiln;

namespace Embervale.LootMultipliers;

public sealed partial class EmbervaleLootMultipliersMod
{
    private const string BeehiveMultiplierPath = "beehiveDropMultiplier";
    // Base_Helper_Bee_Hive_LootDropper spawns two pickups, each with pickupAmount = 1.
    private const uint HiveDropProgram = 0x5753e035;
    private const uint WaxSpawnSite = 0x7ce44ae7;
    private const uint HoneySpawnSite = 0x01b8580d;
    private const uint WaxItem = 0x5682c2ab;
    private const uint HoneyItem = 0x0d89ee9b;
    private static readonly Guid WaxPickup = new("35ff2c53-095f-4e25-b509-30702843854e");
    private static readonly Guid HoneyPickup = new("ffbc55ad-858b-4cc1-ae4d-d97cab9bb54f");
    private IDisposable? _beehiveDrops;

    private static bool IsBeehiveSetting(string path) => path.Equals(BeehiveMultiplierPath, StringComparison.OrdinalIgnoreCase);

    private void ConfigureBeehiveDrops()
    {
        if (_lootConfig.Value.BeehiveDropMultiplier > 1)
            _beehiveDrops ??= Events.On<ImpactNativeEvent>(OnBeehiveDrop);
        else
        {
            _beehiveDrops?.Dispose();
            _beehiveDrops = null;
        }
    }

    private void OnBeehiveDrop(ImpactNativeEvent call)
    {
        if (call is not ImpactSpawnEvent spawn || spawn.Impact.ProgramId != HiveDropProgram || spawn.Error != 0)
            return;
        uint item = BeehiveItemFor(spawn.Impact.ProgramId, spawn.Site, spawn.Template);
        if (item == 0 || spawn.ArgBytes(6).Length < 24)
            return;

        int extra = _lootConfig.Value.BeehiveDropMultiplier - 1;
        if (extra > 0 && Capabilities.Is("spawn.world"))
        {
            var result = Spawn.TryItem(new ItemId(item), extra, spawn.Position);
            if (!result.Ok)
            {
                Log.Warn($"Beehive drops could not add {extra} items. {result.Reason}");
                return;
            }
            if (_lootConfig.Value.LogDropQuantities)
                Log.Info($"Drop debug | beehive extra pickup | {(item == WaxItem ? "Wax" : "Honey")} ×{extra}");
        }
    }

    private static uint BeehiveItemFor(uint program, uint site, Guid template)
    {
        if (program != HiveDropProgram)
            return 0;
        if (site == WaxSpawnSite && template == WaxPickup)
            return WaxItem;
        if (site == HoneySpawnSite && template == HoneyPickup)
            return HoneyItem;
        return 0;
    }
}
