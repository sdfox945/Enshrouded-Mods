# Embervale Minimap changelog

The packaged client and dedicated-server relay use separate version numbers. Entries below record project builds and include versions prepared for testing. See the [Nexus listing](https://www.nexusmods.com/enshrouded/mods/473?tab=files) for the files available there.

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
