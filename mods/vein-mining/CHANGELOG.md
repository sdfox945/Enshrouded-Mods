# Vein Mining changelog

## Vein Mining 0.6.5

- Skip invalid aim samples, including rays longer than Kiln's 256 m limit, so a bad camera reading cannot repeatedly fault the mod.

## Vein Mining 0.6.4

- Updated for official Kiln dev.33.3 and Mod API 0.2.61.
- Keyboard and controller slots on the same binding now share an activation gesture, with existing remaps retained. Toggle resolves once on a quick press and release. Hold continues until the last accepted input is released.

## Vein Mining 0.6.3 development build

- Updated the build and manifest to official Kiln dev.32.37 and Mod API 0.2.56.
- Reused the pickaxe target buffer and reduced temporary allocations during strike checking, radius searches, and excavation. Whole Vein reuses its most recent chunk lookup and keeps the existing tick limits.
- Removed redundant preview pushes during held-input renewals. Joined clients can still request the current server preview.
- Retained the first-voxel pickaxe ray, completed-strike check, and exact protected excavation geometry.

## Vein Mining 0.6.2

- Added a searchable shared Excavation list for Tunnel, Stair Up, and Stair Down alongside the Vein material list. Previously saved per-mode rules carry forward.
- Added excavation width and headroom in half-meter steps with the original floor position and default clearance.
- Added opt-in sticky toggle through tool swaps and gliding, plus rebindable controller mode cycling and optional activation.
- Added Deep Mud as a material search alias for Springlands Dirt.

## Vein Mining 0.6.1

- Initial public release of the combined Vein Mining package.
- Includes Whole Vein and radius mining, Tunnel and Stair modes, a configurable mode picker, and live admin settings for materials, XP, and extra tool wear.
- Includes the MIT software notice. The combined package carries forward existing Vein Mining settings and imports legacy Keys preferences on first use.

## Vein Mining 0.6.0

- Combined Vein Mining and Vein Mining Keys in one package for the game client and dedicated server.
- Routed the solo and co-op host's hotkey, mode picker, and crosshair hint through the local host. Joined players use Kiln networking.
- Retained the binding ID and added first-run migration of client preferences from the Keys add-on.

## Vein Mining 0.5.1

- Expanded the picker to additional mineable terrain from the game catalog, including Gold Coins. These materials are opt-in.
- Raised the tunnel limit to 32 meters and the stair limit to 32 steps. Longer excavation scans run across several server ticks.

## Vein Mining 0.5.0

- Added the in-game server admin panel and searchable per-material overrides for supported deposits.

## Vein Mining 0.4.0

- Included Active Mycelium and mineable Archaic Essence I–VII.
- Included Hold and Toggle controls, a scrollable mode selector, Tunnel and Stair modes, and optional extra durability wear.

## Vein Mining Keys 0.4.1

- Added nine mode picker positions and a 75–200% size range.
- Added a dark panel and a gold highlight for the selected mode.
