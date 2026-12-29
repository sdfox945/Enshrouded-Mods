using Kiln;

namespace Embervale.LootMultipliers;

public sealed partial class EmbervaleLootMultipliersMod
{
    private const long ContributionTime = 180_000;
    private const long ChestDuplicateWindow = 5_000;
    private const int ContributorRange = 80;

    private sealed record BonusPlan(IReadOnlyDictionary<LootTier, BonusRule> Rules, bool Chests, bool Enemies);
    private sealed record BonusSource(LootTier Tier, string Label, int Level);
    private sealed record BonusEncounter(BonusSource Source, Dictionary<BonusRecipient, (EntityId Player, long Time)> Contributors);

    private volatile BonusPlan _bonusPlan = new(new Dictionary<LootTier, BonusRule>(), false, false);
    private readonly Dictionary<EntityRef, BonusEncounter> _bonusEncounters = [];
    private readonly Dictionary<EntityRef, long> _bonusChests = [];
    private readonly Dictionary<EntityRef, long> _bonusDeaths = [];
    private long _pruneBonusAfter;
    private IDisposable? _bonusChestHook, _bonusDamageHook, _bonusDeathHook;

    private void ConfigureBonusRewards()
    {
        var rules = new Dictionary<LootTier, BonusRule>();
        if (_lootConfig.Get(BonusEnabledPath) is true)
            foreach (var tier in AllTiers.Where(tier => tier != SharedTier))
                if (SavedBonusRule(tier) is { Active: true } rule)
                    rules.Add(tier, rule);

        var chests = ChestCategory.Tiers.Any(rules.ContainsKey);
        var enemies = EnemyCategory.Tiers.Any(rules.ContainsKey);
        _bonusPlan = new(rules, chests, enemies);
        if (chests && _bonusChestHook is null && Capabilities.Is("content.loot_roll"))
        {
            try { _bonusChestHook = Content.OnRoll(QueueChestBonus); }
            catch (NotSupportedException error) { Log.Warn($"Personal chest bonus hook unavailable. {error.Message}"); }
        }
        else if (!chests)
        {
            _bonusChestHook?.Dispose();
            _bonusChestHook = null;
        }
        if (enemies && _bonusDamageHook is null && Capabilities.Is("kiln.combat"))
        {
            _bonusDamageHook = Events.On<EntityDamagedEvent>(RecordBonusDamage);
            _bonusDeathHook = Events.On<EntityDeathEvent>(RewardEnemyContributors);
        }
        else if (!enemies)
        {
            _bonusDamageHook?.Dispose();
            _bonusDamageHook = null;
            _bonusDeathHook?.Dispose();
            _bonusDeathHook = null;
            _bonusEncounters.Clear();
        }

        _bonusCatalogPending = rules.Count > 0 && _bonusPool.Length == 0;
        PollBonusCatalog();
    }

    [Subscribe]
    private void OnBonusContentReady(ContentReadyEvent _)
    {
        if (_lootConfig is null) return;
        _bonusPool = [];
        ConfigureBonusRewards();
    }

    [Subscribe]
    private void OnBonusWorldStopping(ServerStoppingEvent _) => StopBonusRewards();

    private void StopBonusRewards()
    {
        _bonusPlan = new(new Dictionary<LootTier, BonusRule>(), false, false);
        _bonusChestHook?.Dispose();
        _bonusDamageHook?.Dispose();
        _bonusDeathHook?.Dispose();
        _bonusChestHook = _bonusDamageHook = _bonusDeathHook = null;
        _bonusCatalogPending = false;
        _bonusPool = [];
        _bonusEncounters.Clear();
        _bonusChests.Clear();
        _bonusDeaths.Clear();
        _pendingBonuses.Clear();
        _pruneBonusAfter = 0;
    }

    private void QueueChestBonus(ref LootRoll roll)
    {
        // The hook is on a game worker. Players.Find is a snapshot read and no inventory or world API runs here.
        if (!_bonusPlan.Chests || roll.Kind != LootRollKind.Container || roll.Source.IsNone || roll.Opener.IsNone ||
            !Players.Available || Players.Find(roll.Opener) is not { InGame: true } opener)
            return;

        var player = roll.Opener;
        var handle = opener.Handle;
        var recipient = BonusRecipient.Of(opener);
        var chest = roll.Source;
        var level = roll.BaseLevel + roll.LevelOffset;
        Context.Scheduler.Post(() => RewardChestOpener(chest, player, handle, recipient, level));
    }

    private void RewardChestOpener(EntityId chest, EntityId player, uint handle, BonusRecipient recipient, float level)
    {
        if (!_bonusPlan.Chests || Players.Find(player) is not { InGame: true } opener || opener.Handle != handle ||
            BonusRecipient.Of(opener) != recipient || !Spawn.Available || Spawn.Inspect(chest)?.TemplateName is not { } template ||
            !ChestRewardLabels.TryGetValue(template, out var label))
            return;

        var tier = template.Contains("gold", StringComparison.OrdinalIgnoreCase) ? GoldTier
            : template.Contains("silver", StringComparison.OrdinalIgnoreCase) ? SilverTier : WoodenTier;
        if (!_bonusPlan.Rules.TryGetValue(tier, out var rule))
            return;

        var now = Environment.TickCount64;
        PruneBonusSources(now);
        if (MarkBonusSource(_bonusChests, EntityRef.Of(chest), now, ChestDuplicateWindow))
            AwardBonus(opener, new(tier, label, float.IsFinite(level) ? (int)Math.Clamp(level, 1, 55) : 1), rule);
    }

    private void RecordBonusDamage(EntityDamagedEvent hit)
    {
        if (!_bonusPlan.Enemies || hit.Origin != CombatOrigin.Game || hit.Amount <= 0 || hit.IsPlayer ||
            hit.Attacker.IsNone || !Players.Available || Players.Find(hit.Attacker) is not { InGame: true } attacker)
            return;

        var now = Environment.TickCount64;
        PruneBonusSources(now);
        var victim = EntityRef.Of(hit.Target);
        if (_bonusDeaths.ContainsKey(victim))
            return;
        if (!_bonusEncounters.TryGetValue(victim, out var encounter))
        {
            if (EnemyBonusSource(hit.Target) is not { } source || !_bonusPlan.Rules.ContainsKey(source.Tier))
                return;
            _bonusEncounters.Add(victim, encounter = new(source, []));
        }
        encounter.Contributors[BonusRecipient.Of(attacker)] = (attacker.Entity, now);
    }

    private void RewardEnemyContributors(EntityDeathEvent death)
    {
        if (!_bonusPlan.Enemies || death.Origin == CombatOrigin.Kiln || death.IsPlayer || !Players.Available || !World.Available)
            return;

        var now = Environment.TickCount64;
        PruneBonusSources(now);
        var victim = EntityRef.Of(death.Victim);
        if (!MarkBonusSource(_bonusDeaths, victim, now, ContributionTime))
            return;

        _bonusEncounters.Remove(victim, out var encounter);
        var source = encounter?.Source ?? EnemyBonusSource(death.Victim);
        if (source is null || !_bonusPlan.Rules.TryGetValue(source.Tier, out var rule))
            return;

        var contributors = encounter?.Contributors ?? [];
        if (!death.Killer.IsNone && Players.Find(death.Killer) is { InGame: true } killer)
            contributors[BonusRecipient.Of(killer)] = (killer.Entity, now);
        foreach (var (key, contribution) in contributors)
            if (now - contribution.Time <= ContributionTime &&
                Players.Find(contribution.Player) is { InGame: true } player && BonusRecipient.Of(player) == key &&
                World.Position(player.Entity) is { } position && position.DistanceTo(death.Position) <= ContributorRange)
                AwardBonus(player, source, rule);
    }

    private static BonusSource? EnemyBonusSource(EntityId entity)
    {
        if (!Capabilities.Is("kiln.creatures") || Creatures.Of(entity).Inspect() is not { Kind: CreatureKind.Enemy } creature ||
            creature.Faction is Faction.Player or Faction.PlayerAlly or Faction.AutomatedPlayer or Faction.FarmAnimal or Faction.Environment or Faction.None ||
            Creatures.Template(creature.Template) is not { } template ||
            (template.Flags & (CreatureFlags.Ally | CreatureFlags.Weakspot)) != 0)
            return null;

        var boss = template.IsBoss || (template.Flags & CreatureFlags.BossHealthBar) != 0;
        if (boss && template.Name.Contains("_Phase1", StringComparison.OrdinalIgnoreCase))
            return null;
        var label = creature.LootLabels == Guid.Empty ? "" : BonusLabel(creature.LootLabels);
        if (boss)
            return new(BossTier, label.Length == 0 ? LegacyBossLabels[0] : label, creature.Level);
        if (creature.LootDisabled || creature.LootSlotsMax <= 0 || label.Length == 0)
            return null;

        var tier = WeakLabels.Contains(label) ? WeakTier : RegularLabels.Contains(label) ? RegularTier
            : ToughLabels.Contains(label) ? ToughTier : EliteTier.Labels.Contains(label) ? EliteTier
            : SharedGoldBossLabels.Contains(label) ? template.XpMod >= 2 ? EliteTier : ToughTier : null;
        return tier is null ? null : new(tier, label, creature.Level);
    }

    private static string BonusLabel(Guid label)
    {
        Span<byte> bytes = stackalloc byte[16];
        label.TryWriteBytes(bytes);
        uint hash = 2166136261;
        foreach (var value in bytes)
            hash = unchecked((hash ^ value) * 16777619);
        return hash.ToString("x8");
    }

    private static bool MarkBonusSource(Dictionary<EntityRef, long> seen, EntityRef entity, long now, long window)
    {
        if (seen.TryGetValue(entity, out var expires) && expires > now)
            return false;
        seen[entity] = now + window;
        return true;
    }

    private void PruneBonusSources(long now)
    {
        if (now < _pruneBonusAfter)
            return;
        _pruneBonusAfter = now + 30_000;
        foreach (var key in _bonusChests.Where(entry => entry.Value <= now).Select(entry => entry.Key).ToArray())
            _bonusChests.Remove(key);
        foreach (var key in _bonusDeaths.Where(entry => entry.Value <= now).Select(entry => entry.Key).ToArray())
            _bonusDeaths.Remove(key);
        foreach (var key in _bonusEncounters.Where(entry => !entry.Key.IsAlive ||
            entry.Value.Contributors.Values.All(contribution => now - contribution.Time > ContributionTime)).Select(entry => entry.Key).ToArray())
            _bonusEncounters.Remove(key);
    }
}
