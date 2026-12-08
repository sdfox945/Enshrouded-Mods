# Loot Overhaul changelog

This history records the mod's development builds. The versions below are recorded independently of Nexus publishing status.

## 0.5.0

- Added optional personal bonus gear with a chance and piece count for each chest and enemy tier, including bosses.
- Biases bonus gear toward the recipient's Warrior, Mage, and Ranger skill investment. Each piece rolls rarity independently.
- Added `/lootbonus claim` to collect bonus pieces waiting for backpack space during the current server session and mod load.

## 0.4.1

- Added Back navigation to the originating chest or enemy tier list, including the shared Gold and Boss page.
- Returning from review retains the draft rarity percentages.

## 0.4.0

- Added independent rarity percentages for chest tiers, enemy difficulty tiers, and the Gold and Boss shared tables.
- Added a 100% total check and the option to restore the current balance. Existing settings carry forward.

## 0.3.0

- Expanded loot tuning to wooden, silver, and gold chests and additional boss and enemy gear tables.
- Added global Chest, Boss, and Enemy Quality controls in Kiln's in-game Server tab, with stronger boosts on higher-tier sources.

## 0.2.4

- Added the native Kiln level stepper to the Gear Bench. Changing the target refreshes the material quote and clears confirmation.
- Added a standalone managed `.kiln` package built and checked on dev.32.25. The Windows bundle remained available for both components.

## 0.2.3

- Added persistent server loot settings for the existing Hollow Hall gold, silver, elite, and Fogger tables.

## 0.2.2

- Moved loot edits to the authoritative server world, resolving the refused edits clients had attempted against server loot tables.

## 0.2.1

- Added the Ember Crucible item icon rendered from its model. The placed station, recipe, and item IDs carried forward.

## 0.2.0

- Added the Ember Crucible and Gear Bench with paid rarity upgrades and level reforging. The Blacksmith crafts the station.
- Added the Windows native reforge companion for paying the recipe cost and applying the level change.

## 0.1.0

- Initial rarity weight edits for selected chests, elite enemies, and the unarmored Fogger boss.
