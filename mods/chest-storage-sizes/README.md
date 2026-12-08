# Chest Storage Sizes (Kiln)

Kelaren · v1.0.1 · [Nexus Mods](https://www.nexusmods.com/enshrouded/mods/474)

Set the capacity of each of Enshrouded's 12 regular and Magic chest types independently. Each setting applies to every placed chest of that type. The first start uses the game's default sizes.

Use [Kiln](https://frostdev.io/kiln/download) with a supported Enshrouded build. The same Chest Storage Sizes ZIP serves the game client and the dedicated server. There are no additional mod dependencies.

**Before reducing a chest's capacity or uninstalling the mod, empty the slots that will disappear and back up the world.** Enshrouded can discard items stored beyond the new capacity when it loads the save.

## Install and configure

1. Import the Chest Storage Sizes ZIP into Kiln Launcher and enable **Chest Storage Sizes** in the active profile. For a drop-in dedicated server install, place the intact `.kiln` file from the current development ZIP into `kiln/mods`. If using an older folder-layout ZIP, extract the `chest-storage-sizes` folder there.
2. Start once to generate `chest-storage-sizes.json` in the active Kiln config directory. Dedicated servers using drop-in folders write it under `kiln/config`.
3. Use the sliders in Kiln's settings or edit `chest-storage-sizes.json` with the server and clients stopped. Each slider moves from 8 to 128 in steps of eight slots. Typed values must follow the same limits. For example, set `"small": 48` and `"smallMagic": 64` to give those two chest types different capacities. Slider changes take effect after restarting the game or server.
4. For multiplayer, install the same mod version and format on the host and on every joining client. Copy the host's edited config to each client's active Kiln config directory before launching. Kiln compares the changes both sides loaded at startup. Restart the game and the server after changing settings.

For the optional single-file package, use Kiln 0.2.0-dev.32.23 or newer. Import `chest-storage-sizes-1.0.1-kiln.zip` in the launcher. For a drop-in server, extract the intact `.kiln` file into `kiln/mods`. A folder with the same mod ID takes precedence, so move the old folder out of `kiln/mods` when switching formats.

The [example config](config/chest-storage-sizes.example.json) contains the default values. Copy it to the active config directory as `chest-storage-sizes.json` if you want to set capacities before the first start. Invalid values or unreadable JSON block startup. Use a single mod to control the capacity of a given chest type.

| Chest | Config key | Default slots |
|---|---|---:|
| Tiny Chest | `tiny` | 16 |
| Small Chest | `small` | 24 |
| Wooden Chest | `wooden` | 24 |
| Medium Chest | `medium` | 32 |
| Large Chest | `large` | 40 |
| Silver Chest | `silver` | 40 |
| Huge Chest | `huge` | 56 |
| Small Magic Chest | `smallMagic` | 24 |
| Medium Magic Chest | `mediumMagic` | 32 |
| Large Magic Chest | `largeMagic` | 40 |
| Huge Magic Chest | `hugeMagic` | 56 |
| Enormous Magic Chest | `enormousMagic` | 72 |

## Upgrade

Stop the game and dedicated server. In Kiln Launcher, import the new ZIP and select its version for **Chest Storage Sizes** in the existing profile. For a drop-in installation, replace the existing `kiln/mods/chest-storage-sizes` folder with the one from the new ZIP. Keep `chest-storage-sizes.json` in the active config folder. The mod ID remains `chest-storage-sizes`. Enable one copy per profile and update the host and all joining clients together.

## Compatibility and testing

- Windows dedicated server build **27094742**, game data **1317040**. v1.0.1 passed capacity and config-schema checks with Kiln dev.32.14, dev.32.23, and dev.32.25.
- On dev.32.25, the staged switch from the folder to the optional package and rollback preserved all 12 capacity settings and saved chest contents, including slot 128.
- The mod icon was verified in Kiln Launcher dev.32.15 using client build **27093864**. Visual verification of the v1.0.1 sliders and in-game chest screen, and a real two-player session, remain pending.

## Credits

The [Kiln contributors](https://github.com/frostdev-ops/kiln) develop the mod framework and SDK. Keen Games develops Enshrouded. OpenAI Codex generated the mod code and OpenAI ImageGen generated the icon and release artwork. See `THIRD-PARTY-NOTICES.txt` for the upstream license.

## Build and test

For development builds, use the current runtime and pinned SDK in the [collection compatibility guide](../../docs/standards/COMPATIBILITY.md). Published downloads retain their own requirements.

Use the .NET 10 SDK. Put `Kiln.Sdk.0.2.0-dev.32.28.nupkg` and `Kiln.Api.0.2.0-dev.32.28.nupkg` from the [pinned Kiln release](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.28) in the local `.kiln-feed` directory next to the project. Then, from this directory:

```powershell
dotnet build -c Release
dotnet build -c Release -t:KilnPack -p:KilnPackageOutputPath=dist/
```

KilnPack produces the installable .kiln and its release ZIP wrapper. The earlier folder ZIP converter remains for historical packages.

For the dedicated-server tests, deploy with `dotnet build -t:KilnDeploy -p:ChestStorageLabTests=true -p:KilnServer=<lab-folder>`. Start a disposable world and run `kiln test chest-storage-sizes GameInitializesAllChestCapacities`. The save tests are a two-step check documented in [ChestStorageSizesTests.cs](tests/ChestStorageSizesTests.cs). Restart the server to apply boot changes. Release builds use the default `ChestStorageLabTests` setting.

See the [changelog](CHANGELOG.md) and [Nexus release checklist](docs/nexus/RELEASE_CHECKLIST.md).
