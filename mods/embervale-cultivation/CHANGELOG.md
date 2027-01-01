# Changelog

## 1.0.0

- Increase the gap between preview and pinned-grid status lines and the shortcut keycaps.
- See the stable player-facing changes in [the release changelog](docs/nexus/CHANGELOG.md).

## 1.0.0-rc.1

- Redesign the planting panel for previews, active planting, recovery, pinned grids and verification.
- Show the configured planting delay, confirmed progress and active input holds in the panel.

## 0.6.0-dev.7

- Show each grid's total capacity and center-to-center dimensions.
- Defer uncertain on-foot targets and pause new inputs during observed dodges. Add optional jump and dodge protection.
- Explain seedling-count discrepancies and record unmatched placement coordinates when planting diagnostics are enabled.

## 0.6.0-dev.6

- Apply a world's saved seedling reach setting when stock item data becomes ready.
- Return closer to verify a grid after planting beyond survey range. Keep unfinished grids pinned through the system menu.
- Add recommended planting intervals for Spark mode and on foot, and clarify what the hotbar scroll hold protects.

## 0.6.0-dev.5

- Set the planting delay to 180 ms by default. The minimum is 160 ms to reduce missed placements.
- Clarify what the hotbar hold protects and report when a seedling change interrupts planting.

## 0.6.0-dev.4

- Add an optional hotbar lock while planting grids.
- Recheck original grid spots when moving closer and refresh the planting target when the cursor reports uncertain occupancy.
- Add a world setting to remove the placement-distance check from supported stock crop and tree seedlings.

## 0.6.0-dev.3

- Prepare each grid placement through the stock building cursor where supported. Pause and resume when the live targeting fallback loses suitable ground.
- Use three-dimensional Spark reach estimates and recheck unfilled positions after moving closer.
- Plant across adjacent rows to reduce long jumps between placement targets.

## 0.6.0-dev.2

- Restore consistent planting cadence by processing placement feedback in the background.
- Retry a busy end-of-pass ground check once without resending plants.

## 0.6.0-dev.1

- Pace planting by server feedback and verify open spots before retrying.
- Remember confirmed plants throughout a batch and pinned follow-ups, including crops harvested during planting.
- Hold unresolved spots when selected-stack changes make retries uncertain. Separate placements, crops still present and stack changes in the diagnostics.
- Flag spots near the estimated planting reach.

## 0.5.13

- Keep incomplete planting grids pinned so players can move closer and fill the gaps without realigning the plot.
- Remember confirmed plants across follow-up batches on the pinned grid.

## 0.5.12

- Add an optional Planting diagnostics setting to log ground checks, placement requests and server feedback.

## 0.5.11

- Start the final ground check when you click a ready grid during its background refresh.
- Keep the checked grid visible after planting so you can retry the remaining open spots.

## 0.5.10

- Keep confirmed plants out of grid retries, even when a follow-up crop survey misses them.
- Plant spots that are still ready when part of the grid changes after previewing it.
- Plant trees across regular and fertile Springlands Dirt in the same grid.

## 0.5.9

- Include Harvest Sweep recipe tracking at startup so hovering over the Alchemist recipes can clear their New marks on the first launch.

## 0.5.8

- Set each Harvest Sweep tier's forward reach and total width independently in the Kiln Server menu. Defaults are 16, 24 and 32 m of reach, with a world-wide limit of 64 m reach and 15 m total width per tier.
- Apply the saved dimensions to the sweeping scythe, harvesting and loose-item pickup on the next cast.

## 0.5.7

- Planting starts at the configured interval (160 ms by default). The first pass slows down when recent server results show repeated misses.
- Show how many ready spots the selected hotbar stack can plant, and cap the confirmed batch to that stack when the server can read it.

## 0.5.6

- Let each Harvest Sweep finish checking loose items in its path even when the harvest scatters more stacks than the old per-cast pickup limit.

## 0.5.5

- Harvest Sweep collects loose items along the cast's path after harvesting. Auto Loot is optional.

## 0.5.4

- Default to 160 ms between planting requests. Existing saved planting intervals are kept.

## 0.5.3

- Raise the world-wide growth override cap to 100×.
- Widen Harvest Sweep II and III to 4 m and 7 m, increase their respective target caps to 24 and 48, and show the sweep's edges with green trails.
- Remove the pale backdrop from the Harvest Sweep icon and register all three existing spells with the game's inventory knowledge system.
- Check both the crop root and its visible growth stage when flagging nearby crops. Report unavailable crop detection and include elapsed time in grid planting logs.

## 0.5.2

- Add an original Harvest Sweep inventory icon and a green swirl that shows the width of each tier.
- Use Kiln's native settings form with one set of controls and keep the three grid presets as action buttons.
- Flag nearby planted crops when a grid is slightly offset, and refresh the preview while the cursor stays in place.

## 0.5.1

- Measure the planting delay from dispatch and retry verified empty spots at no less than 300 ms. A fast first pass can recover gaps without repeating the same fast pace.

## 0.5.0

- Add a client setting for the time between placements in a planting batch.
- Add three Alchemist tiers of Harvest Sweep. Aim the spinning green scythe down a row to harvest mature planted crops using the game's chopping or gather action.
- Custom spells require joining players to have Kiln. Use matching Embervale Cultivation versions for the grid and the spinning scythe preview.

## 0.4.3

- Measure grid reach horizontally from the active Airborne Architect Spark, with 5 m of leeway for planting previews and the vertical survey limit.

## 0.4.2

- Mark grid spots beyond the seedling's placement reach when the game's item data exposes it.
- Recheck batch placements and retry still-empty, reachable spots once, leaving occupied and unsuitable spots alone.

## 0.4.1

- Fix the growth settings window failing to open in the Kiln Server menu.

## 0.4.0

- Add one world-wide growth speed setting for planted crops and saplings in the Kiln Server menu. Hosts and server admins can set 0.25× to 20×, or leave the world’s existing rate in control. Existing stage timers finish at their scheduled times.

## 0.3.2

- Initial public release of Embervale Cultivation with the automatic planting preview, plant-specific spacing, manual layout controls and presets, soil and occupancy markers, and batch planting with outcome checks.

- Read the planting cursor in a Kiln task when a solo or hosted world runs the client callback outside Kiln's tick scope. This keeps the grid and shortcuts visible in those worlds.

## 0.3.1

- Keep the selected plant's fitted spacing while the preview moves and checks new soil.
- Reduce the control panel size and move it up to clear the game's planting hint.

## 0.3.0

- Fit plant and row spacing to the selected seedling's placement footprint. Keep stored spacing values as minimums and offer a manual mode for matching existing beds.
- Show existing crops on the grid and check how many attempted spots contain crops after planting.
- Space out placement requests and show the effective distance between plants in the preview.

## 0.2.2

- Let Kiln offer the client copy when you drop the package onto a local server's Mods page. The manifest uses Kiln's inferred client setting so the server's existing join policy applies.

## 0.2.1

- Compare terrain palette IDs so valid farm soil can pass the grid survey. Retry temporary query limits and distinguish unreadable ground from a known blocked spot.
- Make spot markers larger and give the shortcuts a high-contrast panel with keycaps and soil results.
- Keep the grid aligned as you turn. G + R rotates the rows 90 degrees while game snapping controls placement position.

## 0.2.0

- Show the grid automatically for a selected seedling or sapling.
- Detect the game's active building item on the client and server, including Tomato and Bell Pepper Seedlings.
- Anchor the grid to Enshrouded's resolved placement cursor, including native snapping.
- Hold G and scroll to resize the row length. Add Shift to resize the row count. Hold G and left-click to plant the preview. Plain scroll and click retain their game actions.
- Save resized layouts to the existing client configuration.

## 0.1.0

- Adopted the Embervale Cultivation name and `embervale-cultivation` mod ID. Saved layouts and key bindings migrate from the earlier development build.
- Added a locked in-world grid preview with separate controls to move, rotate, clear and plant.
- Added independent row and column counts and separate plant and row spacing.
- Added crop patch, orchard and long row presets.
- Added server-side terrain sampling and placement through the game's normal input.
