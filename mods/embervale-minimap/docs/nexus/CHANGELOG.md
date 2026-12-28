# Nexus changelog

The [project changelog](../../CHANGELOG.md) preserves the build history.

## Client 1.3.4 and dedicated relay 1.3.1

- Customize individual marker sizes in the new Icon sizes tab, including each chest tier, players, waypoints, and animals.
- Show nearby pets and tameable wildlife with optional species icons and individual filters, including Fae Deer and Redtails & Sailers. Both animal categories start off.
- See Barrier Runes and Artifacts on other explored floors in the same Hollow Hall, with height indicators. Their markers dim when a pickup is detected and brighten when it returns.
- Fixed a settings layout issue when a size control is last on the page.
- Dedicated servers need the optional 1.3.1 relay for animal markers and shared dungeon pickup status.

## Client 1.3.3 with Client Support 1.0.14

- Use Kiln Canvas now supports round north-up overworld maps. The round border covers the canvas edge without shifting markers or changing zoom.
- Collected lore dims through Kiln's local journal, including on dedicated-server joins. Client Support provides the fallback on supported builds.
- Use Vanilla Icons is optional. Embervale artwork supplies missing icons. Tracked landmarks and personal pins can use their own icons on the minimap and at its edge.
- Completed Shroud Roots and Elixir Wells show checkmarks. The root inside The Springs of the Elixir uses its Shroud Root icon.
- Separate filters cover updrafts, jump pads, grapple points, fossils, pearl clams, fishing spots, Dragon Braziers, puzzles, and secret doors. Traversal markers are nearby-only. Puzzles and secret doors start off.
- Fossils and pearl clams show height chevrons and labels, using the same height rules as lore and chests.
- Show Barrier Runes and Show Artifacts mark fixed pickups on explored Hollow Hall floors. Artifacts show names and height differences. Both options start off.
- Requires Kiln dev.33.17 or newer (Mod API 0.2.67) on Enshrouded Hotfix 9. Dedicated multiplayer can use the optional 1.3.0 relay.

## Client 1.3.2 with Client Support 1.0.13

- Enable **Layout → Use Kiln Canvas** for the game's terrain and exploration fog on a square, north-up overworld minimap. The option starts off.
- Embervale draws the frame and markers with either renderer. Round maps, camera-up maps, and Hollow Hall floor plans use Embervale's renderer.
- Tested in solo and on a dedicated-server join with Enshrouded Hotfix 9 and Kiln dev.33.9. This is a client update. Dedicated multiplayer can use the optional 1.3.0 relay.

## Client 1.3.1 with Client Support 1.0.13

- Restores Client Support on Enshrouded Hotfix 9 (1.0.2.5, Steam client 27410447). Terrain detail remains available on future builds while the character, weather and journal hooks await qualification. Includes Client Support 1.0.13. The optional 1.3.0 dedicated-server relay remains compatible.

## Client and dedicated-server relay 1.3.0

Changes since client 1.1.10 and server relay 1.1.7

### Added

- All six Hollow Halls have floor plans generated automatically from the installed game. The client caches the plans for later launches.
- The Dungeon tab adds a separate exploration range and zoom, opt-in 3D chest proximity, a teammate filter, discovered Return Beacons, and exploration saved across relogs.
- Discovered chests show from other floors within range. Nearby chests can appear over dungeon fog with the proximity setting enabled. Hold Home for their height difference.
- Opt-in overworld exploration sharing reveals new terrain for participating players. Shared discoveries stay on the character's game map and carry into other worlds.

### Improved

- Chest status comes from loaded game entities, reducing the work done on the server tick. Terrain updates allocate less memory, and the client loads settings and catalogs in the background.
- Hall terrain stays visible over nearby grates and jumps. Wall-mounted lore plaques use the explored floor beside them and collected lore dims from journal progress.

### Compatibility

- Requires Kiln dev.32.37 (Mod API 0.2.56). Tested on Enshrouded 1.0.2.4 with a dedicated server. Client Support stays at 1.0.12.
- Dedicated-server users can update the optional relay to get the full dungeon roster, teammate elevation, and shared overworld exploration.

## Client 1.1.10 with Client Support 1.0.12

- Turn on **Show lore** to find rolled parchment markers in explored terrain. On Enshrouded 1.0.2.4, the minimap reads your current journal and dims pages as you collect them.
- Set lore and chest icon sizes independently. Collected lore and looted chests have separate dimming controls. Set either to 0% for full brightness or 100% to hide those markers.
- Lore markers now show up or down arrows at a height difference of 3 m or more. Hold Home to see how far above or below you a lore page or chest is.
- **Discovery Range** adjusts how far you uncover fog as you travel, from 50% to 200%. It defaults to 100%, and areas you already explored stay revealed.
- Client update only. The optional dedicated-server relay stays at 1.1.7.

## Client 1.1.9 with Client Support 1.0.11

- Restored automatic character names and local weather on Enshrouded 1.0.2.4 (Hotfix 8).
- Kept support for the previous client build. Dedicated servers can continue using the existing relay.

## Client 1.1.8, Client Support 1.0.10, optional dedicated-server relay 1.1.7

Changes since the published classic 1.0.9 client

- The client ZIP contains the Kiln package and Client Support. The optional dedicated-server ZIP contains the separate roster relay. Both downloads require Kiln dev.32.28 or newer (Mod API 0.2.50).
- Grouped the settings into tabs and added plus and minus controls for sizes, zoom, and range. Turn off Follow Kiln HUD scale to size the minimap independently.
- Added color pickers with previews for main and side quest objectives, personal waypoints, and shared waypoints. Off-screen arrows have their own size and visibility controls.
- Quest colors apply to native objective markers. Places referenced in the journal keep their own landmark icons. Game-visible landmarks, including Hidden Temples, can appear over the fog.
- The relay prefers the game's character name when available and falls back to a generic label when it has no name.

## Client 1.1.7

- Quest colors and arrows apply to the game's quest markers. Places mentioned in the journal keep their own map icons.
- The paired dedicated-server relay is 1.1.6.

## Dedicated-server relay 1.1.6

- Stops sending older quest objectives when the journal reports the quest complete.
