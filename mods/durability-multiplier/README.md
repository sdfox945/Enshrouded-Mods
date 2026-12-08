# Durability Multiplier (Kiln)

A server-side Enshrouded mod that raises the maximum durability of tools and weapons. The server processes gear when players join or acquire items and periodically checks their inventories. It carries the item's wear percentage over when the maximum changes.

**Author** Kelaren · **Source version** 1.0.1 · [Nexus Mods](https://www.nexusmods.com/enshrouded/mods/476)

## Install and configure

Install [Kiln](https://www.nexusmods.com/enshrouded/mods/301) on the dedicated server. Version 1.0.1 requires Kiln dev.32.11 or newer (mod API 0.2.39) and a Kiln runtime that supports your Enshrouded build.

1. Import the Durability Multiplier ZIP into the Kiln library and enable it in the server profile. For manual installation of the current development package, place the intact `.kiln` file from the ZIP in `kiln/mods`. Older folder-layout ZIPs contain a `durability-multiplier` directory to extract there.
2. Start the server and find `Durability Multiplier` in the Kiln mod list or the server's Kiln log. Joining players can play without this mod on their clients.

To upgrade, enable 1.0.1 in the same profile entry. For a manual install, replace the existing `kiln/mods/durability-multiplier` folder while the server is stopped. Keep `kiln/config/durability-multiplier.json` and the world's Kiln data. Use a single active copy.

After the first load, edit `kiln/config/durability-multiplier.json`. The default is `2`. A [config example](config/durability-multiplier.example.json) is included in this source directory.

```json
{
  "durabilityMultiplier": 2
}
```

Kiln watches this file while the server runs. Values from 1 to 100 are supported, including decimals. Set it to `1` to restore the game's maximum as items are processed. If you're removing the mod, set it to `1` first and let players bring affected gear into their inventories so the saved overrides can be cleared.

See [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) for credits. The Kiln icon was created with OpenAI ImageGen.

The source uses the repository's [MIT license](../../LICENSE). The icon and Nexus banner retain [Kelaren's Nexus artwork permissions](https://www.nexusmods.com/enshrouded/mods/476).

## Compatibility and testing

Version 1.0.1 passed isolated Windows dedicated-server tests on Enshrouded game data build `1317040` (Steam server build `27094742`) with Kiln dev.32.20, dev.32.23, and dev.32.25. The tests cover scan scheduling, scaling existing and newly granted axes, pickaxes, swords, and bows, native wear, and repair through the server API. The release also loaded on a dedicated server with a saved 3× multiplier.

Joined-client acquisition and durability display, Workbench interaction, hosted solo play, and two-player co-op still need a play check.

## Build and test

For development builds, use the current runtime and pinned SDK in the [collection compatibility guide](../../docs/standards/COMPATIBILITY.md). Published downloads retain their own requirements.

Build from this directory with the .NET 10 SDK and the [Kiln 0.2.0-dev.32.28 tooling](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.28). The project pins that SDK and the matching NuGet feed. This SDK builds the installable .kiln and its release ZIP wrapper. For a network-free restore, populate the build’s NuGet cache from the exact matching local API and SDK packages before running the build.

```sh
kiln build -c Release
kiln pack -c Release -o dist
```

Test on an isolated server. Deploy the fixture build with `kiln deploy --server <test-server> -- -p:DurabilityLabTests=true`. Start the test server, wait until the game item catalog is ready in `kiln/logs/kiln.log`, and run `kiln test durability-multiplier --server <test-server>`. The fixtures check scan scheduling and use real game items in a spawned chest to exercise the shared inventory scaling code, native wear, and repair to the boosted maximum. The release excludes the fixtures.

See the [changelog](CHANGELOG.md) and [Nexus release checklist](docs/nexus/RELEASE_CHECKLIST.md).
