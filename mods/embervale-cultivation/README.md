# Embervale Cultivation

**Plan with precision. Plant with confidence.**

Embervale Cultivation previews and plants customizable grids of crops and saplings in Enshrouded. Lay out straight crop rows, space orchard trees with room for paths, or repeat an even layout across a landscaped area.

[Release 0.5.8](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/embervale-cultivation-v0.5.8) · [Download .kiln](https://github.com/sdfox945/Enshrouded-Mods/releases/download/embervale-cultivation-v0.5.8/embervale-cultivation-0.5.8.kiln) · [Download ZIP](https://github.com/sdfox945/Enshrouded-Mods/releases/download/embervale-cultivation-v0.5.8/embervale-cultivation-0.5.8.zip) · [SHA-256 checksums](https://github.com/sdfox945/Enshrouded-Mods/releases/download/embervale-cultivation-v0.5.8/SHA256SUMS.txt) · [Watch the gameplay GIF](https://github.com/sdfox945/Enshrouded-Mods/releases/download/embervale-cultivation-v0.3.2/embervale-cultivation-planting-demo.gif)

## Features

- Select a seedling or sapling to see a live planting grid with soil, occupied-spot and readiness indicators. The overlay shows grid size, effective spacing, and shortcuts.
- Match Enshrouded's placement cursor and snapping. The rows keep their world alignment while you turn and rotate 90° when you choose.
- Let the mod fit spacing to the selected plant's placement footprint, or set plant and row spacing independently. Use Crop patch, Orchard and Long row as starting points.
- Resize with the mouse wheel and plant the batch with **G + left-click**. Layouts support up to 96 spots and up to 32 seedlings in a single row.
- Plant single seedlings with plain left-click. After a batch, Cultivation reports how many attempted spots contain crops when Kiln can perform the check.
- Set one world-wide growth speed of up to 100× for planted crops and saplings from the Kiln Server menu.
- Use adaptive planting and see how many ready spots your selected stack can fill.
- Harvest mature crops and collect loose items along the path with three Alchemist-crafted Harvest Sweep tiers. Set the reach and width of each tier in the Kiln Server menu.

## Installation and multiplayer

Install [Kiln](https://www.nexusmods.com/enshrouded/mods/301) **0.2.0-dev.32.37** or later with support for your Enshrouded build. Extract the ZIP if you downloaded it, then import its `.kiln` file in the Kiln Launcher. The standalone `.kiln` is the same package and imports directly.

| World | Installation |
| --- | --- |
| Solo or local | Import and enable the package in the Kiln client profile used to launch Enshrouded. |
| Player-hosted co-op | Use matching versions on the host's profile and on each client that wants the grid. |
| Dedicated server | Import and enable it on the server and on each client that wants the grid. Dropping the file on a local server's Mods page offers to install it in the active client profile too. |

The host or server checks each player's request and submits placement through the game's regular placement system. Joining players need Kiln and the matching Cultivation package to load the spell items, custom icon and spinning scythe effect. The package has no separately distributed server component.

Disable **Planting QoL / Multi Planter** on the world host before enabling Cultivation so the mods do not handle the same placement. If you used the earlier development build **Planting Grid** (`planting-grid`), disable it and use the same Kiln profile to migrate your saved settings. Existing Cultivation settings take precedence.

## Controls

Equip a seedling or sapling and aim at the soil. Switch to another item to hide the preview.

| Default control | Action |
| --- | --- |
| **G + scroll** | Change plants per row. |
| **G + Shift + scroll** | Change the row count. |
| **G + R** | Rotate the grid 90°. |
| **G + left-click** | Plant the previewed grid. |
| **G + Backspace** | Cancel the rest of an active batch. |
| **Left-click** | Use the game's normal single-seedling placement. |
| **Scroll** | Use the game's normal hotbar scrolling. |

Green circles show matching soil, blue checkmarks show occupied spots, amber circles mean checking, pale dashes mean no soil reading, and red crosses show blocked spots, including those near an existing crop. If the preview changes during confirmation, review the new result and click again.

## Configuration

In the game, open Kiln's **Mods** page, then **Embervale Cultivation → Config**. You can open Kiln with **Insert** by default. Edit the layout in the Kiln settings form or choose a button under **Grid presets**. Wheel changes are saved to the active Kiln profile as well.

| Setting | Range and default |
| --- | --- |
| Rows and plants per row | 1–32 each, up to 96 spots total. The default is 3 × 3. |
| Plant and row spacing | 0.5–8 m in 0.25 m steps, default 1 m on both axes. |
| Fit spacing to the selected plant | On by default. The configured distances act as minimums. Turn it off to use exact manual distances. |
| Presets | Crop patch resets to the 3 × 3 crop layout. Orchard uses 3 m between plants and 4 m between rows. Long row starts with 16 plants in one row. |

For manual editing, close the game and edit `embervale-cultivation-client.json` in the active Kiln profile's config directory. Profileless installs use `kiln/config/embervale-cultivation-client.json`. Layout values include `rows`, `columns`, `plantSpacing`, `rowSpacing` and `autoSpacing`. Restart with the same profile. Layout preferences are per client.

Use **Planting interval ms** on the same page to set the starting interval. The default is 160 ms, and existing saved intervals are kept. Choose 80–500 ms. When the server reports enough placements to measure a run and recent requests repeatedly miss, Cultivation increases the interval during the first pass, up to 300 ms. The HUD shows the current interval while planting. Any final retry of empty, suitable spots uses at least 300 ms. The manual key is `plantingIntervalMs`. Kiln sends one input request at a time.

The preview shows how many ready spots can be filled using the selected hotbar stack. When the server can read that stack under normal planting costs, a batch uses at most that number of spots, starting nearest the grid anchor. Other stacks in the backpack do not count toward this number.

### Plant growth speed

As the local world host or a dedicated-server admin, open **Kiln → Server → Embervale Cultivation**. The page shows the current growth rate. Enter a multiplier from **0.25× to 100×** and select **Save growth speed**. For example, `4` sets the world rate to 4× normal speed. Enter `0` to use the world's own rate, the default for each world. The rate is shared by all players, including for seedlings planted with a plain click. Soil and the game's other growing conditions still apply.

The new rate applies live when the game schedules a growth stage. Stages that already have a timer keep their scheduled time. The override is saved with the current world and reapplied when it opens. For file-based configuration, use `growthMultiplier` in `kiln/data/worlds/<world id>/config/embervale-cultivation-world.json` in the active Kiln data directory. Open the world once to let Kiln create the file. A regular game menu difficulty setting or an existing preset supplies the rate whenever the override is off.

## Harvest Sweep

Craft **Harvest Sweep** charges with the Alchemist, equip them with a staff, and aim down the row. The swirl around the scythe shows the width of the selected tier. The sweep checks for mature, player-planted crops. It uses a normal chopping hit where the plant requires one, and the game's gather action for hand-harvested produce. Some trees need multiple casts. The sweep checks base permissions, protected zones and visibility before applying either action.

| Tier | Alchemist equipment | Default sweep | Maximum targets per cast |
| --- | --- | --- | --- |
| I | Mortar, with the Fireball II recipe's ingredients | 16 m long × 1.5 m wide | 8 |
| II | Alchemy Station, with the Fire Totem I recipe's ingredients | 24 m long × 4 m wide | 24 |
| III | Laboratory, with the Fireball III recipe's ingredients | 32 m long × 7 m wide | 48 |

Each craft makes 20 charges. The recipes inherit the reference recipes' station requirements. The green trails mark both sides of the sweep. At 1.5 m row spacing, a centered cast can reach one, three, or five rows respectively, subject to the target cap and placement of the plants.

The host or server admin can open **Kiln → Server → Embervale Cultivation** to set each tier's **Reach** (4–64 m, in whole metres) and **Total width** (1–15 m, in 0.5 m steps). A width of 15 m extends 7.5 m to either side. **Save Harvest Sweep settings** applies the values to the next cast. Each world saves its own settings. The same world config that holds `growthMultiplier` contains `harvestSweepReachI`, `harvestSweepWidthI`, and the corresponding `II` and `III` keys. The target limit still bounds how many crops a cast can harvest in a dense bed.

After chopping, Harvest Sweep tries to collect loose items along the spell's path and up to 0.75 m from its edges, within the maximum forward reach and width. This includes nearby items that were already on the ground. The caster receives what fits through Enshrouded's pickup action. Base permissions, protected zones and line of sight still apply. No separate Auto Loot mod is required.

## Compatibility and limitations

The author tested 0.5.8 on Windows Enshrouded with Kiln dev.33 in a local hosted world and on a dedicated server. Logs confirm the world-specific Harvest Sweep settings saved and were used by all three tiers in both environments. The dedicated test also confirmed adaptive planting and recorded a 90-spot Aloe batch with two retry requests. Guest-specific gameplay in a player-hosted world and Linux or Steam Deck operation remain unverified for this build.

- The terrain survey compares soil around each point with the anchor and skips areas with different or unreadable ground, steep slopes and detected crops. The game still checks reach, available seedlings, clearance and permissions for every placement. A green marker means the survey passed.
- Fitted spacing uses the seedling's placement dimensions and estimates clearance when the dimensions are unavailable. Allow extra space for mature tree canopies, paths and harvesting.
- Large grids can extend beyond the usable bed or placement reach. When the seedling's reach can be read, the preview marks spots too far away. Stand near the middle of the bed to reach more spots. After planting, Cultivation makes one more pass over spots the server still reports as empty and suitable. Plants that are already there and unavailable spots are skipped.
- In Airborne Architect mode, the reach estimate starts at the active Spark when the host or server can read it. The preview adds 5 m of horizontal planting leeway and checks height separately. The game still validates each planting input.

## Updating and uninstalling

Stop active planting before replacing or disabling the mod. Update the host or server and participating clients together, then restart them. Keep the same profile to retain layout preferences. To uninstall, disable or remove Cultivation from the relevant Kiln profiles and server, then restart. Existing plants are regular game placements.

## Support

For a reproducible issue, use [GitHub Issues](https://github.com/sdfox945/Enshrouded-Mods/issues) or the Nexus Bugs tab once the listing is public. Include your Enshrouded build, Kiln and mod versions, world type, selected seedling, whether snapping is enabled, and steps to reproduce. A screenshot of the grid and any relevant Kiln log help.

## Credits and license

Kelaren designed and gameplay-tested Embervale Cultivation. Thanks to **fafawanji**, author of [Planting QoL](https://www.nexusmods.com/enshrouded/mods/349), for inspiring grid planting. Cultivation is independently implemented and uses no Planting QoL code or assets. Kiln provides the mod framework. Enshrouded is by Keen Games. This community mod is unofficial.

The software is released under the [MIT license](../../LICENSE), included in the package as `SOFTWARE-LICENSE-MIT.txt`. Gameplay captures and promotional media are separate from the software license. OpenAI Codex generated most of the implementation, including overlay code, and helped draft public copy under Kelaren's direction. OpenAI ImageGen generated the Nexus promotional banner and the Harvest Sweep icon. Screenshots and the GIF are captures of Kelaren's gameplay.

## Development

Build from this directory with the Kiln dev.32.37 MDK and .NET 10. Put the MDK NuGet packages in `.kiln-feed/` beside the project or configure the local feed in `nuget.config`. Run `kiln build` and `kiln pack`. See the [development changelog](CHANGELOG.md) for earlier versions.
