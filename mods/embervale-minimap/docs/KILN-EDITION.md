# Embervale Minimap — .kiln edition

The Windows x64 edition contains the 1.1.10 client and Client Support 1.0.12. The optional dedicated-server relay is a separate 1.1.7 download. Kiln dev.32.28 supplies the minimum Mod API 0.2.50. For Enshrouded 1.0.2.4, use dev.32.31 or newer. The client update was tested on dev.32.36, which is recommended for this release. Older downloads have their own documented requirements.

## Client installation

1. Import **Embervale-Minimap-1.1.10-Kiln-Client.zip** into your Enshrouded profile with **Play → Add mods**.
2. Enable **Embervale Minimap** and **Embervale Minimap Client Support 1.0.12**. Both come from the client ZIP.
3. Let **Settings → Game art** finish extracting the local map data, then start the game.

Import updates into the same profile to reuse your settings. Select version 1.1.10 in the profile. If you installed the classic version by hand into `kiln/mods`, move its folder out before enabling the package. Kiln loads a same-ID folder first.

Open **Settings → Embervale Minimap** in Kiln’s in-game menu. The category buttons are at the top. **Colors** previews main quests, side quests, your waypoint, and shared waypoints. Select **Apply color** to save your choice. **Off-screen arrows** contains the master switch, the quest, player, and waypoint switches, and the independent arrow scale. Select **‹ Settings** to return to Kiln’s settings list. The tracked quest needs a Kiln API that exposes the player’s current tracking selection.

Under **Layout**, **Follow Kiln HUD scale** is enabled by default. Turn it off to size the minimap frame, markers, labels, arrows, and time and weather display independently of Kiln's HUD setting. Display scaling still applies.

**Layout → Discovery Range** adjusts future exploration from 50% to 200%. At the default 100%, the game uses its normal reveal range. Already-revealed terrain stays saved.

Under **Markers**, enable **Show lore** and adjust the separate lore and chest icon scales and dimming controls. On Steam client build 27234833 with game data 1321983, Client Support reads the active journal so collected lore can dim. Both lore and chest markers have elevation arrows and show the height difference when you hold the marker-label key, **Home** by default.

## Multiplayer

A hosted co-op world uses the relay built into the client's package. For a dedicated server, import **Embervale-Minimap-1.1.7-Kiln-Dedicated-Server.zip** through **Servers → your server → Mods → Add mods**, then restart. Each player who wants the HUD installs the client package and Client Support. Players can pick how shared waypoints look on their own HUD.

The relay refreshes quest categories from the journal. The client applies these colors to native quest markers. Places mentioned in the journal keep their own landmark icons. Game-visible landmarks such as Hidden Temples can appear over terrain fog. The fog still covers unexplored terrain, and chests still require exploration.

The new relay prefers the character name that the game supplies to Kiln. It uses the client-supplied name or a generic player label when the game name is unavailable. Guest markers still wait for gameplay readiness when Kiln can read it. The roster and chest-status protocols keep their existing identifiers.

## Build

Run **Build-Kiln-Edition.ps1 -ClientOnly** in an x64 Developer PowerShell with **-KilnSdkFeed** pointing to the official dev.32.28 **Kiln.Sdk** and **Kiln.Api** NuGet packages, **-KilnHostDir** pointing to the dev.32.29 runtime's `kiln/host` directory, and **-KilnNativeAbi** pointing to the Kiln source's `native/core/abi` directory. The script packs the managed mod with `KilnPack` and compiles Client Support 1.0.12 from the included C++ source.

To build both packages, omit **-ClientOnly**. The relay uses the same pinned runtime host by default. See the [project README](../README.md) for the dependency links and automated checks.
