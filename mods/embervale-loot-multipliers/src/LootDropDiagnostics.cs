using System.Globalization;
using Kiln;

namespace Embervale.LootMultipliers;

public sealed partial class EmbervaleLootMultipliersMod
{
    private const long DropObservationLifetime = 120_000;
    private const string GameLootAmountKey = "resourceDropStackAmountFactor";

    private sealed record DropOrigin(string Template, bool Wildlife);
    private sealed record DropObservation(EntityRef Source, DropOrigin Origin, long Expires)
    {
        public bool LoggedContents { get; set; }
    }

    private readonly Dictionary<EntityId, DropObservation> _observedDrops = [];
    private readonly List<IDisposable> _dropLogHooks = [];
    private long _pruneDropObservationsAfter;

    private void ConfigureDropLogging()
    {
        if (!_lootConfig.Value.LogDropQuantities)
        {
            StopDropLogging();
            return;
        }
        if (_dropLogHooks.Count != 0)
            return;

        _dropLogHooks.Add(Events.On<EntityDeathEvent>(IdentifyLootVictim));
        _dropLogHooks.Add(Events.On<EntityDropsEvent>(ObserveCorpseDrops));
        _dropLogHooks.Add(Events.On<LootEvent>(ObserveCorpseAccess));
        _dropLogHooks.Add(Events.On<ItemsReceivedEvent>(ObserveLootPickup));
        Log.Info("Drop debug enabled. Look for 'Drop debug' after looting an enemy or animal.");
    }

    [Subscribe]
    private void ResetDropObservations(ServerStoppingEvent _)
    {
        _observedDrops.Clear();
        _pruneDropObservationsAfter = 0;
        InvalidateLocalLootPage();
    }

    private void StopDropLogging()
    {
        foreach (var hook in _dropLogHooks)
            hook.Dispose();
        _dropLogHooks.Clear();
        _observedDrops.Clear();
        _pruneDropObservationsAfter = 0;
    }

    private void IdentifyLootVictim(EntityDeathEvent death)
    {
        if (!death.IsPlayer && CreatureDropOrigin(death.Victim) is { } origin)
            RememberDrop(death.Victim, origin);
    }

    private void ObserveCorpseDrops(EntityDropsEvent drops)
    {
        var origin = ObservedDrop(drops.Victim)?.Origin ?? CreatureDropOrigin(drops.Victim) ?? CorpseTemplateOrigin(drops.Container);
        if (origin is null)
            return;

        var observation = ObservedDrop(drops.Container) ?? RememberDrop(drops.Container, origin);
        LogObservedContents(drops.Container, observation);
    }

    private void ObserveCorpseAccess(LootEvent loot)
    {
        if (!loot.ByPlayer || loot.Host.IsNone)
            return;

        var observation = ObservedDrop(loot.Host);
        if (observation is null && CorpseTemplateOrigin(loot.Host) is { } origin)
            observation = RememberDrop(loot.Host, origin);
        if (observation is not null)
            LogObservedContents(loot.Host, observation);
    }

    private void ObserveLootPickup(ItemsReceivedEvent receipt)
    {
        if (receipt.Count <= 0 || receipt.Source.IsNone || receipt.Kind is not (ReceivedKind.Inventory or ReceivedKind.World) ||
            receipt.SourceOrigin == SourceOrigin.Mod)
            return;

        var origin = ObservedDrop(receipt.Source)?.Origin ?? CorpseTemplateOrigin(receipt.Source);
        if (origin is null)
            return;

        Log.Info($"Drop debug | picked up | {DropSettingsLabel(origin)} | {receipt.DisplayName} ×{receipt.Count}");
    }

    private void LogObservedContents(EntityId source, DropObservation observation)
    {
        if (observation.LoggedContents || !Items.Available || Items.Read(source) is not { Initialized: true } inventory)
            return;
        var items = inventory.Slots.Where(slot => !slot.IsEmpty)
            .GroupBy(slot => slot.Item)
            .Select(stacks => $"{stacks.First().DisplayName} ×{stacks.Sum(slot => slot.Count)}")
            .ToArray();
        if (items.Length == 0)
            return;

        observation.LoggedContents = true;
        foreach (var (linked, _) in inventory.Inventories)
            if (linked != source)
                _observedDrops[linked] = observation with { Source = EntityRef.Of(linked) };
        Log.Info($"Drop debug | corpse contents | {DropSettingsLabel(observation.Origin)} | {string.Join(", ", items)}");
    }

    private string DropSettingsLabel(DropOrigin origin)
    {
        var settings = _lootPlan.Settings;
        var world = Capabilities.Is("kiln.settings") && Settings.Has(GameLootAmountKey)
            ? $"{Convert.ToString(Settings.Get(GameLootAmountKey), CultureInfo.InvariantCulture)}×" : "unavailable";
        return $"{(origin.Wildlife ? "wildlife" : "enemy")} {origin.Template} | current mod enemy {settings.EnemyDropMultiplier}×, wildlife {settings.WildlifeDropMultiplier}× | game Loot Amount {world}";
    }

    private DropObservation RememberDrop(EntityId id, DropOrigin origin)
    {
        var now = Environment.TickCount64;
        PruneDropObservations(now);
        var observation = new DropObservation(EntityRef.Of(id), origin, now + DropObservationLifetime);
        _observedDrops[id] = observation;
        return observation;
    }

    private DropObservation? ObservedDrop(EntityId id)
    {
        var now = Environment.TickCount64;
        PruneDropObservations(now);
        if (!_observedDrops.TryGetValue(id, out var observation) || observation.Expires <= now)
            return null;

        // A pickup may be reported after the engine destroys the source. Keep that attribution,
        // while rejecting a still-live entity whose slot now belongs to a different spawn.
        var current = EntityRef.Of(id);
        return current.HasSerial && observation.Source.HasSerial && current != observation.Source ? null : observation;
    }

    private void PruneDropObservations(long now)
    {
        if (now < _pruneDropObservationsAfter)
            return;
        _pruneDropObservationsAfter = now + 30_000;
        foreach (var expired in _observedDrops.Where(pair => pair.Value.Expires <= now).Select(pair => pair.Key).ToArray())
            _observedDrops.Remove(expired);
    }

    private static DropOrigin? CreatureDropOrigin(EntityId victim)
    {
        if (!Capabilities.Is("kiln.creatures") || Creatures.Of(victim).Inspect() is not { TemplateName.Length: > 0 } creature ||
            creature.Faction is Faction.Player or Faction.PlayerAlly or Faction.AutomatedPlayer)
            return null;
        return creature.Kind switch
        {
            CreatureKind.Wildlife or CreatureKind.Animal => new(creature.TemplateName, true),
            CreatureKind.Enemy => new(creature.TemplateName, IsWildlifeDropName(creature.TemplateName)),
            _ => null,
        };
    }

    private static DropOrigin? CorpseTemplateOrigin(EntityId source)
    {
        if (!Spawn.Available || Spawn.Inspect(source)?.TemplateName is not { } name ||
            !(name.StartsWith("LootContainer_Enemy_", StringComparison.OrdinalIgnoreCase) ||
              name.StartsWith("Enemy_Corpse_", StringComparison.OrdinalIgnoreCase)))
            return null;
        return new(name, IsWildlifeDropName(name));
    }

    private static bool IsWildlifeDropName(string template)
    {
        var name = template.ToLowerInvariant();
        if (name.Contains("fog") || name.Contains("boss") || name.Contains("spitter") || name.Contains("vuka"))
            return false;
        return name.StartsWith("animal_") || name.Contains("_wildlife_") || name.Contains("_wolf") ||
            name.Contains("_boar") || name.Contains("_catdeer") || name.Contains("_capybara") ||
            name.Contains("_goat") || name.Contains("_yak") || name.Contains("_sabertooth");
    }
}
