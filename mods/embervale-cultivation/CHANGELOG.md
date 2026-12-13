# Changelog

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
