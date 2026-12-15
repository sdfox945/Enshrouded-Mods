# Food Buff Duration

Food Buff Duration sets the world's food buff multiplier from **0.5× to 10×**, with a default of **4×**. A separate **1×**-by-default setting controls supported timed flasks and buff scrolls. Both settings apply to newly gained effects. The host can also let players dismiss an individual consumable buff early from the pause menu.

## Install

Download version 0.4.1 from [Nexus Mods](https://www.nexusmods.com/enshrouded/mods/517?tab=files) or [GitHub Releases](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/food-buff-duration-v0.4.1). The package requires Kiln `0.2.0-dev.32.28` or newer and Mod API `0.2.50` or a compatible newer API.

- **Dedicated server.** Stop the server, place the intact `.kiln` from the ZIP into `kiln/mods`, then start the server. Players who want the direct pause-menu entry also install the package in their own Kiln game profile.
- **Solo or player-hosted world.** Install the same `.kiln` in the host's Kiln game profile, launch the game, and open the world.

## Change the multiplier

The solo or co-op host and dedicated-server admins can open **Kiln → Server → Food Buff Duration**. Enter a multiplier such as `6.25` and choose **Save multiplier**. The menu writes the authoritative config and the multiplier applies to newly consumed food. The menu requires Kiln on the player opening it.

**Keep food buffs on death** defaults to off. Turn it on and choose **Save death setting** before eating or drinking. The toggle applies only to food and drink buffs gained after it is enabled. Those buffs keep their remaining time through respawn. Food poisoning and hunger follow the base game's rules. In the config file, this is `keepFoodBuffsOnDeath`.

Set **Timed consumable duration multiplier** to a value from **0.5× to 10×** and choose **Save consumable multiplier**. The default is **1×**. The multiplier applies the next time you use a Shroud Survival Flask, Greater Shroud Survival Flask, Flask of the Fell, Mysterious Flask, Drak Soulward Flask, Diver's Endurance Flask, Prayer of the Flame Scroll, or Sacred Vukah Scroll. It scales both timed effects of the Mysterious Flask. Food, drink, instant potions, bandages, and other scrolls keep their existing behavior. In the config file, this is `timedConsumableDurationMultiplier`.

Kiln creates `kiln/config/food-buff-duration-server.json` on first load. If the server uses a Kiln profile with a custom config directory, look there for the same filename. Running servers pick up config edits automatically. Keep the config file when upgrading from 0.2.0. Existing food settings carry forward, and the new setting starts at 1× when its key is absent.

```json
{
  "multiplier": 6.25,
  "keepFoodBuffsOnDeath": false,
  "timedConsumableDurationMultiplier": 1,
  "allowBuffDismissal": false
}
```

The multiplier is relative to normal food duration. It replaces the world's native value while the mod is active. Kiln clamps numbers outside the supported range. The mod config carries the multiplier across restarts. Unloading the mod restores the preceding world value if the mod's multiplier is still active. A [default config example](config/food-buff-duration-server.example.json) is available for provisioning a server before first load.

## Dismiss an active buff

The world host or a server admin can turn on **Allow players to dismiss buffs** in **Pause → Mods → Server → Food Buff Duration** and choose **Save buff dismissal setting**. The option defaults to off. Its config key is `allowBuffDismissal`.

Once enabled, choose **Pause → Buffs**, pick an effect, and confirm. The direct entry appears when the same `.kiln` is installed in your game profile. Players with Kiln can also use **Pause → Mods → Server → Buffs** when the mod is installed on the server alone. The server dismisses only the selected effect on that player's character. The list shows time remaining when it was loaded. Use **Refresh buffs** to update it. Normal food and drink effects may be labeled by their buff type. The list also includes supported flask and buff scroll benefits. Food poisoning, hunger, and the Mysterious Flask's drawback stay protected. After clearing a slot, use the replacement item through the game as usual.

For a dedicated server with strict Kiln mod sync, put `food-buff-duration` in the server's `optionalMods` list if players may join without the pause-menu shortcut installed. The shortcut requires 0.4.1 or newer on the server and in users' game profiles.

In offline solo, the pause screen shows the last snapshot from the running world. After confirming a dismissal, select **Return to Game** so the local server can apply it.

## Build, test, and package

For development builds, use the current runtime and pinned SDK in the [collection compatibility guide](../../docs/standards/COMPATIBILITY.md). Published downloads retain their own requirements.

Install the .NET 10 SDK and the Kiln CLI. Download the `Kiln.Sdk` and `Kiln.Api` NuGet packages for `0.2.0-dev.32.28` from the [Kiln release](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.28). Put both packages in one local folder. In PowerShell, from this mod's directory, set `KILN_FEED` to the absolute path to that folder.

```powershell
$env:KILN_FEED = 'C:\path\to\kiln-mdk\nuget'
kiln build ./src -c Release
kiln pack ./src -c Release -o ./dist
```

The development package is `food-buff-duration-0.4.1.kiln`. The SDK also writes a ZIP wrapper. The build generates `kiln.mod.json` from `src/FoodBuffDuration.csproj`. The runtime config schema comes from `FoodBuffDurationConfig` in `src/FoodBuffDurationMod.cs`.

To verify the live setting, deploy the build to a disposable dedicated server, start the server, then run the included Kiln test.

```powershell
$testServer = 'C:\path\to\disposable-server'
kiln deploy ./src -c Release --server $testServer
# Start the test server before running the test.
kiln test food-buff-duration --server $testServer
```

## Verification

**0.4.1 direct pause entry.** On December 14, 2026, the author tested offline solo, the host in a co-op world with no guests, and joined dedicated-server play on Kiln dev.33.4 (Windows client build 27234833 and dedicated server build 27235125). In offline solo, dismissal queued while the game was paused and removed Sweet on resume. The co-op host dismissed Sweet through **Pause → Buffs**. On the dedicated server, the same package dismissed Liquid while Meat, Fruit, and Sweet continued counting down. Co-op guest gameplay and the new Server-tab page on a dedicated client without this mod remain unverified.

**0.4.0 buff dismissal.** All seven fixtures passed on isolated dedicated Kiln dev.32.29 with dismissal off and preconfigured on. Checks covered page eligibility, protected effects, settings permissions, and refusal of a missing buff. The installed package imported into an isolated Kiln library. Menu rendering, dismissing an active buff, and using a replacement item still need a joined-client and solo gameplay check.

**0.3.0 timed consumables.** On Windows with Kiln dev.32.37 and Enshrouded dedicated server build 27235125, the author saved 2× and restored 4× from the in-game menu and observed extended timers on several consumables. The dedicated server recorded both saves. Its registry showed 4× for all eight supported effects, including both Mysterious Flask effects. The author also confirmed the new multiplier works in solo play. All five fixtures passed on isolated dedicated Kiln dev.32.29 with a fresh config and a preconfigured 2.5× multiplier. Player-hosted co-op gameplay with a real guest remains unverified.

- **Dedicated server.** The startup and settings fixtures passed on Windows with Kiln `0.2.0-dev.32.29`, including ten hot reloads with zero leaked mod contexts. On dev.32.36 and game data build `1321983`, a joined admin saved 6.25× from the Kiln menu. The server applied it live and wrote it to the config. An earlier live session on the same game and Kiln versions showed extended food timers on a joined client. A vanilla-client join remains unverified.
- **Solo.** On Windows with Kiln `0.2.0-dev.32.36` and game data build `1321983`, the local world changed from 1× to 4× after settings became ready. A subsequent menu save applied 6.25× immediately and wrote it to the local Kiln profile's config. Solo world reload and unload remain unverified.
- **Player-hosted co-op.** Gameplay with a real guest remains unverified.

On Kiln dev.32.36, a food buff gained after enabling **Keep food buffs on death** survived an actual death and respawn in both solo and dedicated-server play. On the dedicated server, a buff already active when the toggle was enabled cleared on death.

Earlier dedicated-server testing on Kiln `0.2.0-dev.32.25` and game data build `1317040` also verified live edits to 6.25× and 10×, restart persistence, and restoration of the previous 2× value on unload.

## Credits and license

Food Buff Duration is by Kelaren. OpenAI Codex generated mod code, the settings menu definition, and release copy under Kelaren's direction. OpenAI ImageGen created the promotional illustrations. Enshrouded is developed by Keen Games. The software uses Kiln and is distributed under the [repository MIT license](../../LICENSE).
