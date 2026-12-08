# Embervale Minimap

A configurable Enshrouded minimap for Kiln. It uses the game's terrain and exploration fog with original Flame Altar artwork. Choose round or square, North-up or Camera-up, and adjust the size, position, zoom, icons, and text.

These instructions describe the classic archives. For the current source and packaged edition, see the [project README](../README.md) and [.kiln edition instructions](KILN-EDITION.md).

## Install on Windows

The release targets the Steam client build **27093864** and was prepared against **Kiln 0.2.0-dev.32.14** with mod API **0.2.42**. The optional relay targets the dedicated server build **27094742**. [Kiln release](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.14)

1. In Kiln, choose your Enshrouded profile and import **Embervale-Minimap-1.0.9-Client.zip** through **Play → Add mods**.
2. Enable **Embervale Minimap** and **Embervale Minimap Client Support**. Both come from the same ZIP.
3. In **Settings → Game art**, allow Kiln to finish extracting the map art. Embervale renders the local game height data with a lighter World map palette and subtle contour lines, then applies your character's exploration fog.
4. Start Enshrouded. In a world, use **F6** to toggle the minimap and **Page Up / Page Down** to zoom. Hold **Home** for map marker labels. Use **Keys** in Kiln to rebind them.

Under **Mods → Embervale Minimap → Config**, set **Player Arrow Facing** to **Camera** to point the center arrow where you are looking. **Character** is the default. This setting works with both North-up and Camera-up.

Nearby survivors with visible map markers use a small slate-blue icon. Use **Show NPCs** to toggle their icons and names, and **NPC Icon Scale Percent** to resize the icons. Hold **Home** to show their names, or enable **Show Marker Labels** to keep them visible.

Use **Show Gold Chests**, **Show Silver Chests**, and **Show Wooden Chests** to choose which world loot chests appear. Each type has its own icon and all three are enabled by default. Chests appear in explored terrain within **World Loot Chest Range Metres** (100 m by default, adjustable from 25–300 m). Range is measured horizontally and works independently of zoom. Known empty chests dim while their loot state is available. The first launch after upgrading from 1.0.5 applies your previous combined setting to the new toggles.

A small arrow points up or down when a chest is at least 3 m above or below your character. Hold **Home** (or your configured marker-label key) for the height difference in whole metres.

For dedicated multiplayer, import **Embervale-Minimap-1.0.7-Dedicated-Server.zip** in **Servers → your server → Mods → Add mods** and restart the dedicated server. Each player who wants the minimap uses the client ZIP. Hosted co-op and single-player use the client's built-in loot status reader. Dedicated servers need relay 1.0.5 or newer for chest dimming. The client remains compatible with the original roster protocol.

On Kiln dev.32.17 and newer, the 1.0.9 co-op host and 1.0.7 dedicated-server relay wait for a guest's game to finish loading before including them on the minimap. The roster uses the regular login state when Kiln cannot read gameplay readiness.

## Upgrade from the test builds

Import the new client ZIP into the same profile to keep your minimap configuration and key bindings. On a dedicated server, disable the earlier **Kiln Fog Minimap Roster** before enabling **Embervale Minimap Server Relay**. Both relay versions speak the same roster protocol, so the earlier relay can also remain in use.

## Build

From a Windows x64 Developer PowerShell with the .NET 10 SDK, run **Build-Release.ps1** with **-KilnHostDir** pointing to the stock runtime's kiln/host directory and **-KilnNativeAbi** pointing to the ABI headers from the matching Kiln source tag. Use **-ClientOnly** for a client update. A full build writes one ZIP per side, each named for its own version. The archives carry only mod files and original HUD art. Terrain and fallback localisation data come from the player's local installation.

Client Support uses two checked, read-only observations on the supported game executable for automatic character names and local weather. The terrain, fog, markers, rendering, gameplay position, and clock use stock Kiln or local game art. The relay keeps the original v1 roster protocol.
