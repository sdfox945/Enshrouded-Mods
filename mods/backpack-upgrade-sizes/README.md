# Backpack Upgrade Sizes (Kiln)

Set the extra inventory slots for each current and legacy Enshrouded backpack. Each setting accepts whole rows of eight, from 8 to 128 extra slots. The first start uses the vanilla values.

[Nexus Mods](https://www.nexusmods.com/enshrouded/mods/507) · [GitHub release](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/backpack-upgrade-sizes-v0.1.0) · [Download 0.1.0 ZIP](https://github.com/sdfox945/Enshrouded-Mods/releases/download/backpack-upgrade-sizes-v0.1.0/backpack-upgrade-sizes-0.1.0.zip) · [SHA-256 checksums](https://github.com/sdfox945/Enshrouded-Mods/releases/download/backpack-upgrade-sizes-v0.1.0/SHA256SUMS.txt)

| Backpack | Setting | Default extra slots |
|---|---|---:|
| Tiny | `tiny` | 8 |
| Small | `small` | 16 |
| Medium | `medium` | 24 |
| Large | `large` | 32 |
| Legacy Small | `legacySmall` | 8 |
| Legacy Medium | `legacyMedium` | 16 |
| Legacy Large | `legacyLarge` | 24 |

## Install and configure

Version 0.1.0 targets Kiln mod API 0.2.30. The initial capacity tests used Enshrouded game data build 1287369 and Kiln dev.31.33. Use a Kiln runtime that supports your game build.

1. Import the ZIP into Kiln Launcher and enable it in the active profile. For a drop-in dedicated server, extract the `backpack-upgrade-sizes` folder into that server's `kiln/mods` directory.
2. Start once to generate `backpack-upgrade-sizes.json` in the active Kiln config directory. On a drop-in dedicated server this is `kiln/config`.
3. Stop the game and server before editing. For example, set `"large": 64` for 64 extra slots on the current Large Backpack. Start again to apply the settings. An invalid value stops startup before loading a world and is reported in `kiln.log`.
4. For multiplayer, use the same ZIP and config on the server and every joining client. Set `"modSync": "refuse"` in the server's `kiln/config/network.json` to reject mismatched boot settings.

See the [vanilla configuration example](config/backpack-upgrade-sizes.example.json). Multiplayer clients need the mod. Copy configuration changes to the host or dedicated server and every joining client before restarting.

### Change the size of an equipped backpack

A backpack left equipped during a restart can keep its old slot count after you lower the setting. Unequip it before restarting with the new size.

1. Back up your character. Move items from the extra backpack rows into storage and leave room to stow the bag.
2. Unequip the backpack in-game, then quit. For multiplayer, stop the host or dedicated server and the affected clients.
3. Apply the new setting while the game is closed. Use matching values on the host or dedicated server and all joining clients, then restart them.
4. Re-equip the same backpack and check the number of inventory slots.

In a dedicated-server test with mod 0.1.0 and official Kiln dev.33.9, this reduced the same Large Backpack from 152 to 120 total slots (+128 to +96). The server verified that all item quantities were preserved.

## Expanded backpacks and the native UI

[Official Kiln dev.32.30](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.30) adds native Backpack scrolling on supported clients. With stock dev.32.30 on both the Windows client and dedicated server, a +128 Large Backpack exposed 152 inventory slots in 19 rows. Mouse wheel scrolling reached the last row while both hotbars stayed visible. A stack moved by mouse drag-and-drop from the final slot to the hotbar and back. Controller scrolling, solo play, and player-hosted co-op on this stock pairing await separate testing.

Earlier stock Kiln clients can push the action bars off-screen or leave late slots inaccessible. The [dev.32.25 scrollbar prototype](compat/scrollbar/README.md) documents the Windows workaround and its earlier mouse and controller testing.

## Existing characters

An equipped Large Backpack grew from 32 to 128 extra slots on character load without an equipment swap. Its original stack stayed in place. After lowering the setting to 8, the saved full backpack retained its overflow rows and all 42,000 test logs on load. Back up the character and move excess items to storage before joining a game with smaller backpack sizes.

In a separate dedicated-server equipment test, swapping a full Large Backpack for a smaller one succeeded when its stacks could merge to fit. With every stack at its limit, the game refused the swap and kept the original backpack and its contents.

## Update or remove

Keep your settings file when replacing the ZIP. Before removing the mod, back up the affected character and move items out of slots beyond the backpack's vanilla capacity. The template changes apply at startup. To lower a setting while keeping the mod, follow the [backpack resize steps](#change-the-size-of-an-equipped-backpack). If two mods change the same backpack templates or tooltips, choose one to control those values.

## Build and test

Use .NET 10, PowerShell 7, and the [Kiln dev.31.33 MDK](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.31.33). Run the build script from this directory and pass the MDK's local NuGet feed.

```powershell
./scripts/build.ps1 -Feed <mdk-feed> -Package
./scripts/build.ps1 -Feed <mdk-feed> -LabTests
```

The first command produces the player ZIP in `dist`. The second writes a separate test build to `bin/lab-tests`. Deploy that build to a disposable dedicated server, then run `kiln test backpack-upgrade-sizes TemplatesInitializeAtConfiguredCapacity --server <lab-server>` and the equivalent test for `EquippedBackpacksExposeAllSlots`. Use the character save tests only with a disposable character and world. The player ZIP excludes test code.

## Credits and license

Maintained by Kelaren. Enshrouded is developed by Keen Games. Kiln is developed by Frostdev and the Kiln contributors. OpenAI Codex generated and revised the C# implementation and tests from the author's design and drafted the Nexus listing.

See the [repository license](../../LICENSE) and [Nexus publishing materials](docs/nexus/).
