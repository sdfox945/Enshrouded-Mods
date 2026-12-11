# Enemy Weakness HUD

Kelaren's Enshrouded HUD shows enemy levels, health, stun buildup, and damage susceptibilities before and during combat. See the [changelog](CHANGELOG.md) for version history.

Download [Enemy Weakness HUD 0.2.4 on GitHub](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/enemy-weakness-hud-v0.2.4) as an importable `.kiln` or ZIP wrapper. The ZIP is also available on [Nexus Mods](https://www.nexusmods.com/enshrouded/mods/511?tab=files).

## Installation

Version **0.2.4** targets [Kiln](https://frostdev.io/kiln/) **0.2.0-dev.32.25** or later. Import `enemy-weakness-hud-0.2.4.kiln` into the client profile for solo or locally hosted play. Guests who want the HUD install the same package.

For a dedicated server, drop the package onto the server's **Mods** page in Kiln and use the dialog's offer to add it to your client profile. You can also copy it into the server's `kiln/mods` folder and restart, then import it separately for each client that wants the HUD. Players without the HUD can join under Kiln's default policy. Update the client and dedicated server to use the same release. The mod uses the same network protocol as 0.2.0. Servers with strict mod version checks may require matching versions.

## Display

- **Before combat**, aim at an enemy to see its damage multipliers. The server can use the camera's aim when the stock trace misses. **Show Crosshair Dot** adds an optional center dot with its own size setting. An up arrow means weakness, a down arrow means resistance, and × means immunity. Armor, hit location, attack modifiers and temporary boss mechanics can affect the result of an actual hit.
- **During combat**, the detailed crosshair panel hides by default. The overhead strip follows the aimed enemy and recent combat targets still in range. The red bar shows health. The thin pale gauge below it fills as the enemy's stun stamina is depleted. **Show Stun Gauge** and **Show Empty Stun Gauge** control it independently of the health bar.
- **Enemy level** appears as a number to the left of the overhead health bar and beside the enemy name in the crosshair panel when the server provides it. By default, the number is green at least 5 levels below you, off-white within 4 levels of you, and red at least 5 levels above you. It also appears off-white if coloring is disabled or your level is unavailable. For dedicated play, install a level-enabled build on both the server and client.
- **At range**, both displays can look for a creature near the center of your aim beyond the stock crosshair trace. The overhead strip can appear while you aim a ranged weapon, even before the enemy engages. Shots that land can keep the HUD active briefly while you lower your weapon.
- **When locked on**, a small reticle appears to the left of the target's overhead bar. **Show Target Lock Marker** controls it. The marker reads the game's hard-lock mode and selected combat target. It requires Kiln's client ECS reads for the running game build.
- **Destructible enemy spawners** such as bone piles and nests get a health-only bar when aimed at or recently hit. **Show Spawner Health** controls this independently of creature health bars. The server can disable spawner readings in its settings.

The server verifies target range and, by default, checks for terrain and voxel buildings between the player and enemy. This visibility check covers voxels. Props and the game's own health-bar visibility rules can differ. Both readouts depend on Kiln's supported game-build capabilities.

Open **Enemy HUD Legend** from the in-game pause menu for all eight damage symbols, the four effect markers and both meter colors. You can also view the [legend image](assets/enemy-hud-legend.png) outside the game.

## In-game settings

- **Client:** Open the Kiln menu, then **Mods → Enemy Weakness HUD → Settings**. Control panel visibility and combat behavior, the weakness, resistance, immunity and neutral filters, numbers, colors, minimum difference, distance, target count, sizes, offsets, opacity and refresh rate.
- **Dedicated server:** A server admin opens **Kiln menu → Server → Enemy Weakness HUD**. Edit a field and select its **Apply** button. The server controls access to each display, voxel visibility, wildlife, maximum range and targets, and the time recent combat targets are remembered.
- **Range:** Fresh installs use 100 m. Both **Display Distance Meters** on the client and **Maximum Distance** on the server can go up to 160 m. Upgrades keep saved distances. Raise both to extend the range on an existing installation.
- **Size:** Both HUD size sliders go up to 300%. They use viewport dimensions, so Kiln's global menu size can be set independently.
- **Crosshair panel position:** Choose a position around the crosshair or a screen corner. **Crosshair Offset Pixels** adjusts the gap from that position.
- **Enemy level colors:** **Enemy Level Color Threshold** controls the minimum difference needed for green or red on both displays. It ranges from 1 to 10 in steps of 1 and defaults to 5, including on upgrade. **Show Enemy Level** and **Color Enemy Levels** are separate client toggles and keep their saved values.
- Settings take effect live and persist in `kiln/config/enemy-weakness-hud-client.json` and `kiln/config/enemy-weakness-hud-server.json` on the respective installations.

## Build

For development builds, use the current runtime and pinned SDK in the [collection compatibility guide](../../docs/standards/COMPATIBILITY.md). Published downloads retain their own requirements.

Use PowerShell, the .NET 10 SDK, and the pinned `Kiln.Api` and `Kiln.Sdk` **0.2.0-dev.32.28** NuGet packages from the [Kiln developer kit](https://frostdev.io/kiln/wiki/dev-kit). Put those two `.nupkg` files in a local folder and pass its path as `-SdkFeed`.

```powershell
./scripts/build.ps1 -SdkFeed 'path/to/kiln-feed'
./scripts/build.ps1 -Mode Package
```

The first command stages the packages in the ignored `.kiln-sdk/` folder and builds into `bin/Release/net10.0/`. The second writes the installable `.kiln` package and its release ZIP wrapper into `dist/`. You can add `-SdkFeed` to any mode on a fresh checkout. The project uses no checked-in third-party binaries or game data.

## Test

Run `./scripts/build.ps1 -Mode Lab` to compile the checks in `tests/LabChecks.cs`. With the .NET path and local feed set up, you can also deploy that configuration directly to an isolated Kiln test server.

```powershell
dotnet build -c Release -t:KilnDeploy -p:EnemyHudLabTests=true "-p:KilnServer=<isolated-test-server-folder>"
```

Start the test server, then write `test enemy-weakness-hud` to `kiln/control/enemy-hud-tests.cmd` in the server directory. Kiln writes the result to `kiln/control/enemy-hud-tests.result.json`. These checks spawn test entities and briefly edit the mod's test-server configuration. Use a disposable world.

The 0.2.2 lab checks cover lock-target selection, affinity classification, the wire format, neutral and stun display rules, destructible-spawner recognition, and ranged enemy readings. The package was also exercised on a dedicated server with a simulated client. The 0.2.3 gameplay code was verified in solo for lock-on and panel placement. For 0.2.4, the author checked both enemy level displays in-game and the same gameplay code ran on both sides of a dedicated-server join on Kiln dev.32.36. Offline checks covered threshold boundaries, config persistence, and padded network messages. Player-hosted co-op remains unverified.

## Credits and license

Enemy Weakness HUD is maintained by Kelaren. It uses the [Kiln modding framework](https://github.com/frostdev-ops/kiln) for Enshrouded by Keen Games. See the repository's [MIT license](../../LICENSE).
