# Loot Overhaul 0.5.0 · Ember Crucible

**Author** [Kelaren](https://www.nexusmods.com/profile/Kelaren/mods?gameId=5811)

Loot Overhaul gives Enshrouded hosts control over the rarity of random gear from chests, enemies, and bosses. Optional personal bonus rewards favor gear that fits each player's skill build. The Ember Crucible adds a station for rarity upgrades and level reforging.

The glowing Ember Crucible is a floor prop for a player base. Craft one in **Oswald Anders, the Blacksmith’s** crafting menu for 10 Iron Bars, 8 Copper Bars, and 6 Charcoal. Interact with the placed crucible to open the Gear Bench. Choose a carried or equipped item, review the material cost, then confirm. Bring the materials in your character’s inventory.

Version 0.2.1 adds an item icon rendered from the Crucible mesh. Oswald’s recipe tile and the inventory use this icon. The placed station, original recipe, and existing items keep their Kiln IDs.

Version 0.2.2 applies the loot weights from the authoritative server world. Joining clients no longer submit edits to tables they do not own. The Windows bundle can replace 0.2.1 in place, including its old `content/loot-weights.json`.

## Server loot settings

While in a world, open **Insert → Server → Loot Overhaul**. The world host and players with the `loot-overhaul.settings.edit` permission can edit the settings. Kiln gives that permission to server admins by default.

**Chest tiers** lists Wooden, Silver, and Gold. **Enemy tiers** lists Weak, Regular, Tough, Elite, and Boss. Open a tier and enter whole percentages for Common, Uncommon, Rare, Epic, and Legendary. Choose **Review total**. If the five values total 100%, the review page offers **Apply**. For example, enter 0, 0, 0, 10, and 90 for a 10% Epic and 90% Legendary split on eligible gear rolls. The game's loot pool, gear slots, and rarity restrictions still determine what can drop.

Select **Back to chest tiers** or **Back to enemy tiers** to return to your category. **Back to percentages** returns from the review page with your draft intact.

Each tier starts by using the current balance. Selecting **Use current balance** on a customized tier restores its original weights and multipliers. Two game tables serve both gold chests and bosses, and some enemies use those tables too. Edit them from **Shared Gold & Boss**, listed under both groups. Wooden chests and pearl clams use the same table.

Settings apply to future loot rolls. The global controls below remain the starting values for tiers using the current balance.

| Control | Effect |
| --- | --- |
| Loot tuning | Turns all of the mod's rarity tuning on or off |
| Chest quality | One boost for wooden, silver, and gold chests, including sarcophagi and locked variants |
| Boss quality | One boost for boss random gear tables |
| Enemy quality | One boost across enemy tables, with stronger boosts on tables used by higher-XP enemies |

Each quality setting ranges from 0% to 200%. The default of 100% uses the expanded balance and preserves the odds on the original configured tables. At 0%, the category withdraws its inherited boost. Shared tables combine the active Chest and Boss bonuses while using the current balance. The master switch applies to both inherited and custom odds.

Kiln saves to `kiln/config/loot-overhaul-server.json` on the world host. Launcher-managed profiles use the profile's config folder. Existing values and section switches carry forward. `tierOdds` stores a five-number list for each tier in rarity order. An empty list uses the current balance. The [example configuration](config/loot-overhaul-server.example.json) shows the defaults. Kiln generates the active file and its settings schema from [LootServerSettings.cs](src/LootServerSettings.cs).

| Section | Default rarity settings |
| --- | --- |
| `hollowHallGoldChests` | Rare, Epic, and Legendary weights of 5, 10, and 85 |
| `silverChests` | Epic and Legendary weights multiplied by 1.5 |
| `eliteEnemies` | Epic weight multiplied by 1.5 and Legendary weight by 3 |
| `foggerBoss` | Epic and Legendary weights of 20 and 80 for the unarmored Fogger boss |

Set `enabled` to `false` for a section to remove Loot Overhaul's changes to its original tables. A boost under 100% blends the original tables toward the game's weights. A boost above 100% increases the odds of their higher rarities further. Switching back to 100% restores the saved odds.

Weights set the relative odds among eligible rarities when gear rolls. Fixed drops and quest rewards follow their existing rules. A customized Boss tier can change the rarity weights on boss tables that ordinarily roll only Legendary. An original gold or boss section with all weights set to zero uses its underlying table and logs a warning.

## Personal bonus gear

Open **Insert → Server → Loot Overhaul → Personal bonus gear**. The feature starts off, and each chest, enemy, and boss tier starts at 0% bonus chance with one piece per success. Enable the feature and set a tier's **Bonus chance** (0–100%) and **Pieces per success** (0–10). The file stores them together as `[chance, pieces]`. For example, **Bosses** set to 100% and 2 pieces gives each qualifying player two bonus rolls per kill. At 25% and 2 pieces, each qualifying player has one chance in four to receive the two-piece bundle.

The opener qualifies when a wooden, silver, or gold chest generates fresh loot. For enemy and boss kills, a player qualifies by dealing damage in the last three minutes and being within 80 metres at the kill. The game distributes its shared loot as usual. Personal pieces go to the qualifying player's backpack.

Each piece independently rolls its rarity from the source tier's custom odds when active, or from the source table's current weights. Eligible gear is drawn from the game's random-loot catalog and capped by the source and character levels. Spent points in Warrior, Mage, and Ranger skills increase the draw weight of matching gear. Hybrid builds can favor more than one class.

If your backpack fills up, make space and run `/lootbonus claim`. The queue retains waiting pieces for the current server session and mod load.

## Upgrade rarity

| Upgrade | Price |
| --- | --- |
| Uncommon → Rare | 6 Copper Bars |
| Rare → Epic | 8 Bronze Bars |
| Epic → Legendary | 10 Iron Bars and 1 Krypt Crystal |

Each eligible upgrade adds a locked enhancement slot on the original item. Unlock the new slot at a workbench. Armor that has a suitable enhancement slot remains eligible here.

## Reforge level

Weapons, rings, shields and other supported equipment can gain levels. Armor cannot be reforged. Gear with a fixed native item level has no reforge target. Each gained level costs 1 Iron Bar and 4 Runes. The cap is the lowest of the character’s level, five times world Flame Strength, and the item’s native maximum plus its unlocked enhancements. Reforging preserves rarity, unlocked enhancements, and socketed gems.

Use the Gear Bench stepper to pick a target from one level above the item’s current level through its reforge cap. Each press moves one level. Hold Shift or one controller trigger for ten levels, or Ctrl or both triggers for a hundred. The material cost updates when the target changes. Confirm again after changing a target you were about to purchase.

## Installation

Loot Overhaul requires [Kiln](https://frostdev.io/kiln/) 0.2.0-dev.32.25 or newer. The native payment companion is Windows x64. Install the matching managed package and native companion on the dedicated server and on joining or hosting clients. Kiln advertises both components in the mod handshake. The host owns the loot settings, including for a single-player world.

- Stop the game or server before replacing the mod. Place `loot-overhaul-0.5.0.kiln` in `kiln/mods` or the active profile’s mod folder. Move any loose `loot-overhaul` folder or previous package outside the mod folder so Kiln loads the intended release.
- Install the folder containing `native.json` and `ember-crucible-native.dll` at `kiln/native/ember-crucible-native`. An existing 0.2.0 companion from the earlier Windows bundle can be reused. A build from this repository produces both components.
- Keep `kiln/config/loot-overhaul-server.json` in place, or keep its copy in the active profile’s config folder. Kiln adds the per-tier fields on first load.
- The client cooks the model from its locally installed game. If the launcher did not cook it on import, run `kiln cook "<mod path>" --game "<game>"` with the Kiln dev kit before launching the client. Use the installed `.kiln` file as `<mod path>`.
- Run `/lootforge status` from the server console to check the recipe and native module.

## Build and test

For development builds, use the current runtime and pinned SDK in the [collection compatibility guide](../../docs/standards/COMPATIBILITY.md). Published downloads retain their own requirements.

Run from this mod's directory in PowerShell 7. Building the full mod requires the .NET 10 SDK and Visual Studio Build Tools with the Windows x64 C++ toolchain. The build script fetches the pinned Kiln API and SDK packages from the [official dev.32.28 release](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.28), checks their published SHA-256 values, and keeps them in this mod's `.deps` folder. Use `-SdkAssetDirectory` to point to local copies of the same verified packages.

```powershell
./scripts/build.ps1
./scripts/build.ps1 -TestHostDirectory 'C:/path/to/dev32.29-runtime/kiln/host'
```

The build produces `artifacts/loot-overhaul-0.5.0.kiln` and `artifacts/kiln/native/ember-crucible-native/`. Use -ArtifactsDirectory to choose a separate output folder. Use `-ManagedOnly` to build the `.kiln` on its own when the matching native companion is already available. The test option runs the [bonus gear selection checks](tests/bonus/Program.cs) using the specified Kiln runtime assemblies and the [native reforge bridge checks](tests/crucible-bridge-test.cpp) with a simulated item service. Neither test starts the game. Use the packages from the same build on the server and clients.

The asset inputs in `src/models`, `src/vfx`, and `src/assets/icons` are the mod's distributable files. The [model generator](src/tools/make_crucible_model.py) regenerates the source mesh and ember sprite with Python 3. Kiln cooks the mesh against a local Enshrouded client. The resulting `.bin` and `.blob` stay in the local cook output.

## Compatibility and verification

Version 0.5.0 was checked on Windows with Kiln `0.2.0-dev.32.28` (mod API `0.2.49`) and Enshrouded data build `1317040`. The dedicated lab verified per-tier settings, persistence, the game gear catalog, and ten hot reloads. Client asset cooking and package lint passed. An earlier 0.3.0 live client joined a matching dedicated server and navigated the settings UI. Real-client delivery of personal rewards and a completed live reforge remain to be verified.

Kiln has occasionally reported a native memory allocation failure while registering the Crucible recipe on startup. A restart cleared it in earlier lab checks. The server status command above reports whether the recipe registered on the current boot. Gold chests and some enemies use shared loot tables, as described in the settings section. Personal reward claims waiting for space are held for the current server session and mod load.

## Release notes and credits

See the [changelog](CHANGELOG.md) and [Nexus publishing drafts](docs/nexus/RELEASE_CHECKLIST.md). For a bug report, include the mod, Kiln, and Enshrouded versions, whether the world is hosted or dedicated, reproduction steps, and the relevant log excerpts with private data removed.

Loot Overhaul is maintained by Kelaren. Keen Games develops Enshrouded, and the Kiln project provides the modding framework. Development and documentation used AI assistance. See the repository's [MIT license](../../LICENSE).
