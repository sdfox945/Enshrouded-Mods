# Embervale Minimap — .kiln edition

The Windows x64 **1.1.7 client** requires **Kiln 0.2.0-dev.32.25** or newer (mod API 0.2.49). The **1.1.6 server relay** supports Kiln dev.32.23 and later (mod API 0.2.47). Both downloads use single-file `.kiln` packages inside their ZIPs. The 1.1.1 client is available for Kiln dev.32.23 and dev.32.24. Use the classic 1.0.9 client and 1.0.7 relay on Kiln dev.32.14 through dev.32.22.

## Client installation

1. Import **Embervale-Minimap-1.1.7-Kiln-Client.zip** into your Enshrouded profile with **Play → Add mods**.
2. Enable **Embervale Minimap** and **Embervale Minimap Client Support 1.0.9**. Both come from the client ZIP. Client Support reads local weather and detail height tiles.
3. Let **Settings → Game art** finish extracting the local map data, then start the game.

The edition uses the existing Embervale mod ID and profile settings file. Select version 1.1.7 in the profile. If you installed the classic version by hand into `kiln/mods`, move its folder out before enabling the package. Kiln loads a same-ID folder first.

Open **Settings → Embervale Minimap** in Kiln’s in-game menu. The category buttons are at the top. **Colors** previews main quests, side quests, your waypoint, and shared waypoints. Select **Apply color** to save your choice. **Off-screen arrows** contains the master switch, the quest, player, and waypoint switches, and the independent arrow scale. Select **‹ Settings** to return to Kiln’s settings list. The tracked quest needs a Kiln API that exposes the player’s current tracking selection.

Under **Layout**, **Follow Kiln HUD scale** is enabled by default. Turn it off to size the minimap frame, markers, labels, arrows, and time and weather display independently of Kiln's HUD setting. Display scaling still applies.

## Multiplayer

A hosted co-op world uses the relay built into the client's package. For a dedicated server, import **Embervale-Minimap-1.1.6-Kiln-Dedicated-Server.zip** through **Servers → your server → Mods → Add mods**, then restart. Each player who wants the HUD installs the client package and Client Support. Players can pick how shared waypoints look on their own HUD.

The relay refreshes quest categories from the journal. The client applies these colors to native quest markers. Places mentioned in the journal keep their own landmark icons. Game-visible landmarks such as Hidden Temples can appear over terrain fog. The fog still covers unexplored terrain, and chests still require exploration.

The new relay prefers the character name that the game supplies to Kiln. It uses the client-supplied name or a generic player label when the game name is unavailable. Guest markers still wait for gameplay readiness when Kiln can read it. The existing roster and chest-status protocols let classic and packaged releases play together.

## Build

Run **Build-Kiln-Edition.ps1 -ClientOnly** in an x64 Developer PowerShell with **-KilnSdkFeed** pointing to the official dev.32.25 **Kiln.Sdk** and **Kiln.Api** NuGet packages, **-KilnHostDir** pointing to the dev.32.25 runtime's `kiln/host` directory, and **-KilnNativeAbi** pointing to the Kiln source's `native/core/abi` directory. The script packs the managed mod with `KilnPack` and compiles Client Support 1.0.9 from the included C++ source.

To build both packages, omit **-ClientOnly** and set **-KilnServerHostDir** to the dev.32.23 runtime's `kiln/host` directory. See the [project README](../README.md) for the dependency links and automated checks.
