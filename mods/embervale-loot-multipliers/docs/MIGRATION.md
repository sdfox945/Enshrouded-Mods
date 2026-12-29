# Loot Overhaul configuration mapping

The source schema is the verified combined Loot Overhaul 0.7.1 development package and its matching loot implementation. The same loot mapping applies to Embervale Loot Multipliers 1.0.0. The old host file is `kiln/config/loot-overhaul-server.json` and the new host file is `kiln/config/embervale-loot-multipliers-server.json`. Launcher profiles resolve the same filenames under the active profile’s config directory. Neither mod’s install path determines which profile is active.

For an existing standalone ELM installation, keep the host configuration and local appearance preferences. Missing production and mining values default to 1×. No preset is applied. If a production batch exceeds its full storage capacity, the host keeps the requested values for review and uses safe fallback behavior. [Capacity and safe edits](SETTINGS_AND_PRODUCTION.md#production-capacity-and-safe-edits)

| Farm animals | Fruit trees | Controls |
| --- | --- | --- |
| `animalProduceMultiplier` | `fruitTreeProduceMultiplier` | Yield per refill |
| `animalStorageMultiplier` | `fruitTreeStorageMultiplier` | Finite storage capacity |
| `animalProductionSpeedMultiplier` | `fruitTreeProductionSpeedMultiplier` | Refill frequency |

Every loot field below copies to the same JSON path in the new file. Preserve values specified by the administrator, including `false`, zero and empty arrays. The [example](../config/embervale-loot-multipliers-server.example.json) contains all destination defaults. Local solo and co-op settings are authoritative host settings in that same file. There is no separate loot-client settings file.

| JSON path | Type and accepted range | Default | Meaning |
| --- | --- | --- | --- |
| `enabled` | Boolean | `true` | Master switch for rarity changes, including tier overrides |
| `chestQuality` | Integer 0–200 | `100` | Chest quality boost percent |
| `bossQuality` | Integer 0–200 | `100` | Boss quality boost percent |
| `enemyQuality` | Integer 0–200 | `100` | Enemy quality boost percent |
| `enemyDropMultiplier` | Integer 1–10 | `1` | Fixed enemy drops |
| `wildlifeDropMultiplier` | Integer 1–10 | `1` | Fixed wildlife drops |
| `beehiveDropMultiplier` | Integer 1–10 | `1` | Honey and wax from wild hives |
| `fishingCatchMultiplier` | Integer 1–10 | `1` | Kept rod-caught whole fish |
| `logDropQuantities` | Boolean | `false` | Host reward quantity diagnostics |
| `hollowHallGoldChests.enabled` | Boolean | `true` | Original Hollow Hall gold rule |
| `hollowHallGoldChests.rareWeight` | Number 0–100 | `5` | Relative Rare weight |
| `hollowHallGoldChests.epicWeight` | Number 0–100 | `10` | Relative Epic weight |
| `hollowHallGoldChests.legendaryWeight` | Number 0–100 | `85` | Relative Legendary weight |
| `silverChests.enabled` | Boolean | `true` | Original silver chest rule |
| `silverChests.epicMultiplier` | Number 0–10 | `1.5` | Relative Epic multiplier |
| `silverChests.legendaryMultiplier` | Number 0–10 | `1.5` | Relative Legendary multiplier |
| `eliteEnemies.enabled` | Boolean | `true` | Original elite enemy rule |
| `eliteEnemies.epicMultiplier` | Number 0–10 | `1.5` | Relative Epic multiplier |
| `eliteEnemies.legendaryMultiplier` | Number 0–10 | `3` | Relative Legendary multiplier |
| `foggerBoss.enabled` | Boolean | `true` | Original unarmored Fogger rule |
| `foggerBoss.epicWeight` | Number 0–100 | `20` | Relative Epic weight |
| `foggerBoss.legendaryWeight` | Number 0–100 | `80` | Relative Legendary weight |
| `bonusRewards.enabled` | Boolean | `false` | Personal bonus gear master switch |

The scales and rarity rules are independent. At 100% the quality controls preserve the original configured weights on the legacy tables. The older table-specific settings still apply where configured. An enabled all-zero gold or Fogger rule leaves its underlying table in effect and logs a warning. File-only weights and multipliers accept fractional values.

| Tier | Custom rarity path, default `[]` | Personal bonus path, default `[0, 1]` |
| --- | --- | --- |
| Wooden chests | `tierOdds.woodenChests` | `bonusRewards.woodenChests` |
| Silver chests | `tierOdds.silverChests` | `bonusRewards.silverChests` |
| Gold chests | `tierOdds.goldChests` | `bonusRewards.goldChests` |
| Weak enemies | `tierOdds.weakEnemies` | `bonusRewards.weakEnemies` |
| Regular enemies | `tierOdds.regularEnemies` | `bonusRewards.regularEnemies` |
| Tough enemies | `tierOdds.toughEnemies` | `bonusRewards.toughEnemies` |
| Elite enemies | `tierOdds.eliteEnemies` | `bonusRewards.eliteEnemies` |
| Bosses | `tierOdds.bosses` | `bonusRewards.bosses` |
| Shared Gold & Boss | `tierOdds.sharedGoldAndBoss` | Uses the bonus rule for the actual source tier |

Tier odds allow an empty array for the established balance or exactly five integers 0–100 totaling 100, in Common through Legendary order. A bad list falls back to current balance. Bonus pairs are `[chance, pieces]` with integer chance 0–100 and pieces 0–10. An invalid pair is inactive. Missing entries take typed defaults. Schema keys are case-insensitive and the parser accepts comments, trailing commas and quoted numeric values where numeric types are expected. Numeric range values in the file are clamped when loaded. Invalid individual typed entries fall back. Syntactically unreadable files preserve the last active snapshot and block UI writes. No additional loot aliases or startup import paths were found. Loading an existing file leaves its bytes intact. UI edits replace the selected value and preserve other JSONC content.

## Separate authorized migration

1. Identify and back up the exact combined host and client configs used by the intended installation, along with matching world and Kiln saves if it contains Crucibles.
2. Project supported loot keys only, using the mapping above. Record unknown, duplicate, ill-typed and out-of-range values before generating new files. Keep the old config intact and verify the loaded values against the backup, including zero and disabled settings.
3. Send the entire `crucible` section and the old client’s `gearBenchScale` to the Reforged migration. They have separate destinations determined by Reforged. A queue of unclaimed personal bonus gear lives in the old world session, so claim it before retiring that session.
4. Review permission overrides. `loot-overhaul.settings.edit` becomes `embervale-loot-multipliers.settings.edit`. Move only the intended editors and leave the default administrator policy in place. Stop the host before changing its active package set. Confirm both independent packages before deploying to a world that already uses Crucibles.
