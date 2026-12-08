# Food Buff Duration

Food Buff Duration sets the dedicated world's food buff multiplier from **0.5× to 10×**, with a default of **4×**. A food buff that normally lasts 20 minutes lasts 80 minutes at 4×. Players need to eat again for the new multiplier to apply.

## Install

1. Use Kiln `0.2.0-dev.32.18` or newer on the dedicated server.
2. With the server stopped, place the intact `.kiln` from the current development ZIP into `kiln/mods`. Older folder-layout ZIPs use `kiln/mods/food-buff-duration/kiln.mod.json`.
3. Start the server. Players can join with the base game.

## Change the multiplier

Kiln creates `kiln/config/food-buff-duration-server.json` on first load. If the server uses a Kiln profile with a custom config directory, look there for the same filename. Set `multiplier` and save. Running servers pick up the edit automatically.

```json
{
  "multiplier": 6.25
}
```

The multiplier is relative to normal food duration. It replaces the world's native value while the mod is active. Kiln clamps numbers outside the supported range. The mod config carries the multiplier across restarts. Unloading the mod restores the preceding world value if the mod's multiplier is still active. A [default config example](config/food-buff-duration-server.example.json) is available for provisioning a server before first load.

## Build, test, and package

For development builds, use the current runtime and pinned SDK in the [collection compatibility guide](../../docs/standards/COMPATIBILITY.md). Published downloads retain their own requirements.

Install the .NET 10 SDK and the Kiln CLI. Download the `Kiln.Sdk` and `Kiln.Api` NuGet packages for `0.2.0-dev.32.28` from the [Kiln release](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.28). Put both packages in one local folder. In PowerShell, from this mod's directory, set `KILN_FEED` to the absolute path to that folder.

```powershell
$env:KILN_FEED = 'C:\path\to\kiln-mdk\nuget'
kiln build ./src -c Release
kiln pack ./src -c Release -o ./dist
```

The development package is food-buff-duration-0.1.0.kiln. The SDK also writes a release ZIP wrapper. The build generates `kiln.mod.json` from `src/FoodBuffDuration.csproj`. The runtime config schema comes from `FoodBuffDurationConfig` in `src/FoodBuffDurationMod.cs`.

To verify the live setting, deploy the build to a disposable dedicated server, start the server, then run the included Kiln test.

```powershell
$testServer = 'C:\path\to\disposable-server'
kiln deploy ./src -c Release --server $testServer
# Start the test server before running the test.
kiln test food-buff-duration --server $testServer
```

## Verification

On a disposable Windows dedicated server with Kiln `0.2.0-dev.32.25` and Enshrouded build `1317040`, the game reported 4× at startup and 6.25× after a live config edit. Installing from the ZIP and restarting reapplied 6.25× from the mod config, and another live edit applied 10×. Ten hot reloads completed with zero leaked mod contexts. Unloading restored the server's previous 2× value. Joined-client food timers, player-hosted worlds, and single-player remain unverified.

## Credits and license

Food Buff Duration is by Kelaren, with AI assistance in development, testing, and documentation. Enshrouded is developed by Keen Games. The mod uses the Kiln framework. See the [repository license](../../LICENSE).
