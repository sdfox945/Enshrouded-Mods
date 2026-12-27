# Enemy Weakness HUD 0.5.0

See the HUD on multiple enemies without aiming at each one. Use Enshrouded’s weapon tooltip icons or switch to the original mod icons, and choose how damage indicators are colored.

## Changes since 0.4.5

- **Show Visible Enemies** adds overhead readings for eligible nearby enemies in view, including before combat. The aimed or locked target gets priority. Client and server caps still apply, up to eight overhead targets. The mode uses the server’s configured range and voxel visibility checks.
- **Color by Damage Type** gives each damage type its own color. An up arrow indicates weakness, a down arrow indicates resistance, a cross indicates immunity, and a dash indicates neutral damage. Effect-based coloring remains the default.
- **Use Game Damage Icons** defaults on and uses all eight damage glyphs from Enshrouded’s weapon tooltips. Turn it off to use the original mod icons. The original icons also appear when the game artwork is unavailable. The in-game legend follows the selected appearance.

## Verification

- The author confirmed all three options in dedicated gameplay on Kiln dev.33.35. The gallery shows the game icons in both HUD views and three enemies overhead with damage-type colors. Client and server logs reported zero HUD faults during the reviewed sessions.
- All 21 isolated dedicated-server tests passed on Kiln dev.33.30. They covered overhead target caps, selecting nearby enemies without aiming, voxel occlusion, and the wildlife regression suite.
- All 26 offline checks passed on each of Kiln dev.32.25 and dev.33.35. Coverage included the independent icon and color choices, draw commands for both views, and request compatibility. The ZIP imported successfully into an isolated Kiln library.

## Installation

Import the ZIP or standalone .kiln in Kiln. The package targets Mod API 0.2.49 on supported Windows game builds. Update both the dedicated server and clients to use Show Visible Enemies. The new targeting and color modes are off until enabled in the client’s HUD settings. Live verification for this release covers dedicated play. Solo and player-hosted co-op remain unverified for 0.5.0.
