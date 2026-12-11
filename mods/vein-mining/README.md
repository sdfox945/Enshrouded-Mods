# Vein Mining

Version **0.6.2** · By **Kelaren** · [Nexus Mods](https://www.nexusmods.com/enshrouded/mods/505) · [GitHub release](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/vein-mining-v0.6.2) · [Changelog](CHANGELOG.md)

Vein Mining is one Kiln package for Enshrouded. Whole Vein mode follows face-connected cells of the same terrain material until it reaches the end of the loaded deposit or the cell cap. One swing starts the chain. Large chains discover and write cells over several server ticks. Quarry deposits use a separate, smaller profile.

## Requirements

Install [Kiln](https://frostdev.io/kiln/wiki/install) for your Enshrouded build. The mod declares Mod API 0.2.49, supplied by Kiln dev.32.25. The Nexus Main File lists [Kiln Launcher (Windows)](https://www.nexusmods.com/enshrouded/mods/301) dev.32.29 through Latest as its file requirement. The mod builds with SDK dev.32.28. Terrain editing requires the corresponding runtime capabilities.

## Install

- **Solo:** Import the Vein Mining ZIP into your Kiln profile, then open your world.
- **Dedicated server:** Stop the server, extract the intact `vein-mining-0.6.2.kiln` from the ZIP into `kiln/mods/`, and restart. Players can import the matching `vein-mining-0.6.2.zip` for hotkeys, the mode picker and the target hint. The server also provides `/vein` for players joining without the client mod.
- **Player-hosted co-op:** The host and guest code paths are implemented. Real co-op gameplay is pending verification.

When upgrading, replace the previous Vein Mining version and disable or remove the separate **Vein Mining Keys** add-on. Existing server settings and saved keybinds carry over. The first client launch copies the old add-on's preferences if the combined client config is missing.

## Controls

Use backtick (left of **1**) for mining and the mode picker. Rebind it in **Kiln → Keys → Vein Mining**. Choose **Toggle** or **Hold** in **Kiln → Settings → Vein Mining**.

- **Toggle** uses a quick tap to latch mining on or off. Holding the same key arms mining for the press and opens the picker. Scroll to select a mode while held. Switching away from a pickaxe or Mining Sieve clears the latch by default. Enable **Keep toggle armed** to pause while gliding or using another tool and resume when a mining tool is ready again.
- **Hold** arms mining while the key is down. Scroll while held to change mode, and swing to use it. A swing already accepted by the server can finish after release.

- **Controller.** With a pickaxe equipped, **LB + Y** cycles the modes enabled by the world. Change **Cycle mining mode** on the **Keys** page. Bind the optional **Controller mining activation** action to a free controller button or combination. Tap it in Toggle mode, or hold it in Hold mode. **LB + X** may conflict with Find. Check plain **X** against your game's interactions before assigning it. Joined players should use the same version as the server for these controls.

The picker shows **Vein**, **Tunnel**, **Stair Up**, and **Stair Down** as enabled by the world host. The mouse wheel cycles modes only during the hold. The eligible target appears in pale green below the crosshair. Type `/vein` to toggle mining or `/vein status` to see the selected mode, target, and result of the last strike.

Kiln's server matches the aim sample to a completed strike and checks that a connected target cell actually lost material. Claims and player bases are protected. Extra materials use the game's terrain exchange rate, rounded down to whole items. The initial swing accounts for normal tool wear and XP. The bonus cut uses the game's normal terrain save rules.

Tunnel and stair modes carve eligible terrain in the nearest cardinal direction. They leave a supporting floor and headroom, and stop at an unsupported floor or terrain excluded for that mode. The server scans longer cuts across several ticks. Excavation itself gives no extra items or XP. The normal pickaxe swing still yields its usual rewards.

## Settings

In solo, open the world first. Solo players, co-op hosts, and dedicated-server admins edit world rules through **Kiln → Server → Vein Mining Settings** when Kiln's server windows are available. The same rules apply to all players in that world. In **Excavation and wear**, choose the **Excavation width** and **Excavation headroom** in 0.5 m steps and save each change. The menus mark the default values. Headroom is measured above the supporting floor. Enabled material rules and saved dimensions apply to the next eligible swing.

Open **Individual materials** and choose **Vein** or **Excavation**. Search by material name, by loot ID for Vein, or by terrain cell ID for Excavation. Select a result and choose **Enable selected material**, **Disable selected material**, or **Restore default**. Use **Previous materials** and **Next materials** to browse longer lists. The Excavation list applies to Tunnel, Stair Up, and Stair Down. The existing dirt, stone, rubble, and quarry rules supply its defaults. Additional breakable terrain, such as Gold Coins, can be enabled. Building materials and unbreakable terrain remain excluded.

The Vein picker shows additional deposits as **Off (opt-in)**. Vein opt-ins use the pickaxe and standard Vein limits. A Vein rule applies to eligible terrain variants that yield the same item. An Excavation rule applies to the selected terrain variant. If a swing hits a disabled surface layer, enable that material for the chosen list or clear it to reach an eligible layer beneath.

To vein-mine terrain that gives the **Deep Mud** effect, search for **Deep Mud** and enable **Springlands Dirt** in the Vein list. The rule applies to eligible variants that yield Springlands Dirt.

Open **Kiln → Settings → Vein Mining** for personal preferences. **Keep toggle armed**, **Show crosshair hint**, **Mode picker position**, and **Mode picker size percent** apply during play. The picker defaults to **Below Crosshair** and **125%**, with a size range of 75–200%. Use **Kiln → Keys → Vein Mining** for the keyboard and controller bindings.

### Configuration files and admin commands

On first load, Kiln generates `kiln/config/vein-mining-server.json`. You can also edit that file, use the running server's **Configs** page in Kilnwarden or the Kiln Launcher, or enter these commands as a server admin:

- `/veinsettings` lists the current server settings.
- `/veinsettings wholeVeinMaxExtraCells` shows one setting and its description.
- `/veinsettings wholeVeinMaxExtraCells 2048` saves the change and applies it to the next chain.

These settings apply while the server is running. Kiln's **Reload** action reloads the mod itself and clears its per-session player toggles. Use a mod reload or restart when loading the new mod version.

| Setting | Default | Effect |
| --- | ---: | --- |
| `wholeVeinEnabled` | true | Follow the deposit beyond the radius, up to the whole-vein cap |
| `wholeVeinMaxExtraCells` | 4096 | Non-quarry Whole Vein cap, from 1 to 16,384 cells |
| `radiusMeters` | 2.5 | Chain radius around the struck ore cell, from 0.5 to 8 meters |
| `maxExtraCells` | 128 | Non-quarry cap in radius mode, from 1 to 512 cells |
| `maxStrikeDistanceMeters` | 5 | Maximum distance from player to strike for the mod to chain, from 1 to 12 meters |
| `awardBonusXp` | false | Whether extra items awarded by the chain earn mining XP |
| `bonusXpPerOre` | 1 | Base bonus XP per extra material item, from 1 to 100 |
| `includeCraftingDeposits` | true | Luminous Growth, Lump of Clay, Amber, Active Mycelium, and mineable Archaic Essence I–VII |
| `includeCommonDeposits` | true | Salt, Flintstone, Coal, and Sulfur |
| `includeGemDeposits` | true | Lapislazuli, Amethyst, Obsidian, and Aquamarine mined with a pickaxe |
| `includeUnderwaterMaterials` | true | Underwater Luminous Growth, plus Aquamarine and metal ore mined with the Mining Sieve |
| `includeQuarryMaterials` | true | Red Marble, Granite, Limestone, and Sandstone |
| `materialOverrides` | empty | Per-material Vein rules, managed through **Individual materials** |
| `excavationMaterialOverrides` | empty | Shared Excavation rules by terrain name, such as `TerrainStone=disabled` |
| `quarryWholeVeinEnabled` | false | Follow the full loaded deposit for quarry materials, up to the quarry cell cap |
| `quarryRadiusMeters` | 2.5 | Quarry radius, from 0.5 to 8 meters, while quarry Whole Vein is off |
| `quarryMaxExtraCells` | 64 | Quarry cap per swing in either mode, from 1 to 4,096 cells |
| `enableTunnel` | true | Show Tunnel in the mode picker |
| `enableStairs` | true | Show Stair Up and Stair Down in the mode picker |
| `tunnelLengthMeters` | 4 | Maximum tunnel length, from 1 to 32 meters |
| `stairSteps` | 4 | Maximum number of uphill or downhill steps, from 1 to 32 |
| `excavationWidthMeters` | 1.5 | Clear width, from 1 to 4 m in 0.5 m steps |
| `excavationHeadroomMeters` | 2.5 | Clear height above the floor, from 1.5 to 4 m in 0.5 m steps |
| `extraWearMultiplier` | 0 | Scale optional wear for the extra cut, from 0 to 8 |
| `cellsPerDurability` | 8 | Estimated full terrain cells per durability unit at 1× wear, from 1 to 64 |

At positive wear multipliers, the server takes durability from the exact tool used for the strike. The estimate uses the filled volume of the extra cells, and the tool's ordinary initial debit still applies. The chain limits the cut to batches the tool can afford without breaking. The world can waive durability use according to its own settings.

The game still controls pickaxe reach. When bonus XP is enabled, the mod multiplies the number of extra items actually awarded by `bonusXpPerOre` and the world's mining XP multiplier, then rounds down to whole XP. A world with mining XP set to zero grants zero bonus XP.

Earlier development builds stored Excavation rules separately by mode. Those rules carry forward into the shared list. If older mode-specific rules conflict for one terrain variant, an explicit disable wins until you choose a shared rule or restore its default in the picker.

Personal preferences, including `keepToggleArmed` (default `false`), are saved in `vein-mining-client.json` in the active Kiln profile's config folder. For manual server edits, use the saved JSON in the active server or local Kiln profile. Kiln watches configuration files and applies edits when it reloads the file. Use half-meter values for the two clearance settings. Off-step file values round to the nearest half meter in play. The server panel and `/veinsettings` require a value on the step. If a runtime lacks server windows, use the config file, or the admin command on a running dedicated server.

## Build and package

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and run these commands from `mods/vein-mining`.

```sh
dotnet build src/VeinMining/VeinMining.csproj -c Release
dotnet build src/VeinMining/VeinMining.csproj -c Release -t:KilnPack -p:KilnPackageOutputPath=../../dist
```

NuGet.Config pins the [official dev.32.28 feed](https://frostdev.io/kiln/downloads/0.2.0-dev.32.28/sdk/feed/index.json). KilnPack produces a .kiln and release ZIP wrapper in dist/. The historical standalone Keys 0.4.1 implementation has been retired from active development. Its source and the combined mod’s preference migration are preserved.

Kiln generates the configuration files and their schema from the typed settings in the source. The [server defaults](config/vein-mining-server.example.json) and [client defaults](config/vein-mining-client.example.json) are available as provisioning examples.

## Validation and limitations

Kelaren tested the gameplay code for 0.6.2 in solo and on a dedicated server on Enshrouded 1.0.2.4 (data 1321983, Steam client 27234833 and server 27235125) with Kiln dev.32.36, Mod API 0.2.55. Those sessions used `0.6.2-dev.settings`. The 0.6.2 packaging build uses the same gameplay source. **Player-hosted co-op remains unverified.** Controller inputs and positive extra wear still need dedicated verification. Kiln's tool-wear debit was unavailable in the tested solo runtime. Leave the extra wear multiplier at `0` there.

The [0.6.1 Nexus file](https://www.nexusmods.com/enshrouded/mods/505?tab=files&file_id=3567) was tested in solo and on a dedicated server on Enshrouded 1.0.2.3 with Kiln dev.32.25. Its public archive matched the [0.6.1 GitHub release](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/vein-mining-v0.6.1).

To include the automated tests, build with `dotnet build src/VeinMining/VeinMining.csproj -c Debug -p:VeinMiningLabTests=true`. Deploy that test build to a disposable server, then run `kiln test vein-mining --server <lab-server-folder>`. Package the standard Release build for distribution.

For a clean in-game test, use a disposable world and a Kiln profile without XHL Vein Mining or the legacy Vein Mining Keys add-on installed.

Try Vein on copper and Tunnel, Stair Up, and Stair Down on solid dirt or stone. Add a terrain variant in Excavation and verify all three excavation modes use it. Check a 1.5 m versus 2.0 m cut, restart to verify saved rules and sizes, switch tools and glide with sticky toggle on, then check `LB + Y` and the optional controller activation bind.

## Credits and license

Vein Mining is an unofficial mod maintained by Kelaren. Enshrouded is developed by Keen Games. The mod uses the [Kiln modding framework](https://github.com/frostdev-ops/kiln). Discovering [XHL-Vein-Mining(Kiln) by XiaoHuLi](https://www.nexusmods.com/enshrouded/mods/129?tab=description) inspired Kelaren to develop this independent implementation. OpenAI Codex generated most of the C# implementation and UI code, helped write the tests and documentation, and drafted the Nexus copy. Kelaren directed the features and tested gameplay. See the [MIT software license](../../LICENSE).
