# Glider & Updraft Tweaks

An experimental Enshrouded mod for Kiln. Tune the four vanilla gliders and the learned Updraft skill, then try optional flight assists if you want a different style of flight. Version **1.3.4**.

> **Experimental flight tuning.** Small changes can have surprisingly large effects when settings interact. You may drop abruptly after opening the glider, sustain a climb for much longer than expected, or keep moving forward while your character looks like they're diving. Start with the defaults, keep Sprint Boost and Upward Steering off, and change one setting at a time.

## Install

The package requires Kiln **0.2.0-dev.33.33 or newer** and declares Mod API **0.2.78**. Use a Kiln runtime compatible with your Enshrouded build.

- **Dedicated server.** Stop the server. Extract the download ZIP and place the intact `glider-updraft-1.3.4.kiln` inside the server's `kiln/mods/` directory, or import the inner file from the server's **Mods** page in Kiln Launcher. Start the server. Players who want zoom also install the package on their Kiln client. The host supplies the flight and Updraft settings.
- **Solo.** With the game closed, select your Kiln Launcher profile, choose **Add mods**, and import the inner `.kiln` file. Confirm it is enabled and open your world. Kiln loads the mod when the world starts.
- **Player-hosted co-op.** The host adds the package to their Kiln profile and guests use compatible Kiln clients. See the hosted co-op verification below.

Download from [Nexus Mods](https://www.nexusmods.com/enshrouded/mods/512) or the [GitHub 1.3.4 release](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/glider-updraft-v1.3.4). See [Kiln's installation documentation](https://frostdev.io/kiln/wiki/install) and [dedicated server documentation](https://frostdev.io/kiln/wiki/dedicated-servers).

## Configure and tune

Open **Kiln menu → Server → Glider & Updraft Tweaks** in the world. If needed, enable **Server windows** on the Server page. Pick **All gliders**, **Updraft**, **Flight assists**, or a tier. Click a setting to open its editor. Each button shows the current value. Choose **Save setting** or **Restore default**. Use **Back** to return to the section or the section list. The window uses the same admin permission as `/glide`. If another admin changed the value while you were editing it, review the new value before saving again.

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

## Optional glider zoom

Install the package in your Kiln client profile to use zoom. Open **Kiln → Keys → Glider & Updraft Tweaks** and assign **Toggle zoom while gliding**. The action is unbound by default. Press it while gliding to toggle the 35° view in either standard or assisted flight. The view resets when the glide ends. Zoom needs Kiln's local camera capability.

On a dedicated server, add the .kiln through the server's **Mods** page in Kiln Launcher and accept the offer to add it to your client profile. If you copy the package to the server manually, import the same package into your client profile separately. The server does not advertise the zoom package as a mandatory client install. Your server's own mod-sync rules still govern who can join.

## Co-op diagnostics

The host can check which steering rule Kiln resolves for each player.

Host admins can run `/glide diagnose <player>` in server chat to check the host's steering request, Kiln's rule snapshot and the player's Kiln connection. The same result is saved in the host log. The snapshot describes server-side state. Use the guest's pitch response in flight to confirm what happened on their game.

## Build and package

Use .NET 10 and the [Kiln SDK and API packages for dev.33.33](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.33.33). Put the NuGet packages in one local feed. From this mod directory, run these PowerShell commands.

```powershell
$env:KILN_FEED = 'C:\path\to\kiln-mdk\nuget'
dotnet build ./src/GliderUpdraft.csproj -c Release -t:KilnPack -p:KilnPackageOutputPath=../dist
./scripts/Test-Package.ps1
```

The SDK generates the manifest from [GliderUpdraft.csproj](src/GliderUpdraft.csproj) and writes an installable `.kiln` plus a ZIP wrapper. The package check verifies the manifest, layout, and MIT notice. See the [test procedure](docs/TESTING.md) for game checks.

## Compatibility evidence

Version 1.3.4 was tested in Windows player-hosted co-op on Kiln dev.33.35. The host verified menu navigation and Upward Steering. Kiln enabled steering for the guest after confirming their hook. Both players were observed steering on the preceding 1.3.3 build with the same flight code. Dedicated-server and offline-solo gameplay checks for 1.3.4 remain open. The 1.3.2 release was verified on a Windows dedicated server with a joined Kiln client.

## Credits and license

By Kelaren. OpenAI Codex generated code and in-game settings UI with Kelaren directing the design and testing flight. AI was also used for release text and promotional art. The illustrations are promotional media. This is an unofficial mod. Enshrouded is developed by Keen Games. The mod uses Kiln and is distributed under the [MIT software license](../../LICENSE).
