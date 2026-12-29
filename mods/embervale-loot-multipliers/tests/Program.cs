using System.Collections;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Nodes;

var host = args[0];
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var path = Path.Combine(host, name.Name + ".dll");
    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(args[1]);
bool baseline = assembly.GetName().Name == "LootOverhaul";
var mod = assembly.GetType(baseline ? "LootOverhaul.LootOverhaulMod" : "Embervale.LootMultipliers.EmbervaleLootMultipliersMod", true)!;
var api = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(host, "Kiln.Api.dll"));
var itemId = api.GetType("Kiln.ItemId", true)!;
var entityId = api.GetType("Kiln.EntityId", true)!;
var entityRef = api.GetType("Kiln.EntityRef", true)!;
var rule = Nested("BonusRule");
var gear = Nested("BonusGear");
var spec = Nested("GearSpec");
var rollBundle = Static("RollBonusBundle");
var eligible = Array.CreateInstance(gear, 2);
eligible.SetValue(Activator.CreateInstance(gear, Activator.CreateInstance(itemId, 1u), 24, 1, 20, Enum.Parse(spec, "Mage")), 0);
eligible.SetValue(Activator.CreateInstance(gear, Activator.CreateInstance(itemId, 2u), 24, 1, 20, Enum.Parse(spec, "Ranger")), 1);
Check(!Enumerable.Range(0, 100).Any(i => Chance(0, 2, i)), "zero percent never succeeds");
Check(Enumerable.Range(0, 100).Count(i => Chance(25, 2, i)) == 25, "25 percent is one bundle roll");
Check(Enumerable.Range(0, 100).All(i => Chance(100, 2, i)), "100 percent always succeeds");
Check(!Enumerable.Range(0, 100).Any(i => Chance(100, 0, i)), "zero pieces disables that rule");

var random = new Random(1317040);
var rarities = new int[5];
var identities = new int[3];
for (var i = 0; i < 10_000; i++)
{
    var pieces = (IList)rollBundle.Invoke(null, [2, 18, new double[] { 0, 0, 0, 10, 90 }, new double[] { 1, 1, 1, 4 }, eligible, random])!;
    Check(pieces.Count == 2, "a successful roll produces two pieces");
    foreach (var piece in pieces)
    {
        var type = piece!.GetType();
        rarities[Convert.ToInt32(type.GetProperty("Rarity")!.GetValue(piece))]++;
        Check((int)type.GetProperty("Level")!.GetValue(piece)! == 18, "source level used within native range");
    }
    var first = pieces[0]!;
    var firstItem = first.GetType().GetProperty("Item")!.GetValue(first);
    identities[Convert.ToInt32(itemId.GetProperty("Value")!.GetValue(firstItem))]++;
}
Check(Math.Abs(rarities[4] / 20000.0 - .9) < .02, "rarity is drawn per piece using the configured 90/10 split");
Check(Math.Abs(identities[2] / 10000.0 - .8) < .02, "4x Ranger preference biases the first item without forcing it");
var empty = (IList)rollBundle.Invoke(null, [2, 18, new double[] { 100, 0, 0, 0, 0 }, new double[] { 1, 1, 1, 4 }, eligible, random])!;
Check(empty.Count == 0, "a disabled or ineligible rarity never grants an invalid item");

var makeSeen = typeof(Dictionary<,>).MakeGenericType(entityRef, typeof(long));
var seen = Activator.CreateInstance(makeSeen);
var victim = Activator.CreateInstance(entityRef, Activator.CreateInstance(entityId, 614u), 20ul);
var next = Activator.CreateInstance(entityRef, Activator.CreateInstance(entityId, 614u), 21ul);
var mark = Static("MarkBonusSource");
Check((bool)mark.Invoke(null, [seen, victim, 5000L, 180000L])!, "first event is admitted");
Check(!(bool)mark.Invoke(null, [seen, victim, 5001L, 180000L])!, "a duplicate event does not reroll");
Check((bool)mark.Invoke(null, [seen, next, 5001L, 180000L])!, "a new spawn sharing an entity slot is independent");
Console.WriteLine("PASS bonus chance, quantity, rarity, spec weighting, and event deduplication");

var bonusMod = Activator.CreateInstance(mod)!;
var pendingCatalog = mod.GetField("_bonusCatalogPending", BindingFlags.Instance | BindingFlags.NonPublic)!;
var beginCatalog = mod.GetMethod("TryBeginBonusCatalogBuild", BindingFlags.Instance | BindingFlags.NonPublic)!;
bool BeginCatalog(bool contentReady, bool itemsReady) => (bool)beginCatalog.Invoke(bonusMod, [contentReady, itemsReady])!;
Check(!BeginCatalog(contentReady: true, itemsReady: true), "disabled bonuses do not build the catalog");
pendingCatalog.SetValue(bonusMod, true);
Check(!BeginCatalog(contentReady: true, itemsReady: false) && (bool)pendingCatalog.GetValue(bonusMod)!,
    "ContentReady waits for the separate item catalog instead of leaving an empty bonus pool");
Check(!BeginCatalog(contentReady: false, itemsReady: true), "item readiness alone does not start the build");
Check(BeginCatalog(contentReady: true, itemsReady: true) && !BeginCatalog(contentReady: true, itemsReady: true),
    "when items become ready on a later tick, the pending build runs once");
Console.WriteLine("PASS delayed item catalog initialization");

var dropMultiplierFor = Static("DropMultiplierFor");
var scaleDropCount = Static("ScaleDropCount");
Check((int)dropMultiplierFor.Invoke(null, ["game:drops_fb9937c4", 3, 5])! == 5, "wildlife uses its own multiplier");
Check((int)dropMultiplierFor.Invoke(null, ["game:lootcontainer_enemy_corpse_scavenger_01_a", 3, 5])! == 3,
    "enemy drops use their own multiplier");
Check((int)dropMultiplierFor.Invoke(null, ["game:lootcontainer_enemy_wildlife_catdeer_fog_fur", 3, 5])! == 1,
    "a wildlife table shared with a world container keeps its count");
Check((int)scaleDropCount.Invoke(null, [2, 5, 20])! == 10, "fixed drop quantities can exceed two times");
Check((int)scaleDropCount.Invoke(null, [6, 5, 20])! == 20, "increased counts obey the stack limit");
Check((int)scaleDropCount.Invoke(null, [25, 5, 20])! == 25, "a preexisting oversized count is not reduced");
Check((int)scaleDropCount.Invoke(null, [0, 5, 20])! == 0, "zero-count drops stay empty");
Check((int)scaleDropCount.Invoke(null, [5, 1, 20])! == 5 &&
    (int)scaleDropCount.Invoke(null, [int.MaxValue - 1, 10, int.MaxValue])! == int.MaxValue,
    "identity and largest supported factor preserve bounds without overflow");
Console.WriteLine("PASS separate enemy and wildlife drop multipliers, shared-table exclusion, and stack limits");

var isWildlifeDropName = Static("IsWildlifeDropName");
Check((bool)isWildlifeDropName.Invoke(null, ["Enemy_Wildbeast_Wolf_AG2"])!, "debug identifies ordinary wolves as wildlife");
Check((bool)isWildlifeDropName.Invoke(null, ["LootContainer_Enemy_Corpse_Goat"])!, "debug identifies goat corpse tables as wildlife");
Check(!(bool)isWildlifeDropName.Invoke(null, ["LootContainer_Enemy_Corpse_Scavenger_01_a"])!, "debug identifies Scavenger loot as enemy loot");
Check(!(bool)isWildlifeDropName.Invoke(null, ["Enemy_Fogger_Wildbeast_InfestedBoar"])!, "debug distinguishes the Shroud enemy from an ordinary boar");
Console.WriteLine("PASS enemy and wildlife source labels used in loot diagnostics");

var beehiveItem = Static("BeehiveItemFor");
var wax = new Guid("35ff2c53-095f-4e25-b509-30702843854e");
var honey = new Guid("ffbc55ad-858b-4cc1-ae4d-d97cab9bb54f");
Check((uint)beehiveItem.Invoke(null, [0x5753e035u, 0x7ce44ae7u, wax])! == 0x5682c2abu, "hive wax pickup");
Check((uint)beehiveItem.Invoke(null, [0x5753e035u, 0x01b8580du, honey])! == 0x0d89ee9bu, "hive honey pickup");
Check((uint)beehiveItem.Invoke(null, [1u, 0x7ce44ae7u, wax])! == 0u, "wax from another program is unaffected");
Check((uint)beehiveItem.Invoke(null, [0x5753e035u, 0x7ce44ae7u, honey])! == 0u, "a changed pickup template is unaffected");
Console.WriteLine("PASS beehive-only honey and wax spawn matching");

var wholeFish = Static("IsWholeFish");
bool IsFish(string name) => (bool)wholeFish.Invoke(null, [name])!;
Check(IsFish("_Food_raw_bad_T7_fish_epic_05") && IsFish("_Food_raw_T3_fish_common_03"),
    "whole fish from both raw-food name variants qualify");
Check(!IsFish("_Material_TX_Damaged_FurBoot_Fishing") && !IsFish("Food_T6_raw_fish_FishFilet"),
    "boots and fish parts are excluded");
var keptFish = Static("KeptFish");
bool KeptFish(int before, int after) => (bool)keptFish.Invoke(null, [before, after])!;
Check(KeptFish(0, 1) && KeptFish(8, 9) && KeptFish(9, 10),
    "kept fish counts work for a new stack and both catches observed on the server without the keep input");
Check(!KeptFish(8, 8) && !KeptFish(8, 7) && !KeptFish(8, 10),
    "unchanged, decreased and ambiguous inventory counts do not confirm a single catch");
Console.WriteLine("PASS kept whole fish confirmation for both observed catches and ambiguous counts");

var oddsVersion = Static("OddsVersion");
string Odds(int[] odds) => (string)oddsVersion.Invoke(null, [odds])!;
Check(Odds([]) == "base" && Odds([0, 0, 0, 10, 90]) == "0_0_0_10_90", "default and reviewed custom odds");
Check(Odds([0, 5, 10, 10, 70]) == "invalid" && Odds([100]) == "invalid" &&
    Odds([-1, 1, 0, 0, 100]) == "invalid", "tier odds require all five valid percentages to total 100");
Console.WriteLine("PASS tier odds balance, valid overrides and invalid fallbacks");

var settingsType = assembly.GetType(mod.Namespace + ".LootSettingsFile", true)!;
var settingsDirectory = Directory.CreateDirectory(Path.Combine(args[3], Guid.NewGuid().ToString("N")));
var settingsPath = Path.Combine(settingsDirectory.FullName, "embervale-loot-multipliers-server.json");
try
{
    var settings = Activator.CreateInstance(settingsType, settingsPath)!;
    void Load(bool create = false) => settingsType.GetMethod("Load")!.Invoke(settings, [create]);
    object? Get(string key) => settingsType.GetMethod("Get")!.Invoke(settings, [key]);
    string? Save(string key, object value) => (string?)settingsType.GetMethod("TrySet")!.Invoke(settings, [key, value]);

    Load(create: true);
    Check(File.Exists(settingsPath) && (int)Get("enemyDropMultiplier")! == 1, "fresh defaults are saved");
    var example = JsonNode.Parse(File.ReadAllText(args[2]))!.AsObject();
    if (assembly.GetType("Embervale.LootMultipliers.ProductionFactors") is null)
        foreach (var key in example.Select(pair => pair.Key).Where(key => key.StartsWith("animal", StringComparison.Ordinal) ||
                     key.StartsWith("fruitTree", StringComparison.Ordinal)).ToArray()) example.Remove(key);
    var defaults = JsonNode.Parse(File.ReadAllText(settingsPath))!.AsObject();
    if (baseline) defaults.Remove("crucible");
    if (assembly.GetType("Embervale.LootMultipliers.MiningSettings") is null) example.Remove("mining");
    Check(JsonNode.DeepEquals(defaults, example), "shipped example matches all authoritative loot defaults");

    // Project the combined example by the independent configuration's known top-level fields.
    // Valid legacy loot keys keep their exact type and spelling. The production migration is a separate operation.
    var combined = JsonNode.Parse(File.ReadAllText(args[4]))!.AsObject();
    combined["enemyDropMultiplier"] = 10;
    combined["bossQuality"] = 173;
    combined["silverChests"]!["epicMultiplier"] = 2.25;
    combined["tierOdds"]!["sharedGoldAndBoss"] = JsonNode.Parse("[5, 0, 10, 25, 60]");
    combined["bonusRewards"]!["enabled"] = true;
    combined["bonusRewards"]!["goldChests"] = JsonNode.Parse("[75, 3]");
    combined["crucible"]!["stationCost"] = 1.5;
    var projected = new JsonObject(example.Where(pair => combined.ContainsKey(pair.Key))
        .Select(pair => KeyValuePair.Create<string, JsonNode?>(pair.Key, combined[pair.Key]!.DeepClone())));
    File.WriteAllText(settingsPath, projected.ToJsonString());
    Load();
    var snapshot = JsonSerializer.SerializeToNode(settingsType.GetProperty("Value")!.GetValue(settings),
        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })!.AsObject();
    if (baseline) snapshot.Remove("crucible");
    foreach (var (key, value) in example.Where(pair => !projected.ContainsKey(pair.Key)))
    {
        Check(JsonNode.DeepEquals(snapshot[key], value), $"legacy config supplies the default for {key}");
        projected[key] = value!.DeepClone();
    }
    Check(JsonNode.DeepEquals(projected, snapshot), "projection and loader preserve every mapped value and omit the old progression section");

    File.WriteAllText(settingsPath, """{"ChestQuality":"450","bossQuality":-5,"fishingCatchMultiplier":"10","enemyDropMultiplier":0,"wildlifeDropMultiplier":"garbage","silverChests":{"epicMultiplier":12.5},"bonusRewards":{"weakEnemies":[100,11]}}""");
    Load();
    Check((int)Get("chestQuality")! == 200 && (int)Get("bossQuality")! == 0 &&
        (int)Get("fishingCatchMultiplier")! == 10 && (int)Get("enemyDropMultiplier")! == 1 &&
        (int)Get("wildlifeDropMultiplier")! == 1 && (double)Get("silverChests.epicMultiplier")! == 10,
        "case-insensitive file keys, numeric strings, bounds and malformed value fallback");
    Check(!(bool)rule.GetMethod("Valid")!.Invoke(null, [Get("bonusRewards.weakEnemies")])!, "invalid bonus rule is unusable");
    string legacy = """
        // Existing Kiln config
        {
          "enemyDropMultiplier": 2,
          "wildlifeDropMultiplier": 5,
          "tierOdds": { "silverChests": [0, 5, 20, 65, 10], },
          "bonusRewards": { "bosses": [100, 2], },
          "hollowHallGoldChests": { "legendaryWeight": 83.5, },
          "unknown": "keep me",
        }
        """;
    File.WriteAllText(settingsPath, legacy);
    Load();
    Check(File.ReadAllText(settingsPath) == legacy, "loading an existing JSONC file leaves the bytes untouched");
    Check((int)Get("enemyDropMultiplier")! == 2 && (int)Get("wildlifeDropMultiplier")! == 5,
        "previous multipliers carry forward");
    Check((int)Get("beehiveDropMultiplier")! == 1, "upgraded configs keep vanilla hive quantities by default");
    Check((int)Get("fishingCatchMultiplier")! == 1, "upgraded configs keep vanilla fishing quantities by default");
    Check(((int[])Get("tierOdds.silverChests")!).SequenceEqual([0, 5, 20, 65, 10])
        && ((int[])Get("bonusRewards.bosses")!).SequenceEqual([100, 2])
        && (double)Get("hollowHallGoldChests.legendaryWeight")! == 83.5, "existing odds, rewards and legacy weights carry forward");
    Check(Save("tierOdds.silverChests", new int[] { 0, 5, 20, 60, 15 }) is null, "nested odds can be edited");
    Check(File.ReadAllText(settingsPath) == legacy.Replace("[0, 5, 20, 65, 10]", "[0,5,20,60,15]"),
        "a save replaces only the selected value, preserving comments and the rest of the file");
    Check(Save("tierOdds.goldChests", new int[] { 0, 0, 0, 10, 90 }) is null, "a missing nested field can be added");
    Check(Save("beehiveDropMultiplier", "5") is null && (int)Get("beehiveDropMultiplier")! == 5,
        "the new hive multiplier saves independently");
    Check(Save("fishingCatchMultiplier", "7") is null && (int)Get("fishingCatchMultiplier")! == 7
        && (int)Get("wildlifeDropMultiplier")! == 5, "the fishing multiplier saves independently");
    Check(Save("enemyDropMultiplier", "11") is not null && (int)Get("enemyDropMultiplier")! == 2,
        "an out-of-range UI edit is refused");
    File.WriteAllText(settingsPath, legacy);
    Check(Save("wildlifeDropMultiplier", "6") is not null && File.ReadAllText(settingsPath) == legacy,
        "a concurrent file edit is preserved");
    File.WriteAllText(settingsPath, "{");
    Load();
    Check(Save("wildlifeDropMultiplier", "6") is not null && (int)Get("wildlifeDropMultiplier")! == 5,
        "an invalid file keeps the last working settings and cannot be overwritten from the UI");
    if (args.Length > 5)
    {
        foreach (string prior in Directory.EnumerateFiles(args[5], "*.json"))
        {
            var saved = JsonNode.Parse(File.ReadAllText(prior))!.AsObject();
            saved["enemyDropMultiplier"] = 8;
            saved["tierOdds"]!["silverChests"] = JsonNode.Parse("[10,15,20,25,30]");
            saved["bonusRewards"]!["bosses"] = JsonNode.Parse("[80,2]");
            if (saved.ContainsKey("animalStorageMultiplier")) saved["animalStorageMultiplier"] = 4;
            if (saved["mining"] is { } mining) mining["essence"] = 5;
            string bytes = "// Archived standalone example, with admin choices\n" + saved.ToJsonString();
            File.WriteAllText(settingsPath, bytes);
            Load();
            var loaded = JsonSerializer.SerializeToNode(settingsType.GetProperty("Value")!.GetValue(settings),
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })!.AsObject();
            foreach (var (key, value) in defaults)
                Check(JsonNode.DeepEquals(loaded[key], saved.ContainsKey(key) ? saved[key] : value),
                    $"previous config {Path.GetFileName(prior)} preserves {key}");
            Check(File.ReadAllText(settingsPath) == bytes, "upgrading leaves the existing file unmodified");
        }
        using var image = assembly.GetManifestResourceStream("ELM.Art.landscape.png");
        Check(image is not null, "landscape is included in the built assembly");
        var bytesInPng = new byte[24];
        image!.ReadExactly(bytesInPng);
        Check(bytesInPng.AsSpan(1, 3).SequenceEqual("PNG"u8) &&
            System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytesInPng.AsSpan(16, 4)) == 1000 &&
            System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytesInPng.AsSpan(20, 4)) == 220,
            "the landscape header agrees with the banner's aspect ratio");
        Console.WriteLine("PASS preserved standalone config upgrades and packaged Overview landscape");
    }
}
finally
{
    File.Delete(settingsPath);
    settingsDirectory.Delete();
}
Console.WriteLine("PASS existing JSONC settings, selected-key saves, range checks, and failed-write protection");

if (!baseline)
{
    var forbiddenNames = new[] { "LootOverhaul", "Forge", "Crucible", "GearBench", "BenchScale" };
    var types = assembly.GetTypes();
    Check(!types.Any(type => forbiddenNames.Any(name => type.Name.Contains(name))), "only standalone reward types are present");
    Check(!assembly.GetReferencedAssemblies().Any(reference => reference.Name is "LootOverhaul" or "Kiln.Saves"),
        "no combined assembly, mod networking or progression persistence dependency");
    Check(!types.SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance))
        .Any(method => (method.Attributes & MethodAttributes.PinvokeImpl) != 0), "no native companion entry points");
    Console.WriteLine("PASS managed dependency and native entry point inspection");
}

Type Nested(string name) => mod.GetNestedType(name, BindingFlags.NonPublic)!;
MethodInfo Static(string name) => mod.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!;
bool Chance(int chance, int pieces, int roll) => (bool)Static("BonusSucceeded").Invoke(null, [Activator.CreateInstance(rule, chance, pieces), roll])!;
static void Check(bool ok, string what)
{
    if (!ok)
        throw new InvalidOperationException(what);
}
