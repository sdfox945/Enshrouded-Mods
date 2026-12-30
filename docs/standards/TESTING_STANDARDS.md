# Shared testing standards

Use the existing shared Enshrouded test client and shared dedicated test server. The [test manager](../../tools/test-manager/README.md) operates the stock test server and existing cook-only source. A separate account, license or full installation requires a verified technical need and explicit author approval.

Apply the [workspace storage standard](WORKSPACE_STORAGE_STANDARDS.md) to build, staging, lab selection, high-volume operations, development package retention and milestone closeout.

After a game, runtime or SDK migration, verify the affected roles and review replaced environments for retirement. For a changed local feed, test isolated offline restore, cold and warm builds, missing or changed dependencies and package equivalence. Keep unresolved controls and meaningful results. Historical replay is optional unless still required. Obtain separate reviewed approval before removing pre-existing environments.

## Development packages

For every current and future mod, assign the next version once per completed implementation task that changes functionality, configuration, runtime assets or other distributable content. Before producing the updated package, start from each changed component's latest development version, including unpublished work. Follow the mod's established conventions. Use a patch increment for fixes, smaller improvements and compatibility updates, a minor increment for new features or significant improvements, and a major increment for breaking changes or substantial redesigns where appropriate.

Keep the chosen version through individual edits and build retries within the task. Skip increments for read-only investigations, testing without implementation changes, unchanged-source rebuilds, identical repackaging, documentation edits outside the distribution and Nexus description-only updates. Preserve independent component versions. An unchanged relay or native companion keeps its version even when bundled with a new client.

Update project metadata, runtime version reporting, development changelog and applicable dependency declarations. Compile the updated mod and use its existing packaging workflow to generate the importable `.kiln` package, ZIP wrapper and required companion components as applicable. Check that generated manifests, filenames and wrapper contents match the intended component versions. A DLL alone does not complete the task when an importable package can be produced.

Place completed installable development artifacts in `dist/<mod-slug>/` at the workspace root, the parent of this checkout. Use the existing workflow's output option where supported. Otherwise copy and verify the finished files from its internal output. Keep the current intended package for each needed component, including client, server, relay, native or custom runtime components when applicable. Preserve independent component versions. Use lab outputs for test-only builds, logs and intermediate files. Preserve immutable publication artifacts in `releases/<mod-slug>/<version>/`.

Routine development version increments, compilation and packaging require no separate conversational approval. A hold on in-game testing keeps game and dedicated-server launches on hold while local packaging proceeds. Development work alone authorizes no commits, pushes, tags, GitHub releases or Nexus publication.

Build for the intended runtime. Check the [current compatibility reference](COMPATIBILITY.md) for supported builds and consult the [configured test profiles](../../tools/test-manager/README.md#shared-enshrouded-test-manager) for the runtime and executable pins used by the intended client or server. Use an established compatible profile when needed. Preserve shared dependency pins, keep manifest requirements technically justified, and produce only the variants needed for the intended test. If a usable package cannot be built, report the specific compatibility limitation. Historical archives cannot substitute for the updated build.

In the completion response, include the previous and new versions, changes, build and package result, direct local links to the latest importable artifacts in `dist/<mod-slug>/`, runtime compatibility and outstanding testing. Distinguish local package checks from a verified launcher import or gameplay run.

## Kiln MCP tools

Prefer the official Kiln Launcher MCP for package inspection, installed version checks, runtime diagnostics, log retrieval and supported launcher operations. Use the official Kiln Modding MCP when API, release or compatibility research helps a test. Use these tools when they simplify the work. Fall back to existing tools when an MCP tool is unavailable or unsuitable.

Before running a state-changing operation, verify the intended isolated test installation or profile and follow the existing exclusive testing lease. Protect production installations and server configurations. Keep using the existing build, distribution and publishing workflows.

## Profiles and isolation

Maintain profiles for stock Kiln, individual mods, selected combinations and necessary patched variants. Reserve the pair under its exclusive lease. Check the test executable, runtime and active mod profile. Preserve runtime recovery and hard-link safety. Keep the production installation and launcher profiles outside the test workflow.

Use the author's existing Windows and Steam accounts. Normal Enshrouded and Steam behavior is permitted, including Steam Cloud visibility and synchronization, writes to global.ksd, shared settings and metadata updates, caches, autosaves, startup and shutdown. Select only designated Local test characters and worlds. Keep useful test-save backups, especially before tests that deliberately change progression, inventory or saves. Do not monitor or intercept saves, redirect or restore global.ksd, terminate gameplay for normal save activity, or require routine save fingerprints. Keep save identities and machine-specific paths private.

Use a separate dedicated test world, save directory, configuration and network ports. Verify the test executable, runtime, bind and ports. Leave all other characters and worlds alone.

Prefer loopback and freshly restored disposable fixtures. Keep patched and stock runtime variants explicit. Swap only the documented runtime files on a stopped isolated target with recovery receipts. Verify that mutable indexes, configs, cooks, logs and saves are independent. Treat shared hard-linked payloads as immutable. Track links by file identity before any later cleanup. Preserve the Backpack scrollbar patch until an equivalent is verified.

## Exclusive runtime ownership

Use the [shared closeout protocol](../../tools/test-manager/README.md#successful-run-housekeeping) for the whole operation, including secondary overlays. Register copies on creation. Verify baseline restoration before finalizing under the same lease. Keep failed, interrupted and pending manual evidence with a reason and owner. A successful test can still have incomplete housekeeping. Use [scoped review indicators](WORKSPACE_STORAGE_STANDARDS.md#scoped-storage-review) for material retention.

The manager acquires one OS-backed lease for the entire pair. Use its read-only plan before each run, then opt in with `--execute`. The run stores package and runtime provenance, fixture and process records, and recovery intent. A stale marker requires explicit recovery after image/path verification. Time alone does not clear ownership. Restore the verified baseline before releasing the lease. Offline builds can proceed independently if they use their own outputs.

## Gameplay-mode validation

Maintain a per-mod matrix in the [compatibility reference](COMPATIBILITY.md#gameplay-environment-matrix). Record package hash, game and Kiln versions, environment, host/guest components, fixture, observed result and any untested cases. Use the qualified isolated client and dedicated server, approved Local saves and disposable fixtures. Reuse those installations for the following separate lanes:

| Lane | Minimum applicable checks |
| --- | --- |
| Dedicated server | Start with the pinned runtime, confirm mod initialization and authoritative configuration, exercise server gameplay and a real joined client, then restart and check persistence and synchronization. |
| Player-hosted co-op | Start from the isolated host's game profile, verify host initialization, settings and gameplay, then have an authorized guest join and interact. Check host/guest permissions, administration, late join, disconnect/reconnect, version/protocol agreement and persisted world/character state. Confirm host and client roles in the same process only initialize and apply effects or rewards once. |
| Solo | Open the approved Local world without a dedicated connection, confirm initialization and local configuration/UI, exercise the feature, save and reload, then test safe disabling or removal on a disposable fixture. |

Where applicable, test a vanilla guest, a Kiln-enabled guest without the individual mod, a client-side mod joining an unmodded server, version or configuration mismatch, missing optional components, native loading, and package update and uninstall. Keep authority and synchronization checks intact when supporting vanilla guests. If another player is needed, provide reproducible manual steps for the author and one authorized participant on an existing setup. Simulated clients and dedicated-only tests cannot qualify real co-op or solo. Record pending modes until the corresponding tests run.

## Settings and configuration

Include usable settings UI in the initial implementation and when adding a configurable feature. Use Embervale Minimap's grouped settings as the reference for larger interfaces. During applicable UI checks, verify player-friendly labels and descriptions, helpful tooltips, logical grouping and order, and appropriate controls such as sliders, toggles, dropdowns and color pickers. Check defaults, ranges, increments, units and reset-to-default behavior where supported. Verify that the UI clearly distinguishes changes that apply immediately from changes that require a restart. Keep the layout simple for a small set of options.

For mods with applicable server settings, verify the Kiln Server menu shows current authoritative values. Check that authorized administrators can edit them and ordinary players cannot change them. Exercise valid and invalid inputs, persistence after reload or restart, and delivery of updated values to clients where required. Keep client-only preferences separate and verify that administering server settings does not introduce an unnecessary requirement to install the individual mod on the client.

Prioritize dedicated-server validation and check settings access for solo players and hosted co-op hosts where applicable. Reuse the same configuration definitions and authoritative behavior where practical. Keep config files usable for persistence, advanced editing and dedicated-server automation. Verify that UI edits are reflected in saved configuration and that supported manual edits are reflected in the UI and runtime at the documented reload or restart boundary. Preserve existing keys, defaults and saved values where possible. Record any specific Kiln limitation that prevents exposing a setting and track existing UI gaps in normal mod development.

## Required evidence

Keep detailed verification in the applicable development, release and compatibility records and completion reports. Follow the [public changelog and release notes standard](NEXUS_PUBLISHING_STANDARDS.md#public-changelogs-and-release-notes) when preparing player-facing copy. All evidence and qualification requirements below apply to the release.

Record versions, package hashes, launch isolation, fixture provenance, actions and measured observations. Keep compilation, static archive checks, asset cooking, isolated server tests, client bootstrap, real gameplay and multiplayer results distinct. Release checks include actual launcher import, update/replacement, modern package layout, native dependencies, relevant rendering and controls, persistence, safe uninstall and rollback. Joined-client tests must exercise the retained KILN150 UI paths in Belt Lantern, Enemy Weakness HUD, Loot Overhaul and Skill Point Rewards. Keep the build's UI behavior intact until verified. The Batch 2 Loot recipe remains the supported cook input. Nearby-memory allocation warnings have recurred intermittently across fresh server processes, including a Belt/Loot pair without Backpack. Record registry diagnostics separately from fixture pass counts. The underlying placement cause remains unresolved.

Preserve current fixtures, baseline hashes, useful logs, rare failure evidence, cook receipts, required variants and protected records. Use the [manager's completion protocol](../../tools/test-manager/README.md#successful-run-housekeeping) for new tests. Preserve failed, interrupted, unresolved and comparison runs. Only after the whole operation passes, evidence is recorded and the baseline is verified may the owning session release exact, reproducible copies from that operation. Historical and shared resources require separate review and approval. Public release retention does not govern QA.

[Compatibility reference](COMPATIBILITY.md) · [Kiln profiles](https://frostdev.io/kiln/wiki/profiles) · [Runtime and custom game folders](https://frostdev.io/kiln/wiki/install) · [Dedicated-server setup](https://frostdev.io/kiln/wiki/dedicated-servers)
