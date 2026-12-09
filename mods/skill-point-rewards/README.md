# Skill Point Rewards (Kiln)

By Kelaren for Enshrouded. [Nexus Mods page](https://www.nexusmods.com/enshrouded/mods/475) · [GitHub release](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/skill-point-rewards-v1.1.2) · [SHA-256 checksums](https://github.com/sdfox945/Enshrouded-Mods/releases/download/skill-point-rewards-v1.1.2/SHA256SUMS.txt) · [Changelog](CHANGELOG.md)

Configure the skill points Enshrouded gives for each level gained, standalone Shroud Root, and Elixir Well. Skill Point Rewards 1.1.2 requires Kiln 0.2.0-dev.32.25 or newer (Mod API 0.2.49).

Import **Skill-Point-Rewards-1.1.2.kiln** into Kiln and enable it on the host and every joining client. For a drop-in dedicated server, put the `.kiln` file in `kiln/mods`. On a fresh install, Kiln creates `skill-point-rewards.json` in the active profile's config folder on first launch. Dedicated servers using drop-in mods use `kiln/config`. Use the same reward settings on all sides and restart each game or server process after editing.

For the Nexus folder ZIP, import it through the Kiln Launcher or extract its `skill-point-rewards` folder into the dedicated server's `kiln/mods`. [Nexus install guide](docs/INSTALL-NEXUS.txt)

When upgrading, keep your existing `skill-point-rewards.json`. In a managed profile, select version 1.1.2 for the existing entry. For drop-in installs, close the game or stop the server and move the old mod folder or package outside `kiln/mods` before placing the new package there. A folder takes precedence over a file with the same mod ID.

| Setting | Default | Range |
|---|---:|---:|
| `pointsPerLevel` | 2 | 0–100 |
| `pointsPerShroudRoot` | 1 | 0–255 |
| `pointsPerElixirWell` | 3 | 0–255 |
| `locationOverrides` | `[]` | List of `id=points` strings |
| `rewardNotifications` | `false` | `true` or `false` |

Use the [example configuration](config/skill-point-rewards.example.json) as a reference. The game creates its own active file on first launch.

The standalone root and well rewards still come from their first-clear records for each character. The Cold Heights well divides a single well reward as evenly as possible across its three roots. The numbered roots receive any extra points in order (`.1`, `.2`, `.3`). For example, a 5-point well pays 2, 2, and 1 across those roots.

### In-game display and chat receipts

Choose **Skill Point Rewards** at the Flame Altar to see the applied rewards, the Cold Heights split, and any edits awaiting restart. A range means rewards of that type vary by location. When you join a compatible server, the same panel shows its applied rewards and any differences, including the first differing location.

Set `rewardNotifications` to `true` on the host or dedicated server to enable private chat receipts for natural level-ups and newly earned root or well rewards. Receipts use the resolved point values, including individual Cold Heights roots. This switch applies live and is off by default.

### Location overrides

Add strings to `locationOverrides` using exact knowledge IDs from Kiln's `knowledge` registry or the Shroud Roots catalog, where the location's `knowledge` field supplies the flag. Prefix its eight hexadecimal digits with `game:knowledge_`. Use `cold-heights` to set the entire three-root well.

```json
"locationOverrides": [
  "game:knowledge_00ec3c3e=7",
  "game:knowledge_6534dc35=12",
  "cold-heights=8"
]
```

Amounts can be 0 through 255. Each entry takes precedence over its global setting. A Cold Heights total of 8 splits into 3, 3, and 2. Invalid, unknown, and duplicate entries are reported in the mod log. The first valid value for a duplicate ID wins.

Enshrouded recomputes totals for existing characters using their current level and recorded clears. Lowering a character's total below their spent points can reset their skill tree on next login. Use one mod or admin setting to control each reward. A setting left at its vanilla value normally leaves that reward family available for other mods to manage. The three Cold Heights plants follow the well setting.

## Build and test

Build Skill Point Rewards with the mod-specific dev.32.25 SDK pin so the package can load on Mod API 0.2.49. See the [collection compatibility guide](../../docs/standards/COMPATIBILITY.md) for the shared testing targets.

Use the .NET 10 SDK and PowerShell 7. Create `.kiln-feed` next to this README, then place `Kiln.Sdk.0.2.0-dev.32.25.nupkg` and `Kiln.Api.0.2.0-dev.32.25.nupkg` from the pinned Kiln release in that folder. The project's NuGet configuration resolves the Kiln packages from this feed. [Kiln SDK downloads and checksums](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.25)

From the mod directory run:

```powershell
pwsh -File scripts/build.ps1
pwsh -File scripts/build.ps1 -Package
```

The first command builds the mod into `artifacts/build`. The second also writes the standalone `.kiln`, a folder ZIP for Nexus, and SHA-256 checksums into `artifacts/release/<version>`. Use -ArtifactsDirectory for a separate output root. Git excludes the SDK downloads and generated output.

To build the in-game integration tests, run `pwsh -File scripts/build.ps1 -IncludeLabTests`. Copy `artifacts/lab-build` into an isolated server's `kiln/mods/skill-point-rewards` folder, start the lab server with its own world and settings, point the Kiln CLI at that server, then run `kiln test skill-point-rewards`. The tests compare the registry configuration with the rewards the game uses and check overrides, Cold Heights splits, and the comparison protocol.

## Compatibility and credits

The offline-host fix was checked in a pre-release build on Enshrouded 1.0.2.3 and Kiln 0.2.0-dev.32.25. The client ran an offline session without the repeated `OnClientTick` errors, then joined a dedicated server with matching reward settings. Actual player-hosted co-op gameplay remains unverified.

The compact layout and 3 / 2 / 5 comparison were verified with a Windows client and dedicated server on Enshrouded 1.0.2.3 (game data 1317040) and Kiln 0.2.0-dev.32.25. The author also confirmed the final 1.1.1 package on their installed setup. The comparison displays applied server values. Changes to startup settings still require matching copies and restarts.

The repository build passed all six integration tests on an isolated Windows dedicated server on the same game and Kiln versions. That run used 3 / 2 / 5 and location overrides, and verified all 78 world reward entries.

Enshrouded is developed by Keen Games. Kiln is developed by Frostdev and the Kiln contributors and is distributed separately under the MIT license. OpenAI Codex helped implement and test the mod. Built-in OpenAI ImageGen generated its original Kiln icon and Nexus artwork.

See the [repository license](../../LICENSE) and the [Nexus publishing materials](docs/nexus/RELEASE_CHECKLIST.md).
