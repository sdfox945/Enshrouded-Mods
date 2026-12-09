# Shared testing standards

Use one shared isolated Enshrouded client and one shared isolated dedicated server. The [shared test manager](../../tools/test-manager/README.md) adopts the existing stock server and pins a separate existing cook-only data source. Client and joined runs require verified test resources and writable paths. A separate Windows account, Steam account, game license or complete installation requires a verified technical need and explicit author approval. For another full installation, record alternatives, storage cost, isolation and the retirement plan.

## Profiles and isolation

Maintain lightweight profiles for vanilla, stock Kiln, individual mods, selected combinations, the full collection and necessary patched variants. Each run selects signed-off immutable input packages, a runtime bundle, isolated configuration and disposable world/character copies. Check real executable paths, build and runtime receipts, active mod/loader paths, save roots, profile, Steam context, caches, temporary paths, bind address and ports. A named Kiln profile alone does not isolate Steam saves, cloud sync, global launcher preferences or all caches. Stop at preflight if any write could reach a production installation, profile or save.

The author's existing Windows and Steam accounts are approved when those checks establish the intended test context. Steam Cloud characters may remain visible. Select and modify only explicitly designated test characters and worlds. Verify the actual storage lane, save path and file identity before gameplay. Display names and selection order alone are insufficient. Record offline identification separately from observed runtime save routing. Back up useful test fixtures before destructive inventory, progression, persistence, migration or rollback tests. Preserve production characters, worlds, saves, installations, launcher profiles and Steam Cloud settings. Keep actual save identities, paths and machine-specific configuration in private workspace records.

The shared dedicated server uses a separate test world, save directory, configuration and network ports. Verify the adopted executable and runtime, the intended test world and bind address, all applicable ports and ownership of any running test process before launching. Stop the affected operation if production save data changes unexpectedly.

Prefer loopback and freshly restored disposable fixtures. Keep patched and stock runtime variants explicit. Swap only the documented runtime files on a stopped isolated target with recovery receipts. Verify that mutable indexes, configs, cooks, logs and saves are independent. Treat shared hard-linked payloads as immutable. Track links by file identity before any later cleanup. Preserve the Backpack scrollbar patch until an equivalent is verified.

## Exclusive runtime ownership

The manager acquires one OS-backed lease for the entire pair. Use its read-only plan before each run, then opt in with `--execute`. The run stores package and runtime provenance, fixture and process records, and recovery intent. A stale marker requires explicit recovery after image/path verification. Time alone does not clear ownership. Restore the verified baseline before releasing the lease. Offline builds can proceed independently if they use their own outputs.

## Gameplay-mode validation

Maintain a per-mod matrix in the [compatibility reference](COMPATIBILITY.md#gameplay-environment-matrix). Record package hash, game and Kiln versions, environment, host/guest components, fixture, observed result and any untested cases. Use the qualified isolated client and dedicated server, approved Local saves and disposable fixtures. Reuse those installations for the following separate lanes:

| Lane | Minimum applicable checks |
| --- | --- |
| Dedicated server | Start with the pinned runtime, confirm mod initialization and authoritative configuration, exercise server gameplay and a real joined client, then restart and check persistence and synchronization. |
| Player-hosted co-op | Start from the isolated host's game profile, verify host initialization, settings and gameplay, then have an authorized guest join and interact. Check host/guest permissions, administration, late join, disconnect/reconnect, version/protocol agreement and persisted world/character state. Confirm host and client roles in the same process only initialize and apply effects or rewards once. |
| Solo | Open the approved Local world without a dedicated connection, confirm initialization and local configuration/UI, exercise the feature, save and reload, then test safe disabling or removal on a disposable fixture. |

Where applicable, test a vanilla guest, a Kiln-enabled guest without the individual mod, a client-side mod joining an unmodded server, version or configuration mismatch, missing optional components, native loading, and package update and uninstall. Keep authority and synchronization checks intact when supporting vanilla guests. If another player is needed, provide reproducible manual steps for the author and one authorized participant on an existing setup. Simulated clients and dedicated-only tests cannot qualify real co-op or solo. Record pending modes until the corresponding tests run.

## Required evidence

Record versions, package hashes, launch isolation, fixture provenance, actions and measured observations. Keep compilation, static archive checks, asset cooking, isolated server tests, client bootstrap, real gameplay and multiplayer results distinct. Release checks include actual launcher import, update/replacement, modern package layout, native dependencies, relevant rendering and controls, persistence, safe uninstall and rollback. Joined-client tests must exercise the retained KILN150 UI paths in Belt Lantern, Enemy Weakness HUD, Loot Overhaul and Skill Point Rewards. Keep the build's UI behavior intact until verified. The Batch 2 Loot recipe remains the supported cook input. Nearby-memory allocation warnings have recurred intermittently across fresh server processes, including a Belt/Loot pair without Backpack. Record registry diagnostics separately from fixture pass counts. The underlying placement cause remains unresolved.

Preserve current fixtures, baseline hashes, latest useful test logs, rare failure evidence, cook receipts, required runtime variants and author-protected records. Record disposable generated outputs in a separate test-artifact ledger with provenance, references, reason, link count and proposed retention period. The four-release public rollback window does not govern QA data. Remove test resources only in a separately approved cleanup, after checking dependencies and allocation and preserving the evidence needed to reproduce the test.

[Compatibility reference](COMPATIBILITY.md) · [Kiln profiles](https://frostdev.io/kiln/wiki/profiles) · [Runtime and custom game folders](https://frostdev.io/kiln/wiki/install) · [Dedicated-server setup](https://frostdev.io/kiln/wiki/dedicated-servers)
