# Changelog

## 1.0.1

- Check gear after players acquire tools or weapons. Items acquired together share an inventory scan.
- Scan when players join and periodically catch existing gear and missed updates.
- Add dedicated-server tests for scan scheduling, native wear, and repair to the boosted maximum.
- Require Kiln dev.32.11 or newer (mod API 0.2.39). Existing multiplier settings carry over. The default is 2×.

## 1.0.0

- Initial [Nexus Mods release](https://www.nexusmods.com/enshrouded/mods/476).
- Package the server-only mod with its Kiln icon and installation instructions. The multiplier defaults to 2× and is configurable from 1× to 100×.
- Verified on an isolated Windows dedicated server with Kiln dev.32.15 and Enshrouded game data build 1317040.

## 0.1.0

- Initial local build with per-item scaling for tools and weapons, a configurable multiplier, and wear-percentage preservation.
- Verified on an isolated dedicated server with Kiln dev.31.33. Later smoke-tested on dev.32.14.
