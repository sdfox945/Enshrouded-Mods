# Embervale Minimap

Embervale Minimap adds a configurable HUD map to Enshrouded through Kiln. It renders the game's terrain and your character's existing exploration fog in a round or square Flame Altar frame. [Nexus Mods listing](https://www.nexusmods.com/enshrouded/mods/473)

| Component | Version | Runtime |
| --- | --- | --- |
| Embervale Minimap | 1.3.4 | Kiln dev.33.17 or newer for Hotfix 9 |
| Embervale Minimap Client Support | 1.0.14, included in the client ZIP | Installed with the client |
| Embervale Minimap Server Relay | 1.3.1 | Kiln dev.32.37 (Mod API 0.2.56) |

This table describes the maintained packaged edition. The classic line is historical. See the [changelog](CHANGELOG.md) for older versions and the relevant Nexus Files entry for each published package’s requirements.

[GitHub release](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/embervale-minimap-v1.3.4) · [Client ZIP](https://github.com/sdfox945/Enshrouded-Mods/releases/download/embervale-minimap-v1.3.4/Embervale-Minimap-1.3.4-Kiln-Client.zip) · [Optional dedicated-server ZIP](https://github.com/sdfox945/Enshrouded-Mods/releases/download/embervale-minimap-v1.3.4/Embervale-Minimap-1.3.1-Kiln-Dedicated-Server.zip)

Use Kiln dev.33.17 or newer on Enshrouded Hotfix 9 (1.0.2.5, Steam client 27410447). The optional 1.3.1 relay enables animal markers and shared Hollow Hall pickup status on dedicated servers.

## Features

- Choose north-up or camera-up and set the center arrow to character or camera heading.
- Adjust position, zoom, HUD scaling, marker and label size, and the separate off-screen arrow scale.
- Show native landmarks, quest objectives, survivors, custom pins, and waypoints. Pick quest and waypoint colors with a preview.
- See gold, silver, and wooden chests in explored terrain. Empty chests dim while their live state is available. Height arrows show differences of at least 3 m.
- Show lore with rolled parchment markers in explored terrain. The client journal supplies collection progress on the supported game build.
- Optionally display the in-game time and weather. The map hides in menus.
- Show other players' character names and distances and share waypoints through the multiplayer relay.

## Install and configure

1. In Kiln, select your Enshrouded profile and import the client ZIP through **Play → Add mods**. Enable **Embervale Minimap** and **Embervale Minimap Client Support**.
2. Let **Settings → Game art** finish preparing the local cache. Start the game through Kiln.
3. Open **Settings → Embervale Minimap** in Kiln's in-game menu. The 1.3.4 development build adds **Icon sizes** for marker, arrow, and label sizes.

The defaults are **F6** to toggle the map, **Page Up / Page Down** to zoom, and **hold Home** for labels and chest or lore height differences. Rebind them on Kiln's **Keys** page.

In **Layout**, **Discovery Range** adjusts how far around your character the game reveals terrain on both maps. It defaults to **100%**, and the slider ranges from 50% to 200%. Terrain revealed at a wider setting stays explored in your character's save.

Choose **North-up**, then turn on **Layout → Use Kiln Canvas** to use the game's terrain, contours, and exploration fog on round or square overworld maps. It starts off. Camera-up maps and Hollow Hall floor plans use Embervale's renderer. Small round maps use Embervale's renderer when the frame is too narrow to cover Kiln's clip steps.

Turn on **Markers → Show lore** to see lore within explored terrain. Embervale reads collected lore through Kiln's local journal, with Client Support as a fallback on supported builds. Some entries use shared progress from the current world. Locations without a confirmed collected result stay at full brightness. The lore feature runs on the client and requires no dedicated-server relay.

**Markers → Use Vanilla Icons** uses matching artwork from Kiln's local Game Art cache. It starts off. Embervale supplies its own icons when needed. Tracked landmarks and personal pins can use their own icons, including at the minimap edge. Personal pins retain their color. New category filters cover traversal points, collectibles, Dragon Braziers, puzzles, and secret doors. Traversal markers are nearby-only, and puzzles and secret doors start off.

Under **Markers**, adjust **Lore icon scale** and **Chest icon scale** from 50% to 200% of the general marker size. **Collected lore dimming** and **Looted chest dimming** are independent. At 0%, markers stay at full brightness. At 100%, collected lore or looted chests are hidden. The defaults are 55% for lore and 38% for chests. Lore and chest arrows show elevation differences of 3 m or more, and holding **Home** shows the height difference in metres.

Embervale stores preferences in `kiln-fog-minimap-client.json` in the active Kiln profile's configuration directory. In a drop-in setup, that is the game's `kiln/config` directory. Import client updates into the same profile to keep your settings. The default minimap size is 220, its zoom radius is 225 m, and the horizontal chest range is 100 m (adjustable from 25 to 300 m). For every default and range, see [MinimapSettings.cs](client/MinimapSettings.cs).

The client ZIP includes a Windows x64 support DLL for detailed terrain tiles, selected character names, local weather, and journal lore progress. Client Support recognizes Steam client builds 27093864, 27234833, and 27410447. Journal dimming is available on 27234833 and 27410447. [Packaged edition instructions](docs/KILN-EDITION.md) · [Classic edition notes](docs/CLASSIC-EDITION.md)

### Pets and tameable animals

Under **Markers**, turn on **Show Pets** for nearby placed vanilla pets or **Show Tameable Animals** for nearby wild animals the game allows you to tame. Both settings start off. Pets appear in teal and wild tameable animals in amber. The markers display on explored overworld terrain within 85 m while the animal is loaded. Hold **Home** or turn on **Always show labels** to see their names. Size each category separately under **Icon sizes → Animals**.

**Use Species Icons** starts on. Enabling either animal category reveals individual filters for cats, dogs, goats, bunnies, Fae Deer, yaks, Flightless Redtails and Round-Billed Sailers (one shared filter), capybaras, sand diggers and pandas. All ten start selected. Turning off species artwork keeps those filters and restores the paw and animal-head icons. Unknown animals use generic markers. Species identification on dedicated servers requires relay 1.3.1 or newer. Earlier animal relays provide generic markers only. Panda support depends on the game reporting a matching animal.

The client provides the host-side logic in solo and player-hosted co-op. Dedicated servers need relay 1.3.1 or newer to send these markers. The pet filter covers vanilla pets. Livestock appear under tameable animals while still wild and eligible for taming.

### Hollow Halls

Embervale generates floor plans and Return Beacon positions for all six Hollow Halls from the active Windows game archive. Import the client ZIP into Kiln and launch normally. Look under **Settings → Embervale Minimap → Dungeon** for generation status. The first run prepares the floors in the background, and later launches reuse the local cache. A change to the game archive triggers a fresh extraction.

Turn on **Dungeon → Show Barrier Runes** to see fixed rune locations on explored floors. It starts off. Explored rune markers also show from other floors in the same Hall when within minimap range.

Turn on **Dungeon → Show Artifacts** to see fixed artifact pickups on explored floors. Nearby artifacts show from other floors in the same Hall. Height chevrons show whether the pickup is above or below you. Hold **Home** or enable **Always show labels** for the item name and height difference.

Fixed rune and artifact markers dim when the world reports the pickup entity was destroyed while a player was nearby. This is an estimate of collection. Markers brighten when the entity reappears, after about 30 minutes without a player within 200 m, or when the world restarts. The fallback approximates the [game's area reset rule](https://enshrouded.com/tr-TR/news/changelog-for-patch-1-v0701#game-world). On a dedicated server, dimming requires relay 1.3.1 or newer. Older relays still show the markers.

**Dungeon** settings include:

- **Show nearby chests on unexplored floors** is off by default. Turn it on to see enabled chest types within the **Chest proximity range** (25 m by default), including the height difference. The chest icon can appear over fog. The floor remains hidden until explored.
- **Exploration range** is 18 m by default and can be set from 8 m to 36 m. The survey follows walkable sightlines along the floor as you move.
- **Dungeon zoom radius** is 45 m by default. Page Up and Page Down adjust the current dungeon view independently of the overworld.
- **Show teammates in this dungeon only** filters the roster to the current Hall. The 1.3.0 relay provides elevation for more precise filtering and teammate height arrows. Older relays use horizontal position where only one Hall matches.
- **Show discovered Return Beacons** shows save-point markers after you explore their location.
- **Save dungeon exploration** saves explored floors on this PC and restores them for the character and floor data after relogging. The new relay and local hosts supply a character ID. When an ID is unavailable, the client uses the game-reported character name within its Kiln data directory, so identical names in the same profile can share exploration.

The existing chest rules still apply on explored floors. Discovered chests stay visible from other floors of the same Hall while in range. Hold **Home** to see the height difference.

## Multiplayer

Turn on **Settings → Embervale Minimap → Multiplayer → Share exploration** to exchange newly explored overworld terrain with other opted-in players. The setting is off by default. Shared reveals permanently uncover your character's game map and carry into other worlds. Turning sharing off stops future exchange. Hollow Hall exploration is stored locally on the client.

For a dedicated server, import the optional 1.3.1 relay ZIP through **Servers → your server → Mods → Add mods**, then restart. Players who want the minimap install the client ZIP. The relay supplies player markers, shared waypoints, quest categories, live chest status, and opt-in overworld exploration sharing. The client includes the host-side relay for player-hosted worlds. Solo installs use the client ZIP.

Chest dimming requires the game to report an opened, empty chest while its area is loaded. Character names and quest colors use fallback presentation when the corresponding data is unavailable. Selecting and clearing a tracked quest does not expose a tracked-quest ID to Embervale, so the map colors the native objectives it can associate with the journal.

## Build and test

Build on Windows x64 using PowerShell 7, the .NET 10 SDK, the x64 MSVC tools and a Windows SDK with WIC headers and libraries. Run the scripts from an x64 Developer PowerShell. The offline checks also require Python 3.11+ and the repository’s [shared test manager](../../tools/test-manager/README.md). Use `-BuildPython <python.exe>` to select an executable. The embedded Python ZIP is a separate edition resource. The development edition builder also uses Python 3.11+ and accepts the same override.

| Input | Source |
| --- | --- |
| Client SDK, API packages and runtime host assemblies | [Kiln dev.33.26](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.33.26) |
| Relay SDK and API packages | [Kiln dev.32.37](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.37) |
| Native headers | `native/core/abi` in the [Kiln dev.32.37 source](https://github.com/frostdev-ops/kiln/tree/v0.2.0-dev.32.37/native/core/abi) |
| Dungeon data tools | `tools/kfc` from the same Kiln source and the [official Python 3.14.11 Windows x64 embeddable archive](https://www.python.org/downloads/release/python-31411/) |

```powershell
./Build-Kiln-Edition.ps1 -ClientOnly -KilnSdkFeed <local-nuget-feed> -KilnHostDir <dev33.26-kiln-host> -KilnNativeAbi <kiln-native-abi> -KilnKfcTools <kiln-tools-kfc> -DungeonPythonArchive <python-embed-zip>
./scripts/Test.ps1 -KilnHostDir <dev33.26-kiln-host>
```

The build defaults to `dist/kiln-1.3.4` under this mod. Use a fresh `-OutputDirectory` for comparisons, or target the workspace's `dist/embervale-minimap` for new development packages. The scripts refuse existing archive names. Use `-ClientOnly` for the client and native companion. For both packages, omit that switch, include both SDK/API pairs in the feed and specify the relay host with `-KilnServerHostDir`.
Use `-ClientVersion` and `-ClientSupportVersion` with `-OutputDirectory` when building a private client with changes to both components.

The lore lookup contains only the extracted coordinates and numeric journal requirement IDs. [Extract-LoreCatalog.py](scripts/Extract-LoreCatalog.py) reproduces it from the verified game's local archive, Kiln's game-art marker cache, and the matching Kiln `tools/kfc` source.

The test script uses a synthetic atlas and writes its fixtures to a fresh `.out/jobs/checks-*/` directory. Pass `-MapCatalog` to test a locally extracted `admin-assets/map/game/markers.json`. Adding `-ClientSupportDll` exercises terrain decoding against that local cache when both its detail tiles and shaded tiles are present. Automated tests cover fog compositing, projection, scaling, preferences, marker filtering, chest dimming, and relay serialization. They do not verify gameplay on a new Enshrouded build.

### Offline checks and retained evidence

The checks job prints its output path. Keep its build log, result, previews and fixtures. The runner reuses verified compilation outputs under `.out/incremental/` with a separate writer lock. It selects a new cache when the toolchain, runtime references or project inputs change in ways that require a fresh slot. Failed or changed slots remain available for diagnosis.

Successful checks release the synthetic atlas and any verified, redundant dungeon-tool extractions owned by the job. Use `-KeepGenerated` to retain those copies for comparison. Offline checks use their own lock and do not acquire the shared game or server lease. Run `python -B tests/test_build_storage.py -v` on a filesystem that supports hard links to verify the storage helpers.

### Edition build evidence

The edition builder keeps its own job record and separate locked client and relay caches. Use its `-KeepGenerated` option for comparisons or later steps that need the loose files. Feed paths and package hashes, SDK, host assemblies, .NET toolchain, platform, project settings and input membership control cache reuse. The native DLL is rebuilt privately with the selected compiler and headers. Failed or interrupted cache updates remain available for diagnosis.

Successful edition jobs release only verified job-owned staging copies. For later checks, extract the exact managed `.kiln` and native DLL from the final client ZIP into a fresh private folder. The relay ZIP contains its independently versioned `.kiln`. Keep final archives referenced by approvals or recovery records. Follow the [storage standard](../../docs/standards/WORKSPACE_STORAGE_STANDARDS.md) for retention and the manager's exclusive lease and restoration protocol for actual game or server runs.

## Credits and license

Embervale Minimap is by Kelaren. Its software uses the [MIT License](LICENSE.txt). See [third-party notices](THIRD-PARTY-NOTICES.txt) for Kiln, the original minimap and its fork, and the prototype's ShroudForge and Shroudtopia attribution. Development used AI assistance. The HUD artwork and listing media were generated with AI. [Nexus publishing materials](docs/nexus/RELEASE_CHECKLIST.md)
