# Glider & Updraft

A Kiln mod for Enshrouded dedicated servers. Version **1.2.0** gives server admins controls for glider handling, the Updraft skill, and optional flight assists. The default settings use the game's normal values.

## Install on a dedicated server

1. Install Kiln **0.2.0-dev.32.18 or newer** on the server.
2. With the server stopped, place the intact `.kiln` from the current development ZIP into `kiln/mods`. Older folder-layout ZIPs use `kiln/mods/glider-updraft/kiln.mod.json`.
3. Start the server. Joining players need compatible Kiln clients. Install the mod itself on the server.

Edit **Servers → your server → Configs** in the Kiln Launcher, or edit `kiln/config/glider-updraft-server.json`. Kiln creates the file on first load and reloads changes while the server runs. In-game changes save to the same file. A [default config example](config/glider-updraft-server.example.json) is available for provisioning.

## In-game settings

Open **Kiln menu → Server → Glider & Updraft**. Pick **All gliders**, **Updraft**, **Flight assists**, or an individual glider tier. The page shows the current values. Select a setting, choose **Edit setting**, then save a new value or restore its default.

The window uses the same server permission as `/glide`. A setting changed by another admin while you were editing is shown at its latest value before you can save again. Players use the server window built into Kiln. Enable **Server windows** for this server on the Kiln menu's **Server** page if the entry is hidden.

## Admin commands

Run these in game chat as a server admin. The commands also work in the Kiln server console.

| Command | Action |
| --- | --- |
| `/glide status` | Show the server's non-default settings. |
| `/glide list` | List the setting sections. |
| `/glide list updraft` | Show the current settings for a section. |
| `/glide get updraft.manaCost` | Show the current value and its default. |
| `/glide set glider.acceleration 1.25` | Give all four gliders 25% more forward acceleration. |
| `/glide set tier1.turnSpeed 1.15` | Increase the basic glider's turn speed by another 15%. |
| `/glide set updraft.manaCost 0.5` | Halve the existing Updraft mana cost. |
| `/glide set assists.unlimitedGliding on` | Remove stamina drain while gliding. |
| `/glide set assists.boostDelaySeconds 0.6` | Wait 0.6 seconds after the glider opens before enabling Sprint Boost. |
| `/glide reset tier1.turnSpeed` | Restore one setting's default. |
| `/glide reapply` | Ask Kiln to apply the saved settings again. |

You can tab-complete setting names. Registry changes are queued for the server's next application pass. A new Updraft uses updated settings on its next activation.

## Settings

| Section | What it controls |
| --- | --- |
| `glider` | Forward acceleration, forward/sideways/vertical drag, turn speed, pitch speed, and banking for all four vanilla gliders. |
| `tier1` through `tier4` | The same settings for each glider tier. Multiply these values by the corresponding `glider` values. |
| `updraft` | Vertical lift, how long the push lasts, and mana cost. A multiplier of 1 keeps the original value. Set mana cost to 0 for free Updrafts. |
| `assists` | Unlimited glide stamina, glide gravity, upward steering and climb angle, sprint boost delay, thrust, speed, climb, coast, and lift. |

With Sprint Boost enabled, Boost Delay defaults to 0.6 seconds. It starts over each time a player opens the glider and applies even if Sprint was already held when they jumped. Enter `0` to restore immediate boost. Existing configs pick up the delay on upgrade, and server admins can change it with the command or launcher.

For momentum-based climbs, enable Sprint Boost with Boost Thrust and Boost Lift set to `0` and Upward Steering off. Kiln's separate Upward Steering rule uses nose-based flight, where the game's glider thrust can sustain a climb.

The charge timer uses Enshrouded's world settings. The Updraft controls here apply to the learned skill. Kiln's `rules.json` limits still govern assists, and upward steering needs a client with the matching steering capability. Kiln's boost lift setting applies in boost mode with upward steering disabled. Plane-style boost uses Kiln's flight path, which can differ from the visible glider angle.

## Build and package

For development builds, use the current runtime and pinned SDK in the [collection compatibility guide](../../docs/standards/COMPATIBILITY.md). Published downloads retain their own requirements.

Install the .NET 10 SDK and PowerShell 7. Download the `Kiln.Sdk` and `Kiln.Api` NuGet packages for `0.2.0-dev.32.28` from the [Kiln release](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.28) and put them in one local folder. Run these commands from this mod's directory.

```powershell
$env:KILN_FEED = 'C:\path\to\kiln-mdk\nuget'
dotnet build ./src/GliderUpdraft.csproj -c Release -t:KilnPack -p:KilnPackageOutputPath=../dist
./scripts/Test-Package.ps1
```

The SDK generates the manifest from [GliderUpdraft.csproj](src/GliderUpdraft.csproj), then writes the installable glider-updraft-1.2.0.kiln and a release ZIP wrapper. The package test inspects the .kiln and checks its software license. [FlightSettings.cs](src/FlightSettings.cs) defines the config defaults, ranges, and help text.

## Compatibility and testing

Version 1.2.0 was checked on a disposable Windows dedicated server with Kiln dev.32.25 and Enshrouded dedicated server build 27094742. Simulated Kiln clients exercised the permissions, settings editor, live changes, and stale-edit handling. Ten hot reloads completed with zero leaked mod contexts. The window's appearance and flight feel in a joined game client remain open checks. See the [test procedure](docs/TESTING.md) and [changelog](CHANGELOG.md).

## Credits and license

Glider & Updraft is by Kelaren, with AI assistance in development, testing, and documentation. Enshrouded is developed by Keen Games. The mod uses the Kiln framework. See the [repository license](../../LICENSE).
