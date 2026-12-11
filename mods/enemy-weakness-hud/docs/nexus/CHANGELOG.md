# Enemy Weakness HUD 0.2.4

## Added

- Enemy level numbers appear to the left of the overhead health bar and beside the enemy's name in the crosshair panel.
- Enemy Level Color Threshold sets the minimum difference for green or red. It defaults to 5 and can be set from 1 to 10. At the default, enemies five or more levels lower are green, those five or more levels higher are red, and levels within four are off-white.
- Show Enemy Level and Color Enemy Levels can be turned off separately in Kiln client settings.

## Fixed

- Fixed HUD updates being discarded on dedicated servers when Kiln adds padding to network messages.

## Compatibility

- Requires Kiln Mod API 0.2.49 or later on a supported Windows game build. The level displays were verified in-game, and the same gameplay code passed a dedicated-server join on Kiln dev.32.36. Player-hosted co-op remains unverified.
