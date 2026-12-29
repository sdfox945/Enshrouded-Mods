# Embervale Loot Multipliers

Embervale Loot Multipliers by Kelaren tunes loot quality, drop quantities, terrain mining yields and recurring farm production in Enshrouded. **1.0.0** requires stock **Kiln 0.2.0-dev.33.40** or a newer compatible release with Mod API **0.2.81** or later. [Settings and production](docs/SETTINGS_AND_PRODUCTION.md) · [Mining coverage](docs/MINING_091.md)

[Nexus Mods](https://www.nexusmods.com/enshrouded/mods/595) · [GitHub release](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/embervale-loot-multipliers-v1.0.0)

## Installation model

1. Stop the game or dedicated server. If you downloaded the ZIP wrapper, extract the enclosed `.kiln` archive.
2. Import the `.kiln` in Kiln Launcher and enable it in the dedicated instance or local game profile. For a manually managed instance, place it in the active Kiln mods directory.
3. Keep a single ELM version in the active mod set. Preserve your existing config, then start the game or server. Joining players use the host’s gameplay rules.

ELM declares no required client component. If your server uses `modSync: refuse`, add `embervale-loot-multipliers` to `optionalMods` in its Kiln `network.json` to admit Kiln clients without ELM. Any independent server policy requiring Kiln still applies. [Kiln network settings](https://github.com/Kiln-Team/kiln/blob/v0.2.0-dev.33.40/docs/kiln/network.md)

- **Dedicated host and standard administration.** Install ELM on the dedicated instance. On an administrator’s Kiln client, enable server windows and open **Insert → Server → Embervale Loot Multipliers**.
- **Enhanced dedicated administration.** Install this ELM build on both the dedicated host and the administrator’s local Kiln profile. After joining, open **Insert → Settings → Embervale Loot Multipliers → Open Loot Multipliers Settings**. The editor loads the host’s configuration into Overview after checking `embervale-loot-multipliers.settings.edit`. The standard Server menu remains available when enhanced versions differ.
- **Solo or player-hosted co-op.** Install ELM in the hosting Kiln profile. Open the same **Settings** entry after loading the world. Ordinary joining players can use the host’s settings without an ELM install.

Before switching, stop the host and remove the old combined `loot-overhaul` package from the active mod set. Kiln declares the packages incompatible. If the world contains Ember Crucible stations, validate the independent Embervale Reforged upgrade and retain the matching world and Kiln save backups before switching. The loot package installs independently from Embervale Reforged.

## Configure the host

Enhanced rarity tuning is on by default. Drop, mining and production multipliers start at 1×, and personal bonus gear starts off. The full **Vanilla** preset also turns off ELM rarity tuning.

- Edit `kiln/config/embervale-loot-multipliers-server.json` in the active host’s Kiln config directory. See the [default example](config/embervale-loot-multipliers-server.example.json) and [field-by-field migration mapping](docs/MIGRATION.md). Admin values from the combined project need a separate migration.
- Both editors write the same host file. File edits are picked up by the host polling loop. Rarity and drop table changes apply to new rolls where Kiln supports reauthoring live. Mining changes are saved immediately and apply when the host process restarts.
- The enhanced editor keeps a single draft across all eight pages. **Back** keeps edits. **Cancel**, **Close**, and **Refresh** ask before discarding unsaved edits. **Apply Changes** validates and saves the draft together.
- Use **Appearance** in the enhanced editor header to follow Kiln or set a local ELM size and text preference. If you keep Kiln at 75%, **Custom → Standard (100%)** enlarges ELM alone. **Reset ELM appearance** on the Kiln Settings entry restores the local defaults.
- **Loot tuning** controls rarity adjustments. Chest, boss and enemy quality range from 0–200%, with 100% using the established expanded balance. Per-tier odds use five whole percentages totaling 100 and take priority for their tables. Gold chests and bosses share two tables. Wooden chests also share a table with pearl clams.
- **Drop quantity** has four independent controls at 1× by default, with a 1×–10× range. Enemy and wildlife multipliers apply to eligible fixed stackable drops with stack caps. Tables shared with world containers or across enemy and wildlife sources retain their quantities. Wild hives yield extra honey and wax as pickups. Kept rod catches add extra whole fish of the same species up to available inventory room. Fishing treasure, Wet Boots, fish gathered in the world and crafted Honey Beehive production retain their existing behavior.
- **Personal bonus gear** is off by default. Set a chance and piece count per chest or enemy tier. Fresh chest rolls can reward the opener. Enemy and boss kills can reward each recent contributor within 80 metres. The game’s loot catalog and the character’s level and skill investment guide the eligible draw. Use `/lootbonus claim` to collect any pieces still queued while the same world session is active.
- **Log actual drop counts** reports observed corpse contents, pickups, beehive extras and fish deliveries to the host log. It is off by default. Use it to check interactions with the game’s Loot Amount slider or another reward mod before choosing production settings.
- **Animal production** and **Fruit trees** independently adjust yield, natural storage capacity and production speed. All six values default to 1× and accept whole multipliers through 10×. Changes apply to future refills on supported farm variants and planted refill templates. The editor shows theoretical output where Kiln provides template data.
- **Mining** has seven independent 1×–10× controls, each defaulting to 1×. **Effective Yields** shows stock-based projections and host-observed terrain rates. Boosts are approximate and apply only to allowlisted voxel deposits. [Coverage, rounding and restart behavior](docs/MINING_091.md)
- **Presets** include Builder and the **Mining only** scope. Preview a preset, load it into the draft, then apply. **Cancel** discards the draft. [Preset values](docs/SETTINGS_AND_PRODUCTION.md#presets)

## Compatibility and troubleshooting

- **Game settings and other loot mods.** The host’s native loot settings, item eligibility, and stack or inventory limits still apply where the game uses them. ELM edits eligible fixed drop counts and sends extra rewards only on its supported source paths. Two mods editing the same tables or rewarding the same source can stack or replace changes. Test overlapping boosts at 1× before combining them.
- **Mining and Vein Mining.** ELM changes the native exchange rate for allowlisted deposits. Vein Mining reads that rate from Kiln’s material catalog for its extra excavation. Integer rates round up, which makes some effective boosts smaller than requested. Check the Active rate after restarting the host. Hand-picked crops, wild forage, woodcutting, and private resource nodes are outside this release’s multiplier coverage. [Mining behavior](docs/MINING_091.md)
- **Other Embervale mods.** ELM can be installed independently of Embervale Reforged, Cultivation, Rising Threat, and Vein Mining. Cultivation’s growth and harvest tools are separate from recurring ELM production. Compatible mods can coexist, and mods writing the same loot or producer fields follow Kiln’s composition and load order.
- **Settings access.** Use the standard Kiln Server menu if the graphical connection is unavailable. Check the edit permission and host version. If a config edit fails, check the host log and correct the JSON or file permissions before retrying. **Reset ELM appearance** on the Kiln Settings page recovers the local layout.
- **Rollback or removal.** Back up the host config and stop the host. Replace the archive with the previous standalone ELM build, or remove it and restart. Keep the config for later use. Previously delivered items remain in the world and player inventories. Collect pending personal gear before shutting down if you want to keep it.

## Support and license

For reproducible issues, include your Enshrouded, Kiln and ELM versions, hosting mode, steps to reproduce and sanitized settings or logs. [Report an issue](https://github.com/sdfox945/Enshrouded-Mods/issues)

ELM code is licensed under the MIT License. Promotional artwork and third-party assets have separate terms. [License](../../LICENSE)
