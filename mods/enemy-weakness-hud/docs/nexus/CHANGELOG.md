# Enemy Weakness HUD 0.4.5

This release improves aiming at small tameable wildlife and shows the names of six wild dogs and cats on both HUD displays.

## Changes since 0.4.2

- The camera fallback checks lower body positions when the normal aim trace misses small tameable animals. The server still checks voxel line of sight.
- Wild dogs and cats can show their name and taming progress when the game reports no health pool. The HUD omits the health bar in that case.
- Ruffles, Pompom Jr., Ikko, Captain Whiskers, Tyger, and Sapphire use their pet names when the creature catalog supplies a generated label.

## In-game verification

- On 0.4.4, the author confirmed that dogs and cats appeared on the HUD. The wildlife targeting and visibility fixes are included in 0.4.5.
- On 0.4.5, the author confirmed that pet names appeared correctly. The screenshot shows Ikko by name on both displays, with three overhead hearts and Wild · Calm in the crosshair panel. The client and dedicated server ran matching 0.4.5 packages on Kiln dev.33.35 and reported zero HUD faults in the logs reviewed.

## Automated verification

- All 19 isolated dedicated-server tests passed on Kiln dev.33.30. They checked the six pet names in both display readings, taming data for animals without a health pool, passive wildlife permissions, and blocked voxel line of sight.
- All 24 offline checks passed on Kiln dev.33.30. The build completed without compiler warnings or errors, and the ZIP imported into an isolated Kiln library.

## Installation

Import the ZIP or standalone .kiln in Kiln. The package targets Mod API 0.2.49 on supported Windows game builds. For dedicated play, update the server and each client that uses the HUD. Enable Show Taming Progress on the client and Allow Passive Wildlife Inspection on the server to see taming details while aiming at passive wildlife. The live checks above covered dedicated play. Solo and player-hosted co-op remain unverified for 0.4.5.
