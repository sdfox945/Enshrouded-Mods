# Nexus changelog

The [project changelog](../../CHANGELOG.md) preserves the build history.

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
