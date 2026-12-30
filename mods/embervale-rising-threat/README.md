# Embervale Rising Threat

Keep earlier regions challenging as your world's shared Flame Strength grows. At Flame 6, weaker ordinary enemies can rise to levels 26–28 by default. The game calculates combat stats and loot using the resulting enemy level.

## Install or upgrade

Download [Embervale Rising Threat on Nexus Mods](https://www.nexusmods.com/enshrouded/mods/598).

Use **[Kiln dev.33.40 or a compatible newer release](https://www.nexusmods.com/enshrouded/mods/301)**, Mod API **0.2.81** or later, on Enshrouded **1.0.2.5 Hotfix #9**. Extract the Nexus ZIP, stop the game or dedicated server hosting the world, and install `embervale-rising-threat-1.0.0.kiln` using Kiln Launcher or the server's `kiln/mods` directory. Replace the older archive when upgrading. Keep a backup of `embervale-rising-threat-server.json` and disable Enemy Leveler or other mods that set creature levels.

| Play mode | Install the package on |
| --- | --- |
| Dedicated server | The server only. An authorized administrator uses the native Kiln Server menu from a compatible Kiln client. Joining guests do not need their own copy of Rising Threat. |
| Solo | The local game profile that hosts the world. |
| Player-hosted co-op | The host's game profile. Guests can join without the package. |

After importing an update in Kiln Launcher, check that the intended version is enabled in the active host profile.

## Open the settings

1. Load into a world, press **Insert**, and select **Server**.
2. Under **Permissions**, turn on **Server windows — All worlds** and **On this server** for the current world. Both switches apply in solo too.
3. Scroll through **Offered**, select **Embervale Rising Threat**, then choose **Open Embervale Rising Threat**.

The local host can edit settings. Dedicated administrators need a compatible Kiln client and Kiln admin access or the `embervale-rising-threat.settings.edit` permission. The Server window holds the host's settings.

## Server settings

| Page | Controls |
| --- | --- |
| Overview & Scaling | Current Flame, ordinary/elite/boss targets, radius and the master switch. Raise weaker enemies (on), lower stronger enemies (off), 5 levels per Flame (1–10), target offset −2 (−20 to +20), maximum target 48 (1–50) and radius 80 m (20–120). Includes a five-tier draft preview. |
| Enemies | Fell, Scavengers, Vukah, hostile wildlife, other hostiles, dungeons, hostile summons, elites/minibosses and bosses, all on by default. Elite and boss offsets default to zero (−10 to +10). Lowering stronger bosses requires a separate switch, off by default. |
| Variation | On by default, with a 100% chance (0–100), up to 2 levels below and 0 above (0–10 each). Elite and boss variation default off. |
| Diagnostics | Optional detailed logs, current counts, world-session counts, service readiness and manual refresh. Diagnostics default off on a new config. |

**Save** applies the whole draft. **Back** and **Refresh** keep edits. Use Refresh to update the status and preview while editing. **Cancel** reloads the saved settings. **Reset Defaults** loads a draft after confirmation. Save applies it to the server. Each administrator has an independent draft. If someone saves first, Cancel reloads their current settings. Choose bounded values from dropdowns, or enter an exact radius or variation percentage in the numeric fields.

Starting with 1.0.1, Rising Threat creates `embervale-rising-threat-server.json` with all defaults when a world host starts and the file is missing. Version 1.0.0 creates it on the first **Save**. Existing configurations carry forward. Deleting the file while the world is running uses in-memory defaults. The next host startup or an explicit **Save** can recreate it.

- **Launcher profile on Windows** — `%LOCALAPPDATA%\Kiln\profiles\<profile-id>\config\`
- **Dedicated server** — the server's `kiln/config/` directory.
- **Manual install without a profile** — the game's `kiln/config/` directory.

Once the file exists, Kiln Launcher's **Configs** file list can show it as raw JSON for the applicable local profile or server. The in-game editor lives in **Server**.

If another program temporarily locks the JSON, close it and wait for the next settings check, or use **Refresh**. Invalid edits retain the last valid settings. An invalid file on first load suspends adjustments until the file is corrected.

## Coverage and level rules

Caravan escorts, patrol guards and pack followers can qualify when their guard relationship is verified. Naturally hostile wildlife and Vukah still qualify while temporary player skills make them passive or cause them to defend a player. Actual tames, domestic animals, pets, survivors, and player-owned summons keep their native levels.

**Scale hostile summons** covers independent stock combatants from hostile summoning attacks, including Critter Queen adds and necromancer skulls. Audited summons can qualify after their owner disappears. Authored trigger enemies such as Calcified Fell Soldiers use their ordinary enemy category.

The roster covers verified stock Fell, Scavengers, Vukah, hostile wildlife, Drak, Ancients, Skeletons and authored spitter plants. That includes hostile bats and ravens, some ordinary lore encounters, sleeping constructs once ready, and ordinary or elite Hollow Halls reinforcements. Supported bosses include Scavenger Deep Forest and Desert heavies, Vukah Bigfoot, Fell Monstrosities, Drak heavies and the Ancient Construct Heavy. The family, rank and dungeon switches all apply wherever the corresponding category is identified. Boss rank takes precedence over elite rank, so each actor receives one rank offset.

The primary combat bodies of Lord Vorgoth, the Fell Dragon and the Hollow Halls Cyclopes and giant lizard can qualify once their phases settle. Players, friendly and saved actors, weak points, linked combat parts and transition helpers remain protected. A runtime fallback covers independent hostiles verified by Kiln's native creature catalog, stock metadata and a combat arsenal. The dungeon switch uses template and any available spawn evidence, so a reused ordinary template can have incomplete dungeon information.

Player positions determine where the mod searches. Shared **Flame Strength** sets enemy targets independently of character levels and individual Flame Altar build-area upgrades. The base target is `clamp(Flame Strength × 5 − 2, 1, 48)` with the default settings. The maximum assigned level applies to levels Rising Threat sets. Naturally stronger enemies keep their levels unless lowering is enabled. Each enemy's native maximum also applies. Variation is stable for the life of the enemy and only affects upward adjustments. Lowering uses the target before variation.

Elite and boss offsets change their category targets before variation. Both offsets default to 0 and both rank variation switches default to off. At Flame 6, default targets are 26–28 for weaker ordinary enemies and 28 for elites and bosses. With optional offsets of +1 for elites and +2 for bosses, a range of two levels below and above, and both rank variation switches on, the previews are 26–30, 27–31 and 28–32.

| Flame | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Default target before variation | 3 | 8 | 13 | 18 | 23 | 28 | 33 | 38 | 43 | 48 | 48 |

An eligible living enemy can receive its first adjustment during spawning or combat once its native level, health and any phase are stable. The game recalculates health. An initialized creature normally keeps its remaining health percentage, while the engine's first initialization can fill health. Each incarnation keeps one completed decision, including a decision to leave its level unchanged. Flame and settings changes apply to new assessments. An eligible creature that was already loaded while scaling was off can receive its first adjustment when scaling is enabled. The dedicated-server test preserved an injured enemy's remaining health percentage within one HP. Rising Threat leaves both health and damage calculation to the game. Restarting the world with the feature disabled or its package removed restores native levels for newly loaded enemies.

## Loot and compatibility

The game generates all loot through its native systems. Level-dependent drops can reflect the enemy's resulting level. Fixed rewards and regional loot rules still apply. Rising Threat leaves loot tables, drop quantities, rarity, enhancement levels and equipment ceilings to the game and any separate loot mods.

[Embervale Reforged](https://www.nexusmods.com/enshrouded/mods/596) adds optional equipment upgrading. The default offset can leave room for upgrades, depending on the loot roll, character, Crucible tier and item. Compare gear by **base level** because unlocked enhancements can increase the displayed level. [Embervale Loot Multipliers](https://www.nexusmods.com/enshrouded/mods/595) adds optional reward and resource multipliers. Each companion mod has its own independent settings. When comparing native drops, turn off any separate enemy loot adjustment or bonus gear feature.

If the settings window is missing, resume the world, check both Server switches and scroll through **Offered**. The host log records settings registration and configuration readiness. When reporting a persistent issue, include the active mod and Kiln versions, your play mode, whether other Server windows appear, and relevant sanitized log lines.

If a level stays the same, check that the package is installed on the host, the menu shows a valid Flame Strength, and the enemy is in range. Previously assessed or naturally stronger enemies can keep their level. Rising Threat suspends scaling when Enemy Leveler is loaded and skips conflicting creature level overrides. Turn on Diagnostics and search the authority's `kiln/logs/kiln.log` for **Tracking**, **Nearby coverage**, **Deferred**, **Raised**, **Lowered**, **Post-write sample**, **Death container** and **Gear**. Tracking separates full records, queued work, completed decisions, and diagnostic saturation. Initial verification reports native health observations and unexpected level drift. When the corpse is the loot container, its log entry can link rewards to the stored decision.

## Removal and rollback

Stop the host before removing the package or replacing it with an earlier compatible archive. Keep a backup of the server settings file. Newly loaded enemies use native levels after removal and restart. Collected gear remains in your inventory.

## Build from source

Build with .NET 10 and the verified official dev.33.42 SDK, API packages and runtime archive. Run `pwsh -File scripts/build.ps1 -DotNet <dotnet.exe>` from the mod directory. The script defaults to the collection's verified dev.33.42 dependency folder. Use `-Feed` and `-ValidatorArchive` for other local copies of the same assets. `-CheckOnly` runs managed regressions, Kiln's offline page validator, the build and manifest verification. The normal build writes the standalone archive to the workspace's `dist/embervale-rising-threat` and preserves earlier versions.

## Credits and support

Created by Kelaren. Thanks to fafawanji for inspiring this project with [Enemy Leveler](https://www.nexusmods.com/enshrouded/mods/323), the Kiln team for the framework, and Keen Games for Enshrouded. Rising Threat is independently developed and is an unofficial community mod. OpenAI Codex generated substantial portions of the code, settings interface and tests under the author's direction. ChatGPT assisted with documentation and generated the listing illustrations.

For reproducible issues, use the [collection issue tracker](https://github.com/sdfox945/Enshrouded-Mods/issues) and include the mod, game and Kiln versions, play mode, steps and relevant sanitized logs. The [source code](https://github.com/sdfox945/Enshrouded-Mods/tree/main/mods/embervale-rising-threat) uses the repository's [MIT license](../../LICENSE). Promotional artwork and branding are separate from the software license.
