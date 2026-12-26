# Development status

**Work in Progress — Development On Hold**

| Item | Preserved state |
| --- | --- |
| Internal ID | `embervale-hud` |
| Development version | `1.0.0-dev.18+private`, the last completed feature snapshot |
| Independent assembly | `EmbervaleHud.dll` |
| SDK | Kiln.Sdk `0.2.0-dev.33.2`, built with .NET SDK `10.0.404` |
| Last verified Kiln runtime before separation | `0.2.0-dev.33.2+20261214.12841c7` |
| Mod API | `0.2.60` |
| Historical game builds | Steam client `27234833`, dedicated server `27235125` |

[Official pinned Kiln release](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.33.2)

## Completed milestones

| Private build | Preserved milestone |
| --- | --- |
| dev.1–dev.4 | Classic inspection parity, combat retention, managed sample panels, editor and layout recovery. |
| dev.5–dev.8 | Personal readings, layouts and permissions, effects and survival, sender-only transport correction. |
| dev.9–dev.13 | Combat and nearby-player modules, bounded object inspection, integrated layouts, persistence and first consolidated private candidate. |
| dev.14–dev.15 | 46-element audit, contextual open-then-aim inspection, original artwork and texture caching. |
| dev.16–dev.17 | Integrated player frame, effect icons, opt-in character details, illustrated encounter and inventory panels, accumulated pickup notifications and fantasy layouts. |
| dev.18 | Managed visual gallery, migration and regression checks, paired preflight, dedicated self / Minimap / collection lanes and reload checks under the former ID. |
| Later tooling work | Phase 3 added explicit storage closeout and compact, hash-verified recovery checkpoints for the private workflow. |
| Preservation milestone | Independent ID and private markers, source-only catalog entry, manual build and validation, retirement of the runtime preference importer. |

The historic dev.18 qualification included 372 offline assertions, 35 dedicated fixtures and ten server reloads. It deferred the live client session. Those results belong to the predecessor identity and its frozen game builds. They do not establish coexistence or current-game compatibility. The independent validation is recorded in [validation results](docs/VALIDATION.md).

## Implemented behavior

The Classic reader uses a local host mailbox or the server’s optional inspection channel. Personal modules consume capability-checked and permission-gated data. The HUD hides missing or stale readings. The player name and experience have an explicit permission. Inventory, effects and combat remain modular. The HUD editor supports both synthetic previews and separately enabled live layouts. Its paints and atlas compose the nameplate from individual assets and live values. See the [element audit](docs/AUDIT.md) and [editor guide](docs/EDITOR.md).

## Limits and deferred work

- The pinned client has limited native popup and toast geometry. Discovery, recipe, loot or tutorial UI can still overlap legacy layouts where Kiln does not provide a measurable region. Native replacements are opt-in and use coverage checks. Both mods can still draw in the same part of the screen or request the same native HUD surface.
- Open a storage container or station normally, close its menu, then aim back at it from close range. The HUD can show a recent reading or short-lived timer estimate. No remote station pins, completion guarantees, history or additional inventory access are implemented.
- Some visuals use a category icon when exact game artwork is unavailable. Layout, text, native coexistence and animation still need a live review across resolutions and languages. The implemented medal and bars differ slightly from the concept in proportions, material and trim.
- Joined client, local solo, hosted co-op, guest and PvP behavior for the independent build remain unverified. This version predates later Enemy Weakness HUD work on small wildlife and taming. Those changes are separate.
- Runtime support on later game and Kiln builds, full effect artwork, and full native notice prioritization are deferred. No public package or release workflow is planned.

## Resuming the project

Start from this directory and the current canonical workspace standards. Confirm the preserved manual build on the pinned SDK and review the managed fixtures. If changing framework or game versions, recheck compatibility and signed-in client behavior in a leased isolated environment. A future live check should use the new profile recipe, keep both mods in separate directories, and cover duplicate visual surfaces, dedicated join, solo, hosting and reconnect before making claims about coexistence.

Retain the sealed private dev.18 candidate and the Phase 3 reconstruction evidence for historical recovery. These have a different runtime identity. [Build and validation](docs/BUILD.md) · [Architecture](docs/ARCHITECTURE.md)
