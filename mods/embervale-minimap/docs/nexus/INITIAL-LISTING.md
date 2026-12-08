# Embervale Minimap

## Summary

A configurable minimap for Enshrouded on Kiln, with the game's terrain and exploration fog, Flame Altar artwork, and optional multiplayer player tracking.

## Description

See the terrain around your character as you explore. Embervale Minimap uses the same exploration fog as Enshrouded’s world map. Choose a round or square frame and keep north at the top or let the terrain rotate with the camera. Adjust the minimap’s position, size, zoom, marker size, and label size from Kiln.

- See world landmarks, personal pins, and quest objectives. Hold **Home** to show marker labels.
- Optionally display the in-game clock and local weather.
- Track other players with character names, distance, and off-map direction arrows when the optional roster relay is available.
- Use **F6** to toggle the minimap and **Page Up / Page Down** to zoom. You can rebind the keys in Kiln.

## Files

- **Main file — Embervale Minimap 1.0.0.** Import **Embervale-Minimap-1.0.0-Client.zip** with Kiln and enable both **Embervale Minimap** and **Embervale Minimap Client Support**. Let **Settings → Game art** finish preparing the default game map.
- **Optional file — Embervale Minimap Server Relay 1.0.0.** Import **Embervale-Minimap-1.0.0-Dedicated-Server.zip** on your Kiln dedicated server for multiplayer markers.

## Compatibility

Windows x64, Enshrouded Steam client build **27093864**, and Kiln **0.2.0-dev.32.14** with mod API **0.2.42**. The dedicated-server relay was built for Steam server build **27094742**. The terrain is assembled from Kiln's local map tile cache. [Kiln runtime](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.14)

## Credits and disclosure

Thanks to the Kiln contributors, to elxokker for the original Enshrouded Minimap, and to Aerox912 for maintaining the fork that informed our prototype. Miguel Oppermann (s0t7x) developed Shroudtopia and is named in the upstream MIT copyright notice. License notices are included in the archives. Development used AI assistance, and the custom HUD artwork and listing icon were generated with AI. [Original minimap](https://github.com/elxokker/Enshrouded-minimap), [Aerox912's fork](https://github.com/Aerox912/Enshrouded-minimap), [Shroudtopia](https://github.com/s0t7x/shroudtopia)

## Upload notes

Use the client ZIP as the main download and the server relay ZIP as an optional file. Set Kiln as the requirement. Apply Nexus’s **AI-Generated Content** tag for the included generated artwork and **AI Media** if you use the generated icon as listing media. [Nexus Mods submission guidelines](https://help.nexusmods.com/article/28-file-submission-guidelines)
