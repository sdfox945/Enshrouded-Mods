using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private const string LoosePickupComponent = "DynamicRuntimePickupItem";
    private const int PickupDelayTicks = 6;
    private const int PickupFollowUpTicks = 12;
    private readonly Dictionary<EntityRef, long> _recentSweepPickups = [];

    private async Task CollectSweepPickups(Player original, WorldPosition feet, HarvestVisual wave, int world)
    {
        // Harvesting.Hit applies on a later step. Give the game time to create the loose pickups.
        int sent = 0;
        var attempted = new HashSet<EntityRef>();
        foreach (int delay in new[] { PickupDelayTicks, PickupFollowUpTicks })
        {
            for (int i = 0; i < delay; i++)
                await Context.Scheduler.NextTick();

            if (ActiveSweepCaster(original, feet, world) is not { } player || !Capabilities.Is("identity.entities"))
                break;

            long now = Environment.TickCount64;
            foreach (var pair in _recentSweepPickups.Where(pair => pair.Value <= now).ToArray())
                _recentSweepPickups.Remove(pair.Key);

            // The bounding sphere is only for finding candidates. The sweep shape decides eligibility.
            double searchRadius = wave.SearchRadius(HarvestVisual.PickupMargin);
            var drops = Nearby.Entities(wave.Origin, searchRadius, LoosePickupComponent)
                .Where(entity => World.TryGetPosition(entity, out var at) && wave.ContainsPickup(at))
                .Select(EntityRef.Of)
                .Where(drop => drop.HasSerial)
                .ToArray();

            // One crop can scatter several pickups. Process the full snapshot in bounded slices.
            for (int i = 0; i < drops.Length; i++)
            {
                if (i > 0 && i % SweepWorkPerTick == 0)
                {
                    await Context.Scheduler.NextTick();
                    if (ActiveSweepCaster(original, feet, world) is not { } active || !Capabilities.Is("identity.entities"))
                        return;
                    player = active;
                }

                var drop = drops[i];
                if (attempted.Contains(drop) || _recentSweepPickups.ContainsKey(drop) || !drop.IsAlive ||
                    !World.Has(drop, LoosePickupComponent) || !World.TryGetPosition(drop, out var at) ||
                    !wave.ContainsPickup(at) || !CanGatherHere(player, wave.Origin, at))
                    continue;

                // Use the game's pickup of this exact entity so inventory capacity and loot denials still apply.
                Gameplay.Inject.Loot(player.Entity, drop);
                attempted.Add(drop);
                _recentSweepPickups[drop] = Environment.TickCount64 + 750;
                sent++;
            }
        }

        if (sent > 0)
            Log.Info($"Harvest Sweep queued native pickup requests for {sent} loose item stacks.");
    }
}
