# Nexus Mods changelog

## 0.4.1

- Dismiss one eligible food, drink, flask, or buff scroll effect early. The host or server admin enables this option, which defaults to off.
- Open Buffs directly from the pause menu when the mod is installed in your game profile. Food poisoning and other protected effects stay active.
- Wait for Kiln's Server windows service so the settings and Buffs pages appear when hosting a world.

## 0.3.0

- Added a separate **Timed consumable duration multiplier** for supported flasks and buff scrolls in the Kiln Server menu. It defaults to 1x and applies the next time you use a supported item.
- Both timed effects of the Mysterious Flask scale together. Food, drink, instant potions, and bandages keep their existing behavior.

## 0.2.0

- Added **Keep food buffs on death** in Kiln's Server menu. It defaults to off.
- Enable it before eating or drinking. Only buffs gained after the toggle is enabled carry through death on their existing timers.

## 0.1.0

Initial release

- Adjust food buff durations from 0.5x to 10x normal duration, with a 4x default.
- Change and save the multiplier in Kiln's Server menu or the server config. Newly consumed food uses the new value.
- Apply the configured multiplier once world settings are ready in solo or on a dedicated server.
