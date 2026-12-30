using System.Text.RegularExpressions;
using Kiln;

namespace Embervale.RisingThreat;

internal enum EnemyFaction { Unknown, Fogger, Scavenger, Vukah, WildBeast, Skeleton, Cyclops, Drak, Ancients, HitOthers }
internal enum EnemyRank { Ordinary, Elite, Boss }
internal enum EncounterOrigin { Missing, Natural, StockSpawner, Contradictory, Protected }
internal readonly record struct EnemyDefinition(EnemyFaction Faction, EnemyRank Rank, bool Dungeon, bool HasPhases);
internal readonly record struct OriginEvidence(EncounterOrigin Origin, bool Dungeon = false);
internal readonly record struct Adjustment(int CategoryTarget, int Offset, int Variation, int Level);
[Flags]
internal enum Protection
{
    None = 0, IdentityMismatch = 1, BossMismatch = 2, EliteMismatch = 4, Persistent = 8, RuntimeTemplate = 16,
    PlayerGuard = 32, Ally = 64, WeakPoint = 128, UnsupportedPhase = 256, UnverifiedTemplate = 512, ModOwned = 1024,
    PlayerOwned = 2048, UnverifiedOwner = 4096, Encounter = 8192, ContradictoryOrigin = 16384,
    FriendlyGuardTarget = 32768, NativeAiOrFaction = 65536,
}
internal enum GuardTarget { None, Missing, Hostile, StockObject, TemporaryPlayer, Player, Friendly, Unverified }
internal readonly record struct GuardObservation(GuardTarget Role, string Reason, string? Template = null,
    Guid TemplateId = default, Faction? Faction = null, string? StockMetadata = null);
[Flags]
internal enum GuardFacts
{
    None = 0, Player = 1, Owned = 2, Managed = 4, VerifiedNative = 8, Friendly = 32,
    NativeHostile = 64, Controller = 128,
}
internal enum CatalogExclusion { Passive, Friendly, Noncombat, Unsupported, Unresolved }
internal enum OwnerStatus { Unknown, Hostile, Rejected }
internal enum HealthOutcome { UnchangedMaximum, Percentage, Absolute, FullFallback, OtherNative, DamageObserved, Dead }
internal readonly record struct RuntimeTraits(Guid Template, Faction NaturalFaction, CreatureKind Kind, CreatureFlags Flags,
    EnemyFeatures Features, bool VerifiedTransient, bool ExecutableArsenal, bool Boss, bool Elite, bool Dungeon);

internal static class ThreatPolicy
{
    private const RegexOptions Rules = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
    private static readonly Regex SpecialSpawner = new(
        "spark|summon|weak.?spot|script|questtrigger|questentity|knowledgetrigger|cutscene|test|debug|dummy|training|start.?cave|vorgoth|phase.?change|prefight|_trap_", Rules);
    private static readonly Regex DungeonSpawner = new("dungeon|hollow.?hall|cryptkeeper", Rules);
    private static readonly Regex BossSpawner = new("boss|midboss", Rules);
    private static readonly Regex EliteSpawner = new("elite", Rules);
    private static readonly Dictionary<Guid, EnemyDefinition> Catalog = new();
    private static readonly Dictionary<Guid, (CatalogExclusion Kind, string Reason)> Excluded = new();
    private static readonly HashSet<Guid> GuardControllers = new();
    private static readonly Dictionary<Guid, HashSet<Guid>> Summons = new();
    private static readonly HashSet<Guid> HostileSummonForms = new();
    private static readonly HashSet<Guid> AuthoredCombatants = new();
    private static readonly HashSet<(Guid Source, Guid Child)> Triggers = new();
    private static readonly HashSet<Guid> TriggeredCombatants = new();
    private static readonly HashSet<(Guid Source, Guid Child)> LinkedBodies = new();
    private static readonly Dictionary<(Guid Source, Guid Child), (bool ReviewedEncounter, bool Dungeon)> AuthoredSources = new();

    static ThreatPolicy() => LoadCatalog();

    public static int CatalogCount => Catalog.Count;
    public static bool TryGet(Guid template, out EnemyDefinition definition) => Catalog.TryGetValue(template, out definition);

    public static bool TryGetExclusion(Guid template, out (CatalogExclusion Kind, string Reason) exclusion) =>
        Excluded.TryGetValue(template, out exclusion);

    public static bool RequiresHostileOwner(Guid template) => HostileSummonForms.Contains(template) ||
        Summons.ContainsKey(template) && !AuthoredCombatants.Contains(template);
    public static bool IsTriggered(Guid template) => TriggeredCombatants.Contains(template);
    public static bool IsTriggerSource(Guid template, Guid source) => Triggers.Contains((source, template));
    public static bool IsLinkedBody(Guid template, Guid source) => LinkedBodies.Contains((source, template));
    public static bool MayDiscover(Guid template) => template != Guid.Empty && !Excluded.ContainsKey(template);
    public static bool IsSummonSource(Guid template, Guid source) =>
        Summons.TryGetValue(template, out var owners) && owners.Contains(source);
    public static bool IsGuardController(Guid template) => GuardControllers.Contains(template);

    // Shipped describes Kiln's bundled lookup table. A matching game-data GUID
    // and independent live reads are the evidence for a native combat template.
    public static Protection CombatTemplateProtection(Guid expected, Guid actor, Guid creature, Guid definition,
        TemplateInfo stock, bool runtime, bool saved, bool runtimeClassified = false)
    {
        Protection protection = Protection.None;
        if (!Catalog.ContainsKey(expected) && !runtimeClassified) protection |= Protection.UnverifiedTemplate;
        if (expected != actor || expected != creature || expected != definition || expected != stock.Id)
            protection |= Protection.IdentityMismatch;
        if (runtime) protection |= Protection.RuntimeTemplate;
        if (saved || stock.NeverSaved == false) protection |= Protection.Persistent;
        return protection;
    }

    public static bool MatchesTransientTemplate(Guid id, TemplateInfo? stock) =>
        stock is { NeverSaved: true } && id == stock.Id;

    public static bool TryClassifyRuntime(RuntimeTraits facts, out EnemyDefinition definition)
    {
        definition = default;
        if (facts.Template == Guid.Empty || Excluded.ContainsKey(facts.Template) ||
            !facts.VerifiedTransient || !facts.ExecutableArsenal || facts.Kind != CreatureKind.Enemy ||
            (facts.Features & EnemyFeatures.Combat) == 0 ||
            (facts.Flags & (CreatureFlags.Catalog | CreatureFlags.Loaded)) != (CreatureFlags.Catalog | CreatureFlags.Loaded) ||
            (facts.Flags & (CreatureFlags.Runtime | CreatureFlags.Saved | CreatureFlags.Ally | CreatureFlags.Weakspot)) != 0)
            return false;
        // The faction comes from the template, never the current target or retaliation.
        if (!Enum.TryParse<EnemyFaction>(facts.NaturalFaction.ToString(), out var family) || !Enum.IsDefined(family) ||
            family is EnemyFaction.Unknown or EnemyFaction.HitOthers)
            return false;
        bool phases = (facts.Flags & CreatureFlags.Phases) != 0;
        definition = new(family, facts.Boss ? EnemyRank.Boss : facts.Elite ? EnemyRank.Elite : EnemyRank.Ordinary,
            facts.Dungeon, phases);
        return true;
    }

    public static bool IsDungeonName(string? name) => name is not null && DungeonSpawner.IsMatch(name);

    // Kiln counts every direct field layer plus each layer on a private template
    // copy. Every retained copy has at least one layer. Equality proves that
    // there is no direct field layer, including no native Level override.
    public static bool LevelFieldIsUncontested(int layers, int privateCopies, bool externalLevel) =>
        !externalLevel && layers >= 0 && layers == privateCopies;

    public static bool AcceptsHostileSummon(Guid child, OwnerStatus owner, bool unverifiedLiveOwner) =>
        owner == OwnerStatus.Hostile || owner == OwnerStatus.Unknown && !unverifiedLiveOwner && RequiresHostileOwner(child);

    public static HealthOutcome ObserveNativeHealth(Health before, Health after, bool subsequentDamage)
    {
        if (after.Dead || after.Current <= 0) return HealthOutcome.Dead;
        if (subsequentDamage) return HealthOutcome.DamageObserved;
        if (before.Max == after.Max || before.Max <= 0 || after.Max <= 0) return HealthOutcome.UnchangedMaximum;
        long proportional = (long)before.Current * after.Max / before.Max;
        if (Math.Abs(after.Current - proportional) <= 1 &&
            (after.Current != after.Max || before.Current == before.Max)) return HealthOutcome.Percentage;
        if (after.Current == after.Max && before.Current < before.Max) return HealthOutcome.FullFallback;
        if (after.Current == Math.Min(before.Current, after.Max)) return HealthOutcome.Absolute;
        return after.Current == after.Max ? HealthOutcome.FullFallback : HealthOutcome.OtherNative;
    }

    public static GuardFacts GuardTemplateFacts(Guid id, TemplateInfo? stock, bool saved)
    {
        if (!MatchesTransientTemplate(id, stock) || saved) return GuardFacts.None;
        if (IsGuardController(id)) return GuardFacts.VerifiedNative | GuardFacts.Controller;
        return Catalog.ContainsKey(id) ? GuardFacts.VerifiedNative : GuardFacts.None;
    }

    public static bool MatchesSummonSource(Guid template, Guid observed, LifeKey captured, LifeKey live,
        LifeKey child, bool stockHostile) =>
        IsSummonSource(template, observed) && captured.Serial != 0 && captured == live &&
        captured.Id != child.Id && stockHostile;

    public static bool AllowsSummon(ThreatSettings settings, bool summon) => !summon || settings.ScaleHostileSummons;

    public static bool IndependentOwnerParent(LifeKey parent, LifeKey owner, LifeKey child, EncounterOrigin origin) =>
        parent.Serial != 0 && parent.Id != owner.Id && parent.Id != child.Id && origin == EncounterOrigin.StockSpawner;

    public static Protection OwnershipProtection(bool managed, bool playerOwnedOrTamed,
        bool needsVerifiedOwner, bool verifiedHostileOwner)
    {
        Protection protection = Protection.None;
        if (managed) protection |= Protection.ModOwned;
        if (playerOwnedOrTamed) protection |= Protection.PlayerOwned;
        if (needsVerifiedOwner && !verifiedHostileOwner) protection |= Protection.UnverifiedOwner;
        return protection;
    }

    public static GuardObservation ClassifyGuard(GuardFacts facts, bool temporaryPlayerEligible) => facts switch
    {
        _ when facts.HasFlag(GuardFacts.Owned) => new(GuardTarget.Friendly, "confirmed player owner or tamed animal"),
        _ when facts.HasFlag(GuardFacts.Managed) => new(GuardTarget.Unverified, "managed guard target"),
        _ when facts.HasFlag(GuardFacts.Player) && temporaryPlayerEligible =>
            new(GuardTarget.TemporaryPlayer, "player guard duty on an independent natural hostile"),
        _ when facts.HasFlag(GuardFacts.Player) => new(GuardTarget.Player, "guarded a player"),
        _ when facts.HasFlag(GuardFacts.Friendly) => new(GuardTarget.Friendly, "native friendly or domestic identity"),
        _ when !facts.HasFlag(GuardFacts.VerifiedNative) =>
            new(GuardTarget.Unverified, "guard target is not a verified transient stock actor"),
        _ when facts.HasFlag(GuardFacts.Controller) => new(GuardTarget.StockObject, "verified native hostile group controller"),
        _ when facts.HasFlag(GuardFacts.NativeHostile) => new(GuardTarget.Hostile, "verified independent native hostile"),
        _ => new(GuardTarget.Unverified, "live guard target has no verified hostile or friendly identity"),
    };

    public static bool AllowsTemporaryAllegiance(EnemyDefinition definition) =>
        definition.Faction is EnemyFaction.WildBeast or EnemyFaction.Vukah;

    public static bool MatchesNaturalIdentity(EnemyDefinition definition, Faction stock, Faction live,
        bool nativeEnemy)
    {
        Faction expected = definition.Faction switch
        {
            EnemyFaction.Fogger => Faction.Fogger, EnemyFaction.Scavenger => Faction.Scavenger,
            EnemyFaction.Vukah => Faction.Vukah, EnemyFaction.WildBeast => Faction.WildBeast,
            EnemyFaction.Skeleton => Faction.Skeleton, EnemyFaction.Cyclops => Faction.Cyclops,
            EnemyFaction.Drak => Faction.Drak, EnemyFaction.Ancients => Faction.Ancients, EnemyFaction.HitOthers => Faction.HitOthers,
            _ => Faction.None,
        };
        if (!nativeEnemy || expected == Faction.None || expected != stock)
            return false;
        return live == stock || AllowsTemporaryAllegiance(definition) && live is Faction.PlayerAlly or Faction.Wildlife;
    }

    private static void LoadCatalog()
    {
        using var resource = typeof(ThreatPolicy).Assembly.GetManifestResourceStream("HostileCatalog.tsv") ??
            throw new InvalidDataException("The Rising Threat eligibility index is missing.");
        using var reader = new StreamReader(resource);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var cells = line.Split('\t');
            if (cells is ["G", var guard] && Guid.TryParseExact(guard, "D", out var guardId))
            {
                GuardControllers.Add(guardId);
                continue;
            }
            if (cells is [("S" or "P") and var sourceKind, var spawner, var child, ("0" or "1") and var dungeon] &&
                Guid.TryParseExact(spawner, "D", out var spawnerId) && Guid.TryParseExact(child, "D", out var childId))
            {
                AuthoredSources.Add((spawnerId, childId), (sourceKind == "S", dungeon == "1"));
                AuthoredCombatants.Add(childId);
                continue;
            }
            if (cells is ["O", var summon, var owner] &&
                Guid.TryParseExact(summon, "D", out var summonId) && Guid.TryParseExact(owner, "D", out var ownerId))
            {
                if (!Summons.TryGetValue(summonId, out var owners)) Summons.Add(summonId, owners = []);
                owners.Add(ownerId);
                continue;
            }
            if (cells is ["H", var hostile] && Guid.TryParseExact(hostile, "D", out var hostileId))
            {
                HostileSummonForms.Add(hostileId);
                continue;
            }
            if (cells is ["T", var trigger, var output] &&
                Guid.TryParseExact(trigger, "D", out var triggerId) && Guid.TryParseExact(output, "D", out var outputId))
            {
                Triggers.Add((triggerId, outputId));
                TriggeredCombatants.Add(outputId);
                AuthoredCombatants.Add(outputId);
                continue;
            }
            if (cells is ["L", var linkParent, var linkChild] &&
                Guid.TryParseExact(linkParent, "D", out var linkParentId) && Guid.TryParseExact(linkChild, "D", out var linkChildId))
            {
                LinkedBodies.Add((linkParentId, linkChildId));
                continue;
            }
            if (cells is ["X", var excluded, var kind, var reason] && Guid.TryParseExact(excluded, "D", out var excludedId) &&
                Enum.TryParse<CatalogExclusion>(kind, out var exclusion))
            {
                Excluded.Add(excludedId, (exclusion, reason));
                continue;
            }
            if (cells.Length != 5 || !Guid.TryParseExact(cells[0], "D", out var id) || id == Guid.Empty ||
                !Enum.TryParse<EnemyFaction>(cells[1], out var faction) || !Enum.IsDefined(faction) || faction == EnemyFaction.Unknown ||
                !Enum.TryParse<EnemyRank>(cells[2], out var rank) || !Enum.IsDefined(rank) ||
                cells[3] is not ("0" or "1") || cells[4] is not ("0" or "1"))
                throw new InvalidDataException($"Invalid Rising Threat eligibility index row for {cells[0]}.");
            Catalog.Add(id, new EnemyDefinition(faction, rank, cells[3] == "1", cells[4] == "1"));
        }
    }

    public static OriginEvidence LiveSpawnerOrigin(string? name, bool root, EnemyRank rank, Guid id, Guid child,
        TemplateInfo? stock)
    {
        bool verifiedRoot = root && MatchesTransientTemplate(id, stock);
        if (verifiedRoot && IsGuardController(id)) return new(EncounterOrigin.StockSpawner);
        return SpawnerOrigin(name, verifiedRoot && (stock!.Shipped || AuthoredSources.ContainsKey((id, child))), rank, id, child);
    }

    public static OriginEvidence SpawnerOrigin(string? name, bool verifiedRoot, EnemyRank rank,
        Guid spawner = default, Guid child = default)
    {
        if (name is null) return default;
        bool dungeon = DungeonSpawner.IsMatch(name);
        if (verifiedRoot && AuthoredSources.TryGetValue((spawner, child), out var authored))
        {
            dungeon |= authored.Dungeon;
            if (authored.ReviewedEncounter) return new(EncounterOrigin.StockSpawner, dungeon);
        }
        if (SpecialSpawner.IsMatch(name)) return new(EncounterOrigin.Protected, dungeon);
        if (!verifiedRoot) return new(EncounterOrigin.Contradictory, dungeon);
        bool authoredSpawner = name.StartsWith("Spawnpoint", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("GroupSpawner", StringComparison.OrdinalIgnoreCase);
        if (!authoredSpawner) return new(EncounterOrigin.Contradictory, dungeon);
        if (BossSpawner.IsMatch(name) && rank != EnemyRank.Boss ||
            EliteSpawner.IsMatch(name) && rank == EnemyRank.Ordinary)
            return new(EncounterOrigin.Contradictory, dungeon);
        return new(EncounterOrigin.StockSpawner, dungeon);
    }

    public static EncounterOrigin Combine(EncounterOrigin first, EncounterOrigin second) => first > second ? first : second;

    public static string? Exclusion(EnemyDefinition definition, EnemyFaction liveFaction, bool nativeEnemy,
        bool protectedActor, bool owned, EncounterOrigin origin)
    {
        if (protectedActor || owned || origin == EncounterOrigin.Protected) return "protected actor or encounter";
        if (origin == EncounterOrigin.Contradictory) return "contradictory live origin";
        if (!nativeEnemy || definition.Faction == EnemyFaction.Unknown || definition.Faction != liveFaction)
            return "unsupported native AI or faction mismatch";
        return null;
    }

    public static bool CategoryEnabled(ThreatSettings settings, EnemyDefinition definition) =>
        (!definition.Dungeon || settings.ScaleDungeonEnemies) &&
        (definition.Rank != EnemyRank.Boss || settings.ScaleBosses) &&
        (definition.Rank != EnemyRank.Elite || settings.ScaleEliteEnemies) &&
        (definition.Faction switch
        {
            EnemyFaction.Fogger => settings.ScaleFell,
            EnemyFaction.Scavenger => settings.ScaleScavengers,
            EnemyFaction.Vukah => settings.ScaleVukah,
            EnemyFaction.WildBeast => settings.ScaleHostileWildlife,
            EnemyFaction.Skeleton or EnemyFaction.Cyclops or EnemyFaction.Drak or EnemyFaction.Ancients or EnemyFaction.HitOthers =>
                settings.ScaleOtherHostiles,
            _ => false,
        });

    public static int Offset(ThreatSettings settings, EnemyRank rank) => rank switch
    {
        EnemyRank.Boss => settings.BossLevelOffset,
        EnemyRank.Elite => settings.EliteLevelOffset,
        _ => 0,
    };

    public static int CategoryTarget(ThreatSettings settings, int target, EnemyRank rank) =>
        Math.Clamp(target + Offset(settings, rank), 1, settings.MaximumScalingTarget);

    private static bool Varies(ThreatSettings settings, EnemyRank rank) =>
        settings.EnableLevelVariation && settings.VariationChance > 0 &&
        (rank != EnemyRank.Boss || settings.VaryBossLevels) && (rank != EnemyRank.Elite || settings.VaryEliteLevels);

    public static (int Min, int Max) Preview(ThreatSettings settings, int worldTarget, EnemyRank rank)
    {
        int category = CategoryTarget(settings, worldTarget, rank);
        return Varies(settings, rank)
            ? (Math.Max(1, category - settings.MaximumLevelsBelow), Math.Min(settings.MaximumScalingTarget, category + settings.MaximumLevelsAbove))
            : (category, category);
    }

    public static Adjustment Plan(ThreatSettings settings, EnemyDefinition enemy, int worldTarget, int original, int maximum, LifeKey life)
    {
        int offset = Offset(settings, enemy.Rank);
        int category = CategoryTarget(settings, worldTarget, enemy.Rank);
        int bounded = Math.Min(category, maximum);
        int varied = 0;
        int level = original;
        if (settings.AdjustsEnemies && CategoryEnabled(settings, enemy))
        {
            if (original > bounded && settings.ScaleHigherEnemies && (enemy.Rank != EnemyRank.Boss || settings.LowerBosses))
                level = bounded;
            else if (original < bounded && settings.ScaleWeakerEnemies)
            {
                uint chance = Roll(life, 0x9e3779b9);
                if (Varies(settings, enemy.Rank) && chance % 100 < settings.VariationChance)
                {
                    uint span = (uint)(settings.MaximumLevelsBelow + settings.MaximumLevelsAbove + 1);
                    varied = (int)(Roll(life, 0x85ebca6b) % span) - settings.MaximumLevelsBelow;
                }
                level = Math.Max(original, Math.Clamp(category + varied, 1, Math.Min(maximum, settings.MaximumScalingTarget)));
            }
        }
        return new(category, offset, varied, level);
    }

    // Stateless integer mixing gives the same two samples to every observer of a
    // lifetime. The two draws are separated so selection does not bias the offset.
    internal static uint Roll(LifeKey life, uint salt)
    {
        unchecked
        {
            uint x = life.Id * 0x9e3779b9 ^ (uint)life.Serial ^ (uint)(life.Serial >> 32) * 0x85ebca6b ^ salt;
            x ^= x >> 16;
            x *= 0x7feb352d;
            x ^= x >> 15;
            x *= 0x846ca68b;
            return x ^ (x >> 16);
        }
    }
}
