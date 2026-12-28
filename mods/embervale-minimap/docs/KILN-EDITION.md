# Embervale Minimap — .kiln edition

The Windows x64 edition includes client 1.3.4 and Client Support 1.0.14. The optional dedicated-server relay is a separate 1.3.1 download. Use Kiln dev.33.17 or newer with Enshrouded Hotfix 9 (1.0.2.5). Older downloads have their own documented requirements.

## Client installation

1. Import **Embervale-Minimap-1.3.4-Kiln-Client.zip** into your Enshrouded profile with **Play → Add mods** while the game is closed.
2. Enable **Embervale Minimap** and **Embervale Minimap Client Support 1.0.14**. Both come from the client ZIP.
3. Let **Settings → Game art** finish extracting the local map data, then start through Kiln. On the first launch for a game archive, Embervale prepares its local Hollow Hall cache in the background. The in-game Dungeon tab shows the extraction status.

Import updates into the same profile to reuse your settings. Select version 1.3.4 in the profile. If you installed the classic version by hand into `kiln/mods`, move its folder out before enabling the package. Kiln loads a same-ID folder first.

Open **Settings → Embervale Minimap** in Kiln’s in-game menu. The category buttons are at the top. **Colors** previews main quests, side quests, your waypoint, and shared waypoints. Select **Apply color** to save your choice. **Off-screen arrows** contains the master switch, the quest, player, and waypoint switches, and the independent arrow scale. Select **‹ Settings** to return to Kiln’s settings list. The tracked quest needs a Kiln API that exposes the player’s current tracking selection.

Under **Layout**, **Follow Kiln HUD scale** is enabled by default. Turn it off to size the minimap frame, markers, labels, arrows, and time and weather display independently of Kiln's HUD setting. Display scaling still applies.

**Layout → Use Kiln Canvas** uses the game's terrain and exploration fog on round or square north-up overworld maps. It starts off. Embervale renders camera-up maps, Hollow Hall floor plans, and small round maps whose frames cannot cover Kiln's clip steps.

**Layout → Discovery Range** adjusts future exploration from 50% to 200%. At the default 100%, the game uses its normal reveal range. Already-revealed terrain stays saved.

Under **Markers**, enable **Show lore** and adjust the separate lore and chest icon scales and dimming controls. Embervale uses Kiln's local journal and falls back to Client Support on supported builds. Lore, chests, fossils, and pearl clams show elevation arrows. Hold the marker-label key, **Home** by default, for the height difference. **Use Vanilla Icons** loads available artwork from your local Kiln Game Art cache.

Under **Dungeon**, set the exploration range (18 m by default) and separate zoom (45 m by default). The chest proximity toggle is off by default. When enabled, it shows chests on nearby unexplored floors within the configured 3D range, initially 25 m. You can also filter teammates to the current Hall, show discovered Return Beacons, and save explored floors across relogs. Saved dungeon exploration lives in the client's Kiln data directory.

Enable **Show Barrier Runes** and **Show Artifacts** separately for fixed pickups on explored floors. These markers stay visible after collection.

## Multiplayer

A hosted co-op world uses the relay built into the client's package. For a dedicated server, stop it, import **Embervale-Minimap-1.3.1-Kiln-Dedicated-Server.zip** through **Servers → your server → Mods → Add mods**, then restart it. Each player who wants the HUD installs the client package and Client Support. The 1.3.1 relay also supplies teammate elevation for dungeon arrows and filtering.

The relay refreshes quest categories from the journal. The client applies these colors to native quest markers. Places mentioned in the journal keep their own landmark icons. Game-visible landmarks such as Hidden Temples can appear over terrain fog. The fog still covers unexplored terrain, and chests still require exploration.

The relay prefers the character name that the game supplies to Kiln. It uses the client-supplied name or a generic player label when the game name is unavailable. Guest markers wait for gameplay readiness when Kiln can read it.

Enable **Multiplayer → Share exploration** to exchange newly explored overworld terrain with other opted-in players. The setting starts off. Accepted discoveries permanently reveal the character's game map and carry into other worlds.

## Build

Run **Build-Kiln-Edition.ps1 -ClientOnly** in an x64 Developer PowerShell. Point **-KilnSdkFeed** at the pinned dev.33.26 SDK and API feed and **-KilnHostDir** at Kiln dev.33.26's `kiln/host` directory. Use **-KilnNativeAbi** for `native/core/abi` and **-KilnKfcTools** for `tools/kfc` from the dev.32.37 source. **-DungeonPythonArchive** takes the official Python 3.14.11 Windows x64 embeddable archive. The script packs the managed client and compiles Client Support.

To build both packages, omit **-ClientOnly**, include the dev.32.37 SDK and API packages in the feed, and pass the pinned relay runtime host with **-KilnServerHostDir**. See the [project README](../README.md) for the dependency links and automated checks.

Use the [incremental build and evidence workflow](../README.md#edition-build-evidence) for new jobs. Retain the final ZIPs and use their hashes for review. Select **-KeepGenerated** before running any comparison that needs the intermediate package tree. The historical **Build-Release.ps1** workflow assumes matching client and support versions and is outside this edition workflow.
