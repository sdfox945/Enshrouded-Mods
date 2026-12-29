using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Kiln;
using Kiln.TestKit;

var archive = Path.GetFullPath(args[0]);
var lane = args[1];
int multiplier = lane.EndsWith("1x", StringComparison.Ordinal) ? 1 : 5;
HarnessSide side = lane.EndsWith("hosted", StringComparison.Ordinal) ? HarnessSide.HostingClient : HarnessSide.DedicatedServer;
if (lane == "joined-settings") side = HarnessSide.JoinedClient;
var scratch = Path.Combine(Path.GetFullPath(args[2]), $"{lane}-{Guid.NewGuid():N}");
Directory.CreateDirectory(scratch);
var extracted = Path.Combine(scratch, "extracted");
ZipFile.ExtractToDirectory(archive, extracted, overwriteFiles: false);
using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(extracted, "kiln.mod.json")));
string modId = manifest.RootElement.GetProperty("id").GetString()!;

using var kiln = new KilnHarness(new() { Side = side, TempDirectory = scratch });
var configPath = Path.Combine(kiln.ConfigDirectory, modId + "-server.json");
if (lane == "mining")
{
    CheckMining();
    return;
}
if (lane == "joined-settings")
{
    var guest = kiln.LoadFolder(extracted);
    kiln.Step(3);
    Expect(guest.IsLoaded, "both-side package loads in the joined harness");
    CheckAuthority(guest);
    if (Client.Available)
        Expect(!File.Exists(configPath), "an installed joined client does not start local config authority");
    kiln.Unload(guest);
    Console.WriteLine("PASS joined package load and the dedicated, hosted and joined authority decision table");
    return;
}
if (lane.EndsWith("registry", StringComparison.Ordinal) || lane.EndsWith("disabled", StringComparison.Ordinal))
{
    CheckRegistry(lane.EndsWith("disabled", StringComparison.Ordinal));
    return;
}
if (lane.EndsWith("hives", StringComparison.Ordinal))
{
    CheckHives();
    return;
}
if (lane.EndsWith("bonus", StringComparison.Ordinal))
{
    BonusFixture.Run(kiln, extracted, configPath, modId);
    return;
}
if (lane is "settings-v9" or "baseline-reset")
{
    MilestoneFixture.Run(kiln, extracted, configPath, modId, lane == "baseline-reset");
    return;
}
File.WriteAllText(configPath, $$"""{"fishingCatchMultiplier":{{multiplier}},"logDropQuantities":true}""");
kiln.Items.PlayerInventories = 1;
var fish = kiln.Items.AddItem("_Food_raw_bad_T1_fish_common_01", 100,
    id: new Guid("e26c1c47-bdac-43f1-8a14-72101f2ba56b"));
var boot = kiln.Items.AddItem("_Material_TX_Damaged_FurBoot_Fishing", 1);
var filler = kiln.Items.AddItem("FixtureFiller", 1);
Expect(fish.Value == 0x77800c7d, "fixture uses the same fish ID as production");
var mod = kiln.LoadFolder(extracted);
kiln.Step(3);
Expect(mod.IsLoaded, $"package loads in {side}: {mod.Error}");
var angler = kiln.Players.Join("Angler A");
var other = kiln.Players.Join("Angler B");
kiln.Step(2);
var eventCtor = typeof(PlayerStateChangedEvent).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance,
    null, [typeof(Player), typeof(PlayerStateId), typeof(bool), typeof(ulong), typeof(PlayerSnapshot)], null)!;
ulong step = 0;

void State(FakePlayer who, PlayerStateId id, ItemId selected = default)
{
    var field = id switch
    {
        PlayerStateId.FishingWaitForPlayerInteraction => Ecs.Fishing_State.WaitForPlayerInteraction,
        PlayerStateId.FishingWaitForDiscardFish => Ecs.Fishing_State.WaitForDiscardFish,
        _ => Ecs.Fishing_State.Idle,
    };
    kiln.Entities.Set(who.Entity, new Ecs.NetworkFishing { state = field, selectedFishable = new() { value = selected.Value } });
    kiln.Entities.Set(who.Entity, new Ecs.ServerFishing { stateMachine = new() { state = field } });
    kiln.Run(() =>
    {
        var player = Players.Find(who.Entity) ?? throw new InvalidOperationException("fake player is unavailable");
        var e = (PlayerStateChangedEvent)eventCtor.Invoke([player, id, true, ++step, null]);
        Expect(e.Source == PlayerStateSource.Fishing, "state is classified as fishing by Kiln");
        Events.Post(e);
    });
}

int Grants() => kiln.Items.Calls.Count(c => c.ModId == modId && !c.IsTake);

void Catch(int before, int expectedExtra, string label)
{
    angler.Inventory.Clear();
    if (before > 0) Expect(angler.Inventory.Put(fish, before) == before, "seed inventory");
    int grants = Grants();
    State(angler, PlayerStateId.FishingWaitForPlayerInteraction, fish);
    Expect(angler.Inventory.Put(fish, 1) == 1, "vanilla keep adds one fish");
    State(angler, PlayerStateId.FishingIdle);
    State(angler, PlayerStateId.FishingIdle);
    kiln.Step(4);
    Expect(angler.Inventory.Count(fish) == before + 1 + expectedExtra, $"{label}: final fish count");
    Expect(Grants() - grants == (expectedExtra > 0 ? 1 : 0), $"{label}: each catch grants once");
    if (expectedExtra > 0)
    {
        var call = kiln.Items.Calls.Last();
        Expect(call.Entity == angler.Entity && call.Item == fish && call.Requested == expectedExtra && call.Done == expectedExtra,
            $"{label}: exact fish, player, requested amount and delivered amount");
    }
    Console.WriteLine($"PASS {label}: {before} -> {before + 1} -> {angler.Inventory.Count(fish)}, {Grants()-grants} bonus transaction(s)");
}

Catch(8, multiplier == 1 ? 0 : 4, "logged catch 8 to 9");
Catch(9, multiplier == 1 ? 0 : 4, "logged catch 9 to 10");
Expect(other.Inventory.Count(fish) == 0, "other player is unaffected");

if (multiplier == 1) return;

Catch(0, 4, "first fish starts a new stack");
int initialGrants = Grants();
State(angler, PlayerStateId.FishingWaitForPlayerInteraction, fish);
State(angler, PlayerStateId.FishingWaitForDiscardFish, fish);
State(angler, PlayerStateId.FishingIdle);
State(angler, PlayerStateId.FishingWaitForPlayerInteraction, boot);
Expect(angler.Inventory.Put(boot) == 1, "store the boot");
State(angler, PlayerStateId.FishingIdle);
State(angler, PlayerStateId.FishingWaitForPlayerInteraction, fish);
Expect(angler.Inventory.Put(fish, 2) == 2, "simulate an ambiguous count");
State(angler, PlayerStateId.FishingIdle);
State(angler, PlayerStateId.FishingIdle);
kiln.Step(4);
Expect(Grants() == initialGrants, "discarded fish, boots and ambiguous counts grant zero fish");
Console.WriteLine("PASS discarded fish, boots and ambiguous inventory changes grant zero bonus fish");

angler.Inventory.Clear();
Expect(angler.Inventory.Put(fish, 98) == 98 && angler.Inventory.Put(filler, 7) == 7, "seed slots with only two fish spaces");
State(angler, PlayerStateId.FishingWaitForPlayerInteraction, fish);
Expect(angler.Inventory.Put(fish) == 1, "vanilla fish takes one space");
State(angler, PlayerStateId.FishingIdle);
State(angler, PlayerStateId.FishingIdle);
kiln.Step(4);
var partial = kiln.Items.Calls.Last();
Expect(Grants() == initialGrants + 1 && partial.Requested == 4 && partial.Done == 1 && angler.Inventory.Count(fish) == 100,
    "give requests four and grants only the one extra that fits");
Expect(kiln.HasLog("kept 1, bonus 1/4, total 2", modId), "partial delivery log reports actual amount");
Console.WriteLine("PASS nearly full inventory: four requested, one bonus delivered, exact count in log");

angler.Inventory.Clear();
Expect(angler.Inventory.Put(fish, 99) == 99 && angler.Inventory.Put(filler, 7) == 7, "seed slots with only one fish space");
State(angler, PlayerStateId.FishingWaitForPlayerInteraction, fish);
Expect(angler.Inventory.Put(fish) == 1, "vanilla fish fills last space");
State(angler, PlayerStateId.FishingIdle);
kiln.Step(4);
var full = kiln.Items.Calls.Last();
Expect(Grants() == initialGrants + 2 && full.Requested == 4 && full.Done == 0 && angler.Inventory.Count(fish) == 100,
    "full inventory does not alter the original catch or issue repeat grants");
Expect(kiln.HasLog("kept 1, bonus 0/4, total 1", modId), "full inventory is visible in the delivery log");
Console.WriteLine("PASS full inventory: four requested, zero bonus delivered, exact count in log");

State(angler, PlayerStateId.FishingWaitForPlayerInteraction, fish);
angler.Leave();
kiln.Step(2);
var rejoined = kiln.Players.Join("Angler A");
kiln.Step(2);
int beforeReconnect = Grants();
State(rejoined, PlayerStateId.FishingIdle);
kiln.Step(2);
Expect(Grants() == beforeReconnect, "reconnecting without a new catch cannot claim the old pending catch");

State(rejoined, PlayerStateId.FishingWaitForPlayerInteraction, fish);
kiln.Unload(mod);
Expect(rejoined.Inventory.Put(fish) == 1, "seed the original catch after unload");
State(rejoined, PlayerStateId.FishingIdle);
kiln.Step(2);
Expect(Grants() == beforeReconnect, "the old instance no longer handles fishing events");
Console.WriteLine("PASS reconnect and unload clear pending fishing grants");

#pragma warning disable KILNX031 // Exercise Kiln’s offline recording fake for typed registry authoring.
void CheckMining()
{
    File.WriteAllText(configPath, """{"mining":{"metals":3,"gems":10}}""");
    var mod = kiln.LoadFolder(extracted);
    kiln.Step(3);
    Expect(mod.IsLoaded, "mining package loads");
    const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    var type = mod.Instance.GetType();
    var settingsType = type.Assembly.GetType("Embervale.LootMultipliers.MiningSettings", true)!;
    var settings = Activator.CreateInstance(settingsType)!;
    int Adjust(int rate, int factor) => (int)settingsType.GetMethod("AdjustRate", flags)!.Invoke(null, [rate, factor])!;
    Expect(new[] { 1, 2, 3, 4, 5, 8, 10 }.Select(factor => Adjust(8, factor)).SequenceEqual([8, 4, 3, 2, 2, 1, 1]),
        "approved copper projections");
    foreach (var rate in new[] { 1, 2, 3, 5, 8, 10, 12, 16, 20, 40, 100_000 })
        foreach (var factor in Enumerable.Range(1, 10))
            Expect(Adjust(rate, factor) is var adjusted && adjusted >= 1 && adjusted <= rate && rate <= adjusted * factor,
                "bounded, conservative rate calculation");
    Expect(Adjust(0, 10) == 0 && Adjust(100_001, 3) == 100_001 &&
        Adjust(8, -1) == 8 && Adjust(8, 11) == 8, "unsupported inputs remain unchanged");
    Expect((255L * 8) / (255L * Adjust(8, 3)) == 2 && (255L * 9) / (255L * Adjust(8, 3)) == 3,
        "Vein Mining integer fill model uses the adjusted rate once");
    var materials = (Array)type.Assembly.GetType("Embervale.LootMultipliers.MiningCatalog", true)!
        .GetField("Materials", flags)!.GetValue(null)!;
    var rows = materials.Cast<object>().Select(material => (
        Cell: (int)material.GetType().GetProperty("Cell")!.GetValue(material)!,
        Name: (string)material.GetType().GetProperty("Loot")!.GetValue(material)!,
        Group: material.GetType().GetProperty("Group")!.GetValue(material)!.ToString()!)).ToArray();
    Expect(rows.Select(row => row.Cell).Distinct().Count() == 46 && rows.Length == 46 &&
        rows.GroupBy(row => row.Group).Select(g => g.Count()).SequenceEqual([10, 3, 6, 4, 5, 11, 7]) &&
        rows.All(row => row.Name.StartsWith("game:")), "unique material catalog in seven verified groups");
    Expect(!rows.Any(row => row.Cell is 2 or 102), "placeable and unverified cells stay excluded");
    Expect(type.GetCustomAttribute<RegistryEntryPointsAttribute>() is not null, "explicit registry entry point declaration");

    void Seed(int cell, int rate, string loot)
    {
        var label = $"game:terrain_{cell:x8}";
        kiln.Registry.Seed("terrainMaterials", label, "blocksPerLoot", rate.ToString());
        kiln.Registry.Seed("terrainMaterials", label, "loot", JsonSerializer.Serialize(loot));
    }
    Seed(26, 8, "game:material_t2_ore_copper");
    Seed(27, 10, "game:wrong_loot");
    Seed(3, 16, "game:build_terrainmaterial_t1_stone");
    Seed(2, 8, "game:build_terrainmaterial_t1_stone");
    Seed(96, 15, "game:material_t6_aquamarine");
    Seed(102, 15, "game:unverified");
    var recorder = kiln.Load<RegistryFixture>(new ModManifest("loot-mining-fixture"));
    var fixture = recorder.Instance;
    fixture.GetType().GetProperty(nameof(RegistryFixture.Source))!.SetValue(fixture, mod.Instance);
    fixture.GetType().GetProperty(nameof(RegistryFixture.Mining))!.SetValue(fixture, settings);
    JsonArray Author()
    {
        var patch = kiln.Registry.Author(recorder, RegistryEntryPoint.GameStart, RegistryPhase.Alter);
        Expect(kiln.Registry.Refused is null, $"mining registry patch accepted: {kiln.Registry.Refused}");
        return patch is null ? [] : JsonNode.Parse(patch)!["edits"]!.AsArray();
    }
    Expect(Author().Count == 0, "identity writes no registry edits");
    settingsType.GetProperty("Metals")!.SetValue(settings, 3);
    settingsType.GetProperty("Gems")!.SetValue(settings, 10);
    var first = Author();
    Expect(first.Count == 2 && first.All(row => row!["field"]!.GetValue<string>() == "blocksPerLoot") &&
        first.Any(row => row!["select"]!.GetValue<string>() == "game:terrain_0000001a" && row["op"]!.GetValue<int>() == 3) &&
        first.Any(row => row!["select"]!.GetValue<string>() == "game:terrain_00000060" && row["op"]!.GetValue<int>() == 2),
        "only verified resource identities and active groups emit quantity writes");
    Expect(JsonNode.DeepEquals(first, Author()), "fresh GameStart pass from same base does not compound");
    Console.WriteLine("PASS mining registry simulation, catalog counts, safety exclusions, rounding, and noncompounding boot authoring");
}

void CheckRegistry(bool disabled)
{
    const string enemy = "game:lootcontainer_enemy_corpse_scavenger_01_a";
    const string wildlife = "game:drops_fb9937c4";
    const string shared = "game:lootcontainer_enemy_wildlife_catdeer_fog_fur";
    const string gold = "game:labels_31d57750";
    const string silver = "game:labels_15394ac0";
    const string weak = "game:labels_05bc56d6";
    const string boss = "game:labels_cb2b797a";
    const string goldBoss = "game:labels_96477229";
    File.WriteAllText(configPath, disabled ? """{"enabled":false,"tierOdds":{"sharedGoldAndBoss":[0,0,0,10,90]}}"""
        : """{"enemyDropMultiplier":10,"wildlifeDropMultiplier":3,"tierOdds":{"sharedGoldAndBoss":[0,0,0,10,90]}}""");
    var loaded = kiln.LoadFolder(extracted);
    kiln.Step(3);
    Expect(loaded.IsLoaded, "registry candidate loads");
    kiln.Registry.Seed("items", "game:fixture_meat", "maxStack", "20");
    kiln.Registry.Seed("items", "game:fixture_gear", "maxStack", "1");
    foreach (var drop in new[] { enemy, wildlife, shared })
        kiln.Registry.Seed("drops", drop, "entries", """
            [{"item":"game:fixture_meat","count.min":1,"count.max":3,"chance":0.5},
             {"item":"game:fixture_gear","count.min":1,"count.max":1,"chance":0.25}]
            """);
    foreach (var label in new[] { gold, silver, weak, boss, goldBoss })
        foreach (var rarity in new[] { "common", "uncommon", "rare", "epic", "legendary" })
        {
            kiln.Registry.Seed("randomLoot", label, $"rarity.{rarity}.mode", "\"set\"");
            kiln.Registry.Seed("randomLoot", label, $"rarity.{rarity}.weight", "10");
        }
    var server = new RegistryWorld(1, WorldKind.Server, "fixture");
    // TestKit records registry writes. It deliberately does not advertise a native registry backend.
    var nativeUnavailable = kiln.Registry.Author(loaded, RegistryEntryPoint.WorldLoad, RegistryPhase.Alter, server);
    Expect(nativeUnavailable is null || JsonNode.Parse(nativeUnavailable)!["edits"]!.AsArray().Count == 0,
        "entry point skips edits when the native registry backend is absent");
    var recorder = kiln.Load<RegistryFixture>(new ModManifest("loot-registry-fixture"));
    recorder.Instance.GetType().GetProperty(nameof(RegistryFixture.Source))!.SetValue(recorder.Instance, loaded.Instance);
    var text = kiln.Registry.Author(recorder, RegistryEntryPoint.WorldLoad, RegistryPhase.Alter, server);
    Expect(kiln.Registry.Refused is null, $"authoring fixture accepted: {kiln.Registry.Refused}");
    if (disabled)
    {
        Expect(text is null || JsonNode.Parse(text)!["edits"]!.AsArray().Count == 0,
            "disabled rarity tuning and identity quantities produce no edits, even with saved custom odds");
        Console.WriteLine("PASS disabled rarity and identity drop tables");
        return;
    }
    Expect(text is not null, "server world produces a patch");
    var edits = JsonNode.Parse(text!)!["edits"]!.AsArray();
    File.WriteAllText(Path.Combine(scratch, "registry-ir.json"), text!);
    double Value(string id, string field) => edits.Single(edit => edit!["select"]?.GetValue<string>() == id &&
        edit["field"]?.GetValue<string>() == field)!["op"]!.GetValue<double>();
    Expect(Value(enemy, "entries[0].count.min") == 10 && Value(enemy, "entries[0].count.max") == 20 &&
        Value(wildlife, "entries[0].count.max") == 9, "separate fixed drops, 10× cap and 3× wildlife");
    Expect(!edits.Any(edit => edit!["select"]?.GetValue<string>() == shared ||
        edit["field"]?.GetValue<string>() is "entries[1].count.min" or "entries[1].count.max" or "entries[0].chance"),
        "shared tables, non-stackable entries and chances are unchanged");
    Expect(Value(gold, "rarity.legendary.weight") == 85 && Value(silver, "rarity.epic.weight") == 15 &&
        Value(weak, "rarity.legendary.weight") == 12 && Value(boss, "rarity.legendary.weight") == 80,
        "legacy gold, silver, enemy and Fogger rarity transformations");
    Expect(Value(goldBoss, "rarity.epic.weight") == 10 && Value(goldBoss, "rarity.legendary.weight") == 90,
        "one custom tier edit takes precedence for the shared gold-boss table");
    var clientText = kiln.Registry.Author(loaded, RegistryEntryPoint.WorldLoad, RegistryPhase.Alter,
        new RegistryWorld(2, WorldKind.Client, "fixture"));
    Expect(clientText is null || JsonNode.Parse(clientText)!["edits"]!.AsArray().Count == 0, "no client-world patch");
    Console.WriteLine("PASS registry authoring, client-world guard, source exclusions, stack caps, rarity weights and shared-table odds");
}
#pragma warning restore KILNX031

void CheckHives()
{
    const uint hiveProgram = 0x5753e035;
    const uint otherProgram = 0x42;
    const uint waxSite = 0x7ce44ae7;
    const uint honeySite = 0x01b8580d;
    var waxPickup = new Guid("35ff2c53-095f-4e25-b509-30702843854e");
    var honeyPickup = new Guid("ffbc55ad-858b-4cc1-ae4d-d97cab9bb54f");
    File.WriteAllText(configPath, """{"beehiveDropMultiplier":5,"logDropQuantities":true}""");
    var loaded = kiln.LoadFolder(extracted);
    kiln.Step(3);
    Expect(loaded.IsLoaded, "hive candidate loads");
    var snapshotType = typeof(ImpactNativeEvent).Assembly.GetType("Kiln.NativeSnapshot", throwOnError: true)!;
    var spawnConstructor = typeof(ImpactSpawnEvent).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
        null, [snapshotType.MakeByRefType()], null)!;

    void Pickup(uint program, uint site, Guid template, byte error = 0, byte transformBytes = 24)
    {
        // Inject the managed observation Kiln would emit after the vanilla call, without running game code.
        var snapshot = Activator.CreateInstance(snapshotType)!;
        void Set(string key, object value) => snapshotType.GetProperty(key)!.SetValue(snapshot, value);
        Set("Hash", 0x61b11b03u);
        Set("Impact", new ImpactRef(1, program, default, default));
        Set("Site", site);
        Set("Error", error);
        Set("Args", new uint[] { 0, 0, 0, 0, 0, 0xffff0000, 0xffff0001 });
        Set("Values", new uint[7]);
        Set("Offsets", new byte[] { 255, 255, 255, 255, 255, 0, 16 });
        Set("Sizes", new byte[] { 0, 0, 0, 0, 0, 16, transformBytes });
        Set("Payload", template.ToByteArray().Concat(new byte[transformBytes]).ToArray());
        kiln.Run(() => Events.Post((ImpactNativeEvent)spawnConstructor.Invoke([snapshot])));
        kiln.Step(2);
    }

    Pickup(hiveProgram, waxSite, waxPickup);
    Pickup(hiveProgram, honeySite, honeyPickup);
    Pickup(otherProgram, waxSite, waxPickup);
    Pickup(hiveProgram, waxSite, honeyPickup);
    Pickup(hiveProgram, waxSite, waxPickup, error: 1);
    Pickup(hiveProgram, waxSite, waxPickup, transformBytes: 12);
    Expect(kiln.HasLog("beehive extra pickup | Wax ×4", modId) &&
        kiln.HasLog("beehive extra pickup | Honey ×4", modId) &&
        kiln.Spawned.Calls.Count(call => call.ModId == modId && call.Kind == FakeSpawnKind.Item) == 2,
        "5× gives four extra vanilla pickups each and ignores other programs and templates");
    kiln.Unload(loaded);
    Pickup(hiveProgram, waxSite, waxPickup);
    Expect(kiln.Spawned.Calls.Count(call => call.ModId == modId && call.Kind == FakeSpawnKind.Item) == 2,
        "unload revokes hive hooks");
    Console.WriteLine("PASS wild hive wax and honey quantities, exclusions and unload");
}

void Expect(bool ok, string label)
{
    if (!ok)
        throw new InvalidOperationException($"{lane}: {label}\n{kiln.DumpLogs()}");
}

[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
void CheckAuthority(ModHandle guest)
{
    var ownsWorld = guest.Instance.GetType().GetMethod("OwnsWorld", BindingFlags.Static | BindingFlags.NonPublic)!;
    Expect(!(bool)ownsWorld.Invoke(null, [false, false])! && (bool)ownsWorld.Invoke(null, [true, false])! &&
        (bool)ownsWorld.Invoke(null, [false, true])!, "joined, dedicated and hosted authority decisions");
}
