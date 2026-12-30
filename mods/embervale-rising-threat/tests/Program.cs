using Embervale.RisingThreat;
using Kiln;

int assertions = 0;
void Equal<T>(T expected, T actual, string note)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"{note}: expected {expected}; got {actual}.");
    assertions++;
}

var defaults = new ThreatSettings();

var unvaried = defaults with { EnableLevelVariation = false };
var ordinaryFell = new EnemyDefinition(EnemyFaction.Fogger, EnemyRank.Ordinary, false, false);
var baselineKey = new LifeKey(17, 1);
int Upward(int original, int maximum, int target) =>
    ThreatPolicy.Plan(unvaried, ordinaryFell, target, original, maximum, baselineKey).Level;

int[] targets = [3, 8, 13, 18, 23, 28, 33, 38, 43, 48, 48];
for (int i = 0; i < targets.Length; i++)
{
    Equal<int?>(targets[i], defaults.Target(i + 1), $"Flame {i + 1}");
    Equal(2, ThreatSettings.BaseCeiling(i + 1) - targets[i], "default headroom");
}
foreach (int? invalid in new int?[] { null, -1, 0, 12, int.MaxValue })
    Equal<int?>(null, defaults.Target(invalid), "unavailable or invalid Flame");
Equal<int?>(24, (defaults with { LevelsPerFlame = 6, TargetLevelOffset = 0 }).Target(4), "custom scale");
Equal<int?>(21, (defaults with { TargetLevelOffset = 1 }).Target(4), "positive offset");
Equal<int?>(16, (defaults with { TargetLevelOffset = -4 }).Target(4), "negative offset");
Equal<int?>(9, (defaults with { MaximumScalingTarget = 9 }).Target(4), "custom maximum");
Equal<int?>(1, (defaults with { TargetLevelOffset = -20 }).Target(1), "floor");
Equal<int?>(50, (defaults with { LevelsPerFlame = 10, TargetLevelOffset = 20, MaximumScalingTarget = 50 }).Target(11), "valid upper range");
foreach (var bad in new ThreatSettings[]
{
    defaults with { LevelsPerFlame = 0 }, defaults with { LevelsPerFlame = int.MaxValue },
    defaults with { TargetLevelOffset = int.MinValue }, defaults with { TargetLevelOffset = 21 },
    defaults with { MaximumScalingTarget = 0 }, defaults with { MaximumScalingTarget = 51 },
    defaults with { DetectionRadius = 19 }, defaults with { DetectionRadius = 121 },
    defaults with { DetectionRadius = int.MaxValue },
})
    Equal(true, bad.Validate() is not null, "reject out-of-range settings");
foreach (int radius in new[] { 20, 80, 120 })
    Equal<string?>(null, (defaults with { DetectionRadius = radius }).Validate(), "valid radius");

foreach (int original in new[] { 1, 3, 14, 17, 18, 20, 25, 35, 50 })
    Equal(Math.Max(original, 18), Upward(original, 105, 18), $"upward-only original {original}");
foreach (int original in new[] { 3, 8, 12, 18, 25, 27, 28, 29, 35, 50 })
    Equal(Math.Max(original, 28), Upward(original, 105, defaults.Target(6)!.Value), $"Flame 6 original {original}");
Equal(15, Upward(3, 15, 18), "respect a lower native ceiling");
Equal(false, (defaults with { Enabled = false }).AdjustsEnemies, "master disable");
Equal(false, (defaults with { ScaleWeakerEnemies = false }).AdjustsEnemies, "scale disable");

Guid fell = new("01a0cbe7-2aac-4398-8c6f-1dedb7da705b");
Guid scavenger = new("016c2e66-30a1-494b-9682-35564756f011");
EnemyDefinition Definition(string id) =>
    ThreatPolicy.TryGet(new Guid(id), out var value) ? value : throw new InvalidOperationException("Expected " + id);
Equal(true, ThreatPolicy.CatalogCount >= 350, "expanded catalog is embedded");
foreach (var (id, faction, rank, dungeon) in new[]
{
    ("9da12de0-1762-4b47-9750-9c4ac90b743b", EnemyFaction.Fogger, EnemyRank.Ordinary, false),
    ("f17ad6ee-4e09-41a3-a341-607d3e316557", EnemyFaction.Fogger, EnemyRank.Ordinary, false),
    ("90c868d5-490d-429a-9d21-77fd1f483be0", EnemyFaction.Fogger, EnemyRank.Ordinary, false),
    ("01a0cbe7-2aac-4398-8c6f-1dedb7da705b", EnemyFaction.Fogger, EnemyRank.Ordinary, false),
    ("bba4d39f-7847-49e0-9508-19f3d0016cf2", EnemyFaction.Fogger, EnemyRank.Ordinary, false),
    ("59811b72-4e30-49b5-98f9-ccbca2050712", EnemyFaction.Fogger, EnemyRank.Ordinary, false),
    ("cb9938d0-299d-43ef-9918-9a626fee9c86", EnemyFaction.Fogger, EnemyRank.Ordinary, false),
    ("016c2e66-30a1-494b-9682-35564756f011", EnemyFaction.Scavenger, EnemyRank.Ordinary, false),
    ("87575915-bc75-4611-ab71-0cd4e79535b1", EnemyFaction.Scavenger, EnemyRank.Ordinary, false),
    ("7c3635d3-73bf-4955-a207-1d8b4edda664", EnemyFaction.Scavenger, EnemyRank.Ordinary, false),
    ("0dd19556-32a8-4ef7-909d-b548737f7c89", EnemyFaction.Scavenger, EnemyRank.Ordinary, false),
    ("5a916879-c9cc-47d8-bd30-9217d25b77e8", EnemyFaction.Scavenger, EnemyRank.Ordinary, false),
    ("d5d05217-52dc-467a-9192-26b4f661d8d9", EnemyFaction.Vukah, EnemyRank.Ordinary, false),
    ("f1d88c35-3a48-4943-8c0f-b279fa9bf45e", EnemyFaction.Vukah, EnemyRank.Ordinary, false),
    ("6b71e703-ec29-428c-aa0e-0f050fe187f1", EnemyFaction.Vukah, EnemyRank.Ordinary, false),
    ("478381c5-585f-4264-b373-dbb1ea596eca", EnemyFaction.WildBeast, EnemyRank.Ordinary, false),
    ("2aac8c47-2439-4fc2-be51-2d2932794d99", EnemyFaction.WildBeast, EnemyRank.Ordinary, false),
    ("be4bcc20-7808-4f29-a691-6dccf303fc8a", EnemyFaction.Drak, EnemyRank.Elite, false),
    ("134ab051-4b9a-4520-920d-c0ccb242b471", EnemyFaction.Ancients, EnemyRank.Ordinary, false),
    ("c1c781b9-7950-4e12-896d-91eb7f3a9f4c", EnemyFaction.Scavenger, EnemyRank.Boss, false),
    ("9c8e2008-7259-4114-b6fc-615f0f181c04", EnemyFaction.Vukah, EnemyRank.Boss, false),
    ("3e56df5f-6d99-43e4-86f7-bc9777f61e8f", EnemyFaction.Fogger, EnemyRank.Boss, false),
    ("153ef674-1470-4acc-b299-063899d8e7e8", EnemyFaction.Vukah, EnemyRank.Elite, false),
    ("56c5710b-68c8-477e-b518-54f233533367", EnemyFaction.Skeleton, EnemyRank.Ordinary, true),
    ("6c0c2f81-6da9-4687-8b8f-8d385ec4531f", EnemyFaction.Skeleton, EnemyRank.Elite, true),
    ("333ea93f-04f6-4bd2-b003-1582429dfb66", EnemyFaction.WildBeast, EnemyRank.Ordinary, false), // hostile melee bat
    ("1d3b6264-14c9-401a-8954-24fd605b8c80", EnemyFaction.WildBeast, EnemyRank.Ordinary, false), // territorial raven
    ("54c99a9f-d6d1-4cd9-84bb-dd001915ca98", EnemyFaction.WildBeast, EnemyRank.Ordinary, false), // caravan wolf
    ("c3bcf176-971c-49d4-9b16-ad07844e9c9e", EnemyFaction.Scavenger, EnemyRank.Ordinary, false), // patrol hound
    ("3f44d380-41f6-4be3-99b0-11dbfd0e496f", EnemyFaction.Scavenger, EnemyRank.Ordinary, false), // sabertooth escort
    ("ab5d89ef-7876-46b9-8990-f31bd0811a10", EnemyFaction.Scavenger, EnemyRank.Ordinary, false), // lore quest foe
    ("bba1038b-45fe-49bc-9597-30b3b2193ec9", EnemyFaction.Fogger, EnemyRank.Ordinary, false), // Banshee with kill knowledge
    ("a68e50b4-087d-4843-a1ea-d3d785ec2b1b", EnemyFaction.Skeleton, EnemyRank.Ordinary, true), // bone pile combatant
    ("2a24f118-e4c0-42ff-8968-5b384726f74b", EnemyFaction.Ancients, EnemyRank.Ordinary, false), // sleeping construct
    ("5ab0c6e6-6a36-4b7b-a7e7-06ca15dea42b", EnemyFaction.Ancients, EnemyRank.Ordinary, false), // tube reinforcement
    ("4932e495-d4b3-4aae-8266-bc395c8a2b78", EnemyFaction.HitOthers, EnemyRank.Ordinary, false), // native ranged spitter
    ("3852211a-760b-427f-8dbe-16250b4f3853", EnemyFaction.Fogger, EnemyRank.Ordinary, false),
    ("f4251f20-9db4-4110-a8f9-de1ed6e7b986", EnemyFaction.Fogger, EnemyRank.Ordinary, false),
    ("381cbf39-0358-4396-a9d5-706590cc327b", EnemyFaction.Fogger, EnemyRank.Boss, false),
    ("0d4998f9-b899-4d02-b774-82888ebc2e12", EnemyFaction.Fogger, EnemyRank.Boss, false),
    ("2a96cb70-4c58-42d9-82b1-2b3163ca0502", EnemyFaction.Fogger, EnemyRank.Boss, false),
    ("53ac8e28-15fd-4af4-ac24-82dacd61a12d", EnemyFaction.Skeleton, EnemyRank.Boss, true),
    ("67a47b1c-d594-427d-80c7-7369d2dbbf3b", EnemyFaction.Skeleton, EnemyRank.Boss, true),
    ("a2338abb-d69b-42a0-a6a5-785c270c8854", EnemyFaction.Skeleton, EnemyRank.Ordinary, true),
    ("320ce6f3-e1ed-43bd-91a5-e3a76e530a2c", EnemyFaction.Fogger, EnemyRank.Boss, false),
})
{
    var enemy = Definition(id);
    Equal((faction, rank, dungeon), (enemy.Faction, enemy.Rank, enemy.Dungeon), "catalog role " + id);
    Equal<string?>(null, ThreatPolicy.Exclusion(enemy, faction, true, false, false, EncounterOrigin.Missing),
        "verified independent actor can lack a live parent");
}
foreach (var (name, id) in new[]
{
    ("tutorial Fell", "87f14592-3b53-4c9d-b8a1-b8017f240860"),
    ("boss weak point", "6d5ab84c-ae56-4939-a17d-cec857a2a182"),
    ("Player summon", "ef0c170d-0653-4517-88a7-0c4c9aba8139"),
    ("passive bunny", "1b8afedd-e02c-4746-88ff-c4367b53fa8e"),
})
    Equal(false, ThreatPolicy.TryGet(new(id), out _), name + " is excluded");
Equal(false, ThreatPolicy.TryGet(Guid.Empty, out _), "unknown GUID fails closed");
var fallbackId = new Guid("31ed84cf-8a3c-4b1d-9a3f-ef8aaa47e410");
var fallback = new RuntimeTraits(fallbackId, Faction.Fogger, CreatureKind.Enemy,
    CreatureFlags.Catalog | CreatureFlags.Loaded, EnemyFeatures.Combat, true, true, false, false, false);
Equal(false, ThreatPolicy.TryGet(fallbackId, out _), "fallback actor is not in the generated combat index");
Equal(true, ThreatPolicy.TryClassifyRuntime(fallback, out var fallbackDefinition), "independent stock AI can establish natural hostility at runtime");
Equal(EnemyFaction.Fogger, fallbackDefinition.Faction, "runtime family comes from the natural template");
Equal(Protection.None, ThreatPolicy.CombatTemplateProtection(fallbackId, fallbackId, fallbackId, fallbackId,
    new TemplateInfo(fallbackId, "", "", TemplateKind.Creature, false, true, true), false, false, true),
    "verified runtime stock identity does not depend on bundled metadata");
Equal(EnemyRank.Boss, ThreatPolicy.TryClassifyRuntime(fallback with { Boss = true, Flags = fallback.Flags | CreatureFlags.Phases },
    out var runtimeBoss) ? runtimeBoss.Rank : EnemyRank.Ordinary, "native phased boss keeps boss rank");
foreach (var insufficient in new[]
{
    fallback with { VerifiedTransient = false }, fallback with { ExecutableArsenal = false },
    fallback with { Flags = CreatureFlags.Loaded | CreatureFlags.Runtime },
    fallback with { Flags = fallback.Flags | CreatureFlags.Weakspot },
    fallback with { Features = EnemyFeatures.Roaming }, fallback with { NaturalFaction = Faction.PlayerAlly },
    fallback with { NaturalFaction = Faction.Wildlife }, fallback with { NaturalFaction = Faction.FarmAnimal },
    fallback with { NaturalFaction = Faction.HitOthers }, fallback with { Kind = CreatureKind.Villager },
    fallback with { Template = new("52b5fdd0-bf11-473d-b935-10df558b7b5f"), NaturalFaction = Faction.WildBeast },
})
    Equal(false, ThreatPolicy.TryClassifyRuntime(insufficient, out _), "one combat signal cannot authorize a neutral, unsafe or unknown entity");
var trigger = new Guid("792ea545-64cf-470d-b2c5-7cbf987c172e");
var calcified = new Guid("f4251f20-9db4-4110-a8f9-de1ed6e7b986");
Equal(true, ThreatPolicy.IsTriggered(calcified), "calcified soldier is a true environmental output");
Equal(true, ThreatPolicy.IsTriggerSource(calcified, trigger), "verified stock prop triggers its exact hostile output");
Equal(false, ThreatPolicy.IsTriggerSource(calcified, fallbackId), "unrelated trigger lacks this source relationship");
Equal(false, ThreatPolicy.TryGet(trigger, out _), "the static source prop cannot be scaled");
foreach (var state in new[] { EnemyState.Spawning, EnemyState.Start, EnemyState.Combat, EnemyState.ControlledByAttack,
    EnemyState.Investigate, EnemyState.MoveToMarker, EnemyState.Patrol, EnemyState.Roaming, EnemyState.Flee,
    EnemyState.Stunned, EnemyState.Circling, EnemyState.BlockProjectile, EnemyState.Hit, EnemyState.Invalid })
{
    var emerging = new Life(new(65917, 101), calcified, 0, Discovery.Early, default) { Definition = ordinaryFell, WasInjured = true };
    var snapshot = new Reading(15, 100, true, 1, 556, State: state);
    Equal(Decision.Wait, emerging.Evaluate(snapshot, 150, 28, unvaried, true).Result, $"initial usable stats sampled in {state}");
    Equal((Decision.Raise, 28), emerging.Evaluate(snapshot, 250, 28, unvaried, true),
        $"living injured enemy can scale in {state}");
}
Equal(false, new Reading(15, 100, true, 5, 556, State: EnemyState.Dead).CanWrite, "dead AI state defeats a stale positive health read");
Equal(false, new Reading(15, 100, true, 0, 556, State: EnemyState.Spawning).CanWrite, "zero HP is not a living snapshot");
var injuredBefore = new Health(225, 556, false, true, false);
Equal(HealthOutcome.Percentage, ThreatPolicy.ObserveNativeHealth(injuredBefore, new(501, 1239, false, true, false), false),
    "stock recalculation can preserve remaining health share");
Equal(HealthOutcome.Absolute, ThreatPolicy.ObserveNativeHealth(injuredBefore, new(225, 1239, false, true, false), false),
    "absolute preservation recognized without a correction");
Equal(HealthOutcome.FullFallback, ThreatPolicy.ObserveNativeHealth(injuredBefore, new(1239, 1239, false, true, false), false),
    "native initial full fill observed without adding a health write");
Equal(HealthOutcome.DamageObserved, ThreatPolicy.ObserveNativeHealth(injuredBefore, new(501, 1239, false, true, false), true),
    "intervening damage prevents attributing the observed ratio to scaling");
Equal(HealthOutcome.Dead, ThreatPolicy.ObserveNativeHealth(injuredBefore, new(0, 1239, true, true, false), true),
    "death remains terminal even after an observed hit");
Equal(HealthOutcome.UnchangedMaximum, ThreatPolicy.ObserveNativeHealth(injuredBefore, new(225, 556, false, true, false), false),
    "delayed recalculation cannot be called health preservation");
Equal(HealthOutcome.Percentage, ThreatPolicy.ObserveNativeHealth(new(500, 1000, false, true, false),
    new(125, 250, false, true, false), false), "downward native ratio remains observable");
Equal(true, ThreatPolicy.LevelFieldIsUncontested(0, 0, false), "unlayered creatures can be adjusted");
Equal(true, ThreatPolicy.LevelFieldIsUncontested(2, 2, false), "private-copy-only evidence permits coexistence");
Equal(false, ThreatPolicy.LevelFieldIsUncontested(2, 1, false), "aggregate extra field ownership remains unresolved");
Equal(false, ThreatPolicy.LevelFieldIsUncontested(1, 1, true), "positive external level history overrides private-copy evidence");
TemplateInfo EngineTemplate(Guid id, string name = "", TemplateKind kind = TemplateKind.Creature) =>
    new(id, name, "", kind, Shipped: false, LoadedByGame: true, NeverSaved: true);

using (var catalogReader = new StreamReader(typeof(ThreatPolicy).Assembly.GetManifestResourceStream("HostileCatalog.tsv")!))
{
    int checkedDefinitions = 0;
    while (catalogReader.ReadLine() is { } row)
    {
        if (!Guid.TryParseExact(row.Split('\t')[0], "D", out var id)) continue;
        var unshipped = EngineTemplate(id);
        Equal(Protection.None, ThreatPolicy.CombatTemplateProtection(id, id, id, id, unshipped, false, false),
            "engine-only metadata qualifies the exact stock GUID " + id);
        Equal(Protection.None, ThreatPolicy.CombatTemplateProtection(id, id, id, id, unshipped with { Shipped = true }, false, false),
            "bundled metadata still qualifies the same stock GUID " + id);
        checkedDefinitions++;
    }
    Equal(ThreatPolicy.CatalogCount, checkedDefinitions, "both metadata representations are checked across the entire combat roster");
}

Guid crossbowOne = new("f53503e7-ff10-4703-8635-55e4c406252f");
Guid crossbowTwo = new("0dd19556-32a8-4ef7-909d-b548737f7c89");
Guid meleeHound = new("70757d66-585a-4e4a-9d22-1e4a07ea50a6");
foreach (var (id, entity, serial, inCombat) in new[]
{
    (crossbowOne, 35349u, 3458765349537224309ul, true),
    (crossbowOne, 35363u, 3458765349603890977ul, true),
    (crossbowTwo, 35427u, 3458765351487224348ul, false),
    (meleeHound, 35401u, 3458765350387224326ul, false),
})
{
    var definition = Definition(id.ToString());
    Equal(Protection.None, ThreatPolicy.CombatTemplateProtection(id, id, id, id, EngineTemplate(id), false, false),
        "dedicated-server Scavenger admission " + entity);
    Equal(true, ThreatPolicy.MatchesNaturalIdentity(definition, Faction.Scavenger, Faction.Scavenger, true),
        "the exact Scavenger template still requires matching independent live AI");
    var candidate = new Life(new(entity, serial), id, 0, Discovery.Nearby, default) { Definition = definition };
    var first = new Reading(7, 105, true, 193, 193, State: inCombat ? EnemyState.Combat : EnemyState.Patrol);
    Equal(Decision.Wait, candidate.Evaluate(first, 150, 28, unvaried, true).Result,
        "real Scavenger encounter samples initialized stats " + entity);
    Equal((Decision.Raise, 28), candidate.Evaluate(first, 250, 28, unvaried, true),
        "level-7 Scavenger reaches the Flame 6 target without waiting for combat to end");
}

Guid unknownClone = new("6d94ddc6-6cae-4688-8999-e88a1c30e56a");
var engineCrossbow = EngineTemplate(crossbowOne, "Enemy_Scavenger_Ranger_Crossbow01");
Equal(Protection.UnverifiedTemplate, ThreatPolicy.CombatTemplateProtection(unknownClone, unknownClone, unknownClone,
    unknownClone, EngineTemplate(unknownClone, engineCrossbow.Name), false, false), "matching name does not authorize a custom GUID");
Equal(Protection.IdentityMismatch, ThreatPolicy.CombatTemplateProtection(crossbowOne, crossbowTwo, crossbowOne,
    crossbowOne, engineCrossbow, false, false), "actor template mismatch remains protected");
Equal(Protection.IdentityMismatch, ThreatPolicy.CombatTemplateProtection(crossbowOne, crossbowOne, crossbowOne,
    crossbowOne, engineCrossbow with { Id = unknownClone }, false, false), "Spawn.Template GUID mismatch remains protected");
Equal(Protection.RuntimeTemplate, ThreatPolicy.CombatTemplateProtection(crossbowOne, crossbowOne, crossbowOne,
    crossbowOne, engineCrossbow, true, false), "the runtime template flag still protects a matching GUID");
Equal(Protection.Persistent, ThreatPolicy.CombatTemplateProtection(crossbowOne, crossbowOne, crossbowOne,
    crossbowOne, engineCrossbow with { NeverSaved = false }, false, false), "live persistence overrides the stock catalog");

var crossbowRoot = EngineTemplate(new("72f8bdf7-412f-4512-986b-b9f10ca27f77"),
    "Spawnpoint_POI_Enemy_Scavenger_Ranger_Crossbow", TemplateKind.Other);
foreach (var id in new[] { crossbowOne, crossbowTwo })
    Equal(EncounterOrigin.StockSpawner, ThreatPolicy.LiveSpawnerOrigin(crossbowRoot.Name, true, EnemyRank.Ordinary,
        crossbowRoot.Id, id, crossbowRoot).Origin, "exact stock crossbow spawner link bypasses the bundled table gap");
Equal(EncounterOrigin.Contradictory, ThreatPolicy.LiveSpawnerOrigin(crossbowRoot.Name, true, EnemyRank.Ordinary,
    crossbowRoot.Id, meleeHound, crossbowRoot).Origin, "the same root cannot authorize an unrelated template");
Equal(EncounterOrigin.Contradictory, ThreatPolicy.LiveSpawnerOrigin(crossbowRoot.Name, true, EnemyRank.Ordinary,
    unknownClone, crossbowOne, crossbowRoot with { Id = unknownClone }).Origin, "a lookalike spawner cannot use a native pair");
Equal(EncounterOrigin.Contradictory, ThreatPolicy.LiveSpawnerOrigin(crossbowRoot.Name, false, EnemyRank.Ordinary,
    crossbowRoot.Id, crossbowOne, crossbowRoot).Origin, "nested or managed root cannot use the native pair");
Equal(EncounterOrigin.Contradictory, ThreatPolicy.LiveSpawnerOrigin(crossbowRoot.Name, true, EnemyRank.Ordinary,
    crossbowRoot.Id, crossbowOne, crossbowRoot with { NeverSaved = null }).Origin, "unknown spawner persistence cannot establish provenance");
foreach (var (id, kind, label) in new[]
{
    ("1a2d46a7-cdc5-4592-829e-c13ebf0e14ae", CatalogExclusion.Passive, "wild goat"),
    ("1b8afedd-e02c-4746-88ff-c4367b53fa8e", CatalogExclusion.Passive, "native bunny"),
    ("1ce5ac27-d8b1-4fa8-92db-f568994d080f", CatalogExclusion.Passive, "domestic cat"),
    ("5d9c1829-69fc-4339-8bcc-5e62e63e9a31", CatalogExclusion.Passive, "domestic dog"),
    ("ae8c6943-f581-43ed-8e66-d1b07b2ea4f5", CatalogExclusion.Passive, "wild yak"),
    ("52b5fdd0-bf11-473d-b935-10df558b7b5f", CatalogExclusion.Passive, "wild Dune Armadillo with retaliatory form"),
    ("80b1dcc5-2314-48d8-af1e-16c6d8453a49", CatalogExclusion.Passive, "tamed Dune Armadillo"),
    ("a43040df-33b5-44a9-a8d9-55d91b1de66e", CatalogExclusion.Unresolved, "legacy Sanddigger combat form without natural hostile spawn proof"),
    ("c0a63232-1bbc-4951-aa0d-2bbb62b1625b", CatalogExclusion.Passive, "persistent domestic pet"),
    ("ef0c170d-0653-4517-88a7-0c4c9aba8139", CatalogExclusion.Friendly, "player summon"),
    ("10ae79dc-a6ed-4524-a40c-6e177b24928c", CatalogExclusion.Noncombat, "Scavenger guard controller"),
    ("6af17047-5071-478a-bf65-21e09cc23eff", CatalogExclusion.Noncombat, "dungeon hound guard controller"),
    ("6fef89eb-0c0f-433c-976a-52fcb1e676c6", CatalogExclusion.Noncombat, "Ancient projectile controller"),
    ("8460baab-b766-4e85-8cb6-25a3e8986be7", CatalogExclusion.Noncombat, "noncombat giant crab"),
    ("9e9a55a1-5912-4f00-90d5-235e54ea60a0", CatalogExclusion.Noncombat, "nonattacking HitOthers plant controller"),
})
{
    Equal(false, ThreatPolicy.TryGet(new(id), out _), label + " does not qualify");
    Equal(true, ThreatPolicy.TryGetExclusion(new(id), out var verdict), label + " has an audited reason");
    Equal(kind, verdict.Kind, label + " disposition");
}

Equal(true, Definition("cb9938d0-299d-43ef-9918-9a626fee9c86").HasPhases, "known ordinary caster phase");
Equal(false, ordinaryFell.HasPhases, "ordinary Fell phase-free baseline");
var wolf = Definition("478381c5-585f-4264-b373-dbb1ea596eca");
Equal(false, ThreatPolicy.CategoryEnabled(defaults with { ScaleHostileWildlife = false }, wolf), "wildlife switch");
Equal("protected actor or encounter", ThreatPolicy.Exclusion(wolf, EnemyFaction.WildBeast, true, false, true, EncounterOrigin.Missing), "owned or tame");
Equal("protected actor or encounter", ThreatPolicy.Exclusion(ordinaryFell, EnemyFaction.Fogger, true, true, false, EncounterOrigin.Missing), "protection with missing spawner");
Equal("unsupported native AI or faction mismatch", ThreatPolicy.Exclusion(ordinaryFell, EnemyFaction.Unknown, true, false, false, EncounterOrigin.Missing), "friendly faction");
Equal("unsupported native AI or faction mismatch", ThreatPolicy.Exclusion(ordinaryFell, EnemyFaction.Fogger, false, false, false, EncounterOrigin.Missing), "friendly actor kind");
Equal("unsupported native AI or faction mismatch", ThreatPolicy.Exclusion(default, EnemyFaction.Fogger, true, false, false, EncounterOrigin.Natural), "natural notification cannot approve unsupported template");
var stock = ThreatPolicy.SpawnerOrigin("Spawnpoint_POI_Enemy_Fogger_Depleted", true, EnemyRank.Ordinary);
Equal(EncounterOrigin.StockSpawner, stock.Origin, "verified stock spawner");
Equal(EncounterOrigin.Missing, ThreatPolicy.SpawnerOrigin(null, false, EnemyRank.Ordinary).Origin, "no live parent");
Equal(EncounterOrigin.StockSpawner, ThreatPolicy.Combine(stock.Origin, EncounterOrigin.Missing), "verified parent retired before later inspection");
var scripted = ThreatPolicy.SpawnerOrigin("Sparkworks_ScriptedEnemySpawn", true, EnemyRank.Ordinary).Origin;
Equal(EncounterOrigin.Protected, scripted, "scripted origin identified");
Equal("protected actor or encounter", ThreatPolicy.Exclusion(ordinaryFell, EnemyFaction.Fogger, true, false, false,
    ThreatPolicy.Combine(EncounterOrigin.Natural, scripted)), "confirmed scripted encounter with ordinary template");
Equal(EncounterOrigin.Protected, ThreatPolicy.Combine(scripted, EncounterOrigin.Missing), "retired parent does not erase protection");
var contradiction = ThreatPolicy.SpawnerOrigin("Spawnpoint_Trigger_Enemy_Scavenger_BossHealthBar", true, EnemyRank.Ordinary).Origin;
Equal("contradictory live origin", ThreatPolicy.Exclusion(ordinaryFell, EnemyFaction.Fogger, true, false, false, contradiction), "subordinate of boss spawner");
Equal(EncounterOrigin.Contradictory, ThreatPolicy.SpawnerOrigin("Spawnpoint_POI_Enemy_Fogger_Depleted", false, EnemyRank.Ordinary).Origin, "ownership or ancestry of live spawner is uncertain");
Equal<string?>(null, ThreatPolicy.Exclusion(ordinaryFell, EnemyFaction.Fogger, true, false, false, EncounterOrigin.Natural), "verified natural notification without a parent");
Equal<string?>(null, ThreatPolicy.Exclusion(ordinaryFell, EnemyFaction.Fogger, true, false, false, stock.Origin), "verified ordinary stock spawn");
Equal(new OriginEvidence(EncounterOrigin.StockSpawner, true),
    ThreatPolicy.SpawnerOrigin("Spawnpoint_HollowHall_Dungeon_Mage", true, EnemyRank.Ordinary), "stock dungeon origin is positive evidence");

foreach (Guid templateId in new[] { fell, scavenger })
{
    var enemy = Definition(templateId.ToString());
    var origin = ThreatPolicy.SpawnerOrigin(null, false, enemy.Rank);
    Equal(false, origin.Origin == EncounterOrigin.StockSpawner, "dev.1 requires a live root spawner");
    Equal<string?>(null, ThreatPolicy.Exclusion(enemy, enemy.Faction, true, false, false, origin.Origin), "ordinary evidence still suffices");
    var camp = new Life(new(7, 3), templateId, 0, Discovery.Nearby, default) { Definition = enemy };
    var snapshot = new Reading(3, 105, true, 135, 135);
    Equal(Decision.Wait, camp.Evaluate(snapshot, 150, defaults.Target(6), unvaried, true).Result, "first camp observation");
    Equal((Decision.Raise, 28), camp.Evaluate(snapshot, 300, defaults.Target(6), unvaried, true), "Flame 6 camp regression reaches 28 with variation off");
}

var boss = Definition("c1c781b9-7950-4e12-896d-91eb7f3a9f4c");
var elite = Definition("6c0c2f81-6da9-4687-8b8f-8d385ec4531f");
var adjustedRanks = defaults with { BossLevelOffset = 2, EliteLevelOffset = 1 };
Equal(30, ThreatPolicy.Plan(adjustedRanks, boss, 28, 6, 105, baselineKey).Level, "positive boss offset, no elite stacking");
Equal(29, ThreatPolicy.Plan(adjustedRanks, elite, 28, 6, 105, baselineKey).Level, "positive elite offset");
Equal(26, ThreatPolicy.Plan(adjustedRanks with { BossLevelOffset = -2 }, boss, 28, 6, 105, baselineKey).Level, "negative boss offset");
Equal(27, ThreatPolicy.Plan(adjustedRanks with { EliteLevelOffset = -1 }, elite, 28, 6, 105, baselineKey).Level, "negative elite offset");
Equal(29, ThreatPolicy.Plan(adjustedRanks with { BossLevelOffset = 10 }, boss, 28, 6, 29, baselineKey).Level, "native boss ceiling");
Equal(48, ThreatPolicy.CategoryTarget(adjustedRanks, 48, EnemyRank.Boss), "endgame offset constrained at default ceiling");
Equal(50, ThreatPolicy.CategoryTarget(adjustedRanks with { MaximumScalingTarget = 50 }, 48, EnemyRank.Boss), "raised ceiling permits endgame offset");
Equal(1, ThreatPolicy.CategoryTarget(defaults with { BossLevelOffset = -10 }, 3, EnemyRank.Boss), "category floor");
Equal(false, ThreatPolicy.CategoryEnabled(defaults with { ScaleScavengers = false }, boss), "a disabled family also disables its bosses");
Equal(false, ThreatPolicy.CategoryEnabled(defaults with { ScaleBosses = false }, boss), "boss toggle");
Equal(false, ThreatPolicy.CategoryEnabled(defaults with { ScaleEliteEnemies = false }, elite), "elite toggle");
Equal(false, ThreatPolicy.CategoryEnabled(defaults with { ScaleDungeonEnemies = false }, elite), "dungeon veto applies to elite");
Equal(false, ThreatPolicy.CategoryEnabled(defaults with { ScaleDungeonEnemies = false }, boss with { Dungeon = true }), "dungeon veto applies to boss");
Equal(false, ThreatPolicy.CategoryEnabled(defaults with { ScaleOtherHostiles = false }, elite), "skeleton family toggle");
Equal(false, ThreatPolicy.CategoryEnabled(defaults with { ScaleFell = false }, ordinaryFell), "Fell family toggle");
Equal(false, ThreatPolicy.CategoryEnabled(defaults with { ScaleVukah = false }, new(EnemyFaction.Vukah, EnemyRank.Ordinary, false, false)), "Vukah family toggle");

var negativeKey = Enumerable.Range(1, 64).Select(n => new LifeKey((uint)n, 1))
    .First(id => ThreatPolicy.Plan(defaults, ordinaryFell, 28, 6, 105, id).Variation == -2);
var positiveSettings = defaults with { MaximumLevelsBelow = 0, MaximumLevelsAbove = 2 };
var positiveKey = Enumerable.Range(1, 64).Select(n => new LifeKey((uint)n, 1))
    .First(id => ThreatPolicy.Plan(positiveSettings, ordinaryFell, 28, 6, 105, id).Variation == 2);
Equal((26, 28), ThreatPolicy.Preview(defaults, 28, EnemyRank.Ordinary), "ordinary default preview");
Equal((29, 29), ThreatPolicy.Preview(adjustedRanks, 28, EnemyRank.Elite), "elite default preview");
Equal((30, 30), ThreatPolicy.Preview(adjustedRanks, 28, EnemyRank.Boss), "boss default preview");
Equal((28, 28), ThreatPolicy.Preview(defaults with { VariationChance = 0 }, 28, EnemyRank.Ordinary), "zero chance preview");
Equal(28, ThreatPolicy.Plan(defaults with { VariationChance = 0 }, ordinaryFell, 28, 6, 105, negativeKey).Level, "zero chance yields baseline");
Equal(28, ThreatPolicy.Plan(defaults with { MaximumLevelsBelow = 0 }, ordinaryFell, 28, 6, 105, negativeKey).Level, "zero range");
Equal(26, ThreatPolicy.Plan(defaults, ordinaryFell, 28, 6, 105, negativeKey).Level, "full chance negative roll");
Equal(27, ThreatPolicy.Plan(defaults, ordinaryFell, 28, 27, 105, negativeKey).Level, "variation respects original level");
Equal(30, ThreatPolicy.Plan(positiveSettings, ordinaryFell, 28, 6, 105, positiveKey).Level, "positive roll");
Equal(29, ThreatPolicy.Plan(positiveSettings, ordinaryFell, 28, 29, 105, positiveKey).Level, "positive roll leaves stronger enemy alone");
Equal(28, ThreatPolicy.Plan(positiveSettings, ordinaryFell, 28, 28, 105, positiveKey).Level, "at-target enemy remains native");
Equal(48, ThreatPolicy.Plan(positiveSettings, ordinaryFell, 47, 4, 105, positiveKey).Level, "variation respects mod ceiling");
Equal(29, ThreatPolicy.Plan(positiveSettings, ordinaryFell, 28, 4, 29, positiveKey).Level, "variation respects native ceiling");
Equal(28, ThreatPolicy.Plan(defaults, boss, 28, 6, 105, negativeKey).Level, "boss variation defaults off");
Equal(26, ThreatPolicy.Plan(defaults with { VaryBossLevels = true }, boss, 28, 6, 105, negativeKey).Level, "boss variation opt-in");
Equal(28, ThreatPolicy.Plan(defaults, elite, 28, 6, 105, negativeKey).Level, "elite variation defaults off");
Equal(26, ThreatPolicy.Plan(defaults with { VaryEliteLevels = true }, elite, 28, 6, 105, negativeKey).Level, "elite variation opt-in");
Equal(false, ThreatPolicy.Roll(positiveKey, 0x85ebca6b) ==
    ThreatPolicy.Roll(positiveKey with { Serial = positiveKey.Serial + 1 }, 0x85ebca6b), "reused ID gets fresh incarnation sample");
foreach (var (up, down, weak, strong) in new[]
{
    (true, false, 28, 35), (false, true, 18, 28), (true, true, 28, 28), (false, false, 18, 35),
})
{
    var mode = unvaried with { ScaleWeakerEnemies = up, ScaleHigherEnemies = down };
    Equal(weak, ThreatPolicy.Plan(mode, ordinaryFell, 28, 18, 105, baselineKey).Level, $"weak direction {up}/{down}");
    Equal(strong, ThreatPolicy.Plan(mode, ordinaryFell, 28, 35, 105, baselineKey).Level, $"strong direction {up}/{down}");
}
var downBoth = adjustedRanks with { ScaleHigherEnemies = true };
Equal(28, ThreatPolicy.Plan(downBoth, ordinaryFell, 28, 45, 105, negativeKey).Level, "downward scaling uses unvaried target");
Equal(29, ThreatPolicy.Plan(downBoth with { VaryEliteLevels = true }, elite, 28, 45, 105, negativeKey).Level, "downward elite applies offset without variation");
Equal(45, ThreatPolicy.Plan(downBoth, boss, 28, 45, 105, negativeKey).Level, "stronger boss protected by default");
Equal(30, ThreatPolicy.Plan(downBoth with { LowerBosses = true, VaryBossLevels = true }, boss, 28, 45, 105, negativeKey).Level, "stronger boss has explicit unvaried opt-in");

var tracker = new ThreatTracker();
LifeKey key = new(19, 42);
LifeKey parent = new(20, 5);
var reading = new Reading(3, 105, true, 135, 135);
var life = tracker.Discover(key, fell, 0, Discovery.Nearby, default, out bool added)!;
Equal(true, added, "first proximity-only discovery of already-loaded Fell");
Equal(Discovery.Nearby, life.Sources, "lifecycle notification is unnecessary");
Equal(1, tracker.Pending, "one pending life");
Equal(false, tracker.NextPending(74, out _), "work does not run before the initial observation");
tracker.NextPending(150, out var next);
Equal(life, next, "consume one life");
Equal(Decision.Wait, life.Evaluate(reading, 100, 28, unvaried, true).Result, "settle from first sighting");
Equal(Decision.Unready, life.Evaluate(reading with { StatsReady = false }, 150, 28, unvaried, true).Result, "initialized stats gate");
Equal(Decision.Wait, life.Evaluate(reading, 4_000, 28, unvaried, true).Result, "later idle observation remains eligible past dev.1 deadline");
Equal(Decision.Wait, life.Evaluate(reading with { Level = 4 }, 4_150, 28, unvaried, true).Result, "wait for a stable resolved spawn level");
Equal(Decision.Unready, life.Evaluate(reading with { Level = 4 }, 4_300, null, unvaried, true).Result, "missing Flame defers native creature");
Equal((Decision.Raise, 28), life.Evaluate(reading with { Level = 4 }, 5_100, 28, unvaried, true), "same life can use a newly available Flame");
Equal(4, life.Original, "resolved original retained");
tracker.MarkEligible(life);
tracker.Complete(life, Decision.Raise, 28);
Equal(1, tracker.Eligible, "eligible gauge");
Equal(1, tracker.Scaled, "raised gauge");
Equal<Life?>(null, tracker.Discover(key, fell, 5101, Discovery.Nearby, default, out added), "overlapping visits see the compact completed decision");
Equal(false, added, "overlap does not create a life");
tracker.Observe(key, new() { Sources = Discovery.Lifecycle, Parent = parent }, 5200);
Equal(0, tracker.EvidenceCount, "lifecycle evidence cannot reopen a completed decision");
tracker.Resume(life, 5_500);
Equal(0, tracker.Pending, "raised life never requeues when Flame rises");
Equal(28, life.Applied, "higher Flame does not compound a write");
Equal(true, tracker.FlagCompletedConflict(key), "external change marks the compact decision even after retirement from the full tracker");
Equal(0, tracker.Scaled, "external change withdraws verified raised status");
Equal(0, tracker.Eligible, "external change withdraws eligibility");
Equal(Decision.Conflict, tracker.Completed(key)!.Value.Outcome, "external level conflict remains fenced");

LifeKey successor = new(key.Id, key.Serial + 1);
var replacement = tracker.Discover(successor, fell, 6_200, Discovery.Lifecycle | Discovery.Nearby, parent, out _)!;
Equal<Life?>(null, tracker.Find(key), "old incarnation evicted");
Equal<CompletedLife?>(null, tracker.Completed(key), "new serial cannot reuse the old compact decision");
Equal(0, replacement.Original, "new life avoids stale baseline");
tracker.Remove(key);
Equal(replacement, tracker.Find(successor), "old leave must not remove replacement");
tracker.RemoveRetired(successor.Id, accepted => accepted == successor);
Equal(replacement, tracker.Find(successor), "live leave reconciliation preserves replacement");
tracker.RemoveRetired(successor.Id, _ => false);
Equal(0, tracker.Count, "retired entry removed");
Equal<Life?>(null, tracker.Discover(new(5, 0), fell, 0, Discovery.Nearby, default, out _), "serial is required");
tracker.Clear();

var stableLife = tracker.Discover(negativeKey, fell, 0, Discovery.Nearby, default, out _)!;
var beforeOverlap = ThreatPolicy.Plan(defaults, stableLife.Definition, 28, 6, 105, stableLife.Key);
tracker.Observe(negativeKey, new() { Sources = Discovery.Lifecycle, Parent = parent }, 500);
tracker.Discover(negativeKey, fell, 600, Discovery.Nearby, default, out bool duplicate);
Equal(false, duplicate, "multiple player and event discoveries share variation identity");
Equal(Discovery.Nearby | Discovery.Lifecycle, stableLife.Sources, "live evidence merges into one life");
Equal(beforeOverlap, ThreatPolicy.Plan(defaults, stableLife.Definition, 28, 6, 105, stableLife.Key), "repeated queries preserve the variation sample");
tracker.Clear();
var bossLife = new Life(new(73, 1), new("c1c781b9-7950-4e12-896d-91eb7f3a9f4c"), 0, Discovery.Nearby, default)
    { Definition = boss with { HasPhases = true } };
var bossReading = new Reading(42, 105, true, 500, 1000, Phase: 100, State: EnemyState.Combat);
var lowerBoss = downBoth with { LowerBosses = true };
Equal(Decision.Wait, bossLife.Evaluate(bossReading, 150, 28, lowerBoss, true).Result, "boss needs stable phase observations");
Equal(Decision.Wait, bossLife.Evaluate(bossReading with { Phase = 101 }, 650, 28, lowerBoss, true).Result, "boss phase change restarts settle window");
Equal(Decision.Wait, bossLife.Evaluate(bossReading with { Phase = 101 }, 899, 28, lowerBoss, true).Result, "still settling new phase");
Equal((Decision.Lower, 30), bossLife.Evaluate(bossReading with { Phase = 101 }, 900, 28, lowerBoss, true),
    "initialized injured boss can receive its first downward adjustment when enabled");
var downLife = new Life(new(74, 1), fell, 0, Discovery.Nearby, default) { Definition = ordinaryFell };
downLife.Evaluate(new(35, 105, true, 15, 80), 150, 28, downBoth, true);
Equal((Decision.Lower, 28), downLife.Evaluate(new(35, 105, true, 15, 80), 300, 28, downBoth, true), "safe stronger enemy plans downward readback");

var evidenceKey = new LifeKey(20, 1);
Equal<Life?>(null, tracker.Discover(evidenceKey, fell, 0, Discovery.Lifecycle, parent, out _, out var distantResult),
    "distant lifecycle cannot allocate a full combat record");
Equal(Admission.Distant, distantResult, "distant observation is independent of saturation");
tracker.Observe(evidenceKey, new() { Sources = Discovery.Lifecycle, Parent = parent }, 100);
Equal(0, tracker.Pending, "lifecycle discovery alone cannot write outside the configured radius");
var eventOnly = tracker.Discover(evidenceKey, fell, 300, Discovery.Nearby, default, out _)!;
Equal(parent, eventOnly.Parent, "lightweight ownership evidence transfers on nearby admission");
Equal(1, tracker.Pending, "the same lifecycle can be assessed after a proximity sighting");
tracker.Clear();

var crossbowTemplate = new Guid("0dd19556-32a8-4ef7-909d-b548737f7c89");
var crossbowKey = new LifeKey(14577, 3458764710303878191);
var crossbow = tracker.Discover(crossbowKey, crossbowTemplate, 0, Discovery.Nearby, default, out _)!;
Equal(true, tracker.NextPending(150, out var spawning), "nearby crossbow reaches its first assessment");
Equal(crossbow, spawning, "crossbow assessment uses the captured incarnation");
Equal(Decision.Unready, crossbow.Evaluate(new(7, 105, false, 0, 0, State: EnemyState.Spawning), 150, 28, unvaried, true).Result,
    "crossbow needs a retry while spawning");
crossbow.LastNotice = Decision.Unready;
tracker.Discover(crossbowKey, crossbowTemplate, 850, Discovery.Nearby, default, out _);
tracker.Resume(crossbow, 850);
Equal(true, tracker.NextPending(900, out var readyCrossbow), "a sighting just before the retry deadline still queues the retry");
Equal(crossbow, readyCrossbow, "retry does not wait for another one-second scan");
Equal(Decision.Wait, crossbow.Evaluate(reading with { Level = 7 }, 900, 28, unvaried, true).Result,
    "ready crossbow takes its first stable sample");
Equal(true, tracker.Schedule(crossbow), "a nearby crossbow does not need another sighting to settle");
Equal(true, tracker.NextPending(1_050, out var settledCrossbow), "a settled retry runs at its deadline");
Equal(crossbow, settledCrossbow, "one crossbow survives readiness and settle retries");
Equal((Decision.Raise, 28), crossbow.Evaluate(reading with { Level = 7 }, 1_050, 28, unvaried, true),
    "crossbow reaches Flame 6 target after both retries");
tracker.Clear();

crossbow = tracker.Discover(crossbowKey, crossbowTemplate, 0, Discovery.Nearby, default, out _)!;
Equal(true, tracker.NextPending(150, out _), "first proximity assessment runs");
crossbow.NextCheck = 900;
Equal(true, tracker.Schedule(crossbow), "temporary readiness delay keeps a retry even without another query");
Equal(true, tracker.NextPending(900, out var boundedRetry), "retry survives one short proximity gap");
Equal(crossbow, boundedRetry, "bounded retry retains creature identity");
crossbow.NextCheck = 2_000;
Equal(true, tracker.Schedule(crossbow), "retry fits inside the recent proximity window");
Equal(true, tracker.NextPending(2_001, out var expiredRetry), "stale proximity work drains");
Equal<Life?>(null, expiredRetry, "stale proximity cannot permit assessment");
tracker.Discover(crossbowKey, crossbowTemplate, 3_000, Discovery.Nearby, default, out _);
tracker.Resume(crossbow, 3_000);
Equal(true, tracker.NextPending(3_000, out var returningCrossbow), "another nearby sighting resumes work");
Equal(crossbow, returningCrossbow, "returning sighting keeps the original incarnation");
tracker.Clear();

var ambush = tracker.Discover(new(82, 1), calcified, 0, Discovery.Lifecycle | Discovery.Nearby | Discovery.Early, default, out _)!;
Equal(false, tracker.NextPending(74, out _), "nearby lifecycle discovery has an initialization delay");
Equal(true, tracker.NextPending(75, out var early), "nearby lifecycle discovery assesses ahead of the query cadence");
Equal(ambush, early, "early assessment has the exact incarnation");
ambush.LastNotice = Decision.Unready;
ambush.NextCheck = 3075;
Equal(true, tracker.Schedule(ambush), "initializer schedules a local range recheck without another sighting");
Equal(true, tracker.NextPending(3075, out var dueAmbush), "readiness retry reaches intake after the regular proximity window");
Equal(ambush, dueAmbush, "pending assessment revalidates player range before a write");
ambush.NextCheck = 5500;
Equal(true, tracker.Schedule(ambush), "retry is bounded by its sighting grace");
Equal(true, tracker.NextPending(5501, out var expiredAmbush), "expired job is drained");
Equal<Life?>(null, expiredAmbush, "no assessment runs past the retry grace");
tracker.Clear();

Life Add(uint id) => tracker.Discover(new(id, 1), fell, 0, Discovery.Nearby, default, out _)!;
var active = Add(21);
var activeRead = reading with { State = EnemyState.Combat };
Equal(Decision.Wait, active.Evaluate(activeRead, 200, 28, unvaried, true).Result, "combatant takes a stat sample");
Equal(Decision.Raise, active.Evaluate(activeRead, 300, 28, unvaried, true).Result, "no cooldown after entering combat");
var injured = Add(22);
injured.WasInjured = true;
Equal(Decision.Wait, injured.Evaluate(reading with { Health = 1 }, 200, 28, unvaried, true).Result, "one-HP creature samples living stats");
Equal(Decision.Raise, injured.Evaluate(reading with { Health = 1 }, 300, 28, unvaried, true).Result, "no minimum health percentage");
tracker.Complete(injured, Decision.Raise, 28);
Equal<Life?>(null, tracker.Discover(injured.Key, fell, 9_000, Discovery.Nearby, default, out _), "regeneration cannot reopen a compact completed life");
var disabled = Add(24);
Equal(Decision.Disabled, disabled.Evaluate(reading, 300, 28, unvaried, false).Result, "disabled life stays native");
var preserved = Add(25);
tracker.NextPending(150, out _);
var native = reading with { Level = 29 };
preserved.Evaluate(native, 200, 28, unvaried, true);
Equal(Decision.Preserve, preserved.Evaluate(native, 350, 28, unvaried, true).Result, "higher native level preserved");
tracker.Complete(preserved, Decision.Preserve);
preserved.Revision = 1;
tracker.Resume(preserved, 500);
Equal(Decision.Preserve, tracker.Completed(preserved.Key)!.Value.Outcome, "stronger preserved enemy stays settled when Flame rises");
Equal(Decision.Preserve, preserved.Evaluate(native with { Level = 30 }, 650, 33, downBoth, true).Result,
    "later settings and Flame changes cannot reopen preservation");
tracker.Clear();
Equal(0, tracker.Count, "world teardown removes lives");
Equal(0, tracker.Pending, "world teardown removes work");
Equal<Life?>(null, tracker.NextAudit(), "world teardown removes audit state");
for (uint n = 1; n <= ThreatTracker.PendingCapacity; n++)
    tracker.Discover(new(n, 1), fell, 0, Discovery.Nearby, default, out _);
Equal<Life?>(null, tracker.Discover(new(1000, 1), fell, 0, Discovery.Nearby, default, out _, out var queueResult), "pending cap fails closed");
Equal(Admission.QueueFull, queueResult, "pending pressure is distinct from live storage");
tracker.Remove(new(1, 1));
Equal(ThreatTracker.PendingCapacity - 1, tracker.Pending, "despawn immediately releases its pending slot");
var reused = tracker.Discover(new(1, 2), fell, 0, Discovery.Nearby, default, out _);
Equal(true, reused is not null, "reused ID can enter the formerly full queue");
tracker.Complete(reused!, Decision.Exclude);
Equal(ThreatTracker.PendingCapacity - 1, tracker.Pending, "completed decisions release a pending slot");
tracker.Clear();

// Simulate two players with dense, overlapping results. Limit raw reads and due assessments
// to the same per-step sizes as the runtime while preserving both nearest and farthest entries.
var scan = new ProximityScan<uint>();
int processed = 0;
foreach (var range in new[] { Enumerable.Range(1, 800), Enumerable.Range(401, 800) })
{
    scan.Start(range.Select(n => (uint)n).ToArray());
    long now = 100_000 + processed * 20;
    for (long step = 0; scan.Active; step++)
    {
        now += 20;
        for (int i = 0; i < 32 && scan.Take(out uint id); i++)
        {
            tracker.Discover(new(id, 1), fell, now, Discovery.Nearby, default, out _);
            processed++;
        }
        for (int i = 0; i < 12 && tracker.NextPending(now, out var due); i++)
            if (due is not null) tracker.Complete(due, Decision.Preserve);
    }
    while (tracker.NextPending(now + 150, out var due))
        if (due is not null) tracker.Complete(due, Decision.Preserve);
}
Equal(1_600, processed, "both large query snapshots drain completely");
Equal(1_200, tracker.CompletedCount, "overlapping player snapshots deduplicate completed candidates");
Equal(Decision.Preserve, tracker.Completed(new(1_200, 1))!.Value.Outcome, "farthest creature reaches assessment");
scan.Start([1, 2, 3]);
scan.Clear();
Equal(false, scan.Take(out _), "world teardown drops pending discovery snapshot");
tracker.Clear();

const int GlobalObservations = 60_000;
int ignored = 0;
for (uint n = 1; n <= GlobalObservations; n++)
{
    tracker.Discover(new(n, 1), fell, n, Discovery.Lifecycle, default, out _, out var admission);
    if (admission == Admission.Distant) ignored++;
}
Equal(GlobalObservations, ignored, "global startup lifecycle burst creates no full combat records");
Equal(0, tracker.PeakLive, "zero-player startup leaves all full records available");
Equal(0, tracker.PeakPending, "zero-player startup schedules no work");
for (uint n = 1; n <= 10_000; n++)
    tracker.Observe(new(n, 1), new() { Sources = Discovery.Ownership, EventOwner = parent }, n);
Equal(1_024, tracker.PeakEvidence, "lightweight ownership evidence remains bounded");
var lateSummon = tracker.Discover(new(10_000, 1), fell, 10_100, Discovery.Nearby, default, out _)!;
Equal(parent, lateSummon.EventOwner, "nearby admission does not lose the early owner identity");
tracker.Observe(new(20_000, 1), new() { Sources = Discovery.Ownership, PlayerOwned = true }, 10_200);
tracker.ExpireEvidence(50_100);
Equal(0, tracker.EvidenceCount, "expired evidence is reclaimed");
Equal<Life?>(null, tracker.Discover(new(20_000, 1), fell, 50_200, Discovery.Nearby, default, out _, out var playerOwnedLimit),
    "confirmed player ownership survives short-lived evidence cleanup");
Equal(Admission.Completed, playerOwnedLimit, "player-owned incarnation retains its compact protective disposition");
tracker.Clear();

int retried = 0;
int assigned = 0;
const int Regions = 10;
const int RegionalBurst = 612;
for (int region = 0; region < Regions; region++)
{
    long now = 100_000 + region * 1_000;
    uint firstId = (uint)(region * RegionalBurst + 1);
    for (uint n = firstId; n < firstId + RegionalBurst; n++)
        tracker.Discover(new(n, 1), fell, now, Discovery.Nearby, default, out _, out _);
    while (tracker.NextPending(now + 100, out var candidate))
    {
        if (candidate is null) continue;
        tracker.Complete(candidate, Decision.Raise, 28);
        assigned++;
    }
    for (uint n = firstId + ThreatTracker.PendingCapacity; n < firstId + RegionalBurst; n++)
        if (tracker.Discover(new(n, 1), fell, now + 110, Discovery.Nearby, default, out _) is not null) retried++;
    while (tracker.NextPending(now + 210, out var candidate))
    {
        if (candidate is null) continue;
        tracker.Complete(candidate, Decision.Preserve);
        assigned++;
    }
}
Equal(Regions * (RegionalBurst - ThreatTracker.PendingCapacity), retried, "all temporarily refused candidates are re-admitted");
Equal(Regions * RegionalBurst, assigned, "all nearby candidates across independent populated regions reach a decision");
Equal(0, tracker.Count, "full records are released after completion");
Equal(Regions * RegionalBurst, tracker.CompletedCount, "more than 4,096 living completed incarnations retain compact decisions");
Equal<Life?>(null, tracker.Discover(new(1, 1), fell, 200_000, Discovery.Nearby, default, out _, out var returnAdmission),
    "first enemy cannot rescale after cleanup or a return visit");
Equal(Admission.Completed, returnAdmission, "completed decision is distinct from pressure");
for (uint n = Regions * RegionalBurst + 1; n <= ThreatTracker.CompletedCapacity; n++)
{
    var entrant = tracker.Discover(new(n, 1), fell, 200_000, Discovery.Nearby, default, out _)!;
    tracker.Complete(entrant, Decision.Preserve);
}
Equal<Life?>(null, tracker.Discover(new(20_001, 1), fell, 200_001, Discovery.Nearby, default, out _, out var durableFull),
    "when the compact ledger is full no new write can escape lifetime accounting");
Equal(Admission.DecisionFull, durableFull, "decision capacity is distinct from the pending queue");
tracker.AuditCompleted(_ => false, ThreatTracker.CompletedCapacity);
Equal(0, tracker.CompletedCount, "inactive completed incarnation storage retires independently");
Console.WriteLine($"Tracking stress: {GlobalObservations} distant events, {assigned} nearby decisions, {retried} admission retries, " +
    $"peak {tracker.PeakLive} full records / {tracker.PeakPending} queued, {tracker.Count} full and {tracker.CompletedCount} compact after retirement.");

string fixture = Path.Combine(Path.GetTempPath(), "rising-threat-check-" + Guid.NewGuid().ToString("N") + ".json");
try
{
    var file = new ThreatSettingsFile(fixture);
    file.Refresh();
    Equal(true, file.Usable, "missing file uses defaults");
    Equal(defaults, file.Value, "missing config defaults");
    var chosen = defaults with { MaximumScalingTarget = 32, EnableDiagnostics = true };
    Equal<string?>(null, file.Save(chosen, file.Revision), "first settings save");
    var reopened = new ThreatSettingsFile(fixture);
    reopened.Refresh();
    Equal(chosen, reopened.Value, "settings survive reopening");
    foreach (string invalid in new[] { "{", """{"maximumScalingTarget":51}""",
        """{"enabled":true,"enabled":false}""", """{"customStats":true}""", """{"detectionRadius":0}""",
        """{"detectionRadius":121}""", """{"detectionRadius":80.5}""", """{"bossLevelOffset":11}""",
        """{"eliteLevelOffset":-11}""", """{"variationChance":101}""", """{"maximumLevelsAbove":11}""",
        """{"maximumLevelsBelow":-1}""" })
    {
        File.WriteAllText(fixture, invalid);
        reopened.Refresh(force: true);
        Equal(true, reopened.Error is not null, "reject invalid on-disk edit");
        Equal(chosen, reopened.Value, "retain previous valid config");
    }
    var cold = new ThreatSettingsFile(fixture);
    cold.Refresh();
    Equal(false, cold.Usable, "invalid first boot must not scale");
    var oldConfig = """
        {
          "enabled": true, "scaleWeakerEnemies": true, "levelsPerFlame": 6,
          "targetLevelOffset": -3, "maximumScalingTarget": 45, "scaleHostileWildlife": false, "detectionRadius": 92,
          "enableDiagnostics": true
        }
        """;
    File.WriteAllText(fixture, oldConfig);
    ulong stale = reopened.Revision;
    Equal(true, reopened.Save(chosen, stale) is not null, "stale UI save rejected after file edit");
    Equal<string?>(null, reopened.Error, "recovered config error");
    Equal(defaults with { LevelsPerFlame = 6, TargetLevelOffset = -3, MaximumScalingTarget = 45,
        ScaleHostileWildlife = false, DetectionRadius = 92, EnableDiagnostics = true }, reopened.Value, "dev.2 migration preserves settings and adds new defaults");
    Equal(oldConfig, File.ReadAllText(fixture), "migration reads without rewriting the live settings file");
    Equal<string?>(null, reopened.Save(reopened.Value with { DetectionRadius = 95 }, reopened.Revision), "save custom radius");
    var migrated = new ThreatSettingsFile(fixture);
    migrated.Refresh();
    Equal(95, migrated.Value.DetectionRadius, "custom radius persisted");
    Equal(true, migrated.Value.EnableDiagnostics, "custom radius does not reset diagnostics");
    Equal(true, migrated.Value.ScaleBosses && migrated.Value.ScaleEliteEnemies && migrated.Value.ScaleDungeonEnemies, "new rank defaults preserved");
    Equal((true, 100, 2, 0, false, false), (migrated.Value.EnableLevelVariation, migrated.Value.VariationChance,
        migrated.Value.MaximumLevelsBelow, migrated.Value.MaximumLevelsAbove, migrated.Value.VaryEliteLevels, migrated.Value.VaryBossLevels), "new variation defaults");
    Equal(false, migrated.Value.ScaleHigherEnemies || migrated.Value.LowerBosses, "downward settings default off");

    var firstAdmin = new SettingsDraft(migrated.Value, migrated.Revision);
    var secondAdmin = new SettingsDraft(migrated.Value, migrated.Revision);
    Equal<string?>(null, firstAdmin.Put(firstAdmin.Value with { BossLevelOffset = 2 }), "valid rank draft");
    firstAdmin.Navigate(SettingsSection.Variation);
    Equal<string?>(null, firstAdmin.Put(firstAdmin.Value with { VariationChance = 60 }), "valid variation draft");
    firstAdmin.Navigate(SettingsSection.Overview);
    Equal((2, 60), (firstAdmin.Value.BossLevelOffset, firstAdmin.Value.VariationChance), "valid edits survive navigation and status refresh");
    Equal(true, firstAdmin.Put(firstAdmin.Value with { DetectionRadius = 2 }) is not null, "invalid edit rejected without changing draft");
    Equal(95, firstAdmin.Value.DetectionRadius, "last valid draft retained");
    Equal(0, secondAdmin.Value.BossLevelOffset, "independent viewers");
    Equal<string?>(null, firstAdmin.Save(migrated), "authoritative draft save");
    secondAdmin.ResetDefaults();
    Equal(80, secondAdmin.Value.DetectionRadius, "reset loads defaults into the draft");
    Equal(95, migrated.Value.DetectionRadius, "reset leaves saved file alone until save");
    Equal(true, secondAdmin.Save(migrated) is not null, "revision protects against stale editor");
    secondAdmin.Cancel(migrated.Value, migrated.Revision);
    Equal(SettingsSection.Overview, secondAdmin.Section, "cancel returns to overview");
    Equal((2, 60, 95), (secondAdmin.Value.BossLevelOffset, secondAdmin.Value.VariationChance, secondAdmin.Value.DetectionRadius), "cancel restores current saved values");
    Equal(true, SettingsDraft.CanEdit(true, true, false), "local host permission");
    Equal(true, SettingsDraft.CanEdit(true, false, true), "dedicated admin permission");
    Equal(false, SettingsDraft.CanEdit(true, false, false), "ordinary guest denied");
    Equal(false, SettingsDraft.CanEdit(false, true, true), "missing viewer denied");

    File.WriteAllText(fixture, """{"targetLevelOffset":-3,"enableDiagnostics":true}""");
    var oldRadius = new ThreatSettingsFile(fixture);
    oldRadius.Refresh();
    Equal((80, -3, true), (oldRadius.Value.DetectionRadius, oldRadius.Value.TargetLevelOffset, oldRadius.Value.EnableDiagnostics),
        "older config still defaults a missing radius");
}
finally { File.Delete(fixture); }
var releaseExample = new ThreatSettingsFile(Path.Combine(AppContext.BaseDirectory, "embervale-rising-threat-server.example.json"));
releaseExample.Refresh();
Equal<string?>(null, releaseExample.Error, "packaged example loads");
Equal(new ThreatSettings(), releaseExample.Value, "packaged example matches public defaults");
var observedWorld = defaults with { MaximumLevelsBelow = 3, MaximumLevelsAbove = 2,
    EliteLevelOffset = 2, BossLevelOffset = 2, VaryEliteLevels = true, VaryBossLevels = true };
Equal((25, 30), ThreatPolicy.Preview(observedWorld, 28, EnemyRank.Ordinary), "observed ordinary band");
Equal((27, 32), ThreatPolicy.Preview(observedWorld, 28, EnemyRank.Elite), "observed elite band");
Equal((27, 32), ThreatPolicy.Preview(observedWorld, 28, EnemyRank.Boss), "observed boss band");
foreach (var sample in new[]
{
    ("f2dc7f1e-0924-4be8-ba84-cb6ff27f8fb9", 21),
    ("0dd19556-32a8-4ef7-909d-b548737f7c89", 7),
    ("70757d66-585a-4e4a-9d22-1e4a07ea50a6", 7),
    ("478381c5-585f-4264-b373-dbb1ea596eca", 1),
    ("54c99a9f-d6d1-4cd9-84bb-dd001915ca98", 9),
})
{
    var actor = Definition(sample.Item1);
    var adjusted = ThreatPolicy.Plan(observedWorld, actor, 28, sample.Item2, 105, baselineKey);
    Equal(true, adjusted.Level is >= 25 and <= 30, "observed ordinary creature gets its band");
}
const GuardFacts stockTarget = GuardFacts.VerifiedNative;
var caravanWolf = Definition("54c99a9f-d6d1-4cd9-84bb-dd001915ca98");
var cultureVukah = Definition("d5d05217-52dc-467a-9192-26b4f661d8d9");
Equal(Protection.PlayerOwned, ThreatPolicy.OwnershipProtection(false, true, false, false),
    "confirmed player-owned or native tamed actors remain protected");
Equal(Protection.PlayerOwned | Protection.UnverifiedOwner, ThreatPolicy.OwnershipProtection(false, true, true, false),
    "player-created summons remain protected");
Equal(Protection.ModOwned, ThreatPolicy.OwnershipProtection(true, false, true, true),
    "verified stock spell cannot override managed ownership");
Equal(Protection.None, ThreatPolicy.OwnershipProtection(false, false, true, true),
    "exact verified stock spell allows an independent hostile summon");
var guardLeader = ThreatPolicy.ClassifyGuard(stockTarget | GuardFacts.NativeHostile, true);
Equal(GuardTarget.Hostile, guardLeader.Role, "caravan wolf escorts another naturally hostile pack leader");
Equal(Protection.None, ThreatPolicy.OwnershipProtection(false, false, false, false),
    "guard observations do not establish ownership for a natural patrol combatant");
Equal(true, ThreatPolicy.IsGuardController(new("b79afb0d-c607-4908-a952-041672c39e0f")),
    "verified native grouped wolf spawner is guard context");
Equal(GuardTarget.StockObject, ThreatPolicy.ClassifyGuard(stockTarget | GuardFacts.Controller, false).Role,
    "verified unit formation controller supplies context without being scalable");
Equal(GuardTarget.Hostile, ThreatPolicy.ClassifyGuard(ThreatPolicy.GuardTemplateFacts(crossbowOne, engineCrossbow, false)
    | GuardFacts.NativeHostile, false).Role, "verified guard combatant can be missing from Kiln's bundled table");
Equal(GuardTarget.Unverified, ThreatPolicy.ClassifyGuard(ThreatPolicy.GuardTemplateFacts(unknownClone,
    EngineTemplate(unknownClone, engineCrossbow.Name), false) | GuardFacts.NativeHostile, false).Role,
    "a lookalike hostile guard requires a verified template GUID");
Equal(GuardTarget.Unverified, ThreatPolicy.ClassifyGuard(ThreatPolicy.GuardTemplateFacts(crossbowOne, engineCrossbow, true)
    | GuardFacts.NativeHostile, false).Role, "a saved guard target cannot authorize the hostile relationship");
var engineController = EngineTemplate(new("10ae79dc-a6ed-4524-a40c-6e177b24928c"));
Equal(GuardTarget.StockObject, ThreatPolicy.ClassifyGuard(
    ThreatPolicy.GuardTemplateFacts(engineController.Id, engineController, false), false).Role,
    "verified engine-only controller can supply formation context");
Equal(GuardTarget.Unverified, ThreatPolicy.ClassifyGuard(stockTarget, true).Role, "unknown stock object is unresolved");
Equal(GuardTarget.Unverified, ThreatPolicy.ClassifyGuard(GuardFacts.None, true).Role, "missing evidence does not imply friendliness");
Equal(GuardTarget.Friendly, ThreatPolicy.ClassifyGuard(stockTarget | GuardFacts.Friendly, true).Role,
    "native friendly guard target remains protected");
Equal(GuardTarget.Friendly, ThreatPolicy.ClassifyGuard(stockTarget | GuardFacts.Owned | GuardFacts.NativeHostile, true).Role,
    "actual taming or ownership wins over natural hostile identity");
Equal(GuardTarget.Unverified, ThreatPolicy.ClassifyGuard(stockTarget | GuardFacts.Managed | GuardFacts.NativeHostile, true).Role,
    "managed creature cannot authorize a hostile guard relation");
Equal(GuardTarget.Player, ThreatPolicy.ClassifyGuard(GuardFacts.Player, false).Role,
    "guard duty is labeled independently of ownership");
Equal(GuardTarget.Friendly, ThreatPolicy.ClassifyGuard(GuardFacts.Player | GuardFacts.Owned, true).Role,
    "real ownership wins over temporary player guard duty");
foreach (var (naturallyHostile, faction) in new[] { (caravanWolf, Faction.WildBeast), (cultureVukah, Faction.Vukah) })
{
    var allowed = ThreatPolicy.AllowsTemporaryAllegiance(naturallyHostile);
    Equal(GuardTarget.TemporaryPlayer, ThreatPolicy.ClassifyGuard(GuardFacts.Player, allowed).Role,
        "skill-induced player guard duty preserves natural combat role");
    var firstPlan = ThreatPolicy.Plan(observedWorld, naturallyHostile, 28, 7, 105, baselineKey);
    foreach (var live in new[] { faction, Faction.PlayerAlly, Faction.Wildlife })
    {
        Equal(true, ThreatPolicy.MatchesNaturalIdentity(naturallyHostile, faction, live, true), "temporary allegiance preserves eligibility");
        Equal(firstPlan, ThreatPolicy.Plan(observedWorld, naturallyHostile, 28, 7, 105, baselineKey),
            "the same incarnation has the same Flame adjustment for every discoverer");
    }
    Equal(false, ThreatPolicy.MatchesNaturalIdentity(naturallyHostile, Faction.FarmAnimal, Faction.PlayerAlly, true),
        "natural domestic identity cannot qualify through a temporary faction");
    Equal(false, ThreatPolicy.MatchesNaturalIdentity(naturallyHostile, faction, Faction.PlayerAlly, false),
        "passive or tamed animal AI cannot use the combatant allegiance policy");
}
Equal(false, ThreatPolicy.MatchesNaturalIdentity(ordinaryFell, Faction.Fogger, Faction.PlayerAlly, true),
    "unknown Fell faction override remains fenced");
Equal(false, ThreatPolicy.MatchesNaturalIdentity(caravanWolf, Faction.Wildlife, Faction.WildBeast, true),
    "a naturally passive animal stays excluded after entering retaliatory AI");
var defendingWolf = new Life(new(16658, 3458764778320546218), new("54c99a9f-d6d1-4cd9-84bb-dd001915ca98"), 0,
    Discovery.Nearby, default) { Definition = caravanWolf };
defendingWolf.WasInjured = true;
var defending = new Reading(7, 105, true, 100, 159, State: EnemyState.Combat);
Equal(Decision.Wait, defendingWolf.Evaluate(defending, 150, 28, unvaried, true).Result,
    "naturally hostile wolf assisting a player still needs a stable initial stat read");
Equal((Decision.Raise, 28), defendingWolf.Evaluate(defending, 250, 28, unvaried, true),
    "injured temporary ally receives the normal Flame target during combat");
Guid loreSpawner = new("0d864489-a9de-46db-9cbd-651f5fdca358");
Guid loreEnemy = new("14795b98-3b64-457c-87d9-919a50493a9f");
const string loreSpawnerName = "Spawnpoint_POI_Enemy_Scavenger_Ranger_Cannon_knowledgeTrigger_questEntity";
Equal(EncounterOrigin.StockSpawner, ThreatPolicy.SpawnerOrigin(loreSpawnerName, true, EnemyRank.Ordinary, loreSpawner, loreEnemy).Origin,
    "exact authored lore encounter spawn is ordinary");
Equal(EncounterOrigin.Protected, ThreatPolicy.SpawnerOrigin(loreSpawnerName, false, EnemyRank.Ordinary, loreSpawner, loreEnemy).Origin,
    "managed or non-root lore spawner receives no exception");
Equal(EncounterOrigin.Protected, ThreatPolicy.SpawnerOrigin(loreSpawnerName, true, EnemyRank.Ordinary, loreSpawner, fell).Origin,
    "a quest source cannot establish ordinary provenance for an unrelated template");
var wakingCrossbow = new Life(new(83, 1), new("0dd19556-32a8-4ef7-909d-b548737f7c89"), 0, Discovery.Nearby, default)
    { Definition = Definition("0dd19556-32a8-4ef7-909d-b548737f7c89") };
Equal(Decision.Unready, wakingCrossbow.Evaluate(new(7, 105, false, 0, 0), 150, 28, observedWorld, true).Result,
    "crossbow initialization waits");
Equal(Decision.Wait, wakingCrossbow.Evaluate(new(7, 105, true, 193, 193), 900, 28, observedWorld, true).Result,
    "ready crossbow establishes baseline");
Equal(Decision.Raise, wakingCrossbow.Evaluate(new(7, 105, true, 193, 193), 1050, 28, observedWorld, true).Result,
    "settled crossbow becomes adjustable");
var controller = new Guid("10ae79dc-a6ed-4524-a40c-6e177b24928c");
Equal(true, ThreatPolicy.IsGuardController(controller), "verified hound group is a controller");
Equal(false, ThreatPolicy.TryGet(controller, out _), "controller itself cannot be adjusted");
var queen = new Guid("f13f864d-864f-4ae2-9521-ff9f2a922e58");
var shaman = new Guid("6291f50e-44c7-44de-9544-c135374dc9c1");
foreach (var (template, source) in new[]
{
    ("4d5bb54a-8303-41fd-916a-a3b9c7d6c7cf", queen), ("e744eb9b-6136-43a7-9687-f5085424abaa", queen),
    ("812221cc-77ee-4075-a990-1e20388fff26", shaman),
    ("7c4edbc8-6107-4b31-9cbe-8ad8049b6216", shaman),
    ("f925253e-c6f7-4923-80cd-223321e797dd", shaman),
    ("96086fda-8879-4034-b624-368b296564c4", shaman),
    ("166c94c6-e4ee-4534-a540-04848e2bc4a9", shaman),
})
{
    Equal(true, ThreatPolicy.RequiresHostileOwner(new(template)), "audited hostile summon requires live authority: " + template);
    Equal(true, ThreatPolicy.IsSummonSource(new(template), source), "summon recognizes its stock owner template");
    Equal(EnemyRank.Ordinary, Definition(template).Rank, "source rank is not inherited");
}
var ownerKey = new LifeKey(81, 10);
var childKey = new LifeKey(82, 11);
var queenAdd = new Guid("4d5bb54a-8303-41fd-916a-a3b9c7d6c7cf");
var necromancerSkull = new Guid("50f25eac-0316-4b00-9cdc-14043b827ac8");
Equal(true, ThreatPolicy.IsSummonSource(necromancerSkull, new("6c0c2f81-6da9-4687-8b8f-8d385ec4531f")),
    "verified necromancer projectile resolves to its native skull output");
Equal(true, ThreatPolicy.AcceptsHostileSummon(queenAdd, OwnerStatus.Unknown, false),
    "an authenticated natural hostile body remains eligible after author disappears");
Equal(false, ThreatPolicy.AcceptsHostileSummon(queenAdd, OwnerStatus.Unknown, true),
    "an unverified live owner must be resolved before adjusting");
Equal(false, ThreatPolicy.AcceptsHostileSummon(queenAdd, OwnerStatus.Rejected, false),
    "player or invalid ownership always wins over the authored hostile relationship");
Equal(true, ThreatPolicy.MatchesSummonSource(queenAdd, queen, ownerKey, ownerKey, childKey,
    ThreatPolicy.MatchesTransientTemplate(queen, EngineTemplate(queen))), "verified hostile owner may be absent from the bundled table");
Equal(false, ThreatPolicy.MatchesSummonSource(queenAdd, queen, ownerKey, ownerKey, childKey,
    ThreatPolicy.MatchesTransientTemplate(queen, EngineTemplate(unknownClone))), "mismatched owner metadata cannot authorize a summon");
Equal(false, ThreatPolicy.MatchesSummonSource(queenAdd, queen, ownerKey, ownerKey, childKey,
    ThreatPolicy.MatchesTransientTemplate(queen, EngineTemplate(queen) with { NeverSaved = false })), "persistent owner cannot authorize a summon");
Equal(true, ThreatPolicy.MatchesSummonSource(queenAdd, queen, ownerKey, ownerKey, childKey, true), "verified live hostile owner");
Equal(false, ThreatPolicy.MatchesSummonSource(queenAdd, shaman, ownerKey, ownerKey, childKey, true), "unrelated hostile owner refused");
Equal(false, ThreatPolicy.MatchesSummonSource(queenAdd, queen, default, default, childKey, true), "missing owner refused");
Equal(false, ThreatPolicy.MatchesSummonSource(queenAdd, queen, ownerKey, default, childKey, true), "retired owner refused");
Equal(false, ThreatPolicy.MatchesSummonSource(queenAdd, queen, ownerKey, ownerKey with { Serial = 20 }, childKey, true), "reused owner ID refused");
Equal(false, ThreatPolicy.MatchesSummonSource(queenAdd, queen, childKey, childKey, childKey, true), "self-owner refused");
Equal(false, ThreatPolicy.MatchesSummonSource(queenAdd, queen, ownerKey, ownerKey, childKey, false), "non-hostile or player-owned evidence refused");
Equal(false, ThreatPolicy.IndependentOwnerParent(childKey, ownerKey, childKey, EncounterOrigin.StockSpawner), "cyclic parent refused");
Equal(false, ThreatPolicy.AllowsSummon(defaults with { ScaleHostileSummons = false }, true), "summon toggle");
Equal(true, ThreatPolicy.AllowsSummon(defaults with { ScaleHostileSummons = false }, false), "summon toggle does not disable ordinary enemies");
Equal(35, ThreatPolicy.Plan(observedWorld, ordinaryFell, 28, 35, 105, baselineKey).Level, "observed naturally stronger remains native");

var coverage = new CoverageWindow(2);
Equal(true, coverage.See(childKey), "first raw detection is unique");
Equal(false, coverage.See(childKey), "first player's repeat and second player share one record");
var coveredLife = new Life(childKey, fell, 0, Discovery.Nearby, default)
    { Eligible = true, HostileSummon = true, LastNotice = Decision.Unready };
coverage.Refresh(coveredLife);
Equal(CoverageOutcome.Deferred, coverage.Entries.Single().Outcome, "coverage reports temporary stat deferral");
coveredLife.PendingAssignedLevel = 28;
coverage.Refresh(coveredLife);
Equal(true, coverage.Entries.Single().BelowAssigned, "below-target diagnostics follow the actual planned assignment");
coveredLife.Outcome = Decision.Raise;
coveredLife.PendingAssignedLevel = null;
coverage.Refresh(coveredLife);
Equal(CoverageOutcome.Raised, coverage.Entries.Single().Outcome, "one latest outcome replaces deferral");
coverage.See(ownerKey);
coverage.Reject(ownerKey, CoverageOutcome.Noncombat);
Equal(1, coverage.Entries.Count(e => e.Supported), "controller ignored in supported count");
Equal(false, coverage.See(new(90, 99)), "diagnostics bounded at capacity");
Equal(true, coverage.Saturated, "diagnostic saturation reported");
Equal(true, tracker.Discover(new(90, 99), fell, 201_000, Discovery.Nearby, default, out _) is not null,
    "diagnostic saturation never blocks admission");
coverage.Clear();
Equal(0, coverage.Count, "coverage resets cleanly");
coverage.See(childKey);
coverage.Refresh(coveredLife);
Equal(CoverageOutcome.Raised, coverage.Entries.Single().Outcome, "new interval retains an already-raised enemy's actual status");
Equal(true, coverage.Entries.Single().Summon, "later intervals retain summon classification");
coveredLife.Outcome = Decision.Exclude;
coveredLife.Eligible = false;
coveredLife.Veto = Protection.PlayerOwned;
coverage.Refresh(coveredLife);
Equal(CoverageOutcome.Protected, coverage.Entries.Single().Outcome, "coverage retains a protected enemy's actual status");
Equal(Protection.PlayerOwned, coverage.Entries.Single().Reason, "coverage retains the eligibility veto");
coverage.See(ownerKey);
coverage.Support(ownerKey);
coverage.Reject(ownerKey, CoverageOutcome.QueueCapacity);
Equal(1, coverage.Entries.Count(e => e.Outcome == CoverageOutcome.QueueCapacity), "coverage distinguishes queue saturation");
ServerSettingsChecks.Run((valid, note) => Equal(true, valid, note));
SettingsReliabilityChecks.Run((valid, note) => Equal(true, valid, note));
Console.WriteLine($"Rising Threat offline checks passed ({assertions} assertions).");
