# Changelog

## 0.3.0

- Added a separate **Timed consumable duration multiplier** in the Kiln Server menu. It defaults to **1×** and applies to supported flasks and buff scrolls used after saving.
- Scales both timed effects of the Mysterious Flask together. Instant potions, bandages, and food and drink keep their existing behavior.

## 0.2.0

- Added an opt-in **Keep food buffs on death** toggle in Kiln's Server menu for normal food and drink buffs.
- Enable the toggle before eating or drinking. It applies only to buffs gained after it is enabled.

## 0.1.0 — December 11, 2026

- Added a food buff multiplier from 0.5× to 10× for solo and dedicated worlds, with a 4× default.
- Added a Food Buff Duration page in Kiln's Server tab for hosts and server admins to edit the multiplier in-game.
- Wait for Kiln's world settings before applying the configured multiplier at startup.
- Added live config updates for newly applied food buffs. Unloading restores the previous world multiplier if the mod's value is still active.
