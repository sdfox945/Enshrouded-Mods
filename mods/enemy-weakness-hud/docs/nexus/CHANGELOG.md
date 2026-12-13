# Enemy Weakness HUD 0.3.1

## Added

- Show PvP Opponents displays a hostile player's name, level, and health in both HUDs. Opponents you recently fought can stay overhead for the Remember Combat Targets duration, subject to the server's current hostility, distance, and visibility rules.
- Show Player Health Overhead displays nearby players, including allies when PvP is off. Both player display options are off by default.

## Changed

- On the dedicated server settings page, On/Off controls save and apply in one click. Numeric settings still use Apply.

## Compatibility

- Requires Kiln Mod API 0.2.49 or later on a supported Windows game build. Install the same package on the dedicated server and clients using the HUD.
- The author tested the player HUD and server controls in game. Both sides of the dedicated join ran the same 0.3.1 gameplay code on Kiln dev.32.37. Player-hosted co-op remains unverified.
