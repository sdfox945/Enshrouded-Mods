# Workspace storage standard

Applies to all current and future Kelaren mods, private and experimental work, custom Kiln development, shared tooling, testing and packaging. Paths such as `dist/`, `testing/` and `releases/` are relative to the development workspace. The [testing standard](TESTING_STANDARDS.md) governs isolation and verification. The [publishing standard](NEXUS_PUBLISHING_STANDARDS.md) governs promotion, licensing and public retention.

## Lean Current-Version

Prefer the latest supported Enshrouded builds and compatible official Kiln runtime and SDK. Verify each replacement in its intended role. Keep older inputs only for continuing needs such as active custom variants, migrations, rollback, unresolved investigations or unavailable dependencies. Record the owner, reason and exit condition for significant exceptions. Retained packages alone do not pin entire labs.

## Session ownership

- Start from compatible existing resources. Keep writable outputs in a project and stream-specific build directory or a **fresh**, identifiable job folder. Keep source, immutable inputs, user state, diagnostic evidence and staging separate. Never adopt an existing file as disposable on the basis of its age, name or location.
- At a successful milestone or workspace closure, complete required checks, save evidence, undo temporary deployments, verify restoration, clear only disposable outputs created by this operation, then release the lease. Ordinary safe closeout needs no additional author prompt. A failed cleanup leaves the verdict intact. Record the hold and leave locked files alone.
- Routine disposal requires a known producer, clear ownership, verified recovery or regeneration and no remaining consumer. Check exact paths, links, identity, bytes and dependencies. Reject traversal, junctions, redirects and shared files. Never sweep parents or purge shared caches.
- Retrospective cleanup requires separate reviewed authorization. When the owner explicitly retires historical execution, obsolete generated files need no exact rebuild proof. Verify scope, ownership and absence of active consumers or protected content. Preserve unique source, assets, licenses, user data, evidence and current recovery. Defer uncertainty. Never automate historical deletion.
- A routine task needs no storage audit. Mention only significant retained data, the owner, why it remains and the next release condition. Stop and coordinate on overlapping edits.

## Choosing an environment

Use the existing leased client, dedicated server and cook-only input. Match role, game and data builds, exact runtime hash and variant, SDK/API, native requirements, writable paths and test purpose. Prefer a temporary profile or reversible runtime overlay on a stopped compatible target. Preserve stock, custom, rollback and comparison combinations. Verify dedicated, solo, hosted co-op, joined multiplayer, persistence, reconnect and world-switch cases independently when applicable.

A second complete installation needs a concrete incompatibility or concurrent topology requirement, an owner, an estimated peak, an end condition and explicit approval. Production is never a scratch source for writable state. Share only verified immutable inputs. Never hard-link writable game files, indexes, cook outputs, mutable runtimes, saves, characters, worlds, settings or persistent mod data. A build change needs a separately verified resource pool. Do not use junctions to simulate isolation.

## Space checks

Check free space once on the destination volume for an installation or an operation expected to add **2 GiB or more at peak**, including simultaneous extraction, overlays and copies. This catches a roughly 2.7 GiB HUD launch and 7–8 GiB server copies without gating ordinary builds. Use the lower of current and projected free space. Reassess only if scope or conditions change materially.

| Projected free | Action |
| --- | --- |
| Above 250 GiB | Normal development |
| 150–250 GiB | Prefer reuse and avoid redundant copies |
| 100 to under 150 GiB | Warn once before substantial work |
| Under 100 GiB | Require explicit approval covering the substantial operation and projected headroom |
| Insufficient space for the job | Stop before copying |

An existing approval covering the same operation and low-space condition is sufficient. This check never relaxes installation or production protections. Routine coding, ordinary incremental builds, small packages, documentation and safe housekeeping continue.

## Tests and checkpoints

Register each temporary deployment and secondary runtime when installed. Record the owner and continuing use of shared, incremental, borrowed or protected resources separately. Finalize the entire operation under its existing lease after all borrowed targets have been restored and checked. Report test outcome, restoration and housekeeping independently. Record missing or changed inputs, unresolved results, locked copies and cleanup failures as holds. An interrupted job can recover its baseline without rerunning completed tests. Keep the original result and a separate recovery record. Retirement after a hold requires a new review.

Use the [test manager](../../tools/test-manager/README.md#successful-run-housekeeping). Retain the result, relevant logs, restoration and installation receipts, input versions and hashes, configuration, environment identity, exact fixtures, repro steps and necessary screenshots. Exclude credentials from reports. Preserve saves, persistent data and independent backups. Keep failing, interrupted, pending, diagnostic and unresolved runs until resolved or explicitly released. An interrupted marker requires the normal recovery procedure. Recovery itself never authorizes cleanup.

After complete success, release redundant deployed inputs, temporary game overlays, runtime members, extractions and packaging stages only when proven disposable. Keep incremental products while they save rebuilds. Preserve exceptions for inspection, active comparisons or unresolved warnings.

Keep compact evidence after housekeeping. Avoid permanent absolute paths to disposable outputs. For required replay, retain verified immutable identities, relative layouts, patch deltas and a tested recovery recipe. Existing seals remain binding until separately approved migration or retirement. Preserve original verdicts and seals. Record retired dependencies and lost replay capability separately.

## Retention defaults

| Resource | Retain and reuse |
| --- | --- |
| Development packages | Latest three verified sets per active stream plus protected milestones, current candidates, comparisons, rollback, investigations and referenced builds. Track independently versioned components separately. ZIP wrappers and companions belong to the same set. Keep the intended importable package easy to find in `dist/<slug>/`. No age-based retroactive purge. |
| Published releases | Keep the latest tested published stable logical release plus up to three earlier eligible versions with all required components and records in `releases/<slug>/<version>/`. Never replace published bytes or interrupt approvals, journals or recovery. |
| Build, runtime and SDK inputs | Prefer a verified local NuGet feed where compatible. Pin platform, version, variant and SHA-256. Separate same-version variants. Reuse compatible caches under owner locks with independent writable build outputs. Invalidate on changed inputs. Preserve original feeds while needed, lockfiles, attribution, patches and required diagnostic symbols. Avoid permanent per-job extractions. |
| Backups and logs | Back up affected inputs narrowly. Keep the last verified restore source and active rollback points. Rotate by purpose after a successor is verified. Exclude backup destinations from their own input. Keep relevant logs and failure traces, avoid repeated full snapshots. |
| Research and media | Reuse validated datasets by source build and extraction recipe. Release owned temporary extraction or conversion outputs only after verifying results and regeneration. Keep original media, approved artwork, attribution, licenses and unique captures. |
| Worktrees | Review large generated outputs at milestones and closure. Never automatically remove repositories, branches, worktrees, unique commits, indexes, ignored source, untracked work or local changes. |

## Framework and build lifecycle

Keep the accepted gameplay runtime, previous verified rollback and each pending candidate independent. Acceptance precedes any change to the rollback window. Preserve the matching stock rollback, role manifests, compatibility controls, exact upstream identities, contribution patches, build recipe and current incremental state. For experiments keep the active candidate, stock and independent comparison variants, references and pending review or debugging inputs. Separate mod integration and release preparation from these families.

Reuse verified local feeds and immutable inputs. Key writable build slots by family, role and source/toolchain identities with one writer per slot. Reuse a compatible extraction only after checking its provenance. Store final packages and proof outside temporary stages. Keep symbols and exact sealed files while required. Prefer a tested reconstruction recipe to indefinite historical execution when the owner has released that requirement. Existing resources still require separate retirement approval.

## Scoped storage review

Use [operation accounting](../../tools/test-manager/README.md#operation-accounting) for substantial generated output. Measure owned paths at start, material staging boundaries and closeout. Separate logical size, allocation, shared bytes, verified releases and net retained change. Report partial measurements and observed peaks as such. Review related operations together. Avoid rescanning the workspace or hashing unchanged game data for routine reporting.

Use **1 GiB** of new retained generated output for a brief review and **5 GiB** for an explicit explanation, owner and future review condition. A **525 GiB** measured workspace or **under 150 GiB** free on the working drive prompts a scoped review. These configurable indicators are informational. They confer no deletion authority and do not stop development. Existing preflight space rules still apply.

## Existing sessions and worktrees

A running session may have cached its instructions. Linked checkouts and independent clones retain their own files. Read the current canonical `AGENTS.md` and this standard explicitly at the next task boundary. Use the canonical test manager where compatible. After authorized publication, adopt the reviewed tooling and instructions together through the normal branch integration process when the worktree owner is ready. Never copy over local instructions, switch branches, force a sync or reset active work to propagate policy.
