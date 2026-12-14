using System.Numerics;
using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private const int SweepWorkPerTick = 4;
    private const double CasterMovementLimit = 5;

    private sealed record HarvestTier(HarvestSweepTier Tier, string Block, string VanillaSpell, Guid Recipe, int Targets);

    private static readonly HarvestTier[] HarvestTiers =
    [
        new(HarvestSweepTier.I, "harvest-sweep-i", "Ammo_T2_Spell_Fire_Ball_lvl15", new("c166b51f-3a5a-4ec0-9fe8-41c95e70b708"), 8),
        new(HarvestSweepTier.II, "harvest-sweep-ii", "Ammo_T3_Spell_Fire_Totem_lvl17", new("6edbb15d-713c-4d2c-a220-64fb2a5604f1"), 24),
        new(HarvestSweepTier.III, "harvest-sweep-iii", "Ammo_T5_Spell_Fire_Ball_lvl30", new("01cb4508-ab95-46ed-9ba6-bcf1902a47a1"), 48)
    ];

    private volatile Dictionary<ItemId, HarvestTier> _harvestSpells = [];
    private readonly Dictionary<EntityId, long> _recentHarvests = [];
    private IDisposable? _harvestCast;
    private IDisposable? _harvestRender;
    private NetChannel? _harvestChannel;
    private int _harvestWorld;

    private void LoadHarvestSweep()
    {
        if (Network.Available)
            _harvestChannel = Network.Channel("embervale-cultivation:harvest-visual", "3", required: false)
                .Register<HarvestVisual>(OnHarvestVisual, NetDirection.ToClient);
        if (Client.IsClient)
            _harvestRender = Events.On<RenderFrameEvent>(DrawHarvestSweeps);
        if (Content.Available)
            Content.OnReady(_ => RegisterHarvestRecipes());
        if (Capabilities.Is("kiln.abilities") &&
            (Capabilities.Is("combat.cast_release") || Capabilities.Is("combat.release")))
            _harvestCast = SpellEvents.OnCast(OnHarvestCast);
    }

    private void UnloadHarvestSweep()
    {
        _harvestCast?.Dispose();
        _harvestRender?.Dispose();
        ResetHarvestWorld();
    }

    [Subscribe]
    private void OnHarvestWorldStopping(ServerStoppingEvent _) => ResetHarvestWorld();

    private void ResetHarvestWorld()
    {
        _harvestWorld++;
        _recentHarvests.Clear();
        _recentSweepPickups.Clear();
    }

    private void RegisterHarvestRecipes()
    {
        var spells = new Dictionary<ItemId, HarvestTier>();
        foreach (var tier in HarvestTiers)
        {
            if (Blocks.Find(tier.Block) is not SpellHandle spell)
            {
                Log.Warn($"Harvest Sweep is unavailable: Kiln did not register {tier.Block}.");
                continue;
            }

            spells.Add(new ItemId(spell.Id), tier);
            if (!Capabilities.Is("content.new") || Content.Items.Get(tier.VanillaSpell) is not { } vanilla ||
                Content.Recipes.FirstOrDefault(recipe => recipe.Outputs.Any(output => output.Item.Value == vanilla.Id)) is not { } source)
            {
                Log.Warn($"Could not find the Alchemist recipe for {tier.VanillaSpell}. No fallback recipe was added for {tier.Block}.");
                continue;
            }

            // Cloning the recipe keeps the Alchemist workshop and its exact required crafting props.
            Content.Recipes.Register(new RecipeDefinition
            {
                Guid = tier.Recipe,
                Name = $"embervale-cultivation.{tier.Block}-recipe",
                BaseOn = $"0x{source.Id:x8}",
                MenuGroup = CraftingGroups.Alchemist.Ammo,
                Inputs = source.Inputs.Select(input => input.Item.IsNone
                    ? RecipeIngredient.OfCategory(input.Category, input.Count)
                    : RecipeIngredient.Of($"0x{input.Item.Value:x8}", input.Count)).ToArray(),
                Outputs = [(spell.GameName, 20)]
            });
        }
        _harvestSpells = spells;
    }

    private void OnHarvestCast(ref SpellCastEvent cast)
    {
        if (!_harvestSpells.TryGetValue(cast.Spell, out var tier) || cast.IsCanceled)
            return;

        // The staff pays its normal cost. Gameplay hits are applied by the server sweep, not by projectile damage.
        var caster = cast.Caster;
        var direction = cast.Aim?.Direction;
        var world = Volatile.Read(ref _harvestWorld);
        var available = caster.IsPlayer && direction.HasValue && HarvestAvailable();
        cast.Refund = !available;
        cast.Cancel();
        if (available && direction is Vector3 aim)
            Context.Scheduler.Post(() => _ = RunHarvestSweep(caster, aim, tier, world));
    }

    private static bool HarvestAvailable() => Capabilities.Is("kiln.players") && Capabilities.Is("kiln.world") && Capabilities.Is("queries.crops") &&
        Capabilities.Is("abilities.harvest") && Capabilities.Is("gameplay.emit") &&
        Capabilities.Is("kiln.gameplay") && Capabilities.Is("queries.line_of_sight") && Bases.MayBuildAvailable;

    private async Task RunHarvestSweep(EntityId caster, Vector3 aim, HarvestTier tier, int world)
    {
        var direction = new Vector2(aim.X, aim.Z);
        float lengthSquared = direction.LengthSquared();
        if (world != _harvestWorld || !float.IsFinite(lengthSquared) || lengthSquared < 0.0001f || !Capabilities.Is("kiln.players") ||
            !HarvestAvailable() || Players.Find(caster) is not { IsDead: false, Position: { } feet } original)
            return;

        direction /= MathF.Sqrt(lengthSquared);
        var player = original;
        var origin = feet with { Y = feet.Y + 0.7 };
        var dimensions = CurrentHarvestDimensions(tier.Tier);
        var wave = new HarvestVisual(origin, direction.X, direction.Y, tier.Tier, dimensions);
        try
        {
            var crops = Crops.All(origin, wave.SearchRadius())
                .Where(crop => IsMature(crop) && World.TryGetPosition(crop.Crop, out var at) && wave.Contains(at))
                .ToArray();
            _harvestChannel?.SendToAll(wave);
            if (Client.IsClient && Client.IsHosting)
                Client.Post(() => ShowHarvestVisual(wave));

            var now = Environment.TickCount64;
            foreach (var pair in _recentHarvests.Where(pair => pair.Value <= now).ToArray())
                _recentHarvests.Remove(pair.Key);

            int sent = 0, work = 0;
            foreach (var initial in crops)
            {
                if (sent >= tier.Targets)
                    break;
                if (work++ % SweepWorkPerTick == 0 && work > 1)
                {
                    await Context.Scheduler.NextTick();
                    if (ActiveSweepCaster(original, feet, world) is not { } active)
                        return;
                    player = active;
                }

                if (_recentHarvests.ContainsKey(initial.Crop) || Crops.Of(initial.Crop) is not { } crop ||
                    !IsMature(crop) || !World.TryGetPosition(crop.Crop, out var at) || !wave.Contains(at) ||
                    !CanHarvestHere(player, origin, at))
                    continue;

                if (TryHarvest(caster, crop))
                {
                    sent++;
                    _recentHarvests[crop.Crop] = Environment.TickCount64 + 650;
                }
            }
            Log.Info(FormattableString.Invariant(
                $"Harvest Sweep queued native harvest actions for {sent} mature crops (tier {tier.Tier}, {wave.Length} m reach, {wave.Width:0.#} m width)."));
            if (Capabilities.Is("identity.entities"))
                await CollectSweepPickups(original, feet, wave, world);
        }
        catch (OperationCanceledException)
        {
            // The world or mod ended before the sweep finished.
        }
        catch (KilnUnavailableException failure)
        {
            Log.Warn($"Harvest Sweep stopped: {failure.Message}");
        }
    }

    private static bool IsMature(CropResult crop) => crop.IsPlanted && !crop.Stage.IsNone &&
        HarvestMaturity.IsMature(crop.StageTemplateName, crop.IsLastStage);

    private Player? ActiveSweepCaster(Player original, WorldPosition feet, int world)
    {
        if (world != _harvestWorld || !Capabilities.Is("kiln.players") || !HarvestAvailable() ||
            Players.Find(original.Entity) is not { IsDead: false, Position: { } current } active ||
            active.Handle != original.Handle || active.JoinedStep != original.JoinedStep ||
            current.DistanceTo(feet) > CasterMovementLimit)
            return null;

        return active;
    }

    private static bool CanHarvestHere(Player player, WorldPosition origin, WorldPosition at) =>
        Capabilities.Is("kiln.gameplay") && !Gameplay.IsDenied(player.Entity, at, GameplayActions.Break, out _) &&
        CanGatherHere(player, origin, at);

    private static bool CanGatherHere(Player player, WorldPosition origin, WorldPosition at) =>
        Capabilities.Is("bases.may_build") && Bases.MayBuild(player, at).Allowed &&
        Capabilities.Is("kiln.gameplay") &&
        !Gameplay.IsDenied(player.Entity, at, GameplayActions.Interact, out _) &&
        !Gameplay.IsDenied(player.Entity, at, GameplayActions.Loot, out _) &&
        Capabilities.Is("queries.line_of_sight") &&
        Queries.VoxelLineOfSightBetween(origin, at with { Y = at.Y + 0.45 }) is { Ok: true, Visible: true };

    private static bool TryHarvest(EntityId caster, CropResult crop)
    {
        if (!Capabilities.Is("abilities.harvest"))
            return false;
        var target = Harvesting.TargetOf(crop.Crop);
        if (target is { Ok: true, Planted: true })
            return Harvesting.Hit(crop.Crop, caster).Ok;

        if (target.Status != HarvestStatus.NotHarvestable || !Capabilities.Is("kiln.world") ||
            !World.Has(crop.Stage, "InteractionOfferRuntime") || !Capabilities.Is("gameplay.emit"))
            return false;

        // The spell supplies reach. This is the game's normal loot event, after maturity and protection checks.
        Gameplay.Inject.Loot(caster, crop.Stage);
        return true;
    }
}
