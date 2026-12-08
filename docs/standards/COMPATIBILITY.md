# Current compatibility

Reviewed December 7, 2026. The development target is Enshrouded 1.0.2.3, game data 1317040, Steam Windows client 27093864 and dedicated server 27094742. Steam client and server build numbers identify separate binaries. [Keen Games patch notes](https://steamcommunity.com/app/1203620/announcements/) · [Steam client build](https://steamdb.info/app/1203620/depots/) · [Steam server build](https://steamdb.info/app/2278520/depots/)

The official runtime and controller target is Kiln **0.2.0-dev.32.29**. Its Windows bundle reports native ABI **1**, Mod API **0.2.50** and private .NET runtime **10.0.14**. The latest corresponding Windows CLI, SDK, API, Templates and TestKit packages are **0.2.0-dev.32.28**. The dev.32.29 release changed overlay memory checks while retaining the preceding managed API and native ABI. Build with .NET 10. Native builds also require the existing Windows x64 MSVC and Windows SDK toolchain. [Runtime release](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.29) · [Developer kit release](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.28)

| Mod | Build profile | Functional requirement |
| --- | --- | --- |
| Backpack Upgrade Sizes | SDK dev.31.33 and Mod API 0.2.30. | Preserve the verified dev.32.25 patched Windows client for full expanded grid access until [Kiln #206](https://github.com/frostdev-ops/kiln/issues/206) is resolved and accepted in game. The stock server capacity path is separate. |
| Belt Lantern | SDK dev.32.28, API 0.2.50. | Managed mod on host/client with authored models and runtime cooking. |
| Chest Storage Sizes | SDK dev.32.28, API 0.2.50. | Matching boot settings on host and clients. |
| Durability Multiplier | SDK dev.32.28. Declared API 0.2.39. | Dedicated server only. The lower declared API is distinct from the current verified target. |
| Embervale Minimap | SDK dev.32.28, API 0.2.50, dev.32.29 host references. | Modern client and relay remain separate. Client Support 1.0.9 requires Windows x64 and native ABI 1. |
| Enemy Weakness HUD | SDK dev.32.28, API 0.2.50. | Windows client HUD and dedicated server targeting paths. |
| Food Buff Duration | SDK dev.32.28, API 0.2.50. | Dedicated server only. |
| Glider & Updraft | SDK dev.32.28, API 0.2.50. | Dedicated server and Kiln clients. |
| Loot Overhaul | SDK dev.32.28, API 0.2.50. | Native companion 0.2.0 on Windows x64, native ABI 1. |
| Skill Point Rewards | SDK dev.32.28, API 0.2.50. | Matching boot settings on host and clients. |
| Vein Mining | SDK dev.32.28, API 0.2.50. | Combined server and client implementation. The standalone Keys 0.4.1 project is historical. |

These are development requirements. The requirements on already published downloads remain tied to their exact packages and test evidence.

## Framework update procedure

1. Verify official game and Kiln releases, changelogs, bundle manifests, Steam builds and published digests. Record separate runtime, SDK, API, CLI, .NET and ABI versions.
2. Select the latest suitable target and pin exact artifacts. Keep locally patched packages separate from publisher hashes. Record an exception with the functionality and test needed to close it.
3. Inspect each affected mod's dependencies, deprecated APIs, required custom behavior and save/config contracts. Test a candidate before replacing a known-working pin.
4. Build managed and native components. Run existing automated checks, package in isolated output folders and inspect manifests, content, version, notices and cook inputs.
5. Test isolated standalone and relevant combined servers. Verify writable state, profile and save isolation before starting clients. Check applicable install, update, uninstall, UI, persistence and multiplayer paths. Record verified and untested behaviors separately.
6. Update this reference and the mod's development workflow. Identify meaningful distributable changes, proposed version increments and changelog entries. A compatible, unchanged package does not need an automatic release.
7. Follow the [Nexus publishing standard](NEXUS_PUBLISHING_STANDARDS.md) when authorized to prepare a release or promote it to stable. A framework upgrade alone does not start rolling cleanup.
