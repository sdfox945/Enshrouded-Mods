# Embervale Minimap — .kiln edition

The Windows x64 edition contains the 1.1.9 client, Client Support 1.0.11 and the optional 1.1.7 relay. It requires Kiln dev.32.28 or newer (Mod API 0.2.50). Use dev.32.31 or newer for built-in Enshrouded 1.0.2.4 support. Client Support was verified in a joined session on dev.32.32. Install the appropriate ZIP, which contains the packaged mod and any required companion. Older downloads have their own documented requirements.

## Client installation

1. Import **Embervale-Minimap-1.1.9-Kiln-Client.zip** into your Enshrouded profile with **Play → Add mods**.
2. Enable **Embervale Minimap** and **Embervale Minimap Client Support 1.0.11**. Both come from the client ZIP. Client Support reads local weather and detail height tiles.
3. Let **Settings → Game art** finish extracting the local map data, then start the game.

The edition uses the existing Embervale mod ID and profile settings file. Select version 1.1.9 in the profile. If you installed the classic version by hand into `kiln/mods`, move its folder out before enabling the package. Kiln loads a same-ID folder first.

Open **Settings → Embervale Minimap** in Kiln’s in-game menu. The category buttons are at the top. **Colors** previews main quests, side quests, your waypoint, and shared waypoints. Select **Apply color** to save your choice. **Off-screen arrows** contains the master switch, the quest, player, and waypoint switches, and the independent arrow scale. Select **‹ Settings** to return to Kiln’s settings list. The tracked quest needs a Kiln API that exposes the player’s current tracking selection.

Under **Layout**, **Follow Kiln HUD scale** is enabled by default. Turn it off to size the minimap frame, markers, labels, arrows, and time and weather display independently of Kiln's HUD setting. Display scaling still applies.

## Multiplayer

A hosted co-op world uses the relay built into the client's package. For a dedicated server, import **Embervale-Minimap-1.1.7-Kiln-Dedicated-Server.zip** through **Servers → your server → Mods → Add mods**, then restart. Each player who wants the HUD installs the client package and Client Support. Players can pick how shared waypoints look on their own HUD.

The relay refreshes quest categories from the journal. The client applies these colors to native quest markers. Places mentioned in the journal keep their own landmark icons. Game-visible landmarks such as Hidden Temples can appear over terrain fog. The fog still covers unexplored terrain, and chests still require exploration.

The new relay prefers the character name that the game supplies to Kiln. It uses the client-supplied name or a generic player label when the game name is unavailable. Guest markers still wait for gameplay readiness when Kiln can read it. The roster and chest-status protocols keep their existing identifiers.

## Build

Run **Build-Kiln-Edition.ps1 -ClientOnly** in an x64 Developer PowerShell with **-KilnSdkFeed** pointing to the official dev.32.28 **Kiln.Sdk** and **Kiln.Api** NuGet packages, **-KilnHostDir** pointing to the dev.32.29 runtime's `kiln/host` directory, and **-KilnNativeAbi** pointing to the Kiln source's `native/core/abi` directory. The script packs the managed mod with `KilnPack` and compiles Client Support 1.0.11 from the included C++ source.

To build both packages, omit **-ClientOnly**. The relay uses the same pinned runtime host by default. See the [project README](../README.md) for the dependency links and automated checks.
