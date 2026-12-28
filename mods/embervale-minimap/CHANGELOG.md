# Embervale Minimap changelog

The packaged client and dedicated-server relay use separate version numbers. Entries below record project builds and include versions prepared for testing. See the [Nexus listing](https://www.nexusmods.com/enshrouded/mods/473?tab=files) for the files available there.

## 1.3.4 client with Client Support 1.0.14 and dedicated relay 1.3.1

- Customize individual marker sizes in the new Icon sizes tab, including each chest tier, players, waypoints, and animals.
- Show nearby pets and tameable wildlife with optional species icons and individual filters, including Fae Deer and Redtails & Sailers. Both animal categories start off.
- See Barrier Runes and Artifacts on other explored floors in the same Hollow Hall, with height indicators. Their markers dim when a pickup is detected and brighten when it returns.
- Fixed a settings layout issue when a size control is last on the page.
- Dedicated servers need the optional 1.3.1 relay for animal markers and shared dungeon pickup status.

## 1.3.4-dev.8 client

- Registers spacing after numeric settings controls to fix the ImGui layout warning when a stepper ends the page, including on Icon sizes.

## 1.3.4-dev.7 client and 1.3.1-dev.4 relay

- Adds ten species icons and individual filters under Markers. Known pets use teal and wild tameable animals use amber. The two animal categories still start off.
- Adds an optional species channel for filtering before the marker limit. Older animal relays and unidentified species keep the generic markers.

## 1.3.4-dev.6 client and 1.3.1-dev.3 relay

- Adds a cached server-side animal lookup when the concurrent spatial query produces no usable candidates.
- Records scan, eligibility, relay, and explored-terrain counts to help diagnose missing animal markers.

## 1.3.4-dev.5 client and 1.3.1-dev.2 relay

- Adds opt-in **Show Pets** and **Show Tameable Animals** marker filters for nearby loaded animals. Placed vanilla pets have a paw icon. Wild animals the game marks as tameable have a separate animal-head icon.
- Adds independent sizing under **Icon sizes → Animals**. Dedicated servers use the updated optional relay to provide these markers.

## 1.3.4-dev.4 client and 1.3.1-dev.1 relay

- Dims fixed Barrier Rune and Artifact markers after the world reports the pickup entity was destroyed with a player close by. On dedicated servers this uses the updated optional relay.
- Brightens those markers when the pickup entity reappears or after an estimated 30 minutes with the area unoccupied. A world restart clears the temporary collection state.

## 1.3.4-dev.3 client

- Keeps fixed Artifact markers visible from other floors after their location has been explored in the current Hollow Hall. Artifact height chevrons and labels use the pickup's elevation.

## 1.3.4-dev.2 client

- Keeps fixed Barrier Rune markers visible within minimap range when their floor has been explored in the current Hollow Hall. Height indicators show runes above or below the player.

## 1.3.4-dev.1 client

- Adds an **Icon sizes** tab with size controls for marker categories, individual chest tiers, player arrows, and waypoints. Existing size preferences carry over.

## 1.3.3 client with Client Support 1.0.14

- Extends the optional Kiln Canvas to round north-up overworld maps and fits the round clip under the frame without shifting markers.
- Uses Kiln's client journal to dim collected lore. Client Support supplies the fallback reader and loads vanilla marker artwork from Kiln's local game-art cache.
- Adds optional vanilla icons, completion checkmarks for Shroud Roots and Elixir Wells, and matching icons for tracked landmarks and personal pins.
- Adds independent filters for traversal points, fossils, pearl clams, fishing spots, Dragon Braziers, puzzles, and secret doors. Fossil and pearl clam icons show height differences.
- Adds optional fixed Barrier Rune and Artifact markers on explored Hollow Hall floors. Artifact markers show names and height differences.
- Requires Kiln dev.33.17 or newer (Mod API 0.2.67). Dedicated multiplayer can use relay 1.3.0.

## 1.3.3-dev.10 client

- Adds elevation chevrons and height labels to fossil and pearl clam markers.

## 1.3.3-dev.9 client

- Fits Kiln's round canvas under the minimap frame while preserving terrain zoom and marker alignment. Small round canvases use Embervale's renderer when the frame cannot cover Kiln's clip steps.

## 1.3.3-dev.8 client

- Reads collected lore through Kiln's local journal on the client. Keeps Client Support as a fallback where Kiln's journal service is unavailable.
- Extends **Use Kiln Canvas** to round north-up overworld maps. Requires Kiln dev.33.17 or newer.

## 1.3.3-dev.7 client

- Adds **Dungeon → Show Artifacts**, off by default. Shows fixed Hollow Hall artifact pickups on explored floors, with names and height indicators.

## 1.3.3-dev.6 client

- Adds **Dungeon → Show Barrier Runes**, off by default. Shows fixed Barrier Rune locations on explored Hollow Hall floors. Location markers stay visible after collection.

## 1.3.3-dev.5 client

- Uses the Shroud Root icon for the first Elixir Well's label-only root marker in both icon styles.

## 1.3.3-dev.4 client

- Adds dedicated Embervale icons for all nine new marker categories, including distinct traversal icons and a compact arched Secret Door. The new artwork appears when Vanilla Icons is off or a game icon is unavailable.

## 1.3.3-dev.3 client

- Reduces the size of Secret Door icons so they fit in with nearby minimap markers.

## 1.3.3-dev.2 client

- Shows completed Shroud Roots and Elixir Wells with checkmarks using the main map's completion state.
- Uses the icon of a uniquely matched tracked landmark or personal pin on the minimap and at its edge. Personal pins keep their own colour. Plain waypoints use the existing diamond and arrow.
- Adds individual minimap filters for updrafts, jump pads, grapple points, fossils, pearl clams, fishing spots, Dragon Braziers, puzzles, and secret doors. Traversal markers appear within 80 m in explored areas. Puzzles and secret doors start off.

## 1.3.3-dev.1 client

- Adds **Markers → Use Vanilla Icons**, off by default. Matching icons come from Kiln's local Game Art cache. Embervale's artwork fills in wherever a game icon is missing or unreadable. The option works with either terrain renderer.
- Client Support 1.0.14-dev.1 loads the cached marker images for the client.

## 1.3.2 client

- Adds **Layout → Use Kiln Canvas** to draw the game's terrain and exploration fog in square, north-up overworld minimaps. It defaults to off. Embervale continues to draw the frame, arrows, and markers.
- Round maps, camera-up maps, and Hollow Hall floor plans use Embervale's renderer. The client also switches to that renderer when Kiln Canvas is unavailable.
- Tested in solo and on a dedicated-server join with Enshrouded Hotfix 9 and Kiln dev.33.9. Includes Client Support 1.0.13. Dedicated multiplayer can use the optional 1.3.0 relay.

## 1.3.2-dev.3 client

- Adds **Use Kiln Canvas** as a regular Layout option for square, north-up overworld maps. Carries forward the canvas choice from dev.2 and removes the rendering comparison logs. Round maps, camera-up maps, and dungeon floors use Embervale's renderer.

## 1.3.2-dev.2 client

- Adds an off-by-default rendering comparison for the square, north-up overworld minimap. Compare the Embervale renderer with Kiln's native terrain and fog canvas using the same layout and markers. Both modes log presented-frame timings, and the canvas test falls back to Embervale if Kiln cannot submit terrain.

## 1.3.2-dev.1 client

- Logs explicit-player and default lore query counts separately, with aggregate additions and removals as the collected results change. This captures a comparison baseline for [Kiln #329](https://github.com/frostdev-ops/kiln/issues/329) while using the existing Client Support 1.0.13 reader.

## 1.3.1 client

- Restores Client Support on Enshrouded Hotfix 9 (1.0.2.5, Steam client 27410447). Terrain detail remains available on future builds while the character, weather and journal hooks await qualification. Includes Client Support 1.0.13. The optional 1.3.0 dedicated-server relay remains compatible.

## 1.3.1-dev.1 client

- Adds a checked Client Support profile for Enshrouded Hotfix 9, Steam client 27410447. The active game archive yielded the same 506 lore mappings as Hotfix 8.
- Terrain tile decoding loads on clients without qualified character, weather and journal hooks. Those optional readers still require a verified profile.
- Includes Client Support 1.0.13-dev.1. Compatible with the existing 1.3.0 dedicated-server relay.

## 1.3.0 client and dedicated-server relay

- Adds automatic floor plans for the six Hollow Halls, discovered Return Beacons, and saved dungeon exploration across relogs.
- Adds a Dungeon tab for separate zoom and exploration range, opt-in 3D chest proximity, and a toggle to hide teammates outside the current dungeon. The relay supplies teammate elevation for height arrows and more precise filtering.
- Adds opt-in overworld exploration sharing. Shared reveals carry over with the character.
- Reduces terrain rendering allocations and moves map catalog loading and configuration polling off the gameplay tick. Chest status uses loaded entities and avoids placement archive reads during relay requests.
- Uses the active game archive for local extraction. This prevents older loader backups from supplying floor data after a game update.
- Targets Kiln dev.32.37 and Mod API 0.2.56. Client Support remains 1.0.12.

## 1.3.0-dev.1 client and dedicated-server relay

- Generates Hollow Hall floor plans and Return Beacon locations from the installed Windows client. Generation runs in a background process and caches the result by the game archive and extractor revision.
- Adds a Dungeon tab with opt-in 3D chest proximity, independent zoom and exploration range, and controls for teammate filtering, Return Beacons, and saving exploration.
- Shows discovered Return Beacons and saves dungeon exploration locally across relogs.
- Adds an optional roster channel for player elevation and the recipient's own character ID. The previous roster channel still serves older clients. Client Support stays at 1.0.12.

## 1.2.1-dev.6 client

- Hollow Hall lore plaques choose the floor below them when an upper ledge is equally close. This restores the marker for **To My Fellow Flamekeeper** in its explored room and keeps journal-based dimming.

## 1.2.1-dev.5 client

- Keeps discovered Hollow Hall chest markers visible from other floors of the same hall while they are in range. Height arrows and labels show whether the chest is above or below you.
- Keeps explored terrain visible while crossing grates, standing on props or jumping over small gaps in the mapped floor.

## 1.2.1-dev.4 client

- Adds cataloged lore to explored Hollow Hall floors. Wall plaques can match the floor beside them. The Show Lore setting, journal dimming and height indicators apply in the halls.

## 1.2.1-dev.3 client

- Enlarges the local Hollow Hall reveal from roughly 4 m to up to 18 m along walkable sightlines. Walls and separate floors still limit what the map reveals.
- Brings the Hollow Hall view closer while preserving the usual zoom controls. The client computes the larger reveal on a background worker.

## 1.2.1-dev.2 client

- Switches to a closer interior minimap in the six Hollow Halls when local HAL4 floor data is installed.
- Draws floors and shows cataloged loot chests as you explore connected walkable areas during the current session. Chest type settings, range and looted dimming still apply.
- The client accepts a local floor-data file as described in the README.

## 1.2.1-dev.1 client and dedicated-server relay

- Targets official Kiln dev.32.37 and Mod API 0.2.56.
- Reads live looted-chest state from a shared snapshot of loaded entities. Chest status requests no longer read placement archives or search for a live entity per placement.
- Reads settings and parses map annotations off the gameplay tick. Reuses terrain raster buffers, avoids copying Kiln's immutable fog data, and skips redundant fog reads during raster work.
- Bounds shared exploration work per step and avoids polling multiplayer subscriptions every step. Client Support remains at 1.0.12.

## 1.2.0-dev.1 client and dedicated-server relay

- Added **Share exploration** under Multiplayer, off by default. Opted-in players share newly explored terrain. Received discoveries use the game's native fog and carry into other worlds with the character.
- Added a separate optional relay channel for shared exploration. Dedicated servers need the updated relay to enable the feature. The client includes its own host-side relay for hosted co-op.

## 1.1.10

- Added optional lore markers in explored terrain, with a rolled parchment icon. On Enshrouded 1.0.2.4, Client Support 1.0.12 reads the active character's journal and dims collected pages as you read them.
- Added separate icon scales and dimming controls for collected lore and looted chests.
- Added lore elevation arrows for differences of at least 3 m. Hold Home to see how far above or below you lore and chests are.
- Added a 50–200% Discovery Range slider for future map exploration. It defaults to 100%, and revealed terrain stays saved.
- The existing 1.1.7 dedicated-server relay remains the optional download.

## 1.1.9

- Restored automatic character names and local weather on Enshrouded 1.0.2.4 (Hotfix 8) with Client Support 1.0.11.
- Retained Client Support for the previous game build. The existing 1.1.7 dedicated-server relay is still the optional download.

## 1.1.8

- Updated the packaged client and optional relay to Kiln Mod API 0.2.50. The minimum Kiln version is dev.32.28.
- Bundled Client Support 1.0.10 with the client and prepared dedicated-server relay 1.1.7 as an optional download.
- The gameplay changes since the last Nexus version are listed in the [Nexus changelog](docs/nexus/CHANGELOG.md).

## 1.1.7

- Client quest colors and off-screen arrows use native quest markers. A journal reference to a landmark keeps its landmark icon.
- Uses dedicated-server relay 1.1.6.

## 1.1.6

- Retired completed objectives from the client and relay while keeping landmark icons.
- Let landmarks the game marks visible, including dungeons such as Hidden Temples, show over terrain fog.

## 1.1.5

- Preserved display scaling when **Follow Kiln HUD scale** is off.
- Added left padding to keep grouped settings labels clear of the clipping edge.

## 1.1.4

- Added **Follow Kiln HUD scale**, enabled by default.

## 1.1.3

- Opened grouped controls directly from Embervale's Settings page and placed steppers beside their labels.
- Carried existing profile settings forward.

## 1.1.2

- Added color pickers with previews for quest and waypoint icons and arrows.
- Added arrow visibility controls and separate arrow scaling.
- Added grouped settings and Kiln steppers.

## 1.1.1

- Added configurable colors for main and side quest objectives and their off-screen arrows, with quest categories supplied by the relay.

## 1.1.0

- Added the alternate `.kiln` package format.
- Preferred the character name exposed by the game, with fallback naming and existing roster compatibility.

## 1.0.9

- Waited for guest gameplay readiness where Kiln exposes it.

## 1.0.8

- Adjusted the terrain palette and contours toward Enshrouded's World map.
- Made gold, silver, and wooden chests easier to tell apart.

## 1.0.7

- Added arrows when chests are at least 3 m above or below the player and signed height differences while holding the label key.

## 1.0.6

- Added independent visibility switches for gold, silver, and wooden chests.

## 1.0.5

- Added world loot chests in explored terrain, adjustable range, and live empty-chest dimming with the relay.

## 1.0.4

- Added a subtler survivor icon and independent NPC visibility and scale.

## 1.0.2–1.0.3

- Added named survivor markers.
- Fixed the startup regression that could leave the minimap invisible while Kiln showed it loaded.

## 1.0.1

- Added the option for the center arrow to follow the camera.

## 1.0.0

- Initial Embervale release with native terrain and exploration fog, configurable layouts, map markers, time and weather, and optional multiplayer markers.
