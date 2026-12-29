# Enemy Weakness HUD changelog

## 0.6.0

- Track Focused Light (up to 3 stacks) and Corruption (up to 5 stacks) on the overhead HUD and crosshair panel.
- Use the game’s status icons or the mod’s fallback icons. Toggle each effect and each display under Enemy Marks.
- Server admins can turn off Allow Enemy Marks under Access. Update both the server or host and HUD clients to 0.6.0 to see marks.

## 0.5.1

- Restored the illustrated pause-menu legend for the game and classic damage icons, including Color by Damage Type.
- Replaced font-dependent weakness and resistance triangles with artwork so both markers display correctly.

## 0.5.0

- Added an opt-in Show Visible Enemies setting for overhead readings before aiming at enemies or entering combat. Client and server target limits still apply.
- Added Color by Damage Type as an independent option. The arrow, cross, or dash still indicates the damage effect.
- Use Enshrouded's weapon tooltip damage icons by default. Turn off Use Game Damage Icons to use the original HUD icons. The HUD also uses those original icons when game artwork is unavailable.
- Dedicated gameplay on Kiln dev.33.35 confirmed all three options. The isolated dedicated-server suite passed all 21 tests on dev.33.30.

## 0.4.5

- Show the pet names Ruffles, Pompom Jr., Ikko, Captain Whiskers, Tyger, and Sapphire on both HUD displays when Kiln supplies a generated wildlife label.
- Dedicated testing confirmed all six names in server readings on Kiln dev.33.30. The author confirmed in-game naming on dev.33.35, with Ikko shown on both displays.

## 0.4.4 (test build)

- Fixed wild dogs and cats disappearing from both displays when the game reports no health pool. Aimed tameable wildlife can show its name and taming details without a health bar.

## 0.4.3 (test build)

- Improved camera targeting of cats and other tameable wild animals by checking their lower body when the normal aim trace misses. The server still checks voxel line of sight before showing a reading.

## 0.4.2

- Show the animal's alert level alongside taming progress. An overhead yellow question mark signals Alert and a red exclamation mark signals Danger. The crosshair panel shows Calm, Alert, or Danger alongside the action when the game provides the alert level.
- The author confirmed the alert indicator appeared during dedicated gameplay on Kiln dev.33.26. The client and server logs reported zero HUD faults. Offline coverage included both warning levels and clearing the warning when calm.

## 0.4.1 (preview)

- Creature parts without damage susceptibility no longer interrupt HUD updates. Aiming at such a part can resolve to its parent.
- Sync server settings to connected clients so their Kiln settings page shows the server's active values.
- 13 lab checks and 7 additional offline checks passed on each of Kiln dev.32.25 and dev.33.11. The author verified the Sporehead fix, live settings sync and the taming status display in-game.

## 0.4.0 (test build)

- Added **Show Taming Progress**, an off-by-default client option. See hearts and completed steps above an aimed tameable animal and the step count and taming status in the crosshair panel.

## 0.3.1

- Server On/Off controls save and apply in one click. Numeric limits still have Apply buttons.
- Added **Show Player Health Overhead** for nearby players, including allies, independently of PvP.

## 0.3.0

- Added **Show PvP Opponents**, a server option that starts off. Shows hostile players' names, levels, and health in both HUD displays.
- Keep recent PvP opponents overhead for the configured combat target duration, subject to current hostility, distance, and visibility checks.

## 0.2.5

- Grouped and clarified client and server settings. Existing values are migrated and the original files are backed up.
- Split overhead damage icon scaling from the health, stun, level, and lock marker group. Both start at the saved overhead scale.
- Added independent health text modes for the overhead bar and the new optional crosshair panel health bar.
- Added an option to keep the crosshair panel on a locked target during combat. Panel pinning and the panel health bar default off.
- Added a server option to show aimed-at passive wildlife on both HUD displays.

## 0.2.4

- Added enemy level numbers beside the overhead health bar and in the crosshair panel.
- Added a client setting for the minimum level difference that turns the number green or red. It defaults to 5 and can be set from 1 to 10. Smaller differences appear off-white.
- Fixed HUD updates being discarded when Kiln pads dedicated-server network messages.

## 0.2.3

- Fixed the HUD disappearing after locking on in a solo world.
- Added eight placement options for the crosshair details panel.

## 0.2.2

- Updated the Fire, Poison, and Shroud symbols and the in-game legend.
- Added an optional, resizable center aim dot and a lock-on reticle beside the selected target's health bar.
- Let the server use camera aim for the detailed panel when the stock crosshair trace misses.

## 0.2.1

- Added a visual legend to the in-game pause menu with the damage symbols, effect markers, health bar, and stun gauge.

## 0.2.0

- Extended the supported display distance to 160 m, with a 100 m default for new configurations.
- Added ranged aim fallback for the overhead strip and made the two HUD size settings independent of Kiln's menu size.
- Added a stun gauge, a health-only strip for destructible enemy spawners, and health bars for enemies with neutral defenses.

## 0.1.1

- Changed package metadata so the launcher offers to add the client copy when installing the server copy.

## 0.1.0

- Added the aim panel, combat overhead health strip, weaknesses, resistances, and immunities.
- Added live dedicated-server readings and separate in-game settings for players and server administrators.
