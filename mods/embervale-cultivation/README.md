# Embervale Cultivation

**Plan with precision. Plant with confidence.**

Embervale Cultivation previews and plants customizable grids of crops and saplings in Enshrouded. Lay out straight crop rows, space orchard trees with room for paths, or repeat an even layout across a landscaped area.

[Nexus Mods](https://www.nexusmods.com/enshrouded/mods/526) · [GitHub releases](https://github.com/sdfox945/Enshrouded-Mods/releases)

## Features

- Select a seedling or sapling to see a live planting grid with soil, occupied-spot and readiness indicators. The overlay shows grid size, effective spacing, and shortcuts.
- Match Enshrouded's placement cursor and snapping. The rows keep their world alignment while you turn and rotate 90° when you choose.
- Let the mod fit spacing to the selected plant's placement footprint, or set plant and row spacing independently. Use Crop patch, Orchard and Long row as starting points.
- Resize with the mouse wheel and plant the batch with **G + left-click**. Layouts support up to 96 spots and up to 32 seedlings in a single row.
- Plant single seedlings with plain left-click. After a batch, Cultivation reports how many attempted spots contain crops when Kiln can perform the check.
- Set one world-wide growth speed of up to 100× for planted crops and saplings from the Kiln Server menu.
- Choose a planting interval and see how many ready spots your selected stack can fill. Recover eligible gaps on the original grid.
- Harvest mature crops and collect loose items along the path with three Alchemist-crafted Harvest Sweep tiers. Set the reach and width of each tier in the Kiln Server menu.

## Installation and multiplayer

Install [Kiln](https://www.nexusmods.com/enshrouded/mods/301) **0.2.0-dev.32.37** or later with support for your Enshrouded build. Extract the ZIP if you downloaded it, then import its `.kiln` file in the Kiln Launcher. The standalone `.kiln` is the same package and imports directly.

| World | Installation |
| --- | --- |
| Solo or local | Import and enable the package in the Kiln client profile used to launch Enshrouded. |
| Player-hosted co-op | Enable matching versions in the host's profile and every joining player's profile. |
| Dedicated server | In Kiln Launcher, select the dedicated server under **Servers**, open **Mods**, and import or drag in the `.kiln`. Enable the same version in every joining player's profile, then restart the server and clients. |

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
| **G + Backspace** | Cancel the rest of an active batch or unlock a pinned grid. |
| **Left-click** | Use the game's normal single-seedling placement. |
| **Scroll** | Use the game's normal hotbar scrolling. |

Green circles show matching soil, blue checkmarks show occupied spots, amber circles mean checking or near the estimated reach limit, pale dashes mean the spot needs verification, and red crosses show blocked spots. If the preview changes during confirmation, review the new result and click again.

Cultivation can prepare its planting targets through Kiln’s own building cursor on compatible stock versions. You can still move and turn the camera. If suitable targeting is lost, the grid can pause so you can aim back at soil. Moving closer can also bring deferred spots back into the active batch. If spots are still open after recovery, the grid stays pinned. Move closer, check the updated markers, then press **G + left-click** to fill only the gaps. Press **G + Backspace** to stop or unlock the grid. While the batch owns the planting cursor, an ordinary left-click stops the batch and hands the cursor back.

If you move beyond survey range before a batch can be verified, return closer within about 30 seconds to let Cultivation verify the original spots and recover eligible gaps. The cursor and scroll hold are released while you wait. The system menu stops planting and preserves an unfinished grid in the same world and character. After returning, use **G + left-click** to check held spots, then click again to fill verified gaps. **G + Backspace** unlocks the grid.

## Configuration

In the game, open Kiln's **Mods** page, then **Embervale Cultivation → Config**. You can open Kiln with **Insert** by default. Edit the layout in the Kiln settings form or choose a button under **Grid presets**. Wheel changes are saved to the active Kiln profile as well.

| Setting | Range and default |
| --- | --- |
| Rows and plants per row | 1–32 each, up to 96 spots total. The default is 3 × 3. |
| Plant and row spacing | 0.5–8 m in 0.25 m steps, default 1 m on both axes. |
| Fit spacing to the selected plant | On by default. The configured distances act as minimums. Turn it off to use exact manual distances. |
| Presets | Crop patch resets to the 3 × 3 crop layout. Orchard uses 3 m between plants and 4 m between rows. Long row starts with 16 plants in one row. |

For manual editing, close the game and edit `embervale-cultivation-client.json` in the active Kiln profile's config directory. Profileless installs use `kiln/config/embervale-cultivation-client.json`. Layout values include `rows`, `columns`, `plantSpacing`, `rowSpacing` and `autoSpacing`. Restart with the same profile. Layout preferences are per client.

Use **Planting interval ms** to set the minimum pause after a planting input is sent. Try **160–180 ms in Spark mode** and **180 ms or higher on foot**. Large grids are easier to position from the Spark. Choose 160–500 ms in 20 ms steps, with 180 ms as the default. Saved values below 160 ms move up to 160 ms. Changes apply to the next confirmed batch. Cultivation checks for crops before retrying suitable spots at intervals of at least 300 ms. If an inventory change or missing verification makes a retry uncertain, the pinned grid holds those spots for review. The manual key is `plantingIntervalMs`.

**Lock Hotbar During Planting** is on by default. On supported clients, it holds hotbar scrolling during a confirmed grid operation while you look and move freely. Direct slot keys can still change the selected seedling and stop a batch. Press **G + Backspace** to cancel and release the hold. The manual client key is `lockHotbarDuringPlanting`.

**On Foot Planting Lock** is an optional client setting, off by default. When the game reports an active on-foot batch and readable character state, Cultivation can hold mapped jump and dodge inputs. The panel shows **Jump/dodge held** while protection is effective. Walking, running and native camera look remain available. Spark planting keeps its normal controls. Use **G + Backspace** to stop. A detected dodge temporarily pauses new placement inputs even with the optional lock off.

The controls panel shows capacity, center-to-center grid dimensions, spacing and the configured planting delay. The delay is read-only. Active and recovery bars show confirmed placements, and the panel shows input holds while they are active. The pinned panel distinguishes verifying held spots from filling eligible gaps. Crop clearance extends beyond the outermost planting centers. If the selected stack decreases by more than the confirmed placements, unmatched spots stay held for verification.

Turn on **Planting diagnostics** in the mod's client settings before reproducing a planting issue. The local client's `kiln/logs/kiln.log` records **Grid diagnostics** entries for the ground checks, each placement request, server feedback and retries. A matching host or server also reports whether the survey used the character or the Spark and the estimated distances for missed spots. The setting is off by default and applies to the next confirmed batch.

The progress total remembers server-confirmed plants and crops observed at their intended spots. The final crop count describes what was still present when checked, so it can be lower if crops were harvested during planting. The selected-stack difference is a separate diagnostic. The reach indicators are estimates, and the game enforces placement reach.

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

The author qualified the current planting implementation with a Windows client and dedicated server. Earlier local-host testing covered Harvest Sweep settings and casting. Player-hosted guest gameplay, Linux and Steam Deck are unverified for 1.0.0.

- The terrain survey compares soil around each point with the anchor and skips areas with different or unreadable ground, steep slopes and detected crops. Tree grids can span regular and fertile Springlands Dirt. The game still checks reach, available seedlings, clearance and permissions for every placement. A green marker means the survey passed.
- Fitted spacing uses the seedling's placement dimensions and estimates clearance when the dimensions are unavailable. Allow extra space for mature tree canopies, paths and harvesting.
- Large grids can extend beyond the usable bed or placement reach. When the seedling's reach can be read, the preview marks spots too far away. Stand near the middle of the bed to reach more spots. Cultivation plants spots that were ready when you clicked and are still suitable when the server checks them. It can retry empty spots once and skips successful placements reported by the server.
- By default, planting uses native reach. The Airborne Architect estimate uses distance in three dimensions from the active Spark when the server can read it. Moving closer can bring original spots into the same batch after a fresh ground, crop and stock check.
- A host or server admin can enable **Unrestricted Planting Reach** under **Kiln → Server → Embervale Cultivation → Planting**. The world setting is off by default. It removes the stock item distance check for supported crop and tree seedlings, including for ordinary manual placement. Native aiming, loaded terrain, tile surveys, collisions, permissions and seedling costs still apply. The world config key is `unrestrictedPlantingReach`.

## Updating and uninstalling

Stop active planting before replacing or disabling the mod. Update the host or server and participating clients together, then restart them. Keep the same profile to retain layout preferences. To uninstall, disable or remove Cultivation from the relevant Kiln profiles and server, then restart. Existing plants are regular game placements.

## Support

For a reproducible issue, use the [Nexus Bugs tab](https://www.nexusmods.com/enshrouded/mods/526?tab=bugs) or [GitHub Issues](https://github.com/sdfox945/Enshrouded-Mods/issues). Include your Enshrouded build, Kiln and mod versions, world type, selected seedling, whether snapping is enabled, and steps to reproduce. A screenshot of the grid and relevant Kiln logs help.

## Credits and license

Kelaren designed and gameplay-tested Embervale Cultivation. Thanks to **fafawanji**, author of [Planting QoL](https://www.nexusmods.com/enshrouded/mods/349), for inspiring grid planting. Cultivation is independently implemented and uses no Planting QoL code or assets. Kiln provides the mod framework. Enshrouded is by Keen Games. This community mod is unofficial.

The software is released under the [MIT license](../../LICENSE), included in the package as `SOFTWARE-LICENSE-MIT.txt`. Gameplay captures and promotional media are separate from the software license. OpenAI Codex generated most of the implementation, including overlay code, and helped draft public copy under Kelaren's direction. OpenAI ImageGen generated the Nexus promotional banner and the Harvest Sweep icon. Screenshots and the GIF are captures of Kelaren's gameplay.

## Development

Build from this directory with the Kiln dev.32.37 MDK and .NET 10. Put the MDK NuGet packages in `.kiln-feed/` beside the project or configure the local feed in `nuget.config`. Run `kiln build` and `kiln pack`. See the [development changelog](CHANGELOG.md) for earlier versions.
