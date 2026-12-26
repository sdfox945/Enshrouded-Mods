# Manual build and validation

Use PowerShell on Windows x64 with Python 3.11 or later and the .NET 10 SDK on PATH. The recorded SDK is .NET 10.0.404. Supply a local feed containing the two original `Kiln.Api.0.2.0-dev.33.2.nupkg` and `Kiln.Sdk.0.2.0-dev.33.2.nupkg` files. The script checks their SHA-256 hashes before restoring. The dependency and test-tool pins are defined in the script. [Official SDK and runtime assets](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.33.2)

From `mods/embervale-hud`, set `$feed` to the existing SDK feed directory and run the manual builds.

```powershell
& ./scripts/build.ps1 -Mode Build -SdkFeed $feed
& ./scripts/build.ps1 -Mode Lab -SdkFeed $feed
```

Build emits `EmbervaleHud.dll`, manifest and required assets into the private build directory. Lab includes the original Kiln test cases and compile-time diagnostics. The script defaults to ignored `.out` storage and accepts `-Output` for a dedicated build directory. It reuses the pinned feed, extraction cache and incremental outputs, and serializes writes to a chosen output directory. Those outputs belong to this checkout. The project blocks automatic deployment and packaging, including `KilnDeploy`, `KilnPack`, `Publish` and `Pack`.

For managed validation, set `$runtimeBundle` to the original `kiln-runtime-0.2.0-dev.33.2.zip` and `$kilnSource` to an unpacked source tree for tag `v0.2.0-dev.33.2`. The test runner checks the archive and the two upstream test adapters by hash.

```powershell
& ./scripts/build.ps1 -Mode Test -SdkFeed $feed -RuntimeBundle $runtimeBundle -KilnSource $kilnSource
```

Test uses synthetic settings and layout files. It runs the Classic wire, drawing and settings fixtures, HUD editor and recovery suites, layout matrix, sprite lifetime checks and visual previews. Each validation produces a separate result directory with logs and generated images. Keep failures and comparisons in scope when cleaning up local build outputs. [Testing standards](../../../docs/standards/TESTING_STANDARDS.md) Â· [Workspace storage standard](../../../docs/standards/WORKSPACE_STORAGE_STANDARDS.md)

## Isolated runtime profile

For a future client or server session, create distinct disposable profiles such as `embervale-hud-wip-client` and `embervale-hud-wip-server` through the shared testing workflow. Use the approved isolated client, server and save fixtures. Verify the intended runtime, profile roots, recovery marker and lease before putting the manual build output in a test profile. Set `EMBERVALE_HUD_WIP_ROOT` for each test process to the absolute root that owns its Kiln config and mod data.

| Within each fresh root | Purpose |
| --- | --- |
| `config/.embervale-hud-independent-v1` | Test profile marker. Its content is `embervale-hud-independent-v1`. |
| `data/embervale-hud/.embervale-hud-independent-v1` | Matching data marker with the same content. |
| `config/embervale-hud-client.json` | Kiln-owned client settings. |
| `config/embervale-hud-server.json` | Kiln-owned server settings. |
| `config/embervale-hud-access-server.json` | Server controls for optional data. |
| `data/embervale-hud/` | Editor library, settings and layout exchanges. The shared Kiln HUD layout uses `embervale-hud` as its owner key. |

Start with fresh Embervale settings. The preceding worktreeâ€™s testing profile and artifacts are kept for recovery under their original identity. They use different markers and settings. Before qualifying real coexistence, test both manifests side by side in an approved isolated profile and check their overlapping native HUD controls. [Shared test manager](../../../tools/test-manager/README.md)
