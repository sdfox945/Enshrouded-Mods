# Glider & Updraft Tweaks

An experimental Enshrouded mod for Kiln. Tune the four vanilla gliders and the learned Updraft skill, then try optional flight assists if you want a different style of flight. Version **1.2.0**.

> **Experimental flight tuning.** Small changes can have surprisingly large effects when settings interact. You may drop abruptly after opening the glider, sustain a climb for much longer than expected, or keep moving forward while your character looks like they're diving. Start with the defaults, keep Sprint Boost and Upward Steering off, and change one setting at a time.

## Install

The package requires Kiln **0.2.0-dev.32.28 or newer** and declares Mod API **0.2.50**. Use a Kiln runtime compatible with your Enshrouded build.

- **Dedicated server.** Stop the server. Extract the download ZIP and place the intact `glider-updraft-1.2.0.kiln` inside the server's `kiln/mods/` directory, or import the inner file from the server's **Mods** page in Kiln Launcher. Start the server. Joining players need compatible Kiln on their clients. The host supplies the mod.
- **Solo.** With the game closed, select your Kiln Launcher profile, choose **Add mods**, and import the inner `.kiln` file. Confirm it is enabled and open your world. Kiln loads the mod when the world starts.
- **Player-hosted co-op.** The host adds the package to their Kiln profile and guests use compatible Kiln clients. Actual guest gameplay and synchronization are pending validation.

Download from [Nexus Mods](https://www.nexusmods.com/enshrouded/mods/512) or the [GitHub 1.2.0 release](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/glider-updraft-v1.2.0). See [Kiln's installation documentation](https://frostdev.io/kiln/wiki/install) and [dedicated server documentation](https://frostdev.io/kiln/wiki/dedicated-servers).

## Configure and tune

Open **Kiln menu → Server → Glider & Updraft Tweaks** in the world. If needed, enable **Server windows** on the Server page. Pick **All gliders**, **Updraft**, **Flight assists**, or a tier. Select a setting and choose **Edit setting**, then **Save setting** or **Restore default**. The window uses the same admin permission as `/glide`. If another admin changed the value while you were editing it, review the new value before saving again.

The host owns the settings. On a dedicated server, use the launcher's server **Configs** view or edit `kiln/config/glider-updraft-server.json`. With a local launcher profile, use that profile's config directory. On Windows this is typically `%LOCALAPPDATA%/Kiln/profiles/<profile>/config/`. Kiln creates the file on first load. Valid changes apply during the session and persist in the same file. Use the next glide or Updraft activation to compare changes. See the [setting-by-setting guide](docs/SETTINGS.md) and [default config example](config/glider-updraft-server.example.json).

### Admin commands

Use these in server chat or in the Kiln server console. In offline solo play, use the Kiln settings window or the profile config.

| Command | Action |
| --- | --- |
| `/glide status` | Show non-default settings and any registry update error. |
| `/glide list` | List setting sections. |
| `/glide list updraft` | Show current settings in one section. |
| `/glide get updraft.manaCost` | Show a value and its default. |
| `/glide set glider.verticalDrag 1.10` | Increase vertical drag for all four gliders by 10% before tier multipliers. |
| `/glide set assists.sprintBoost off` | Turn off Sprint Boost. |
| `/glide reset glider.verticalDrag` | Restore a setting's default. |
| `/glide reapply` | Ask Kiln to reapply the current settings. |

## Update or remove

Close the game or stop the server first. Keep a copy of `glider-updraft-server.json` if you want to preserve your settings. Replace the old package with the new one. If you have an older unpacked `glider-updraft` folder, move it out of the active mods directory because Kiln gives it priority over a same-ID package. Restart and check the mod version in `kiln.log`. To uninstall, disable or remove the package and restart. Keep the config for later use.

## Build and package

Use .NET 10 and the [Kiln SDK and API packages for dev.32.28](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.28). Put the NuGet packages in one local feed. From this mod directory, run these PowerShell commands.

```powershell
$env:KILN_FEED = 'C:\path\to\kiln-mdk\nuget'
dotnet build ./src/GliderUpdraft.csproj -c Release -t:KilnPack -p:KilnPackageOutputPath=../dist
./scripts/Test-Package.ps1
```

The SDK generates the manifest from [GliderUpdraft.csproj](src/GliderUpdraft.csproj) and writes an installable `.kiln` plus a ZIP wrapper. The package check verifies the manifest, layout, and MIT notice. See the [test procedure](docs/TESTING.md) for game checks.

## Compatibility evidence

The pre-rename dev.32.28 package loaded on a Windows dedicated server with stock Kiln dev.32.29 and Enshrouded server build 27094742. An earlier dev.32.25 build passed simulated admin and guest editor checks. A live Windows solo session on Backpack-patched dev.32.25 confirmed that the installed 1.2.0 build loaded and applied the copied glider and Updraft settings. The renamed package retains the dev.32.28 minimum. Exact-package import, update and gameplay validation, including actual hosted-co-op guest behavior, remain open.

## Credits and license

By Kelaren. OpenAI Codex generated code and in-game settings UI with Kelaren directing the design and testing flight. AI was also used for release text and promotional art. The illustrations are promotional media. This is an unofficial mod. Enshrouded is developed by Keen Games. The mod uses Kiln and is distributed under the [MIT software license](../../LICENSE).
