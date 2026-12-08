# Shared testing standards

Use one shared isolated Enshrouded client and one shared isolated dedicated server once both are qualified. Reuse existing verified labs during the transition. Additional complete installations require an author decision that records the limitation, alternatives, storage cost, isolation and retirement plan. The centralized environment and its future manager are designs during Batch 2.5.

## Profiles and isolation

Maintain lightweight profiles for vanilla, stock Kiln, individual mods, selected combinations, the full collection and necessary patched variants. Each run selects signed-off immutable input packages, a runtime bundle, isolated configuration and disposable world/character copies. Check real executable paths, build and runtime receipts, active mod/loader paths, save roots, profile, Steam context, caches, temporary paths, bind address and ports. A named Kiln profile alone does not isolate Steam saves, cloud sync, global launcher preferences or all caches. Stop at preflight if any write could reach a production installation, profile or save.

Prefer loopback and freshly restored disposable fixtures. Keep patched and stock runtime variants explicit. Swap only the documented runtime files on a stopped isolated target with recovery receipts. Verify that mutable indexes, configs, cooks, logs and saves are independent. Treat shared hard-linked payloads as immutable. Track links by file identity before any later cleanup. Preserve the Backpack scrollbar patch until an equivalent is verified.

## Exclusive runtime ownership

The future test manager must acquire an OS-enforced exclusive lease before touching a shared runtime, with one lease covering both installations for joined runs. Record run ID, owner, profile/runtime/build, resources, acquisition time, owned PIDs with start times and recovery manifest in a durable record. Reject competing runs. A stale record requires process and path verification and deliberate recovery. Time alone does not clear ownership. Stop only owned processes and restore the verified baseline before releasing the lease. Offline builds can proceed independently if they use their own outputs.

## Required evidence

Record versions, package hashes, launch isolation, fixture provenance, actions and measured observations. Keep compilation, static archive checks, asset cooking, isolated server tests, client bootstrap, real gameplay and multiplayer results distinct. Release checks include actual launcher import, update/replacement, modern package layout, native dependencies, relevant rendering and controls, persistence, safe uninstall and rollback. Joined-client tests must exercise the retained KILN150 UI paths in Belt Lantern, Enemy Weakness HUD, Loot Overhaul and Skill Point Rewards. Keep the build's UI behavior intact until verified. The Batch 2 Loot recipe is the supported cook input. The Batch 1 combined registry symptoms were not reproduced on the Batch 2 runtime; the earlier cause remains unknown.

Preserve current fixtures, baseline hashes, latest useful test logs, rare failure evidence, cook receipts, required runtime variants and author-protected records. Record disposable generated outputs in a separate test-artifact ledger with provenance, references, reason, link count and proposed retention period. The four-release public rollback window does not govern QA data. Remove test resources only in a separately approved cleanup, after checking dependencies and allocation and preserving the evidence needed to reproduce the test.

[Compatibility reference](COMPATIBILITY.md) · [Kiln profiles](https://frostdev.io/kiln/wiki/profiles) · [Runtime and custom game folders](https://frostdev.io/kiln/wiki/install) · [Dedicated-server setup](https://frostdev.io/kiln/wiki/dedicated-servers)
