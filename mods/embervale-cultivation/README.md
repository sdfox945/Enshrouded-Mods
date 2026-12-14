# Embervale Cultivation

**Plan with precision. Plant with confidence.**

Embervale Cultivation previews and plants customizable grids of crops and saplings in Enshrouded. Lay out straight crop rows, space orchard trees with room for paths, or repeat an even layout across a landscaped area.

[Release 0.4.3](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/embervale-cultivation-v0.4.3) · [Download .kiln](https://github.com/sdfox945/Enshrouded-Mods/releases/download/embervale-cultivation-v0.4.3/embervale-cultivation-0.4.3.kiln) · [Download ZIP](https://github.com/sdfox945/Enshrouded-Mods/releases/download/embervale-cultivation-v0.4.3/embervale-cultivation-0.4.3.zip) · [SHA-256 checksums](https://github.com/sdfox945/Enshrouded-Mods/releases/download/embervale-cultivation-v0.4.3/SHA256SUMS.txt) · [Watch the gameplay GIF](https://github.com/sdfox945/Enshrouded-Mods/releases/download/embervale-cultivation-v0.3.2/embervale-cultivation-planting-demo.gif)

## Features

- Select a seedling or sapling to see a live planting grid with soil, occupied-spot and readiness indicators. The overlay shows grid size, effective spacing, and shortcuts.
- Match Enshrouded's placement cursor and snapping. The rows keep their world alignment while you turn and rotate 90° when you choose.
- Let the mod fit spacing to the selected plant's placement footprint, or set plant and row spacing independently. Use Crop patch, Orchard and Long row as starting points.
- Resize with the mouse wheel and plant the batch with **G + left-click**. Layouts support up to 96 spots and up to 32 seedlings in a single row.
- Plant single seedlings with plain left-click. After a batch, Cultivation reports how many attempted spots contain crops when Kiln can perform the check.
- Set one world-wide growth speed for planted crops and saplings from the Kiln Server menu.

## Installation and multiplayer

Install [Kiln](https://www.nexusmods.com/enshrouded/mods/301) **0.2.0-dev.32.37** or later with support for your Enshrouded build. Extract the ZIP if you downloaded it, then import its `.kiln` file in the Kiln Launcher. The standalone `.kiln` is the same package and imports directly.

| World | Installation |
| --- | --- |
| Solo or local | Import and enable the package in the Kiln client profile used to launch Enshrouded. |
| Player-hosted co-op | Use matching versions on the host's profile and on each client that wants the grid. |
| Dedicated server | Import and enable it on the server and on each client that wants the grid. Dropping the file on a local server's Mods page offers to install it in the active client profile too. |

The host or server checks each player's request and submits placement through the game's regular placement system. The server's existing join policy applies. Clients without Cultivation have no grid controls. The package has no separately distributed server component.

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

Green circles show matching soil, blue checkmarks show occupied spots, amber circles mean checking, pale dashes mean no soil reading, and red crosses show other unsuitable or unavailable spots. If the preview changes during confirmation, review the new result and click again.

## Configuration

In the game, open Kiln's **Mods** page, then **Embervale Cultivation → Config**. You can open Kiln with **Insert** by default. Choose a preset or edit the layout, then select **Apply layout**. Wheel changes are saved to the active Kiln profile as well.

| Setting | Range and default |
| --- | --- |
| Rows and plants per row | 1–32 each, up to 96 spots total. The default is 3 × 3. |
| Plant and row spacing | 0.5–8 m in 0.25 m steps, default 1 m on both axes. |
| Fit spacing to the selected plant | On by default. The configured distances act as minimums. Turn it off to use exact manual distances. |
| Presets | Crop patch resets to the 3 × 3 crop layout. Orchard uses 3 m between plants and 4 m between rows. Long row starts with 16 plants in one row. |

For manual editing, close the game and edit `embervale-cultivation-client.json` in the active Kiln profile's config directory. Profileless installs use `kiln/config/embervale-cultivation-client.json`. Layout values include `rows`, `columns`, `plantSpacing`, `rowSpacing` and `autoSpacing`. Restart with the same profile. Layout preferences are per client.

### Plant growth speed

As the local world host or a dedicated-server admin, open **Kiln → Server → Embervale Cultivation**. The page shows the current growth rate. Enter a multiplier from **0.25× to 20×** and select **Save growth speed**. For example, `4` sets the world rate to 4× normal speed. Enter `0` to use the world's own rate, the default for each world. The rate is shared by all players, including for seedlings planted with a plain click. Soil and the game's other growing conditions still apply.

The new rate applies live when the game schedules a growth stage. Stages that already have a timer keep their scheduled time. The override is saved with the current world and reapplied when it opens. For file-based configuration, use `growthMultiplier` in `kiln/data/worlds/<world id>/config/embervale-cultivation-world.json` in the active Kiln data directory. Open the world once to let Kiln create the file. A regular game menu difficulty setting or an existing preset supplies the rate whenever the override is off.

## Compatibility and limitations

The author tested 0.4.3 in solo, player-hosted co-op and on a dedicated server. Logs confirm 0.4.3 on Windows Enshrouded 1.0.2.4 with Kiln dev.33. The dedicated server reapplied its saved 5× growth setting after restart. Guest permissions, joining without Cultivation on the client, and Linux/Steam Deck remain unverified.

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

The software is released under the [MIT license](../../LICENSE), included in the package as `SOFTWARE-LICENSE-MIT.txt`. Gameplay captures and promotional media are separate from the software license. OpenAI Codex generated most of the implementation, including overlay code, and helped draft public copy under Kelaren's direction. OpenAI ImageGen generated the Nexus promotional banner. Screenshots and the GIF are captures of Kelaren's gameplay.

## Development

Build from this directory with the Kiln dev.32.37 MDK and .NET 10. Put the MDK NuGet packages in `.kiln-feed/` beside the project or configure the local feed in `nuget.config`. Run `kiln build` and `kiln pack`. See the [development changelog](CHANGELOG.md) for earlier versions.
