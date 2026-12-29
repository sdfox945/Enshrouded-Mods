# Enemy Weakness HUD

Kelaren's Enshrouded HUD shows enemy levels, health, stun buildup, and damage susceptibilities before and during combat. See the [changelog](CHANGELOG.md) for version history.

Download [Enemy Weakness HUD 0.6.0 on GitHub](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/enemy-weakness-hud-v0.6.0) as a standalone `.kiln` or importable ZIP. The ZIP is also available on [Nexus Mods](https://www.nexusmods.com/enshrouded/mods/511?tab=files).

Version **0.6.0** adds Focused Light and Corruption stack counts to the overhead HUD and crosshair panel. [Nexus gallery](https://www.nexusmods.com/enshrouded/mods/511?tab=images)

## Installation

Version **0.6.0** targets [Kiln](https://frostdev.io/kiln/) **0.2.0-dev.32.25** / Mod API **0.2.49**. Import `enemy-weakness-hud-0.6.0.kiln` into the client profile for solo or locally hosted play. Guests who want the HUD install the same package.

For a dedicated server, drop the package onto the server's **Mods** page in Kiln and use the dialog's offer to add it to your client profile. You can also copy it into the server's `kiln/mods` folder and restart, then import it separately for each client that wants the HUD. Players without the HUD can join under Kiln's default policy. Update the client and dedicated server to use the same release. The mod uses the same network protocol as 0.2.0. Servers with strict mod version checks may require matching versions.

## Display

- **Before combat**, aim at an enemy to see its damage multipliers. The server can use the camera's aim when the stock trace misses. **Show Aim Dot** adds an optional center dot with its own size setting. An up arrow means weakness, a down arrow means resistance, and × means immunity. Armor, hit location, attack modifiers and temporary boss mechanics can affect the result of an actual hit.
- **During combat**, the detailed crosshair panel hides by default. The overhead strip follows the aimed enemy and recent combat targets still in range. The red bar shows health. The thin pale gauge below it fills as the enemy's stun stamina is depleted. **Show Stun Gauge** and **Show Empty Stun Gauge** control it independently of the health bar.
- **Visible enemies.** Enable **Show Visible Enemies** under **Overhead HUD** to see readings on nearby enemies in view before aiming or entering combat. The aimed or locked target gets the first slot, followed by nearby enemies. Server range and voxel visibility rules still apply. The client and server each cap overhead targets at up to eight.
- **Enemy level** appears as a number to the left of the overhead health bar and beside the enemy name in the crosshair panel when the server provides it. By default, the number is green at least 5 levels below you, off-white within 4 levels of you, and red at least 5 levels above you. It also appears off-white if coloring is disabled or your level is unavailable. For dedicated play, install a level-enabled build on both the server and client.
- **At range**, both displays can look for a creature near the center of your aim beyond the stock crosshair trace. The overhead strip can appear while you aim a ranged weapon, even before the enemy engages. Shots that land can keep the HUD active briefly while you lower your weapon.
- **When locked on**, a small reticle appears to the left of the target's overhead bar. **Show Lock-On Marker** controls it. **Keep Panel on Locked Target** can keep the panel on that enemy during combat. It clears when a valid reading is lost and returns to ordinary aiming behavior on unlock. Lock-on requires Kiln's client ECS reads for the running game build.
- **Destructible enemy spawners** such as bone piles and nests get a health-only bar when aimed at or recently hit. **Show Destructible Spawner Health** controls this independently of creature health bars. The server can disable spawner readings in its settings.

The server verifies target range and, by default, checks for terrain and voxel buildings between the player and enemy. This visibility check covers voxels. Props and the game's own health-bar visibility rules can differ. Both readouts depend on Kiln's supported game-build capabilities.

Open **Enemy HUD Legend** from the in-game pause menu for all eight damage symbols, the four effect markers and both meter colors. The legend keeps the illustrated layout with either icon set and shows the damage-type palette when **Color by Damage Type** is enabled. The [original legend image](assets/enemy-hud-legend.png) is also available outside the game.

## In-game settings

- **Enemy marks.** See Focused Light (up to three stacks) and Corruption (up to five) on eligible enemies. Under **Enemy Marks**, choose either display, either effect, and whether to use the game status icons. Both displays and both effects start on. The HUD uses its own icons when game artwork is unavailable. The marks describe the target's current effects. The HUD does not attribute them to a specific player.
- **Server mark access.** **Allow Enemy Marks** starts on under **Access** in the server menu. Existing distance, line-of-sight, and display rules apply. Install 0.6.0 on both the dedicated server (or co-op host) and HUD clients for mark readings.

- **Client.** Open **Kiln → Mods → Enemy Weakness HUD → Settings**. Settings are grouped under **Crosshair Panel**, **Overhead HUD**, **Aim Dot**, **Scale and Appearance**, **Position and Range**, **Enemy Levels**, and **Damage Readings**.
- **Dedicated server.** Admins open **Kiln → Server → Enemy Weakness HUD**. Select an On/Off control under **Access** or **Eligible Targets** to save and apply it immediately. Under **Limits**, finish entering a number and select **Apply**. With 0.4.1 on both ends and Kiln config sync enabled, connected clients see the server's active values as read-only in their mod settings.
- **Range.** Fresh installs use 100 m. **HUD Display Distance** on the client and **Maximum HUD Distance** on the server each go up to 160 m. Both limits apply.
- **Scale.** **Crosshair Panel Scale** controls the detailed panel. **Aim Dot Diameter** controls the center marker. **Overhead Bar Group Scale** controls health, stun, level and lock marker. **Overhead Damage Icon Scale** controls weaknesses, resistances, immunities and their overhead multipliers. The old overhead scale becomes the starting value for both overhead sliders.
- **Damage icons and colors.** **Use Game Damage Icons** defaults on and reads the weapon tooltip icons from the installed game. Turn it off to use the original mod icons. Missing artwork falls back to the original symbols. **Color by Damage Type** is optional and uses color for the damage type. The up triangle, down triangle, cross, and dash still show weakness, resistance, immunity, and neutral damage.
- **Crosshair panel position.** **Panel Position** selects an anchor. **Panel Gap Pixels** sets the gap from it. **Keep Panel on Locked Target** and **Show Panel Health Bar** start off.
- **Health text.** **Overhead Health Text** and **Panel Health Text** each offer Off, Percent, Current and Max, or Both. Use the updated package on both ends of a dedicated connection for exact totals. If totals are unavailable, Both falls back to percent where health is known. Spawners with unknown health totals keep the bar without a number.
- **Wildlife.** Turn on **Allow Passive Wildlife Inspection** in the server settings to show aimed-at passive wildlife on both displays. Enable **Show Overhead HUD Outside Combat** on the client to see overhead readings while aiming outside combat. The camera fallback can pick up the lower bodies of small tameable animals. Animals without a health pool can show their name and taming details. **Show Neutral Damage in Panel** controls whether near-normal damage is listed there. Friendly creatures and farm animals stay excluded.
- **Taming progress.** Turn on **Wildlife → Show Taming Progress** in the client's Kiln settings, then aim at a tameable animal. The overhead HUD shows hearts and the exact completed and required steps, including outside combat. The crosshair panel shows the same count and the animal's action. Passive animals require **Allow Passive Wildlife Inspection**.
- **Taming alerts.** With **Show Taming Progress** enabled, a yellow `?` indicates Alert and a red `!` indicates Danger above the animal. The crosshair panel shows Calm, Alert, or Danger alongside the action. Alert warnings require 0.4.2 on both ends of a dedicated connection and appear when the game supplies the wildlife alert state.
- **Enemy level colors:** **Enemy Level Color Threshold** controls the minimum difference needed for green or red on both displays. It ranges from 1 to 10 in steps of 1 and defaults to 5, including on upgrade. **Show Enemy Level** and **Color Enemy Levels** are separate client toggles and keep their saved values.
- Settings take effect live and persist in `kiln/config/enemy-weakness-hud-client.json` and `kiln/config/enemy-weakness-hud-server.json` on the respective installations. Existing flat configs move into groups and keep their saved values. The original config is kept alongside the migrated file as a `.before-hud-groups.bak` backup.

## PvP opponents

Install the same release on the server and every client using the player HUD. Enable **Show PvP Opponents** under **Kiln → Server → Enemy Weakness HUD → Eligible Targets**, and activate PvP through your server's PvP controls. The HUD option defaults to off. The server supplies readouts only for players Kiln currently considers hostile to the viewer, within the configured range and voxel visibility limits.

Aim at an opponent to see their name, level, and health. The panel uses its usual combat visibility setting and includes a PvP health bar. The overhead display can stay on opponents who recently hit you or took a hit from you. It uses **Remember Combat Targets** as its timeout. PvP readouts lack lock-on markers, stun gauges, and damage badges.

## Player health overhead

Enable **Show Player Health Overhead** under **Eligible Targets** to show nearby players, including allies, when PvP is off. This server setting starts off and only adds overhead readouts. Clients use their existing overhead health, level and text options, and the server's range, visibility and target limits still apply. To use these bars in place of Enshrouded's friendly bars, set **Friendly Health Bars** to **Hidden** under **Settings → Game → HUD Visibility** on the client.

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

The 0.2.2 lab checks cover lock-target selection, affinity classification, the wire format, neutral and stun display rules, destructible-spawner recognition, and ranged enemy readings. The package was also exercised on a dedicated server with a simulated client. The 0.2.3 gameplay code was verified in solo for lock-on and panel placement. For 0.2.4, the author checked both enemy level displays in-game and the same gameplay code ran on both sides of a dedicated-server join on Kiln dev.32.36. For 0.2.5, the author verified passive wildlife on both displays. The same gameplay code ran in solo and on both sides of a dedicated-server join on Kiln dev.32.36. Offline checks covered grouped config migration, independent sizing, lock-on, health text, and padded network messages. The author tested the 0.3.1 player HUD and server controls. The same gameplay code ran on both sides of a successful dedicated-server join on Kiln dev.32.37, with zero HUD warnings, decode errors, or sampled faults. Offline checks covered immediate settings persistence, player HUD rendering, and compatibility with older request formats. Player-hosted co-op remains unverified.

## Credits and license

Enemy Weakness HUD is maintained by Kelaren. It uses the [Kiln modding framework](https://github.com/frostdev-ops/kiln) for Enshrouded by Keen Games. See the repository's [MIT license](../../LICENSE).
