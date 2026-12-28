// SPDX-License-Identifier: MIT
using Kiln;
using EmbervaleMinimap;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using MapView = EmbervaleMinimap.MapView;

const int size = FogMapRaster.TextureSide;
const int atlasSide = FogMapRaster.AtlasSide;
if (args.Length is < 2 or > 4)
    throw new ArgumentException("Pass the local terrain atlas, fixture directory, optional game marker catalog, and optional client support DLL.");
var terrain = File.ReadAllBytes(args[0]);
var output = args[1];
Directory.CreateDirectory(output);
var fixtureKiln = Path.GetFullPath(Path.Combine(output, "kiln"));
Environment.SetEnvironmentVariable("KILN_ROOT", fixtureKiln);

using (var declarations = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "kiln.programs.json"))))
{
    var survivorQuery = declarations.RootElement.GetProperty("programs").GetProperty("minimap_survivors");
    Check(survivorQuery.GetProperty("world").GetString() == "client" &&
          survivorQuery.TryGetProperty("flags", out var flags) && flags.ValueKind == JsonValueKind.Array &&
          !flags.EnumerateArray().Any(flag => flag.GetString() is "system" or "hostOnly"),
        "The survivor query must declare client entity flags explicitly or Kiln rejects both minimap programs.");
}
Console.WriteLine("PASS: the client survivor declaration uses entity-query flags.");

var fog = new byte[atlasSide * atlasSide];
// Pixel (96,96) lands exactly on the centre of a texel with this origin.
var sampleCenter = new Vector2(4002, 2006);
var window = new FogWindow(0, 0, atlasSide, atlasSide, fog);
int Pixel(int x, int y) => (y * size + x) * 4;
int Texel(int x, int y) => y * atlasSide + x;
static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
var sampledRune = new DungeonPickup(419, 241.75f, 9183, false);
Check(sampledRune.Matches(sampledRune with { X = 419.25f, Y = 242, Z = 9183.5f }) &&
      !sampledRune.Matches(sampledRune with { Artifact = true }) &&
      !sampledRune.Matches(sampledRune with { Y = 244 }) &&
      !sampledRune.Matches(sampledRune with { X = 420, Z = 9184 }),
    "Pickup matching allows small placement offsets but keeps marker types and floors separate.");
var pickupReset = new DungeonPickupRelay.Collection(0);
long resetDelay = DungeonPickupRelay.ResetDelayMs;
Check(!pickupReset.Update(resetDelay - 1, occupied: false) &&
      !pickupReset.Update(resetDelay, occupied: true) &&
      !pickupReset.Update(2 * resetDelay - 1, occupied: false) &&
      pickupReset.Update(2 * resetDelay, occupied: false),
    "A nearby player restarts the 30-minute fallback countdown.");
Console.WriteLine("PASS: dungeon pickup matching and unoccupied reset fallback.");
byte[] Draw(Vector2 center)
{
    var image = new byte[size * size * 4];
    FogMapRaster.Draw(center, window, terrain, image);
    return image;
}

var hidden = Draw(sampleCenter);
// A lower corridor, a separate room beyond a wall, and a second floor directly overhead.
const int hallRowOffset = 24 + 256 * 4 + 6 * 32;
(ushort X, ushort Length, ushort Surface, byte Hall)[] runs =
    [(100, 13, 0x2064, 0), (114, 2, 0x2064, 0), (100, 13, 0x2070, 0),
     (120, 1, 0x2064, 1), (140, 1, 0x2064, 2), (160, 1, 0x2064, 3),
     (180, 1, 0x2064, 4), (200, 1, 0x2064, 5)];
const int hallRunOffset = hallRowOffset + 8;
int hallOwnerOffset = hallRunOffset + runs.Length * 6;
var hallBytes = new byte[hallOwnerOffset + 2 * runs.Length];
"HAL4"u8.CopyTo(hallBytes);
BitConverter.GetBytes(8000).CopyTo(hallBytes, 4);
BitConverter.GetBytes(1).CopyTo(hallBytes, 8);
BitConverter.GetBytes(runs.Length).CopyTo(hallBytes, 12);
BitConverter.GetBytes(6).CopyTo(hallBytes, 16);
BitConverter.GetBytes(runs.Length).CopyTo(hallBytes, hallRowOffset + 4);
for (int i = 0; i < runs.Length; i++)
{
    var run = runs[i];
    BitConverter.GetBytes(run.X).CopyTo(hallBytes, hallRunOffset + i * 6);
    BitConverter.GetBytes(run.Length).CopyTo(hallBytes, hallRunOffset + i * 6 + 2);
    BitConverter.GetBytes(run.Surface).CopyTo(hallBytes, hallRunOffset + i * 6 + 4);
    hallBytes[hallOwnerOffset + i] = run.Hall;
}
Check(HollowHallLayout.Parse(hallBytes.AsSpan(0, hallBytes.Length - 1)) is null, "A truncated Hall layout was accepted.");
var hallLayout = HollowHallLayout.Parse(hallBytes) ?? throw new InvalidOperationException("Valid Hall layout refused.");
var hallPlayer = new Vector2(101.5f, 8000.5f);
Check(hallLayout.FindPlayerFloor(new(101, 6000), 100) is null, "A player outside the halls entered the dungeon view.");
var lowerFloor = hallLayout.FindPlayerFloor(hallPlayer, 100) ?? throw new InvalidOperationException("Hall floor missing.");
var upperFloor = hallLayout.FindPlayerFloor(hallPlayer, 112) ?? throw new InvalidOperationException("Upper Hall floor missing.");
Check(lowerFloor.Height == 100 && upperFloor.Height == 112, "Stacked Hall floors were not distinguished by elevation.");
var lowerVisit = new HollowHallView(hallLayout, lowerFloor, ImmutableHashSet<HallCell>.Empty).Explore();
var corridorChest = new WorldLootChest(new(111, 8000), 100, ChestKind.Gold);
var walledChest = new WorldLootChest(new(115, 8000), 100, ChestKind.Silver);
var upperChest = new WorldLootChest(new(111, 8000), 112, ChestKind.Wood);
Check(lowerVisit.ShowsChest(corridorChest) && !lowerVisit.ShowsChest(walledChest) && !lowerVisit.ShowsChest(upperChest),
    "The lower survey should expose the corridor farther than 4 m and hide chests in unexplored spaces.");
var upperVisit = (lowerVisit with { Floor = upperFloor }).Explore();
var unopened = lowerVisit with { Visited = ImmutableHashSet<HallCell>.Empty };
var runeLayoutBytes = new byte[hallBytes.Length + 8 + 16];
hallBytes.CopyTo(runeLayoutBytes, 0);
int runeOffset = hallBytes.Length;
"RUN1"u8.CopyTo(runeLayoutBytes.AsSpan(runeOffset));
BitConverter.GetBytes(1).CopyTo(runeLayoutBytes, runeOffset + 4);
BitConverter.GetBytes(111f).CopyTo(runeLayoutBytes, runeOffset + 12);
BitConverter.GetBytes(114f).CopyTo(runeLayoutBytes, runeOffset + 16);
BitConverter.GetBytes(8000f).CopyTo(runeLayoutBytes, runeOffset + 20);
var runeLayout = HollowHallLayout.Parse(runeLayoutBytes) ?? throw new InvalidOperationException("Rune trailer refused.");
var elevatedRune = runeLayout.Runes(0).Single();
Check(!hallLayout.HasRuneData && runeLayout.HasRuneData && runeLayout.Runes(1).Count == 0 &&
      runeLayout.Fingerprint == hallLayout.Fingerprint && HollowHallLayout.Parse(runeLayoutBytes.AsSpan(0, runeLayoutBytes.Length - 1)) is null &&
      !new MinimapSettings().ShowsMarker(MapAnnotations.BarrierRuneSprite) &&
      new MinimapSettings { ShowBarrierRunes = true }.ShowsMarker(MapAnnotations.BarrierRuneSprite) &&
      upperVisit.ShowsRune(elevatedRune) && (upperVisit with { Floor = lowerFloor }).ShowsRune(elevatedRune) &&
      !lowerVisit.ShowsRune(elevatedRune) &&
      !(upperVisit with { Floor = lowerFloor with { Hall = 1 } }).ShowsRune(elevatedRune) &&
      !(unopened with { Floor = upperFloor }).ShowsRune(elevatedRune),
    "Runes must show across explored floors in the same Hall and preserve the original floor fingerprint.");
Console.WriteLine("PASS: Barrier Rune cache compatibility, opt-in, and visibility across explored floors in the same Hall.");
var artifactLayoutBytes = new byte[runeLayoutBytes.Length + 8 + 20];
runeLayoutBytes.CopyTo(artifactLayoutBytes, 0);
int artifactOffset = runeLayoutBytes.Length;
"ART1"u8.CopyTo(artifactLayoutBytes.AsSpan(artifactOffset));
BitConverter.GetBytes(1).CopyTo(artifactLayoutBytes, artifactOffset + 4);
BitConverter.GetBytes(6).CopyTo(artifactLayoutBytes, artifactOffset + 12);
BitConverter.GetBytes(111f).CopyTo(artifactLayoutBytes, artifactOffset + 16);
BitConverter.GetBytes(115f).CopyTo(artifactLayoutBytes, artifactOffset + 20);
BitConverter.GetBytes(8000f).CopyTo(artifactLayoutBytes, artifactOffset + 24);
var artifactLayout = HollowHallLayout.Parse(artifactLayoutBytes) ?? throw new InvalidOperationException("Artifact trailer refused.");
var artifact = artifactLayout.Artifacts(0).Single();
var artifactMarker = new Annotation(artifact.Point.X, artifact.Point.Z,
    new(MapAnnotations.ArtifactSprite, artifact.Title.English, ""), artifact.Title.English, null, PlacementHeight: artifact.Point.Height);
Check(!runeLayout.HasArtifactData && artifactLayout.HasArtifactData && artifactLayout.Artifacts(1).Count == 0 &&
      artifactLayout.Fingerprint == hallLayout.Fingerprint && artifactLayout.Runes(0).Single() == elevatedRune &&
      artifact.Title == (0x8633b7e5u, "Mysterious Tome") &&
      Annotation.ElevationDirection(artifactMarker.ElevationFrom(100)!.Value) == 1 &&
      Annotation.ElevationDirection(artifactMarker.ElevationFrom(120)!.Value) == -1 &&
      !new MinimapSettings().ShowsMarker(MapAnnotations.ArtifactSprite) &&
      new MinimapSettings { ShowArtifacts = true }.ShowsMarker(MapAnnotations.ArtifactSprite) &&
      upperVisit.ShowsArtifact(artifact) && (upperVisit with { Floor = lowerFloor }).ShowsArtifact(artifact) &&
      !lowerVisit.ShowsArtifact(artifact) &&
      !(upperVisit with { Floor = lowerFloor with { Hall = 1 } }).ShowsArtifact(artifact) &&
      !(unopened with { Floor = upperFloor }).ShowsArtifact(artifact),
    "Artifacts must keep their names and elevation and appear across explored floors in the same Hall.");
BitConverter.GetBytes(HallArtifact.KindCount).CopyTo(artifactLayoutBytes, artifactOffset + 12);
Check(HollowHallLayout.Parse(artifactLayoutBytes) is null, "Unrecognized artifact identity was accepted.");
Console.WriteLine("PASS: named artifacts keep height indicators and show across explored floors in the same Hall.");
var directlyAbove = new Vector2(115, 8000);
Check(!unopened.ShowsChest(walledChest, directlyAbove, 112) &&
      unopened.ShowsChest(walledChest, directlyAbove, 112, proximity: 12) &&
      !unopened.ShowsChest(walledChest, directlyAbove, 113, proximity: 12) &&
      !unopened.ShowsChest(walledChest with { Point = new(120, 8000) }, directlyAbove, 112, proximity: 25),
    "Proximity should use 3D range, obey its toggle and never expose another Hall's chest.");
Check((unopened with { RevealMetres = 8 }).Explore().Visited.Count <
      (unopened with { RevealMetres = 18 }).Explore().Visited.Count,
    "Dungeon exploration range should control the amount of connected floor revealed.");
var heightWire = new NetWriter();
var selfCharacter = Guid.NewGuid();
var altitudeRoster = new RosterReply(1, [new(new(105, 8000), "Other", null, 112)], null, 0, 0)
    { SelfCharacterId = selfCharacter };
new DungeonRosterReply(altitudeRoster).Encode(heightWire);
var heightReader = new NetReader(heightWire.WrittenSpan);
var extendedRoster = DungeonRosterReply.Decode(ref heightReader).Roster;
Check(heightReader.End && extendedRoster.SelfCharacterId == selfCharacter &&
      extendedRoster.Players[0].Height == 112 &&
      hallLayout.HallOf(extendedRoster.Players[0].Position, extendedRoster.Players[0].Height) == lowerFloor.Hall,
    "Dungeon roster should carry a private recipient character key and the peer's elevation.");
var legacyWire = new NetWriter();
altitudeRoster.Encode(legacyWire);
var legacyReader = new NetReader(legacyWire.WrittenSpan);
var legacyRoster = RosterReply.Decode(ref legacyReader);
Check(legacyReader.End && legacyRoster.SelfCharacterId == Guid.Empty && legacyRoster.Players[0].Height is null,
    "The original roster should remain compatible with previous releases.");

string savedDungeon = Path.Combine(output, "test-hall-state", "exploration.gz");
DungeonExplorationStore.Write(savedDungeon, upperVisit.Visited);
var restoredDungeon = DungeonExplorationStore.Read(savedDungeon);
Check(restoredDungeon.SetEquals(upperVisit.Visited) && (unopened with { Visited = restoredDungeon }).ShowsChest(upperChest),
    "Reopening the dungeon cache should restore discovered floors and chest visibility.");
string characterCache = Path.Combine(output, "test-hall-characters");
var priorSession = new HollowHallExploration();
priorSession.Merge(upperVisit.Visited);
var firstStore = new DungeonExplorationStore(characterCache);
long saveClock = 0;
Check(SpinWait.SpinUntil(() =>
{
    firstStore.Poll("id:synthetic-first", hallLayout, priorSession, saveClock += 2500);
    return Directory.Exists(characterCache) && Directory.EnumerateFiles(characterCache, "*.gz").Any();
}, 3000), "A dungeon session should eventually save explored floor cells.");
firstStore.Leave(priorSession);
var nextSession = new HollowHallExploration();
var reopenedStore = new DungeonExplorationStore(characterCache);
Check(SpinWait.SpinUntil(() =>
{
    reopenedStore.Poll("id:synthetic-first", hallLayout, nextSession, saveClock += 2500);
    return nextSession.Visited.SetEquals(upperVisit.Visited);
}, 3000), "A dungeon relog with the same character and layout should load the prior session's exploration.");
Check(upperVisit.ShowsChest(upperChest) && upperVisit.ShowsChest(corridorChest) &&
      (upperVisit with { Floor = lowerFloor }).ShowsChest(upperChest) && !upperVisit.ShowsChest(walledChest),
    "Known chests should stay visible 12 m above or below the player in the same Hall, while unexplored chests remain hidden.");
var otherHallFloor = hallLayout.FindPlayerFloor(new(120.5f, 8000.5f), 100)
    ?? throw new InvalidOperationException("The neighboring Hall fixture is missing.");
var otherHallChest = corridorChest with { Point = new(120, 8000) };
var visitAcrossHalls = (upperVisit with { Floor = otherHallFloor }).Explore();
Check(visitAcrossHalls.ShowsChest(otherHallChest) && !visitAcrossHalls.ShowsChest(corridorChest) &&
      !(visitAcrossHalls with { Floor = lowerFloor }).ShowsChest(otherHallChest),
    "A chest discovered in one Hall should stay off the map in another Hall.");
Annotation wallLore = new(99.8f, 8000.5f, new(MapAnnotations.LoreSprite, "Lore", ""), "Plaque", null, PlacementHeight: 102);
Check(lowerVisit.ShowsLore(wallLore) &&
      !lowerVisit.ShowsLore(wallLore with { X = 115.5f }) &&
      !lowerVisit.ShowsLore(wallLore with { PlacementHeight = 114 }) &&
      upperVisit.ShowsLore(wallLore with { PlacementHeight = 114 }),
    "Hollow Hall lore should match the walkable floor beside its wall and respect exploration and height.");
var hallExploration = new HollowHallExploration();
Check(SpinWait.SpinUntil(() => hallExploration.Track(hallLayout, hallPlayer, 100)?.ShowsChest(corridorChest) == true, 2000),
    "The background survey did not publish the lower corridor.");
var gratePosition = new Vector2(104.5f, 8001.5f);
Check(hallLayout.FindPlayerFloor(gratePosition, 108) is null &&
      hallExploration.Track(hallLayout, gratePosition, 108) is { } onGrate &&
      onGrate.Floor == lowerFloor && onGrate.ShowsChest(corridorChest) && !onGrate.ShowsChest(walledChest),
    "Crossing a grate with no floor data should keep the explored view without revealing the other room.");
Check(hallExploration.Track(hallLayout, new(108.5f, 8001.5f), 109) is { } inAir && inAir.Floor == lowerFloor &&
      hallExploration.Track(hallLayout, new(108.5f, 8000.5f), 112) is { } landed && landed.Floor.Height == 112,
    "A jump should keep the Hall map until the player lands on another mapped level.");
Check(hallExploration.Track(hallLayout, new(380, 8001), 112) is null &&
      hallExploration.Track(hallLayout, gratePosition, 108) is null,
    "The last known floor should not follow a player outside the local gap or after a teleport.");
hallExploration.Reset();
Check(hallExploration.Track(hallLayout, hallPlayer, 112) is { } reset && !reset.Visited.Contains(lowerFloor),
    "Dungeon exploration leaked across sessions.");
const int hallSide = FogMapRaster.SourceSide;
var hallPixels = new byte[hallSide * hallSide * 4];
lowerVisit.Draw(hallPlayer, 18, hallPixels);
Check(hallPixels[4 * (hallSide / 2 * hallSide + hallSide / 2)] > 22 && hallPixels[0] == 22,
    "The Hall texture did not show explored floor with dark unexplored surroundings.");
HollowHallLayout? actualHalls = null;
if (Environment.GetEnvironmentVariable("EMBERVALE_TEST_DUNGEON_PACKAGE") is { Length: > 0 } package &&
    Environment.GetEnvironmentVariable("EMBERVALE_TEST_GAME") is { Length: > 0 } game)
{
    using var archive = ZipFile.OpenRead(package);
    Stream OpenPack(string path) => (archive.GetEntry(path) ?? throw new FileNotFoundException(path)).Open();
    string data = Path.Combine(output, "cold-floor-cache");
    var stopwatch = Stopwatch.StartNew();
    var generated = DungeonFloorCache.Load(data, game, "", OpenPack, CancellationToken.None).GetAwaiter().GetResult();
    actualHalls = generated.Layout ?? throw new InvalidOperationException(generated.Status);
    Console.WriteLine($"PASS: imported resources generated {generated.Status} Cold cache took {stopwatch.Elapsed.TotalSeconds:F1} s.");
    var reused = DungeonFloorCache.Load(data, game, "", _ => throw new InvalidOperationException("The cache should already exist."),
        CancellationToken.None).GetAwaiter().GetResult();
    Check(reused.Layout?.Fingerprint == actualHalls.Fingerprint, "Reload did not reuse the generated floor file.");
    Console.WriteLine("PASS: reloading reuses the local floor cache without starting the extractor.");
    if (Environment.GetEnvironmentVariable("EMBERVALE_HALL_TEST_LAYOUT") is { Length: > 0 } previousLayout)
    {
        string warmData = Path.Combine(output, "warm-floor-cache");
        string cache = Path.Combine(warmData, "dungeon-floor-cache");
        Directory.CreateDirectory(cache);
        using var gameIndex = File.OpenRead(Path.Combine(game, "enshrouded.kfc"));
        string key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(gameIndex));
        var previous = HollowHallLayout.Load(previousLayout) ?? throw new InvalidOperationException("Old cache refused.");
        string revision = previous.HasRuneData ? "20261218-1" : "20261212-1";
        File.Copy(previousLayout, Path.Combine(cache, $"{revision}-{key}.hal4"));
        var warm = DungeonFloorCache.Load(warmData, game, "", OpenPack, CancellationToken.None).GetAwaiter().GetResult();
        Check(!previous.HasArtifactData && warm.Layout is { HasRuneData: true, HasArtifactData: true } upgraded &&
              upgraded.Fingerprint == previous.Fingerprint && !warm.Status.Contains("Generated", StringComparison.Ordinal),
            "Cache upgrade should add artifact data without replacing the old floor fingerprint or regenerating floors.");
        Check(!previous.HasRuneData || Enumerable.Range(0, 6)
            .All(hall => previous.Runes((byte)hall).SequenceEqual(warm.Layout!.Runes((byte)hall))),
            "Upgrading the rune-aware cache changed rune markers.");
        Console.WriteLine("PASS: upgrading cached dungeon floors adds artifacts and keeps runes and saved exploration compatible.");
    }
}
else if (Environment.GetEnvironmentVariable("EMBERVALE_HALL_TEST_LAYOUT") is { Length: > 0 } localLayout)
    actualHalls = HollowHallLayout.Load(localLayout) ?? throw new InvalidOperationException("Local Hollow Halls layout refused.");
if (actualHalls is not null)
{
    (float X, float Y, float Z)[] arrivals =
        [(1396.5f, 285, 8916), (1146.5f, 221, 9341.5f), (1789.5f, 405.5f, 9934.5f),
         (1234.25f, 706.5f, 8311.5f), (493.5f, 715, 9168), (308, 555, 9604.5f)];
    var halls = new HashSet<byte>();
    var entranceCoverage = new List<int>();
    foreach (var arrival in arrivals)
    {
        var floor = actualHalls.FindPlayerFloor(new(arrival.X, arrival.Z), arrival.Y)
            ?? throw new InvalidOperationException("A known Hollow Hall arrival is missing.");
        Check(halls.Add(floor.Hall), "Multiple arrivals were assigned to one Hollow Hall.");
        entranceCoverage.Add(new HollowHallView(actualHalls, floor, ImmutableHashSet<HallCell>.Empty).Explore().Visited.Count);
    }
    int beaconCount = 0;
    foreach (byte hall in halls)
    {
        var beacons = actualHalls.Beacons(hall);
        Check(beacons.Count > 0, "An actual Hall has no locally extracted Return Beacons.");
        beaconCount += beacons.Count;
        Check(beacons.Any(beacon =>
        {
            var floor = actualHalls.FindPlayerFloor(new(beacon.X, beacon.Z), beacon.Height);
            return floor is { } at && at.Hall == hall &&
                new HollowHallView(actualHalls, at, ImmutableHashSet<HallCell>.Empty).Explore().ShowsBeacon(beacon);
        }), "No explored Return Beacon can be displayed for a Hall.");
    }
    Console.WriteLine($"PASS: the six Hollow Hall arrivals reveal {string.Join(", ", entranceCoverage)} floor cells.");
    Console.WriteLine($"PASS: the map has {beaconCount} Return Beacons with discovered markers verified in all six Halls.");
    if (actualHalls.HasRuneData)
    {
        var runeCounts = halls.Order().Select(hall => actualHalls.Runes(hall).Count).ToArray();
        var anchored = halls.SelectMany(hall => actualHalls.Runes(hall)).Where(rune => rune.Anchor.HasValue).ToArray();
        Check(anchored.All(rune =>
        {
            var floor = rune.Anchor!.Value;
            var view = new HollowHallView(actualHalls, floor, ImmutableHashSet<HallCell>.Empty);
            return !view.ShowsRune(rune) && view.Explore().ShowsRune(rune);
        }), "Fixed Barrier Runes must require exploration of their terrain anchors.");
        Console.WriteLine($"PASS: {anchored.Length}/{runeCounts.Sum()} fixed Barrier Runes anchor to explored floors. Placements by Hall: {string.Join(", ", runeCounts)}.");
    }
    if (actualHalls.HasArtifactData)
    {
        var artifacts = halls.SelectMany(hall => actualHalls.Artifacts(hall)).ToArray();
        var anchored = artifacts.Where(artifact => artifact.Anchor.HasValue).ToArray();
        Check(anchored.All(artifact =>
        {
            var floor = artifact.Anchor!.Value;
            var view = new HollowHallView(actualHalls, floor, ImmutableHashSet<HallCell>.Empty);
            return !view.ShowsArtifact(artifact) && view.Explore().ShowsArtifact(artifact);
        }), "An artifact should be visible only after exploring its anchor.");
        Console.WriteLine($"PASS: {anchored.Length}/{artifacts.Length} fixed artifacts anchor to explored floors, covering {artifacts.Select(a => a.Kind).Distinct().Count()} artifact names.");
    }
}
Console.WriteLine("PASS: Hollow Halls retain explored terrain over gaps and show discovered chests across floors of the same Hall.");
var center = Pixel(96, 96);
Check(hidden.AsSpan(center, 4).SequenceEqual(new byte[] { 22, 22, 22, 255 }), "Hidden fog exposed terrain.");
Check(hidden[3] == 0 && hidden[Pixel(size - 1, size - 1) + 3] == 0, "Round corners are not transparent.");

const int centerX = 500, centerY = 1029;
int atlasIndex = (centerY * atlasSide + centerX) * 4;
fog[Texel(centerX, centerY)] = 255;
var visible = Draw(sampleCenter);
Check(visible.AsSpan(center, 3).SequenceEqual(terrain.AsSpan(atlasIndex, 3)), "Terrain and row-major fog coordinates do not align.");
Check(visible.AsSpan(Pixel(96, 94), 3).SequenceEqual(hidden.AsSpan(Pixel(96, 94), 3)), "Fog is visible on the wrong row.");
fog[Texel(centerX, centerY)] = 128;
var partial = Draw(sampleCenter);
for (int c = 0; c < 3; c++)
    Check(Math.Abs(partial[center + c] - (22 + (terrain[atlasIndex + c] - 22) * (128f / 255))) <= 0.501,
        "The fog edge does not blend with terrain coverage.");

Array.Fill(fog, (byte)255);
var edge = Draw(new(3, sampleCenter.Y));
Check(edge.AsSpan(Pixel(80, 95), 3).SequenceEqual(hidden.AsSpan(Pixel(80, 95), 3)),
    "The west edge repeats terrain outside the map.");
Array.Clear(fog);

void Reveal(int x0, int y0, int radius)
{
    for (int y = y0 - radius; y <= y0 + radius; y++)
    for (int x = x0 - radius; x <= x0 + radius; x++)
    {
        float distance = MathF.Sqrt((x - x0) * (x - x0) + (y - y0) * (y - y0));
        byte coverage = (byte)Math.Clamp((radius - distance) * (255 / 4f), 0, 255);
        int index = Texel(x, y);
        fog[index] = Math.Max(fog[index], coverage);
    }
}

Reveal(centerX - 12, centerY + 8, 22);
var before = Draw(sampleCenter);
Reveal(centerX + 14, centerY - 4, 23);
var after = Draw(sampleCenter);
int changed = 0;
for (int i = 0; i < before.Length; i += 4)
    if (!before.AsSpan(i, 4).SequenceEqual(after.AsSpan(i, 4))) ++changed;
Check(changed > 1000, "The new exploration did not uncover a useful area of the original terrain.");
File.WriteAllBytes(Path.Combine(output, "before.rgba"), before);
File.WriteAllBytes(Path.Combine(output, "after.rgba"), after);
File.WriteAllBytes(Path.Combine(output, "after.png"), PngImage.Encode(after, size, size));
var cropped = new FogWindow(10, 20, 2, 2, [1, 2, 3, 4]);
Check(cropped.At(10, 20) == 1 && cropped.At(11, 21) == 4 && cropped.At(10, 22) == 0 && cropped.At(9, 20) == 0,
    "A cropped Kiln fog read is offset or leaks past the window.");
Console.WriteLine($"PASS: game terrain, cropped row-major fog, soft edges, clipping and exploration ({changed:N0} changed pixels).");

var square = new MapView(MinimapShape.Square, 384, MathF.PI / 2);
var squarePixels = new byte[after.Length];
FogMapRaster.Draw(sampleCenter, window, terrain, squarePixels, square);
Check(squarePixels[3] == 255 && squarePixels[Pixel(size - 1, size - 1) + 3] == 255, "Square terrain has transparent corners.");
var east = square.Project(192, 0);
Check(MathF.Abs(east.X) < 0.001 && MathF.Abs(east.Y + 0.5f) < 0.001, "Camera east does not rotate to the top.");
foreach (var shape in Enum.GetValues<MinimapShape>())
foreach (float yaw in new[] { 0, MathF.PI / 2, MathF.PI, -MathF.PI / 2 })
{
    float facing = MapView.CharacterHeading(Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));
    var northUp = new MapView(shape, 100, 0);
    var cameraUp = northUp with { Heading = 7 * MathF.PI / 4 };
    foreach (var view in new[] { northUp, cameraUp })
    {
        var target = view.Project(100 * MathF.Sin(yaw), 100 * MathF.Cos(yaw));
        float rotation = view.PlayerArrowRotation(ArrowFacing.Character, facing, cameraUp.Heading);
        Check(MathF.Abs(rotation) <= MathF.PI && MathF.Abs(MathF.Sin(rotation) - target.X) < 0.001f &&
              MathF.Abs(-MathF.Cos(rotation) - target.Y) < 0.001f,
            $"The {shape} player arrow does not point toward the mapped direction of travel.");
    }
}
Check(float.IsNaN(MapView.CharacterHeading(default)) &&
      float.IsNaN(MapView.CharacterHeading(Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2))),
    "An invalid or vertical orientation produced a compass direction.");
Console.WriteLine("PASS: character facing in both map modes and shapes, heading wraparound, and unavailable heading.");

Check(new MinimapSettings().PlayerArrowFacing == ArrowFacing.Character,
    "The default arrow no longer follows the character.");
foreach (var shape in Enum.GetValues<MinimapShape>())
{
    var northUp = new MapView(shape, 100, 0);
    const float cameraHeading = 7 * MathF.PI / 4;
    const float characterHeading = MathF.PI / 2;
    var cameraUp = northUp with { Heading = cameraHeading };
    Check(MathF.Abs(northUp.PlayerArrowRotation(ArrowFacing.Camera, float.NaN, cameraHeading) + MathF.PI / 4) < 0.001f &&
          cameraUp.PlayerArrowRotation(ArrowFacing.Camera, characterHeading, cameraHeading) == 0,
        $"The {shape} camera-facing arrow does not rotate on North-up or point straight up on Camera-up.");
    Check(northUp.PlayerArrowRotation(ArrowFacing.Camera, characterHeading, float.NaN) == characterHeading &&
          float.IsNaN(northUp.PlayerArrowRotation(ArrowFacing.Camera, float.NaN, float.NaN)),
        "The arrow did not fall back correctly when the camera became unavailable.");
}
Console.WriteLine("PASS: camera-facing arrows on both map shapes, with character-facing fallback.");

var source = new byte[FogMapRaster.SourceSide * FogMapRaster.SourceSide * 4];
FogMapRaster.DrawSource(sampleCenter, window, terrain, source, square.Radius);
FogMapRaster.Draw(sampleCenter, window, terrain, squarePixels, square with { Heading = 0 });
int pad = (FogMapRaster.SourceSide - size) / 2;
for (int row = 0; row < size; row++)
    Check(source.AsSpan(4 * ((row + pad) * FogMapRaster.SourceSide + pad), 4 * size)
            .SequenceEqual(squarePixels.AsSpan(4 * row * size, 4 * size)),
        "The cached terrain changes the north-up map or its fog coverage.");

Span<Vector2> vertices = stackalloc Vector2[96], uv = stackalloc Vector2[96];
var centerOnScreen = new Vector2(221, 143);
foreach (var shape in Enum.GetValues<MinimapShape>())
{
    Vector2 lastSample = default;
    for (int frame = 0; frame <= 720; frame++)
    {
        var view = new MapView(shape, square.Radius, frame * MathF.Tau / 720);
        view.ProjectTerrain(centerOnScreen, 96, vertices, uv);
        for (int i = 0; i < view.Outline.Length; i++)
        {
            Check(uv[i].X is >= 0 and <= 1 && uv[i].Y is >= 0 and <= 1,
                $"The {shape} map samples outside the padded texture.");
            float metresPerUv = 2 * view.Radius * FogMapRaster.SourceSide / size;
            var offset = (uv[i] - new Vector2(0.5f)) * metresPerUv;
            var drawn = view.Project(offset.X, -offset.Y);
            Check(Vector2.Distance(vertices[i], centerOnScreen + new Vector2(drawn.X, drawn.Y) * 96) < 0.001f,
                $"The {shape} terrain rotation disagrees with marker projection.");
        }
        Check(frame == 0 || Vector2.Distance(uv[0], lastSample) is > 0.001f and < 0.01f,
            $"The {shape} map has a dead step or jumps between half-degree camera headings.");
        lastSample = uv[0];
    }
}
Console.WriteLine("PASS: cached fog coverage, round and square texture bounds, marker alignment and continuous half-degree rotation.");

long step = Stopwatch.Frequency / 60;
var previousPose = new MapPose(new Vector2(4000, 2000), 0, step);
var nextPose = new MapPose(new Vector2(4000.5f, 2000.25f), 0, 2 * step);
Check(Vector2.Distance(nextPose.CenterAt(previousPose, 2 * step + step / 2), new(4000.25f, 2000.125f)) < 0.001f,
    "A render frame between game steps did not interpolate the character's position.");
Check(nextPose.CenterAt(previousPose, 4 * step) == nextPose.Center &&
      (nextPose with { Center = new(9000, 1500) }).CenterAt(previousPose, 2 * step) == new Vector2(9000, 1500),
    "A delayed frame overshot the player, or the camera interpolated across a teleport.");
foreach (var shape in Enum.GetValues<MinimapShape>())
foreach (float heading in new[] { 0, MathF.PI / 4 })
{
    var view = new MapView(shape, 40, heading);
    var origin = new Vector2(4000, 2000);
    var wanted = origin + new Vector2(10, -10);
    Check(view.CoveredCenter(wanted, origin) == wanted, "At minimum zoom a running player outran the cached terrain.");
    foreach (var offset in new[] { wanted - origin, view.CoveredCenter(origin + new Vector2(1000, -1000), origin) - origin })
    {
        view.ProjectTerrain(centerOnScreen, 96, vertices, uv, offset);
        for (int i = 0; i < view.Outline.Length; i++)
        {
            Check(uv[i].X is >= 0 and <= 1 && uv[i].Y is >= 0 and <= 1, "Moving the map sampled beyond its cache.");
            var mapMetres = (uv[i] - new Vector2(0.5f)) * (2 * view.Radius * FogMapRaster.SourceSide / size);
            var projected = view.Project(mapMetres.X - offset.X, -mapMetres.Y - offset.Y);
            Check(Vector2.Distance(vertices[i], centerOnScreen + 96 * new Vector2(projected.X, projected.Y)) < 0.001f,
                "A marker moved out of alignment with the scrolling terrain.");
        }
    }
}
Console.WriteLine("PASS: interpolated movement, rotation at minimum zoom, cache bounds and fixed marker alignment.");
Check(!MapAnnotations.OnMap(square, 1600, 0, out var arrow, clamp: true) && MathF.Abs(arrow.Y + 0.86f) < 0.001,
    "Off-map arrows do not clamp to the correct rotated edge.");
var smaller = new MapView(MinimapShape.Square, 192, 0).Project(96, 0);
Check(MathF.Abs(smaller.X - 0.5f) < 0.001, "Zoom does not scale map projections.");

var defaults = new MinimapSettings();
var topRight = MapLayout.Fit(defaults, 2560, 1440, 1, true);
var followsHud = new MinimapSettings { Size = 350 };
var fullHud = MapLayout.Fit(followsHud, 2560, 1440, 1, true);
var reducedHud = MapLayout.Fit(followsHud, 2560, 1440, 0.8f, true);
Check(followsHud.FollowKilnHudScale && reducedHud.Side == 280 &&
      reducedHud.MarkerSize(20, 1) == fullHud.MarkerSize(20, 1) * 0.8f &&
      reducedHud.LabelSize(1) == fullHud.LabelSize(1) * 0.8f,
    "The default minimap settings no longer follow Kiln's HUD scale.");
followsHud.FollowKilnHudScale = false;
var independentHud = MapLayout.Fit(followsHud, 2560, 1440, 0.8f, true);
Check(independentHud == fullHud && independentHud == MapLayout.Fit(followsHud, 2560, 1440, 1.25f, true) &&
      independentHud.MarkerSize(20, 1.45f) == fullHud.MarkerSize(20, 1.45f) &&
      independentHud.LabelSize(1.5f) == fullHud.LabelSize(1.5f),
    "Independent sizing changed the minimap layout, markers, or labels with Kiln's HUD scale.");
followsHud.Size = 250;
const float displayScale4k = 1.5f;
var independent4k = MapLayout.Fit(followsHud, 3840, 2160, displayScale4k * 0.8f, true, displayScale4k);
Check(independent4k.Side == 375 && independent4k.Scale == displayScale4k &&
      independent4k == MapLayout.Fit(followsHud, 3840, 2160, displayScale4k * 1.25f, true, displayScale4k),
    "Independent sizing at 4K discarded display scaling or picked up Kiln's size setting.");
followsHud.FollowKilnHudScale = true;
Check(independent4k == MapLayout.Fit(followsHud, 3840, 2160, displayScale4k, true, displayScale4k),
    "Independent sizing should match the minimap's footprint at 100% Kiln HUD scale.");
Console.WriteLine("PASS: independent sizing preserves display DPI and strips Kiln's HUD size multiplier.");
Check(topRight.Top > 118 && Math.Abs(topRight.Left + topRight.Side + 22 - 2560) < 0.01,
    "The default minimap crosses the measured quest tracker area or loses its right inset.");
foreach (var corner in Enum.GetValues<MinimapCorner>())
{
    var layout = MapLayout.Fit(new() { Corner = corner, Size = 480, HorizontalInset = 500, VerticalInset = 500 },
        800, 450, 2, true);
    Check(layout.Left >= 0 && layout.Top >= 0 && layout.Left + layout.Side <= 800 &&
        layout.Top + layout.Side * (1 + 52 / 384f) + 4 <= 450.001f,
        $"Configured {corner} layout puts pixels outside the viewport.");
}
Check(MapAnnotations.For(0x3a761350, true).Sprite == 21 &&
      MapAnnotations.For(0xc52e92e5, false).Sprite == 33, "Custom pin and quest art are mapped incorrectly.");

var smith = new SurvivorMarker(3100.25f, 2800.1f, 101, Guid.Empty);
var hunter = new SurvivorMarker(3101.0f, 2800.0f, 102, Guid.Empty);
SurvivorMarker[] survivors = [hunter, smith];
Check(MapAnnotations.FindSurvivor(0, 3100, 2800, survivors) == smith,
    "The native placeholder did not select the nearest survivor's dialogue name.");
Check(MapAnnotations.FindSurvivor(0, 4000, 2800, survivors) is null &&
      MapAnnotations.FindSurvivor(0xa447cba3, 3100, 2800, survivors) is null,
    "An unrelated or named native marker was classified as a survivor.");
Check(MapAnnotations.FindSurvivor(0, 3100, 2800, [smith, smith with { DialogueName = 102 }]) is { DialogueName: 0 },
    "An ambiguous native marker acquired an arbitrary survivor's name.");
var unknownMarker = MapAnnotations.For(0, false);
Check(MapAnnotations.UnknownMarkerLabel(0, unknownMarker, "Marker 00000000") == "Point of interest" &&
      MapAnnotations.UnknownMarkerLabel(0, unknownMarker, "Native landmark") == "Native landmark",
    "Native marker fallback labels are not readable.");
Console.WriteLine("PASS: survivor matching and NPC names, ambiguous positions, and native marker fallback labels.");

var npcOptions = new MinimapSettings();
var npcLayout = new MapLayout(0, 0, 220);
const int survivorSprite = MapAnnotations.SurvivorSprite;
var npcMarker = new Annotation(0, 0, new(survivorSprite, "Survivor", ""), "Survivor", null);
var genericMarker = new Annotation(0, 0, unknownMarker, "Landmark", null);
float defaultNpcSize = npcOptions.SizeOfMarker(npcMarker, npcLayout);
float normalMarkerSize = npcOptions.SizeOfMarker(genericMarker, npcLayout);
Check(npcOptions.ShowsMarker(survivorSprite) && defaultNpcSize < normalMarkerSize,
    "Survivors must be shown by default with a smaller icon.");
npcOptions.NpcIconScalePercent = 150;
Check(npcOptions.SizeOfMarker(npcMarker, npcLayout) > defaultNpcSize &&
      npcOptions.SizeOfMarker(genericMarker, npcLayout) == normalMarkerSize,
    "Changing the NPC scale affected another marker or failed to resize the survivor.");
npcOptions.ShowNpcs = false;
Check(!npcOptions.ShowsMarker(survivorSprite) && npcOptions.ShowsMarker(11),
    "The NPC toggle hid a landmark or left an NPC visible.");
npcOptions.ShowNpcs = true;
npcOptions.ShowLandmarks = false;
Check(npcOptions.ShowsMarker(survivorSprite) && !npcOptions.ShowsMarker(11),
    "The landmark toggle also hid NPCs.");
Console.WriteLine("PASS: default survivor size and independent NPC icon scale and visibility.");
Console.WriteLine("PASS: square, camera heading, off-map arrow, zoom, all four anchors, quest tracker clearance and pin styling.");

foreach (var shape in Enum.GetValues<MinimapShape>())
{
    var small = MapLayout.Fit(new() { Shape = shape, Size = 220 }, 2560, 1440, 1, true);
    var large = MapLayout.Fit(new() { Shape = shape, Size = 310 }, 2560, 1440, 1, true);
    float smallFont = EnvironmentPlateLayout.PreferredTextSize(small.Side);
    float largeFont = EnvironmentPlateLayout.PreferredTextSize(large.Side);
    var smallPlate = EnvironmentPlateLayout.Fit(small.Side, 7 * smallFont, true);
    var largePlate = EnvironmentPlateLayout.Fit(large.Side, 7 * largeFont, true);
    Check(smallPlate.TextSize > 18 && largePlate.TextSize > smallPlate.TextSize * 1.4f &&
        largePlate.WeatherRadius > smallPlate.WeatherRadius * 1.4f,
        $"The {shape} readout is too small or stops scaling with the minimap.");

    const float longLabelWidth = 500;
    var fitted = EnvironmentPlateLayout.Fit(large.Side, longLabelWidth, true);
    float left = fitted.WeatherOffset - fitted.WeatherRadius;
    float right = fitted.TextOffset + longLabelWidth * (fitted.TextSize / largeFont) / 2;
    Check(MathF.Abs(left + right) < 0.01f && right - left <= large.Side * 0.82f + 0.01f,
        $"The {shape} readout is not centered inside the frame's bevels.");
    Check(EnvironmentPlateLayout.Fit(large.Side, largeFont * 4, false).TextOffset == 0,
        "The clock should be centered when the weather is hidden.");
}
Console.WriteLine("PASS: time, weather and icon scale with both map shapes and fit the frame.");

Check(defaults.MarkerScale == 1 && defaults.TextScale == 1 && defaults.LabelScale == 1,
    "Existing configurations should keep their 100% scales.");
foreach (var shape in Enum.GetValues<MinimapShape>())
{
    var box = new MapLayout(20, 30, 275);
    var scaled = new MinimapSettings { Shape = shape, MarkerScalePercent = 175, TextScalePercent = 150, LabelScalePercent = 125 };
    float marker = box.MarkerSize(23, scaled.MarkerScale);
    float font = box.LabelSize(scaled.LabelScale);
    Check(MathF.Abs(marker - 40.25f) < 0.001f && MathF.Abs(font - 15) < 0.001f,
        "The marker and label controls are not independent.");
    float plate = EnvironmentPlateLayout.PlateHeight(box.Side, scaled.TextScale);
    float targetText = EnvironmentPlateLayout.PreferredTextSize(box.Side, scaled.TextScale);
    Check(MathF.Abs(plate / EnvironmentPlateLayout.PlateHeight(box.Side, 1) - 1.5f) < 0.001f &&
          MathF.Abs(targetText / EnvironmentPlateLayout.PreferredTextSize(box.Side) - 1.5f) < 0.001f,
        "The time and weather controls do not scale the panel and text together.");
    var fitted = EnvironmentPlateLayout.Fit(box.Side, targetText * 16, true, scaled.TextScale);
    Check(fitted.TextSize < targetText && fitted.TextSize > 0 && fitted.WeatherRadius * 2 < plate,
        "Long weather text must fit the enlarged plate.");

    var rim = new System.Numerics.Vector2(0.82f, 0.8f);
    var markerCenter = box.MarkerCenter(rim, marker, shape);
    var toCenter = markerCenter - new System.Numerics.Vector2(box.Left + box.Side / 2, box.Top + box.Side / 2);
    float occupied = shape == MinimapShape.Round ? toCenter.Length() + marker * MathF.Sqrt(2) / 2
        : MathF.Max(MathF.Abs(toCenter.X), MathF.Abs(toCenter.Y)) + marker / 2;
    Check(occupied <= box.Side / 2, $"The enlarged {shape} marker overlaps the frame.");

    scaled.Corner = MinimapCorner.BottomRight;
    scaled.TextScalePercent = 200;
    scaled.VerticalInset = 500;
    var docked = MapLayout.Fit(scaled, 800, 450, 2, true);
    Check(docked.Top >= 0 && docked.Top + docked.Side + 4 +
        EnvironmentPlateLayout.PlateHeight(docked.Side, scaled.TextScale) <= 450.001f,
        $"The enlarged {shape} plate escapes the viewport.");
}
Console.WriteLine("PASS: independent icon, readout and label scales, including large markers and bottom anchors.");

var request = new RosterRequest(19, "Odaïn", true);
var writer = new NetWriter();
request.Encode(writer);
var reader = new NetReader(writer.WrittenSpan);
Check(RosterRequest.Decode(ref reader) == request, "The server cannot read the character and waypoint preference.");

writer.Clear();
new RosterReply(19, [new(new(1600, 2700), "Odaïn", new MapPoint(2200, 2800))],
    new MapPoint(1800, 2600), 1234, 5).Encode(writer);
reader = new NetReader(writer.WrittenSpan);
var roster = RosterReply.Decode(ref reader);
Check(roster.Sequence == 19 && roster.LocalWaypoint == new MapPoint(1800, 2600) &&
    roster.Minute == 1234 && roster.Weather == 5 && roster.Players is [{ Name: "Odaïn", Waypoint: not null }],
    "The client cannot decode the roster, environment and waypoint fields.");
writer.Clear();
writer.UInt64(1).Int16(0).Byte(0).Bool(false).Byte(17);
reader = new NetReader(writer.WrittenSpan);
try
{
    RosterReply.Decode(ref reader);
    throw new InvalidOperationException("The roster accepted more players than Enshrouded supports.");
}
catch (FormatException) { }
Check(MinimapRoster.SafeName(new string('雪', 70)).Length == 40 && MinimapRoster.SafeName("O\ndaïn") == "Odaïn",
    "Roster labels are not bounded or sanitized.");
Console.WriteLine("PASS: roster request, labels, supported player limit, private waypoint preference, positions and environment wire format.");

#if EMBERVALE_KILN_PACKAGE
Check(MinimapRoster.SelectCharacterName(" Odain\n", "Guest alias") == "Odain" &&
      MinimapRoster.SelectCharacterName("Odain", "") == "Odain" &&
      MinimapRoster.SelectCharacterName(null, "Guest alias") == "Guest alias" &&
      MinimapRoster.SelectCharacterName("\n", "") == "",
    "The packaged relay must prefer the sanitized game name and fall back when it cannot read one.");
Console.WriteLine("PASS: game-supplied character names take priority, including for a guest with no Embervale profile.");
#endif

var guest = new Player { State = PlayerState.InGame };
Check(!MinimapRoster.ReadyForMarker(guest with { State = PlayerState.Joining }, localHost: false) &&
      !MinimapRoster.ReadyForMarker(guest with { State = PlayerState.Leaving }, localHost: false),
    "Players entering or leaving the roster must have a logged-in game entity to appear.");
Check(MinimapRoster.ReadyForMarker(guest, localHost: false),
    "A logged-in guest must remain visible when Kiln cannot read readiness.");
if (typeof(Player).GetProperty("IsInGameplayKnown") is { } known &&
    typeof(Player).GetProperty("IsInGameplay") is { } ready)
{
    known.SetValue(guest, true);
    ready.SetValue(guest, false);
    Check(!MinimapRoster.ReadyForMarker(guest, localHost: false),
        "A logged-in guest still loading should have no minimap marker.");
    Check(MinimapRoster.ReadyForMarker(guest, localHost: true),
        "The hosted world's local player must remain visible to guests.");
    ready.SetValue(guest, true);
    Check(MinimapRoster.ReadyForMarker(guest, localHost: false),
        "The guest's marker must appear once the game reports readiness.");
    Console.WriteLine("PASS: roster hides a known loading guest, includes a ready guest or local host, and falls back for unknown state.");
}
else
{
    Console.WriteLine("PASS: the roster uses its logged-in fallback on older Kiln.");
}

var chestOptions = new MinimapSettings();
Check(chestOptions.ShowsChest(ChestKind.Gold) && chestOptions.ShowsChest(ChestKind.Silver) &&
      chestOptions.ShowsChest(ChestKind.Wood) && chestOptions.ChestRange == 100,
    "Each world loot chest type must default to on at 100 m.");
chestOptions.ShowGoldChests = false;
Check(!chestOptions.ShowsChest(ChestKind.Gold) && chestOptions.ShowsChest(ChestKind.Silver) &&
      chestOptions.ShowsChest(ChestKind.Wood) && chestOptions.ChestRange == 100,
    "Turning off gold chests affected another type.");
chestOptions.ShowSilverChests = false;
Check(!chestOptions.ShowsChest(ChestKind.Silver) && chestOptions.ShowsChest(ChestKind.Wood),
    "Turning off silver chests affected wooden chests.");
chestOptions.ShowWoodenChests = false;
Check(!chestOptions.ShowsChest(ChestKind.Wood) && chestOptions.ChestRange == 0 && chestOptions.ShowsMarker(21),
    "Turning off all chest types must suspend status polling and leave custom chest pins enabled.");
chestOptions.ShowGoldChests = true;
chestOptions.WorldLootChestRangeMetres = int.MaxValue;
Check(chestOptions.ChestRange == WorldLootChest.MaximumRange, "Out-of-bounds chest range was not clamped.");

var catalogPath = Path.Combine(output, "chest-catalog.json");
File.WriteAllText(catalogPath, """
    {"cats":[{"id":"chest-gold"},"chest-silver",{"id":"chest-wood"},{"id":"pearl-clam"},{"id":"storage"}],
     "points":[[0,4002,2006,150,null],[1,4002,2006,158,"Silver Chest"],[2,4004,2008,151,"Wooden Chest"],
               [3,4002,2006,148,"Pearl Clam"],[4,4002,2006,153,"Base Chest"],[2,null,2006,150,"Bad row"]]}
    """);
var catalog = new MapAnnotations(catalogPath);
var chestRows = catalog.NearbyChests(sampleCenter, 100).ToArray();
Check(chestRows.Select(row => row.Label).SequenceEqual(["Gold Chest", "Silver Chest", "Wooden Chest"]),
    "The catalog did not isolate the three world loot chest types.");
var gold = chestRows[0].Chest!.Value;
Check(chestRows[0].ElevationFrom(147) == 3 &&
      Annotation.ElevationDirection(gold.Height - 147d) == 1 &&
      Annotation.ElevationDirection(gold.Height - 153d) == -1 &&
      Annotation.ElevationDirection(gold.Height - 147.01d) == 0 &&
      Annotation.ElevationDirection(gold.Height - 152.99d) == 0,
    "The elevation arrows must point the right way and appear at exactly three metres.");
Check(Annotation.ElevationLabel(gold.Height - 137.75d) == "12 m above" &&
      Annotation.ElevationLabel(gold.Height - 161.5d) == "12 m below" &&
      Annotation.ElevationLabel(gold.Height - 148.75d) == "1 m above" &&
      Annotation.ElevationLabel(gold.Height - 150.25d) == "Same height",
    "Held elevation labels must show signed, rounded metres, including differences under the arrow threshold.");
Console.WriteLine("PASS: chest elevation direction, 3 m arrow boundary, and rounded height labels.");
Array.Clear(fog);
Check(!MapAnnotations.ShowChest(gold, sampleCenter, 100, window), "A world loot chest revealed unexplored terrain.");
fog[Texel(centerX, centerY)] = 255;
Check(MapAnnotations.ShowChest(gold, sampleCenter + new Vector2(60, 80), 100, window) &&
      !MapAnnotations.ShowChest(gold, sampleCenter + new Vector2(60, 81), 100, window) &&
      !MapAnnotations.ShowChest(gold, sampleCenter, 0, window),
    "Chest visibility did not honor the horizontal 100 m boundary and toggle.");
Check(WorldLootChest.FromTemplate("LootChest_Random_Gold_Level10") == ChestKind.Gold &&
      WorldLootChest.FromTemplate("StorageChest_Wood") == 0 &&
      WorldLootChest.FromTemplate("LootChest_Random_Shell") == 0, "Relay chest classification included another container type.");

var lorePath = Path.Combine(output, "lore-catalog.json");
const string loreFixture = """
    {"build":1321983,"cats":[{"id":"lore"}],
     "points":[[0,4002,2006,150,"Same title"],[0,4002,2006,153,"Same title"],[0,4002,2006,156,"Plaque"],
               [0,4002,2006,null,"No height"]]}
    """;
File.WriteAllText(lorePath, loreFixture);
Stream OpenLoreFlags(string _) => new MemoryStream(System.Text.Encoding.ASCII.GetBytes(
    "40020\t20060\t1500\t123\t1\n40020\t20060\t1530\t456\t0\n"));
var lore = new MapAnnotations(lorePath, OpenLoreFlags);
var collectedLore = new HashSet<LoreProgressKey> { new(123, 1) };
Check(!new MinimapSettings().ShowsMarker(MapAnnotations.LoreSprite) &&
      new MinimapSettings { ShowLore = true, ShowLandmarks = false }.ShowsMarker(MapAnnotations.LoreSprite),
    "Show lore must be opt-in and independent of the landmark setting.");
var loreVisible = lore.NearbyLore(sampleCenter, 100, window, collectedLore).ToArray();
Check(loreVisible.Length == 4 && loreVisible.Count(row => row.LoreCollected) == 1 &&
      loreVisible.Single(row => row.LoreCollected).Lore == new LoreProgressKey(123, 1) &&
      loreVisible.Single(row => row.Label == "Plaque").Lore.Id == 0,
    "Only the exact collected entry should dim, even at the same horizontal coordinates or with the same title.");
Check(loreVisible[0].ElevationFrom(153) == -3 &&
      loreVisible[1].ElevationFrom(150) == 3 &&
      loreVisible.Single(row => row.Label == "Plaque").ElevationFrom(144) == 12 &&
      loreVisible.Single(row => row.Label == "No height").ElevationFrom(150) is null &&
      loreVisible[0].ElevationFrom(null) is null,
    "Lore elevation must use each placement's height independently of its journal match and skip missing heights.");
Check(!lore.NearbyLore(sampleCenter, 100, window with { Texels = new byte[fog.Length] }, collectedLore).Any(),
    "Lore markers must stay hidden under exploration fog.");
File.WriteAllText(lorePath, loreFixture.Replace("1321983", "1321984", StringComparison.Ordinal));
var staleLore = new MapAnnotations(lorePath, OpenLoreFlags);
Check(staleLore.LoreKeys.Length == 0 &&
      staleLore.NearbyLore(sampleCenter, 100, window, collectedLore).Count(row => !row.LoreCollected) == 4,
    "Lore from a newer map cache must remain visible without using an older progress mapping.");
Console.WriteLine("PASS: lore toggle defaults, exploration fog, exact placement, dimming, elevation and build fallback.");

var trace = new LoreProgressTrace();
var explicitRequirement = new LoreProgressKey(123, 1);
var defaultRequirement = new LoreProgressKey(123, 0);
LoreProgressKey[] traceRequirements = [explicitRequirement, defaultRequirement];
var traceCollected = new HashSet<LoreProgressKey>();
Check(trace.Observe(traceRequirements, traceCollected) is
    ({ Requested: 1, Collected: 0, Added: 0, Removed: 0 }, { Requested: 1, Collected: 0, Added: 0, Removed: 0 }, true),
    "The first readable lore snapshot should report a baseline even if nothing was collected.");
traceCollected.Add(explicitRequirement);
Check(trace.Observe(traceRequirements, traceCollected) is ({ Collected: 1, Added: 1 }, { Collected: 0, Added: 0 }, false),
    "A collected explicit-player result should increment only the explicit-player scope.");
Check(trace.Observe(traceRequirements, traceCollected) is null, "An unchanged snapshot should stay quiet.");
traceCollected.Clear();
traceCollected.Add(defaultRequirement);
Check(trace.Observe(traceRequirements, traceCollected) is
    ({ Collected: 0, Added: 0, Removed: 1 }, { Collected: 1, Added: 1, Removed: 0 }, false),
    "A scope change with the same overall count and ID should still be logged.");
trace.Reset();
Check(trace.Observe(traceRequirements, traceCollected) is (_, { Collected: 1, Added: 0 }, true),
    "A new client session should get its own baseline without reporting prior progress as newly collected.");
Console.WriteLine("PASS: client journal traces report scope-specific baselines and changes.");

var canvasSettings = new MinimapSettings { Shape = MinimapShape.Square };
Check(!canvasSettings.UseKilnCanvasForOverworld, "Kiln Canvas should default off even on a square north-up map.");
canvasSettings.UseKilnCanvas = true;
Check(canvasSettings.UseKilnCanvasForOverworld, "Enabling Kiln Canvas should apply on a square north-up map.");
canvasSettings.Shape = MinimapShape.Round;
Check(canvasSettings.UseKilnCanvasForOverworld, "Enabling Kiln Canvas should also apply on a round north-up map.");
canvasSettings.UseKilnCanvas = false;
Check(!canvasSettings.UseKilnCanvasForOverworld, "Round maps should use Embervale when Kiln Canvas is disabled.");
canvasSettings.UseKilnCanvas = true;
canvasSettings.Shape = MinimapShape.Square;
canvasSettings.Orientation = MinimapOrientation.CameraUp;
Check(!canvasSettings.UseKilnCanvasForOverworld, "Camera-up maps should use Embervale's renderer.");
var canvasBox = new MapLayout(200, 120, 400, 2);
Check(CanvasLayout.InGameUnits(canvasBox, new(3840, 2160), null) == new MapLayout(100, 60, 200, 2) &&
      CanvasLayout.InGameUnits(canvasBox, new(2560, 1080), new(1920, 1080)) == new MapLayout(-120, 120, 400, 2),
    "Canvas placement should scale with the HUD canvas and compensate for a centered inset.");
var roundFrame = new MapLayout(100, 60, 200, 2);
var roundClip = CanvasLayout.FitFrame(roundFrame, 225, MinimapShape.Round);
Check(roundClip is { } fittedRound &&
      MathF.Abs(fittedRound.Clip.Left + fittedRound.Clip.Side * 0.5f - 200) < 0.001f &&
      MathF.Abs(fittedRound.Clip.Top + fittedRound.Clip.Side * 0.5f - 160) < 0.001f &&
      MathF.Abs(fittedRound.Clip.Side - 192) < 0.001f &&
      MathF.Abs(fittedRound.Radius / fittedRound.Clip.Side - 225f / roundFrame.Side) < 0.001f &&
      CanvasLayout.FitFrame(roundFrame, 225, MinimapShape.Square) == (roundFrame, 225f) &&
      CanvasLayout.FitFrame(roundFrame with { Side = 140 }, 225, MinimapShape.Round) is null,
    "The round rim inset must preserve the projection and use the Embervale renderer for coarse masks.");
var canvasConfig = Path.Combine(output, "canvas-settings.json");
File.WriteAllText(canvasConfig, "{\n  // Keep the previous diagnostic preference.\n  \"renderingTest\": \"KilnCanvas\", \"shape\": \"Square\"\n}");
var canvasPreferences = new MinimapPreferences(canvasConfig);
canvasPreferences.Poll(0);
Check(canvasPreferences.Value.UseKilnCanvasForOverworld, "The Kiln Canvas diagnostic choice should migrate as enabled.");
Check(canvasPreferences.TrySet("useKilnCanvas", false, out _), "The migrated canvas setting should be editable.");
var reloadedCanvas = new MinimapPreferences(canvasConfig);
reloadedCanvas.Poll(0);
Check(!reloadedCanvas.Value.UseKilnCanvas && File.ReadAllText(canvasConfig).Contains("// Keep the previous diagnostic preference."),
    "An explicit choice should override the old diagnostic choice while preserving the config comment.");
File.WriteAllText(canvasConfig, "{\"renderingTest\": 2}");
reloadedCanvas.Poll(2000);
Check(reloadedCanvas.Value.UseKilnCanvas, "The numeric diagnostic choice for Kiln Canvas should also carry forward.");
File.WriteAllText(canvasConfig, "{\"renderingTest\": \"Embervale\"}");
reloadedCanvas.Poll(4000);
Check(!reloadedCanvas.Value.UseKilnCanvas, "The Embervale diagnostic choice should keep Kiln Canvas off.");
Console.WriteLine("PASS: Kiln Canvas eligibility, layout, dev.2 migration and persistent override.");

Check(!new MinimapSettings().UseVanillaIcons, "Vanilla icons should be off by default.");
var iconSettingsPath = Path.Combine(output, "vanilla-icon-settings.json");
var iconSettings = new MinimapPreferences(iconSettingsPath);
Check(iconSettings.TrySet("useVanillaIcons", true, out _), "The vanilla icon option should save.");
var reloadedIcons = new MinimapPreferences(iconSettingsPath);
reloadedIcons.Poll(0);
Check(reloadedIcons.Value.UseVanillaIcons, "The vanilla icon preference should survive a reload.");
var testSpire = new Annotation(0, 0, MapAnnotations.For(0xa17072be, false), "Spire", null, NativeType: 0xa17072be);
Check(VanillaMapIcons.For(testSpire) == "mapmarker_tower" &&
      VanillaMapIcons.For(testSpire with { NativeType = 0x98b2d65d }) == "mapmarker_tower_locked" &&
      VanillaMapIcons.For(testSpire with { NativeType = 0 }) is null &&
      VanillaMapIcons.For(testSpire with { Chest = gold }) == "icon_chest-gold" &&
      VanillaMapIcons.For(loreVisible[0]) == "journal_lorePageFound",
    "Vanilla icon selection should preserve marker identity and fall back for unmapped types.");
Console.WriteLine("PASS: vanilla icon preference and per-marker texture selection.");

var waypointPosition = new MapPoint(4002, 2006);
var shrineTarget = new Annotation(4003, 2006, MapAnnotations.For(0x7b4c9e16, false), "Flame Shrine", null,
    NativeVisibility: MapGameMarkerVisibility.Visible, NativeType: 0x7b4c9e16);
var fishingPin = new Annotation(4002, 2006, MapAnnotations.For(0xfe2fd02d, true), "Fishing pin", new Color(165, 179, 230),
    NativeType: 0xfe2fd02d, IsPersonalPin: true);
Check(MapAnnotations.TrackedMarker(waypointPosition, [shrineTarget]) == shrineTarget &&
      MapAnnotations.TrackedMarker(waypointPosition, [fishingPin]) is { IsPersonalPin: true } pinTarget &&
      pinTarget.Tint == fishingPin.Tint && VanillaMapIcons.For(pinTarget) == "icon_fish" &&
      MapAnnotations.TrackedMarker(waypointPosition, [shrineTarget, fishingPin]) is null &&
      MapAnnotations.TrackedMarker(waypointPosition, [shrineTarget with { X = 4005 }]) is null &&
      MapAnnotations.TrackedMarker(waypointPosition, [shrineTarget with { NativeVisibility = MapGameMarkerVisibility.Hint }]) is null,
    "A waypoint should borrow only a single visible landmark or personal pin, with its icon and colour intact.");
Console.WriteLine("PASS: tracked waypoint icon and personal pin matching, with generic fallback for ambiguous or unmatched targets.");

var featurePath = Path.Combine(output, "extra-markers.json");
File.WriteAllText(featurePath, """
    {"cats":["updraft","jump-pad","grapple","fossil","pearl-clam","fishing","dragon-brazier","puzzle","secret-door"],
     "points":[[0,4002,2006,150,null],[1,4007,2006,150,null],[2,4008,2006,150,null],[2,4152,2006,150,null],
        [3,4003,2006,143,null],[4,4004,2006,154,null],[5,4005,2006,150,null],[6,4006,2006,150,null],
        [7,4009,2006,150,null],[8,4010,2006,150,null]]}
    """);
var featureCatalog = new MapAnnotations(featurePath);
var featureFog = window with { Texels = Enumerable.Repeat(byte.MaxValue, fog.Length).ToArray() };
var featureSettings = new MinimapSettings();
var defaultFeatures = featureCatalog.NearbyFeatures(sampleCenter, 200, featureFog, featureSettings).ToArray();
Check(defaultFeatures.Length == 7 && defaultFeatures.Count(m => m.Feature == MapFeature.Grapple) == 1 &&
      defaultFeatures.Any(m => m.Feature == MapFeature.FishingSpot && VanillaMapIcons.For(m) == "icon_fish") &&
      !featureCatalog.NearbyFeatures(sampleCenter, 200, featureFog with { Texels = new byte[fog.Length] }, featureSettings).Any(),
    "Nearby traversal and explored terrain should bound the catalog, with puzzles and secret doors off by default.");
featureSettings.ShowPuzzles = true;
featureSettings.ShowPearlClams = false;
var filteredFeatures = featureCatalog.NearbyFeatures(sampleCenter, 200, featureFog, featureSettings).ToArray();
Check(filteredFeatures.Any(m => m.Feature == MapFeature.Puzzle) &&
      !filteredFeatures.Any(m => m.Feature is MapFeature.PearlClam or MapFeature.SecretDoor),
    "New category filters should operate independently.");
Console.WriteLine("PASS: nine new marker categories, independent filters, explored-fog and nearby traversal limits.");
var fossil = defaultFeatures.Single(m => m.Feature == MapFeature.Fossil);
var pearlClam = defaultFeatures.Single(m => m.Feature == MapFeature.PearlClam);
Check(fossil.ElevationFrom(150) == -7 && pearlClam.ElevationFrom(150) == 4 &&
      fossil.ElevationFrom(null) is null && defaultFeatures.Single(m => m.Feature == MapFeature.FishingSpot).ElevationFrom(150) is null,
    "Collectible height indicators should use pickup elevation and leave other feature markers unchanged.");
Console.WriteLine("PASS: fossils and pearl clams preserve their catalog elevation.");

var chestRequest = new ChestStatusRequest(23, 100);
writer.Clear();
chestRequest.Encode(writer);
reader = new NetReader(writer.WrittenSpan);
Check(ChestStatusRequest.Decode(ref reader) == chestRequest, "The chest request did not preserve the configured range.");
writer.Clear();
new ChestStatusReply(23, [gold with { Height = 150.04f, Point = new(4002.03f, 2005.96f) }]).Encode(writer);
reader = new NetReader(writer.WrittenSpan);
var chestStatus = ChestStatusReply.Decode(ref reader);
Check(chestStatus.Sequence == 23 && MapAnnotations.IsLooted(gold, chestStatus.Looted) &&
      !MapAnnotations.IsLooted(gold with { Height = 158 }, chestStatus.Looted) &&
      !MapAnnotations.IsLooted(chestRows[1].Chest!.Value, chestStatus.Looted),
    "Loot-state matching dimmed a different chest or did not tolerate catalog rounding.");
writer.Clear();
new ChestStatusReply(24, []).Encode(writer);
reader = new NetReader(writer.WrittenSpan);
Check(!MapAnnotations.IsLooted(gold, ChestStatusReply.Decode(ref reader).Looted),
    "The chest stayed dim after its looted status cleared.");
writer.Clear();
writer.UInt64(25).UInt16(WorldLootChest.MaximumRange + 1);
reader = new NetReader(writer.WrittenSpan);
try
{
    ChestStatusRequest.Decode(ref reader);
    throw new InvalidOperationException("The relay accepted an oversized chest range.");
}
catch (FormatException) { }
writer.Clear();
writer.UInt64(25).Byte(ChestStatusReply.MaxRows + 1);
reader = new NetReader(writer.WrittenSpan);
try
{
    ChestStatusReply.Decode(ref reader);
    throw new InvalidOperationException("The client accepted an oversized chest response.");
}
catch (FormatException) { }
Console.WriteLine("PASS: world chest catalog, default toggle, range, fog, loot-state round trip, and emptied/respawn display rules.");

writer.Clear();
new QuestMarkerReply(27, new() { [0xb9803e6a] = QuestMarkerKind.Main, [0xa08b4ed2] = QuestMarkerKind.Side,
    [0x1e202ad0] = QuestMarkerKind.Shared }).Encode(writer);
reader = new NetReader(writer.WrittenSpan);
var questMarkers = QuestMarkerReply.Decode(ref reader);
Check(questMarkers.Sequence == 27 && questMarkers.Markers[0xb9803e6a] == QuestMarkerKind.Main &&
      questMarkers.Markers[0xa08b4ed2] == QuestMarkerKind.Side && questMarkers.Markers[0x1e202ad0] == QuestMarkerKind.Shared,
    "The quest relay did not preserve marker IDs and categories.");
var questIcon = MapAnnotations.For(0xc52e92e5, custom: false);
var templeIcon = MapAnnotations.For(0xb824ea45, custom: false);
var villageIcon = MapAnnotations.For(0xb5d01766, custom: false);
Check(MapAnnotations.QuestPresentation(questIcon, MapGameMarkerVisibility.Completed, QuestMarkerKind.Main) is null &&
      MapAnnotations.QuestPresentation(templeIcon, MapGameMarkerVisibility.Completed, QuestMarkerKind.Main) == QuestMarkerKind.None &&
      MapAnnotations.QuestPresentation(questIcon, MapGameMarkerVisibility.Visible, QuestMarkerKind.Side) == QuestMarkerKind.Side &&
      MapAnnotations.QuestPresentation(questIcon, MapGameMarkerVisibility.Hint, QuestMarkerKind.None) == QuestMarkerKind.None &&
      MapAnnotations.QuestPresentation(villageIcon, MapGameMarkerVisibility.Visible, QuestMarkerKind.Main) == QuestMarkerKind.None &&
      !new Annotation(5137.9f, 4146.8f, villageIcon, "Pikemead's Reach", null, Quest: QuestMarkerKind.Main).IsQuest,
    "Only native objectives may draw a quest icon and its off-screen arrow. A journal reference must keep the landmark's icon.");
var unexplored = new FogWindow(0, 0, 1, 1, [0]);
var temple = new Annotation(500, 500, templeIcon, "Hidden Temple", null, NativeVisibility: MapGameMarkerVisibility.Visible);
Check(templeIcon.Category == "dungeon" && temple.ShowWithFog(unexplored, showQuestObjectives: false) &&
      !(temple with { NativeVisibility = MapGameMarkerVisibility.Hint }).ShowWithFog(unexplored, showQuestObjectives: false),
    "An officially visible temple must show as a dungeon without exposing unexplored hints.");
var rootMarker = new Annotation(505, 500, MapAnnotations.For(MapAnnotations.ShroudSiteType, false), "Shroud Root", null,
    NativeVisibility: MapGameMarkerVisibility.Completed, NativeType: MapAnnotations.ShroudSiteType);
Check(rootMarker.IsCompletedShroudSite && (rootMarker with { Label = "Elixir Well" }).IsCompletedShroudSite &&
      rootMarker.ShowWithFog(unexplored, showQuestObjectives: false) &&
      !(rootMarker with { NativeVisibility = MapGameMarkerVisibility.Visible }).IsCompletedShroudSite &&
      !(temple with { NativeVisibility = MapGameMarkerVisibility.Completed }).IsCompletedShroudSite,
    "Only roots and wells marked completed by the game should show a completion checkmark.");
Console.WriteLine("PASS: Shroud Root and Elixir Well checkmarks use the main map's completion state.");

const uint elixirWellRootLoca = 0x1e73cf6b;
var wellRoot = rootMarker with { NativeType = 0, Symbol = MapAnnotations.ForGameMarker(0, elixirWellRootLoca) };
var unrelatedLabel = wellRoot with { Symbol = MapAnnotations.ForGameMarker(0, 0xc305e981) };
Check(wellRoot.Symbol.Sprite == rootMarker.Symbol.Sprite && wellRoot.Symbol.Name == "Shroud Root" &&
      VanillaMapIcons.For(wellRoot) == "mapmarker_well_plant" && wellRoot.IsCompletedShroudSite &&
      !(wellRoot with { NativeVisibility = MapGameMarkerVisibility.Visible }).IsCompletedShroudSite &&
      unrelatedLabel.Symbol.Sprite == 11 && VanillaMapIcons.For(unrelatedLabel) is null && !unrelatedLabel.IsCompletedShroudSite &&
      MapAnnotations.ForGameMarker(0xb824ea45, elixirWellRootLoca) == templeIcon,
    "Only the label-only Elixir Well root should inherit Shroud Root art and completion styling.");
Console.WriteLine("PASS: the label-only Elixir Well root uses root artwork in both icon styles.");

var earlierObjective = new JournalStep(0, 11, 0, 0, 201, KnowledgeQuery.IsSet(101), KnowledgeQuery.IsSet(102), 0, 0);
var finalStep = earlierObjective with { Index = 1, EntryId = 12, MapMarkerTag = 0, Done = KnowledgeQuery.IsSet(103) };
var mainQuest = new JournalQuest(0, 1, 0, default, default, true, false, false, 0, [earlierObjective, finalStep], 0, [], []);
var sideQuest = mainQuest with { EntryId = 2, IsMain = false,
    Steps = [earlierObjective with { Done = KnowledgeQuery.IsSet(104) }] };
var beforeComplete = QuestMarkers.Collect([mainQuest, sideQuest], _ => false, q => q.Id == 101);
var afterComplete = QuestMarkers.Collect([mainQuest, sideQuest], _ => false, q => q.Id is 101 or 103);
var afterBoth = QuestMarkers.Collect([mainQuest, sideQuest], _ => false, q => q.Id is 101 or 103 or 104);
Check(beforeComplete.GetValueOrDefault(201u) == QuestMarkerKind.Shared &&
      afterComplete.GetValueOrDefault(201u) == QuestMarkerKind.Side && afterBoth.Count == 0,
    "A completed quest must stop promoting its older marker before rewards, while another active quest may share the site.");
Console.WriteLine("PASS: completed quest icons retire and visible dungeon markers remain readable.");
var questColors = new MinimapSettings { MainQuestColor = "#12ab45", SideQuestColor = "not a color" };
Check(questColors.QuestColor(QuestMarkerKind.Main) == new Color(18, 171, 69) &&
      questColors.QuestColor(QuestMarkerKind.Side) == new MinimapSettings().QuestColor(QuestMarkerKind.Side) &&
      questColors.QuestColor(QuestMarkerKind.Shared) is null,
    "Quest colors did not honor the selected color, invalid-value fallback, or shared objective.");
var arrows = new MinimapSettings { MarkerScalePercent = 65, OffMapArrowScalePercent = 135, ShowQuestOffMapArrows = false };
Check(!arrows.QuestArrows && arrows.PlayerArrows && arrows.WaypointArrows &&
      arrows.MarkerScale == 0.65f && arrows.OffMapArrowScale == 1.35f,
    "Off-screen arrow settings should be independent of marker scale and one another.");
arrows.ShowOffMapArrows = false;
Check(!arrows.QuestArrows && !arrows.PlayerArrows && !arrows.WaypointArrows,
    "The off-screen arrow master switch did not hide every supported arrow group.");

Check(Path.GetFullPath(Config.Directory) == Path.Combine(fixtureKiln, "config"), "Config checks must use the fixture directory.");
Directory.CreateDirectory(Config.Directory);
var oldConfig = Path.Combine(Config.Directory, "chest-upgrade-client.json");
File.WriteAllText(oldConfig, """
    {
      // Use an older profile's settings.
      "showWorldLootChests": false,
      "worldLootChestRangeMetres": 150,
      "showNpcs": false,
    }
    """);
ChestConfigUpgrade.Apply(oldConfig);
var migrated = Config.Register<MinimapSettings>(ConfigKind.Client, "chest-upgrade");
var togglePaths = migrated.Schema()["entries"]!.AsArray()
    .Where(row => row!["type"]!.GetValue<string>() == "bool").Select(row => row!["path"]!.GetValue<string>()).ToArray();
Check(new[] { "showGoldChests", "showSilverChests", "showWoodenChests" }.All(togglePaths.Contains) &&
      !togglePaths.Contains("showWorldLootChests") && !File.ReadAllText(oldConfig).Contains("showWorldLootChests"),
    "Kiln did not expose only the separate chest switches.");
Check(migrated.Value.ChestRange == 0 && migrated.Value.WorldLootChestRangeMetres == 150 && !migrated.Value.ShowNpcs,
    "The migration did not preserve the previous combined off setting and unrelated preferences.");
Check(migrated.TrySet("showSilverChests", true, out _), "Kiln could not save an individual chest switch.");
Check(migrated.TrySet("mainQuestColor", "#13579B", out _) && migrated.TrySet("sideQuestColor", "#E7C123", out _),
    "Kiln could not save the configured quest colors.");
Check(migrated.TrySet("localWaypointColor", "#F59FFF", out _) && migrated.TrySet("teamWaypointColor", "#3C9756", out _) &&
      migrated.TrySet("showWaypointOffMapArrows", false, out _) && migrated.TrySet("offMapArrowScalePercent", 145, out _),
    "Kiln could not save the waypoint colors or arrow controls.");
ChestConfigUpgrade.Apply(oldConfig);
migrated.Reload();
Check(!migrated.Value.ShowGoldChests && migrated.Value.ShowSilverChests && !migrated.Value.ShowWoodenChests &&
      migrated.Value.ChestRange == 150, "A separate chest choice did not survive saving and reloading.");
Check(migrated.Value.QuestColor(QuestMarkerKind.Main) == new Color(19, 87, 155) &&
      migrated.Value.QuestColor(QuestMarkerKind.Side) == new Color(231, 193, 35),
    "The configured quest colors did not survive saving and reloading.");
Check(migrated.Value.WaypointColor(true) == new Color(245, 159, 255) &&
      migrated.Value.WaypointColor(false) == new Color(60, 151, 86) &&
      !migrated.Value.WaypointArrows && migrated.Value.PlayerArrows && migrated.Value.OffMapArrowScale == 1.45f,
    "The waypoint colors or independent arrow controls did not survive saving and reloading.");
Console.WriteLine("PASS: quest marker categories on the relay, configurable colors, and saved color reload.");

var mixedConfig = Path.Combine(Config.Directory, "chest-upgrade-mixed-client.json");
File.WriteAllText(mixedConfig, """{"ShowWorldLootChests": "on", "ShowGoldChests": false}""");
ChestConfigUpgrade.Apply(mixedConfig);
var mixed = Config.Register<MinimapSettings>(ConfigKind.Client, "chest-upgrade-mixed");
Check(!mixed.Value.ShowGoldChests && mixed.Value.ShowSilverChests && mixed.Value.ShowWoodenChests,
    "The migration overwrote a new toggle or lost a legacy boolean string.");
Console.WriteLine("PASS: independent Kiln chest toggles, upgrade from the combined switch, and saved settings reload.");

var groupedPath = Path.Combine(fixtureKiln, "grouped-client.json");
var oldSettings = """
    {
      // Keep my HUD preferences.
      "shape": "Square",
      "size": 350,
      "showNpcs": false,
      "mainQuestColor": "#A331DF",
      "futureOption": { "keep": true },
    }
    """;
File.WriteAllText(groupedPath, oldSettings);
var grouped = new MinimapPreferences(groupedPath);
grouped.Poll(1000);
Check(grouped.Value.Shape == MinimapShape.Square && grouped.Value.Size == 350 && !grouped.Value.ShowNpcs &&
      grouped.Value.MainQuestColor == "#A331DF" && grouped.Value.FollowKilnHudScale,
    "An existing profile lost preferences or failed to default to following Kiln's HUD scale.");
Check(grouped.TrySet("size", 354, out _) && grouped.TrySet("sideQuestColor", "#5600BE", out _) &&
      grouped.TrySet("followKilnHudScale", false, out _),
    "The grouped page could not change an existing value and add a missing one.");
string editedSettings = File.ReadAllText(groupedPath);
Check(editedSettings.Contains("// Keep my HUD preferences.") && editedSettings.Contains("\"futureOption\": { \"keep\": true }") &&
      editedSettings.Contains("\"mainQuestColor\": \"#A331DF\""),
    "Editing through grouped settings changed existing comments or unrelated configuration.");
var reopened = new MinimapPreferences(groupedPath);
reopened.Poll(1000);
Check(reopened.Value.Size == 354 && reopened.Value.SideQuestColor == "#5600BE" && !reopened.Value.ShowNpcs &&
      !reopened.Value.FollowKilnHudScale &&
      !reopened.TrySet("size", 9999, out _) && File.ReadAllText(groupedPath) == editedSettings,
    "A grouped settings edit did not persist or range validation wrote an invalid value.");
Check(!reopened.TryApply([new("size", 400), new("markerScalePercent", 999)], out _, out _) &&
      File.ReadAllText(groupedPath) == editedSettings && reopened.Value.Size == 354,
    "A failed settings batch saved only part of its changes.");
Check(reopened.TryApply([new("size", 220), new("shape", MinimapShape.Round)], out var undoSettings, out _) &&
      reopened.Value.Size == 220 && reopened.Value.Shape == MinimapShape.Round &&
      reopened.TryApply(undoSettings, out _, out _) && reopened.Value.Size == 354 &&
      reopened.Value.Shape == MinimapShape.Square && reopened.Value.SideQuestColor == "#5600BE",
    "A reset and undo did not restore the original values.");
const string invalidPreferences = """{"size":""";
File.WriteAllText(groupedPath, invalidPreferences);
reopened.Poll(3000);
Check(reopened.Error is not null && reopened.Value.Size == 354 && !reopened.TrySet("size", 400, out _) &&
      File.ReadAllText(groupedPath) == invalidPreferences, "Invalid JSON caused the saved file or last good settings to be overwritten.");
Console.WriteLine("PASS: grouped settings reuse existing JSONC, preserve other settings, and reject an invalid file.");

var discoveryPath = Path.Combine(fixtureKiln, "discovery-client.json");
File.WriteAllText(discoveryPath, "{\"size\":310}");
var discovery = new MinimapPreferences(discoveryPath);
discovery.Poll(0);
Check(discovery.Value.DiscoveryRange == 100, "Existing settings must default to the game's normal discovery range.");
Check(discovery.TryApply([new("discoveryRangePercent", 150)], out var discoveryUndo, out _) &&
      !discovery.TrySet("discoveryRangePercent", 205, out _), "Discovery Range must save valid values and reject out-of-range edits.");
var discoveryReload = new MinimapPreferences(discoveryPath);
discoveryReload.Poll(0);
Check(discoveryReload.Value.DiscoveryRange == 150 && discoveryReload.Value.Size == 310 &&
      discoveryReload.TryApply(discoveryUndo, out _, out _) && discoveryReload.Value.DiscoveryRange == 100,
    "Discovery Range must survive reloading and restore the default through Undo without changing the minimap size.");
Console.WriteLine("PASS: Discovery Range defaults to normal, persists, and can be undone without changing other settings.");

var markerOptionsPath = Path.Combine(fixtureKiln, "marker-options-client.json");
File.WriteAllText(markerOptionsPath, "{\"markerScalePercent\":125}");
var markerOptions = new MinimapPreferences(markerOptionsPath);
markerOptions.Poll(0);
var markerOptionsLayout = new MapLayout(0, 0, 220);
var scaleLore = genericMarker with { Symbol = new(MapAnnotations.LoreSprite, "Lore", "lore") };
var scaleGold = genericMarker with { Chest = corridorChest };
var scaleSilver = genericMarker with { Chest = walledChest };
float regularSize = markerOptions.Value.SizeOfMarker(genericMarker, markerOptionsLayout);
Check(MathF.Abs(markerOptions.Value.SizeOfMarker(genericMarker with { Feature = MapFeature.SecretDoor }, markerOptionsLayout) -
                regularSize * (11f / 18f)) < 0.001f &&
      markerOptions.Value.SizeOfMarker(genericMarker with { Feature = MapFeature.Puzzle }, markerOptionsLayout) == regularSize,
    "Secret doors should use a compact size without changing other map features.");
Check(markerOptions.Value.CollectedLoreAlpha == 115 && markerOptions.Value.LootedChestBrightness == 158 &&
      markerOptions.Value.SizeOfMarker(scaleLore, markerOptionsLayout) == regularSize &&
      markerOptions.Value.SizeOfMarker(scaleGold, markerOptionsLayout) == regularSize,
    "Existing profiles must keep their original marker scales and default dimming.");
Check(markerOptions.TrySet("collectedLoreDimmingPercent", 100, out _) &&
      markerOptions.Value.CollectedLoreAlpha == 0 && markerOptions.Value.LootedChestBrightness == 158 &&
      markerOptions.TrySet("lootedChestDimmingPercent", 0, out _) &&
      markerOptions.TrySet("loreIconScalePercent", 150, out _) &&
      markerOptions.TrySet("chestIconScalePercent", 80, out _) &&
      !markerOptions.TrySet("lootedChestDimmingPercent", 101, out _) &&
      !markerOptions.TrySet("loreIconScalePercent", 49, out _),
    "Lore and chest controls must be independent and reject invalid values.");
var markerOptionsReload = new MinimapPreferences(markerOptionsPath);
markerOptionsReload.Poll(0);
var savedMarkerOptions = markerOptionsReload.Value;
Check(savedMarkerOptions.CollectedLoreAlpha == 0 && savedMarkerOptions.LootedChestBrightness == 255 &&
      MathF.Abs(savedMarkerOptions.SizeOfMarker(scaleLore, markerOptionsLayout) - regularSize * 1.5f) < 0.001f &&
      MathF.Abs(savedMarkerOptions.SizeOfMarker(scaleGold, markerOptionsLayout) - regularSize * 0.8f) < 0.001f &&
      savedMarkerOptions.SizeOfMarker(genericMarker, markerOptionsLayout) == regularSize,
    "Marker controls must persist and affect only the selected marker category.");
Console.WriteLine("PASS: independent lore and chest dimming and icon scales persist.");

Check(markerOptionsReload.TrySet("goldChestIconScalePercent", 150, out _) &&
      markerOptionsReload.TrySet("nightSanctumIconScalePercent", 50, out _) &&
      markerOptionsReload.TrySet("fossilIconScalePercent", 150, out _) &&
      markerOptionsReload.TrySet("localPlayerIconScalePercent", 150, out _) &&
      markerOptionsReload.TrySet("teamPlayerIconScalePercent", 50, out _) &&
      markerOptionsReload.TrySet("mainQuestIconScalePercent", 150, out _) &&
      !markerOptionsReload.TrySet("fossilIconScalePercent", 205, out _),
    "The new category sizes must be available to the full preference validation path.");
var categoryPrefs = new MinimapPreferences(markerOptionsPath);
categoryPrefs.Poll(0);
var scales = categoryPrefs.Value;
var sanctumMarker = genericMarker with { Symbol = MapAnnotations.For(0x6df85109, false) };
var vaultMarker = genericMarker with { Symbol = MapAnnotations.For(0x549e3dba, false) };
var mainMarker = genericMarker with { Symbol = questIcon, Quest = QuestMarkerKind.Main };
Check(MathF.Abs(scales.SizeOfMarker(scaleGold, markerOptionsLayout) - regularSize * 1.2f) < 0.001f &&
      MathF.Abs(scales.SizeOfMarker(scaleSilver, markerOptionsLayout) - regularSize * 0.8f) < 0.001f &&
      scales.SizeOfMarker(sanctumMarker, markerOptionsLayout) == regularSize * 0.5f &&
      scales.SizeOfMarker(vaultMarker, markerOptionsLayout) == regularSize &&
      scales.SizeOfMarker(genericMarker with { Feature = MapFeature.Fossil }, markerOptionsLayout) == regularSize * 1.5f &&
      scales.SizeOfPlayer(markerOptionsLayout, local: true) == 30 &&
      scales.SizeOfPlayer(markerOptionsLayout, local: false, offMap: true) == 10 &&
      scales.SizeOfMarker(mainMarker, markerOptionsLayout, offMap: true) == 34.5f &&
      scales.SizeOfWaypoint(markerOptionsLayout, local: true, offMap: true, tracked: mainMarker) == 30,
    "Category scales must apply to their on-map, tracked, and edge icons without mixing shared sprites or chest tiers.");
Console.WriteLine("PASS: category scales persist and cover independent markers, tracked icons and off-screen arrows.");

var animalPath = Path.Combine(fixtureKiln, "animal-markers-client.json");
var animalOptions = new MinimapPreferences(animalPath);
animalOptions.Poll(0);
Check(animalOptions.Value.AnimalMarkers == AnimalMarkerKind.None &&
      !animalOptions.Value.ShowsMarker(MapAnnotations.PetSprite) &&
      !animalOptions.Value.ShowsMarker(MapAnnotations.TameableAnimalSprite),
    "Both animal categories should start disabled.");
Check(animalOptions.TrySet("showPets", true, out _) &&
      animalOptions.Value.AnimalMarkers == AnimalMarkerKind.Pet &&
      animalOptions.TrySet("showTameableAnimals", true, out _) &&
      animalOptions.TrySet("petIconScalePercent", 50, out _) &&
      animalOptions.TrySet("tameableAnimalIconScalePercent", 150, out _),
    "Both animal categories and their individual sizes should be editable.");
var reopenedAnimals = new MinimapPreferences(animalPath);
reopenedAnimals.Poll(0);
var pets = genericMarker with { Symbol = new(MapAnnotations.PetSprite, "Pet", "") };
var tameable = genericMarker with { Symbol = new(MapAnnotations.TameableAnimalSprite, "Tameable Animal", "") };
float animalBaseSize = reopenedAnimals.Value.SizeOfMarker(genericMarker, markerOptionsLayout);
Check(reopenedAnimals.Value.AnimalMarkers == (AnimalMarkerKind.Pet | AnimalMarkerKind.Tameable) &&
      reopenedAnimals.Value.SizeOfMarker(pets, markerOptionsLayout) == animalBaseSize * 0.5f &&
      reopenedAnimals.Value.SizeOfMarker(tameable, markerOptionsLayout) == animalBaseSize * 1.5f,
    "Animal marker preferences should survive reload and scale separately.");
var animalRequest = new AnimalMarkerRequest(44, reopenedAnimals.Value.AnimalMarkers);
writer.Clear();
animalRequest.Encode(writer);
reader = new NetReader(writer.WrittenSpan);
Check(AnimalMarkerRequest.Decode(ref reader) == animalRequest, "Animal requests should preserve both selected categories.");
AnimalMarker[] animalRows =
[
    new(new(4010, 2000), "Captain Whiskers", AnimalMarkerKind.Pet),
    new(new(4014, 2007), "Wild Goat", AnimalMarkerKind.Tameable)
];
writer.Clear();
new AnimalMarkerReply(44, animalRows).Encode(writer);
reader = new NetReader(writer.WrittenSpan);
var animalReply = AnimalMarkerReply.Decode(ref reader);
Check(animalReply.Sequence == 44 && animalReply.Markers.SequenceEqual(animalRows),
    "The relay should preserve live positions, names and marker categories.");
Console.WriteLine("PASS: animal markers default off, save separate scales, and round-trip through the relay.");
var speciesSettings = reopenedAnimals.Value;
Check(speciesSettings.UseSpeciesIcons && speciesSettings.SpeciesMask == 0x7fe,
    "Existing preferences should enable all ten species without changing animal category preferences.");
string[] templates = ["Animal_Wildlife_Cat_02_striped_AG2", "Animal_Wildlife_Dog_03_dark_AG2",
    "Animal_Wildlife_T1_Goat_AG2", "Animal_Wildlife_T2_Bunny_AG2", "Animal_Wildlife_T2_Catdeer_AG2",
    "Animal_Wildlife_T5_Yak_AG2", "Animal_Wildlife_T4_Bird_Desert_AG2", "Animal_Wildlife_T6_Capybara_AG2",
    "Enemy_Animal_Wildlife_T4_Transformer_Sanddigger", "Panda"];
for (int i = 0; i < templates.Length; i++)
{
    var species = (AnimalSpecies)(i + 1);
    Check(AnimalMarker.Identify(templates[i]) == species, $"Wrong animal atlas tile for {templates[i]}.");
    var field = "showSpecies" + species;
    Check(reopenedAnimals.TrySet(field, false, out _) &&
          reopenedAnimals.Value.SpeciesMask == (0x7fe & ~(1 << (int)species)) &&
          reopenedAnimals.TrySet(field, true, out _), $"Filter failed for {species}.");
}
Check(reopenedAnimals.TrySet("showSpeciesCat", false, out _) &&
      reopenedAnimals.TrySet("useSpeciesIcons", false, out _), "Generic icons should be selectable.");
var restoredAnimals = new MinimapPreferences(animalPath);
restoredAnimals.Poll(0);
ushort filterMask = restoredAnimals.Value.SpeciesMask;
Check(!restoredAnimals.Value.UseSpeciesIcons && !AnimalMarker.Enabled(filterMask, AnimalSpecies.Cat) &&
      AnimalMarker.Enabled(filterMask, AnimalSpecies.Catdeer) && AnimalMarker.Enabled(filterMask, AnimalMarker.Identify("Piglet")),
    "Species filtering must persist independently of artwork and preserve generic fallbacks.");
writer.Clear();
var speciesRequest = new SpeciesRequest(animalRequest, filterMask);
speciesRequest.Encode(writer);
reader = new NetReader(writer.WrittenSpan);
Check(SpeciesRequest.Decode(ref reader) == speciesRequest, "The species request lost the filters.");
var identified = animalRows.Select((m, i) => m with { Species = i == 0 ? AnimalSpecies.Cat : AnimalSpecies.Goat }).ToArray();
writer.Clear();
new SpeciesReply(new(45, identified)).Encode(writer);
reader = new NetReader(writer.WrittenSpan);
Check(SpeciesReply.Decode(ref reader).Reply.Markers.SequenceEqual(identified), "The species reply lost marker identity.");
writer.Clear();
new AnimalMarkerReply(45, identified).Encode(writer);
reader = new NetReader(writer.WrittenSpan);
Check(AnimalMarkerReply.Decode(ref reader).Markers.SequenceEqual(animalRows), "Legacy animal replies should stay generic.");
Console.WriteLine("PASS: all ten species, persisted filters, generic fallback and both animal protocols.");

var sharingPath = Path.Combine(fixtureKiln, "exploration-sharing-client.json");
var sharingPrefs = new MinimapPreferences(sharingPath);
sharingPrefs.Poll(0);
Check(!sharingPrefs.Value.ShareExploration && sharingPrefs.TrySet("shareExploration", true, out _),
    "Sharing must default to off and permit explicit opt-in.");
var reopenedSharing = new MinimapPreferences(sharingPath);
reopenedSharing.Poll(0);
Check(reopenedSharing.Value.ShareExploration, "The exploration opt-in did not survive a preference reload.");

var offer = new ExplorationOffer(41, true, new ExplorationDisc(200, 300, 24));
writer.Clear();
offer.Encode(writer);
reader = new NetReader(writer.WrittenSpan);
Check(ExplorationOffer.Decode(ref reader) == offer, "The exploration opt-in or area failed its wire round trip.");
writer.Clear();
new ExplorationOffer(41, false, offer.Area).Encode(writer);
reader = new NetReader(writer.WrittenSpan);
try
{
    ExplorationOffer.Decode(ref reader);
    Check(false, "An opted-out peer may not submit an area.");
}
catch (FormatException) { }
writer.Clear();
new ExplorationUpdate(41, new ExplorationDisc(200, 300, 513)).Encode(writer);
reader = new NetReader(writer.WrittenSpan);
try
{
    ExplorationUpdate.Decode(ref reader);
    Check(false, "An out-of-bounds exploration radius was accepted.");
}
catch (FormatException) { }
var testArea = offer.Area!.Value;
Check(testArea.Near(testArea.Center) &&
      !testArea.Near(new WorldPosition(testArea.Center.X + 97, 0, testArea.Center.Z)),
    "The relay must reject areas outside the sender's position window.");

var explorationGrid = new MapFogGrid(1, 8, 10240, 1280, 1280, 128);
byte[] explorationBytes = Enumerable.Repeat((byte)255, 17 * 17).ToArray();
explorationBytes[8 * 17 + 12] = 0; // A dark texel 32 m east caps the send radius at 24 m.
var explorationSample = (MapFogMask)Activator.CreateInstance(typeof(MapFogMask),
    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
    null, [explorationGrid, 192, 292, 17, 17, explorationBytes], null)!;
byte[] explorationSeen = new byte[1280 * 1280];
Check(ExplorationFog.MatchesGrid(explorationSample.Grid) &&
      ExplorationFog.NewArea(explorationSample, 200, 300, explorationSeen) == testArea &&
      ExplorationFog.AlreadyExplored(explorationSample, testArea),
    "A share must fit the explored area with an allowance for its soft edge.");
ExplorationFog.Remember(testArea, explorationSeen, received: true);
Check(ExplorationFog.NewArea(explorationSample, 200, 300, explorationSeen) is null,
    "Terrain received from a teammate must not trigger another share.");
Console.WriteLine("PASS: exploration opt-in defaults and persists, payloads and player bounds are checked, and received fog cannot trigger a repeat.");

if (args.Length >= 3)
{
    var extracted = new MapAnnotations(args[2], path => File.OpenRead(Path.Combine(AppContext.BaseDirectory, path)));
    using var doc = JsonDocument.Parse(File.ReadAllBytes(args[2]));
    var categories = doc.RootElement.GetProperty("cats");
    var points = doc.RootElement.GetProperty("points");
    foreach (var kind in new[] { ChestKind.Gold, ChestKind.Silver, ChestKind.Wood })
    {
        int index = Enumerable.Range(0, categories.GetArrayLength()).Single(i =>
            WorldLootChest.FromCategory(categories[i].ValueKind == JsonValueKind.Object
                ? categories[i].GetProperty("id").GetString() : categories[i].GetString()) == kind);
        var sample = points.EnumerateArray().First(point => point[0].GetInt32() == index);
        Check(extracted.NearbyChests(new(sample[1].GetSingle(), sample[2].GetSingle()), 1)
            .Any(row => row.Chest?.Kind == kind), $"The extracted Kiln catalog did not load the sampled {kind} chest.");
    }
    Console.WriteLine("PASS: all three chest types loaded from the installed Kiln game-art catalog.");
    string catalogBuild = doc.RootElement.GetProperty("build").ToString();
    if (actualHalls is not null && catalogBuild is "1321983" or "1326332")
    {
        var hallMatches = new Dictionary<byte, int>();
        foreach (var marker in extracted.NearbyChests(new(1350, 9070), 1800))
        {
            if (marker.Chest is not { } chest ||
                actualHalls.FindPlayerFloor(new(chest.Point.X, chest.Point.Z), chest.Height) is not { } floor)
                continue;
            var exploration = new HollowHallView(actualHalls, floor, ImmutableHashSet<HallCell>.Empty).Explore();
            if (exploration.ShowsChest(chest))
                hallMatches[floor.Hall] = hallMatches.GetValueOrDefault(floor.Hall) + 1;
        }
        Check(hallMatches.Count == 6, "Expected catalog chests that become visible on each Hall's floor.");
        Console.WriteLine($"PASS: {hallMatches.Values.Sum()} catalog chests aligned with explored floors across all six Hollow Halls.");

        int loreCategory = Enumerable.Range(0, categories.GetArrayLength()).Single(i =>
            (categories[i].ValueKind == JsonValueKind.Object ? categories[i].GetProperty("id").GetString() :
                categories[i].GetString()) == "lore");
        int visibleLore = 0, dimmedLore = 0;
        var journal = new HashSet<LoreProgressKey>();
        foreach (var row in points.EnumerateArray())
        {
            if (row[0].GetInt32() != loreCategory || row[3].ValueKind != JsonValueKind.Number ||
                !row[3].TryGetSingle(out float height)) continue;
            var position = new Vector2(row[1].GetSingle(), row[2].GetSingle());
            if (actualHalls.FindPlayerFloor(position, height) is not { } floor) continue;
            var exploration = new HollowHallView(actualHalls, floor, ImmutableHashSet<HallCell>.Empty).Explore();
            var marker = extracted.NearbyLore(position, 1, null, journal, exploration)
                .FirstOrDefault(marker => marker.X == position.X && marker.Z == position.Y);
            if (marker.Symbol.Sprite != MapAnnotations.LoreSprite) continue;
            visibleLore++;
            if (marker.Lore.Id == 0) continue;
            journal.Add(marker.Lore);
            if (extracted.NearbyLore(position, 1, null, journal, exploration)
                .Any(collected => collected.Lore == marker.Lore && collected.LoreCollected)) dimmedLore++;
            journal.Clear();
        }
        Check(visibleLore > 0 && dimmedLore > 0, "No installed lore placements could be displayed and dimmed in a Hollow Hall.");
        Console.WriteLine($"PASS: {visibleLore} installed lore placements matched explored Hall floors and {dimmedLore} dimmed with journal progress.");

        var plaqueRoom = new Vector2(1193.5f, 8915.5f);
        var plaqueFloor = actualHalls.FindPlayerFloor(plaqueRoom, 266)
            ?? throw new InvalidOperationException("The Springlands plaque room floor is missing.");
        var exploredRoom = new HollowHallView(actualHalls, plaqueFloor, ImmutableHashSet<HallCell>.Empty).Explore();
        const string plaqueTitle = "To My Fellow Flamekeeper";
        var roomPlaque = extracted.NearbyLore(plaqueRoom, 6, null, journal, exploredRoom)
            .FirstOrDefault(marker => marker.Label == plaqueTitle);
        Check(roomPlaque.Lore.Id != 0, "An equally close ledge concealed the lore plaque in the explored Springlands room.");
        journal.Add(roomPlaque.Lore);
        Check(extracted.NearbyLore(plaqueRoom, 6, null, journal, exploredRoom)
                .Any(marker => marker.Label == plaqueTitle && marker.LoreCollected),
            "The Springlands plaque should remain visible and dim when collected.");
        Console.WriteLine("PASS: To My Fellow Flamekeeper is visible and dims from its explored room floor.");
    }
    if (catalogBuild is "1321983" or "1326332")
    {
        using var flags = File.OpenText(Path.Combine(AppContext.BaseDirectory, "art", "lore-flags-1321983.tsv"));
        int rows = 0;
        while (flags.ReadLine() is not null) rows++;
        Check(rows == 506 && extracted.LoreKeys.Length is > 0 and <= 506,
            "The packaged lore table did not load for its matching Kiln map-art build.");
        Console.WriteLine($"PASS: 506 placement mappings loaded for game data {catalogBuild}.");
    }
}

var flat = new ushort[atlasSide * atlasSide];
Array.Fill(flat, (ushort)Math.Round(850d * ushort.MaxValue / 4096));
var neutral = WorldMapTerrain.Render(flat, []);
Check(neutral.AsSpan(0, 4).SequenceEqual(new byte[] { 140, 135, 115, 255 }),
    "Flat ground should match the brightness and gray-beige color sampled in the World map reference.");
var fine = new byte[FogMapRaster.AtlasBytes];
Array.Fill(fine, (byte)128);
fine[0] = 250;
var detailed = WorldMapTerrain.Render(flat, fine);
Check(!detailed.AsSpan(0, 3).SequenceEqual(neutral.AsSpan(0, 3)) &&
      detailed.AsSpan(40 * 4, 3).SequenceEqual(neutral.AsSpan(40 * 4, 3)),
    "Detail heights should only affect their area and adjacent shading.");
Array.Clear(fog);
var hiddenNewPalette = new byte[size * size * 4];
FogMapRaster.Draw(sampleCenter, window, detailed, hiddenNewPalette);
Check(hiddenNewPalette.AsSpan(center, 4).SequenceEqual(new byte[] { 22, 22, 22, 255 }),
    "The brighter terrain became visible through unexplored fog.");
fog[Texel(centerX, centerY)] = 128;
FogMapRaster.Draw(sampleCenter, window, detailed, hiddenNewPalette);
Check(hiddenNewPalette[center] == 81,
    "The brighter terrain did not use the game's partial fog coverage.");
Console.WriteLine("PASS: reference terrain color, fine heights, and native fog over the lighter palette.");

var icons = new[] { "chest-gold.rgba", "chest-silver.rgba", "chest-wood.rgba" }
    .Select(name => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, name))).ToArray();
Check(icons.All(icon => icon.Length == 64 * 64 * 4 && icon[3] == 0 && icon[(32 * 64 + 32) * 4 + 3] == 255),
    "Each chest should have a transparent surround and an opaque interior.");
static int PixelsWith(byte[] icon, Func<byte, byte, byte, bool> colored, byte minimumAlpha = 255) =>
    Enumerable.Range(0, 64 * 64).Count(i =>
        icon[i * 4 + 3] >= minimumAlpha && colored(icon[i * 4], icon[i * 4 + 1], icon[i * 4 + 2]));
Check(PixelsWith(icons[0], (r, g, b) => r > 210 && g > 165 && b < 160) > 350 &&
      PixelsWith(icons[1], (r, g, b) => b > r + 18 && b > 155 && g > 130) > 350 &&
      PixelsWith(icons[2], (r, g, b) => r > g + 45 && g > b + 20 && g < 150) > 350,
    "The chest sprites do not have clearly differentiated brass, silver, and wood palettes.");
Console.WriteLine("PASS: separate transparent chest sprites with distinct gold, silver, and wood palettes.");
var loreScroll = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "lore-scroll.rgba"));
Check(loreScroll.Length == 64 * 64 * 4 && loreScroll[3] == 0 && loreScroll[^1] == 0 &&
      PixelsWith(loreScroll, (r, g, b) => r > g + 55 && g > b + 12, minimumAlpha: 200) > 100,
    "The lore icon must be a transparent 64-pixel scroll with a visible copper accent.");
Console.WriteLine("PASS: transparent rolled parchment sprite and copper accent.");

if (args.Length == 4)
{
    var dll = NativeLibrary.Load(Path.GetFullPath(args[3]));
    try
    {
        Check(NativeLibrary.TryGetExport(dll, "minimap_lore_progress", out _) &&
              !ClientDetails.CollectedLore([new(123, 1)], []),
            "Client Support should provide the lore export and report unknown progress outside a game session.");
        Console.WriteLine("PASS: packaged Client Support reports unknown lore progress outside a game session.");
        string map = Directory.GetParent(Path.GetDirectoryName(Path.GetFullPath(args[2]))!)!.FullName;
        Environment.SetEnvironmentVariable("KILN_DATA_DIR", Directory.GetParent(Directory.GetParent(map)!.FullName)!.FullName);
        var vanillaAtlas = VanillaMapIcons.LoadDirectory(Path.Combine(map, "i"));
        Check(vanillaAtlas is not null && vanillaAtlas.Tiles.ContainsKey("mapmarker_flame_altar") &&
              vanillaAtlas.Tiles.ContainsKey("icon_chest-gold") && vanillaAtlas.Tiles.ContainsKey("journal_lorePageFound") &&
              vanillaAtlas.Tiles.ContainsKey("mapmarker_quest") && vanillaAtlas.Tiles.ContainsKey("mapmarker_dungeon") &&
              vanillaAtlas.Tiles.ContainsKey(VanillaMapIcons.Completed) && MapFeatures.Icons.All(vanillaAtlas.Tiles.ContainsKey) &&
              vanillaAtlas.Tiles[VanillaMapIcons.Waypoint].Original != vanillaAtlas.Tiles[VanillaMapIcons.Waypoint].ColorMask,
            "The installed Game Art cache should produce small and large landmark, quest, chest, lore and waypoint icons.");
        string incompleteArt = Path.Combine(output, "incomplete-vanilla-icons");
        Directory.CreateDirectory(incompleteArt);
        File.Copy(Path.Combine(map, "i", "g-mapmarker_flame_altar.webp"), Path.Combine(incompleteArt, "g-mapmarker_flame_altar.webp"));
        File.WriteAllText(Path.Combine(incompleteArt, "g-mapmarker_tower.webp"), "invalid image");
        var fallbackIcons = VanillaMapIcons.LoadDirectory(incompleteArt);
        Check(fallbackIcons is not null && fallbackIcons.Tiles.Count == 1 && fallbackIcons.Tiles.ContainsKey("mapmarker_flame_altar"),
            "Missing or corrupt icons should leave their slots absent for fallback without losing usable icons.");
        Console.WriteLine($"PASS: decoded {vanillaAtlas!.Tiles.Count} vanilla icons and kept the usable icon in an incomplete cache.");
        var timer = Stopwatch.StartNew();
        var atlas = GameTerrain.Load(output);
        Check(atlas is { Pixels.Length: FogMapRaster.AtlasBytes, Source: "Kiln's local base and detail height textures" } &&
              atlas.Catalog == args[2], "The production loader did not use the extracted base and native-decoded detail heights.");
        var old = ClientDetails.ReadMapTiles(Path.Combine(map, "tiles", "3"));
        Check(old is not null, "The older shaded tile fallback could not decode the actual cache.");
        var location = new Vector2(3641.4f, 1407.2f); // Longkeep in the extracted catalog.
        var comparison = new byte[size * size * 4];
        var view = new MapView(MinimapShape.Square, 225, 0);
        Array.Fill(fog, (byte)255);
        FogMapRaster.Draw(location, window, old, comparison, view);
        File.WriteAllBytes(Path.Combine(output, "longkeep-old-tiles.png"), PngImage.Encode(comparison, size, size));
        FogMapRaster.Draw(location, window, atlas!.Pixels, comparison, view);
        File.WriteAllBytes(Path.Combine(output, "longkeep-world-map-palette.png"), PngImage.Encode(comparison, size, size));
        Console.WriteLine($"PASS: production atlas loaded from installed base and detail heights in {timer.Elapsed.TotalSeconds:F2} s, including preview render.");
    }
    finally { NativeLibrary.Free(dll); }
}
