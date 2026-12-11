# Embervale Minimap

Embervale Minimap adds a configurable HUD map to Enshrouded through Kiln. It renders the game's terrain and your character's existing exploration fog in a round or square Flame Altar frame. [Nexus Mods listing](https://www.nexusmods.com/enshrouded/mods/473)

| Component | Current source | Current development target |
| --- | --- | --- |
| Embervale Minimap | 1.1.10 | dev.32.28 minimum (Mod API 0.2.50). dev.32.36 recommended |
| Embervale Minimap Client Support | 1.0.12, included in the client ZIP | Installed with the client |
| Embervale Minimap Server Relay | 1.1.7 | dev.32.29 (mod API 0.2.50) |

This table describes the maintained packaged edition. The classic line is historical. See the [changelog](CHANGELOG.md) for older versions and the relevant Nexus Files entry for each published package’s requirements.

[GitHub release](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/embervale-minimap-v1.1.10) · [Client ZIP](https://github.com/sdfox945/Enshrouded-Mods/releases/download/embervale-minimap-v1.1.10/Embervale-Minimap-1.1.10-Kiln-Client.zip) · [Optional dedicated-server ZIP](https://github.com/sdfox945/Enshrouded-Mods/releases/download/embervale-minimap-v1.1.8/Embervale-Minimap-1.1.7-Kiln-Dedicated-Server.zip)

For Enshrouded 1.0.2.4, use Kiln dev.32.31 or newer for built-in game support. The client update was tested on Kiln dev.32.36. The journal reader supports Steam client build 27234833 with game data 1321983.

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
3. Open **Settings → Embervale Minimap** in Kiln's in-game menu. The settings are grouped under Layout, Markers, Multiplayer, Off-screen arrows, and Colors.

The defaults are **F6** to toggle the map, **Page Up / Page Down** to zoom, and **hold Home** for labels and chest or lore height differences. Rebind them on Kiln's **Keys** page.

In **Layout**, **Discovery Range** adjusts how far around your character the game reveals terrain on both maps. It defaults to **100%**, and the slider ranges from 50% to 200%. Terrain revealed at a wider setting stays explored in your character's save.

Turn on **Markers → Show lore** to see lore within explored terrain. On Steam client build 27234833 with map data 1321983, Client Support reads the same progress as the in-game journal and dims confirmed entries. Locations without a matching journal entry stay at full brightness. The lore feature runs on the client and requires no dedicated-server relay.

Under **Markers**, adjust **Lore icon scale** and **Chest icon scale** from 50% to 200% of the general marker size. **Collected lore dimming** and **Looted chest dimming** are independent. At 0%, markers stay at full brightness. At 100%, collected lore or looted chests are hidden. The defaults are 55% for lore and 38% for chests. Lore and chest arrows show elevation differences of 3 m or more, and holding **Home** shows the height difference in metres.

Embervale stores preferences in `kiln-fog-minimap-client.json` in the active Kiln profile's configuration directory. In a drop-in setup, that is the game's `kiln/config` directory. Import client updates into the same profile to keep your settings. The default minimap size is 220, its zoom radius is 225 m, and the horizontal chest range is 100 m (adjustable from 25 to 300 m). For every default and range, see [MinimapSettings.cs](client/MinimapSettings.cs).

The client ZIP includes a Windows x64 support DLL for detailed terrain tiles, selected character names, local weather, and journal lore progress. Client Support recognizes Steam client builds 27093864 and 27234833. Journal dimming is available on 27234833. [Packaged edition instructions](docs/KILN-EDITION.md) · [Classic edition notes](docs/CLASSIC-EDITION.md)

## Multiplayer

Hosted co-op uses the relay in the host's client. For a dedicated server, import the server relay ZIP through **Servers → your server → Mods → Add mods**, then restart. Players who want the minimap install the client ZIP. The relay is optional for joining the world and supplies player markers, shared waypoint data, quest categories, and live chest status.

Chest dimming requires the game to report an opened, empty chest while its area is loaded. Character names and quest colors use fallback presentation when the corresponding data is unavailable. Selecting and clearing a tracked quest does not expose a tracked-quest ID to Embervale, so the map colors the native objectives it can associate with the journal.

## Build and test

Build on Windows x64 using PowerShell 7, the .NET 10 SDK, the x64 MSVC tools and a Windows SDK with WIC headers and libraries. Run the scripts from an x64 Developer PowerShell.

| Input | Source |
| --- | --- |
| Kiln SDK and API NuGet packages | [Kiln dev.32.28 MDK](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.28) |
| Client and relay host assemblies | [Kiln dev.32.29 runtime](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.29) |
| Native headers | `native/core/abi` in the [Kiln dev.32.29 source](https://github.com/frostdev-ops/kiln/tree/v0.2.0-dev.32.29/native/core/abi) |

```powershell
./Build-Kiln-Edition.ps1 -KilnSdkFeed <local-nuget-feed> -KilnHostDir <dev32.29-kiln-host> -KilnNativeAbi <kiln-native-abi>
./scripts/Test.ps1 -KilnHostDir <dev32.29-kiln-host>
```

The build writes separate client and server ZIPs to `dist/kiln-1.1.10`. Add `-ClientOnly` to build the client. The installed Kiln runtimes supply the framework assemblies and game data.
Use `-ClientVersion` and `-ClientSupportVersion` with `-OutputDirectory` when building a private client with changes to both components.

The lore lookup contains only the extracted coordinates and numeric journal requirement IDs. [Extract-LoreCatalog.py](scripts/Extract-LoreCatalog.py) reproduces it from the verified game's local archive, Kiln's game-art marker cache, and the matching Kiln `tools/kfc` source.

The test script uses a synthetic atlas and writes its fixtures to `.out/`. Pass `-MapCatalog` to test a locally extracted `admin-assets/map/game/markers.json`. Adding `-ClientSupportDll` exercises terrain decoding against that local cache when both its detail tiles and shaded tiles are present. Automated tests cover fog compositing, projection, scaling, preferences, marker filtering, chest dimming, and relay serialization. They do not verify gameplay on a new Enshrouded build.

## Credits and license

Embervale Minimap is by Kelaren. Its software uses the [MIT License](LICENSE.txt). See [third-party notices](THIRD-PARTY-NOTICES.txt) for Kiln, the original minimap and its fork, and the prototype's ShroudForge and Shroudtopia attribution. Development used AI assistance. The HUD artwork and listing media were generated with AI. [Nexus publishing materials](docs/nexus/RELEASE_CHECKLIST.md)
