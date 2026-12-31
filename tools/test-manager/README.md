# Shared Enshrouded test manager

Windows runtime manager for the existing test server and cook-only source. Python 3.11+ and the standard library. Client and joined gameplay are manual under the same exclusive lease. Use the author's existing accounts and designated Local test saves. Let the game and Steam operate normally, including Cloud sync, global.ksd, caches, settings and autosaves. The gameplay workflow needs no save monitor, save-triggered shutdown or routine save rehashing. Keep test-save backups and use the separate dedicated test world and ports.

Run from the development workspace with the private `testing/config/environment.json` and `testing/profiles/profiles.json`:

```powershell
$manager = 'Enshrouded-Mods/tools/test-manager/test_manager.py'
$config = 'testing/config/environment.json'
python -B $manager --config $config inspect
python -B $manager --config $config plan collection
python -B $manager --config $config run stock-server --execute
python -B $manager --config $config run belt-only loot-only belt-loot collection --execute
python -B $manager --config $config run chest-save-write chest-save-read --execute
python -B $manager --config $config run cook --execute
python -B $manager --config $config recover --execute
```

Configuration binds existing roots, executable and runtime pins, approved immutable files, fixture CLI and package fingerprints. Profiles contain runtime and mode, approved package keys, expected load checks, mod configuration, fixture names and an optional previous lane supplying a world copy. A profile may also record a gate for future launcher or manual gameplay qualification. The manager compares manifests and local package fingerprints during planning and again before deployment. Supported deployment inputs are pinned installable Kiln files and already prepared fixture/native directories.

An OS-backed byte-range lease covers the pair. The persistent marker records the run, owner, requested profiles, selected roots and versions. The immutable receipts and data are hashed before/after execution. Mutable paths use an intent record and are renamed into private recovery on the same volume. Generated state is retained separately. The Windows Job Object owns launched processes, and run evidence includes executable, PID and creation time. Do not use direct launcher, Steam or legacy scripts against the adopted roots while a lease is active.

After interruption, inspect the marker and owned-process records. Stop only a process independently identified as yours. Run explicit recovery after confirming the owned images have stopped. Recovery restores only the known state paths and checks original fingerprints. Keep the records when recovery reports drift. New profiles, deployable archives and earlier world lanes remain private. The [testing standard](../../docs/standards/TESTING_STANDARDS.md) governs release evidence.

## Successful run housekeeping

The CLI releases verified disposable deployment and cook-tool copies only after the **whole suite** passes, results are written and the baseline is restored under the same lease. Add `--keep-generated` to `run` for investigations and comparisons. Failure, interruption and explicit recovery retain the generated state. Unknown files, mutable data, evidence and worlds are outside automatic cleanup.

The CLI totals pinned deployment and cook tool sizes before execution. Account separately for large extracts or custom overlays in their owning runner. Use `--space-approved` only after explicit authorization for the projected low-space job. It grants no authority to create another installation.

Create one fresh run with `storage = lease.results(workspace, run, owner=project, operation=milestone, inputs=pins)`. Supply compact public identities or digests only. Call `storage.borrowed(tx)` after preparing a borrowed target. Register **each** pinned overlay immediately with `storage.installed(tx, bundle)`. Pass `storage=storage` to server and cook calls. Keep all normal checks. After restoration, evidence and marker closure, call `storage.finish(result_path, passed=verdict)` before lease release. Supply the verified whole-operation verdict. For a supervised hold use `storage.retain("manual pending", reason, review=condition)`. A failed verdict or omitted closeout keeps the payloads. Interrupted recovery restores borrowed state only.

Keep `storage.json` with original inputs and installer receipts. Verify each archive and restore the recorded members to an isolated target when needed. `storage-open.json` identifies the job. `storage-groups.jsonl` records registrations. `housekeeping.json` records the terminal status, logical bytes, verified physical releases and holds separately from the verdict. On Windows, the manager verifies and releases each disposable file through the same handle. Empty directories, unknown siblings and unregistered secondary installs are preserved. Missing terminal evidence calls for investigation. Review settled holds against the original receipt, owner, reconstruction sources and tested successor before requesting retrospective approval.

## Operation accounting

For a runner that owns multiple stages or both sides of a test, use the [shared operation lifecycle](LIFECYCLE.md). It provides one outer verdict and receipt for Python and PowerShell callers alongside the existing manager entry points.

Use Python 3.11+ with the tools directory on the import path. For packaging rehearsal use `BundleScratch`. For other temporary copies use `BuildStage(parent, owner, operation)`, its `stage_copy(source, relative, sha256)`, and `finish(proof_path, passed=True)` with a separate JSON verification record containing `"verified": true`. Only files created by that instance are eligible. Keep final packages, originals and incremental resources outside the stage. Call `check_space` before substantial work under the [storage standard](../../docs/standards/WORKSPACE_STORAGE_STANDARDS.md).

For an incremental build use `with storage_accounting.incremental(parent, family, role, pins, sources=paths) as slot:` with matching dictionaries of SHA-256 pins and absolute paths. Reuse the verified slot under its writer lock. Declare only the generated subdirectories in `Operation(owner, milestone, roots, inputs=pins)`. Call `sample()` at major boundaries and save the result of `close(reason, review)` in the existing evidence. This measures changes and never deletes a build tree. A sampled peak is a lower bound. Measurements exclude the terminal receipt itself. Shared identities are charged once per sample, with independent allocation shown separately. Scope overlap between independent operations needs owner review.

Read the immediate children of a results directory or pass specific job paths or receipts. The summary ranks net independently allocated growth, groups it by owner and flags open or interrupted operations. Each receipt also reports the scoped allocation delta, which includes shared files. Unknown measurements leave the delta unavailable. Older receipts may only have the scoped delta. Compare non-overlapping operations and use `--help` for configurable indicators. Supply a workspace measurement only when one already exists.

A source map pairs original absolute paths with proposed exact replacements. Replay planning checks the sealed direct files, external dependencies, archives and archive members. Missing or changed inputs block the check. A match covers the inputs listed in the seal. It leaves the original seal and test verdict intact and does not execute or certify reconstruction.

```powershell
python -B Enshrouded-Mods/tools/test-manager/storage_accounting.py testing/results
python -B Enshrouded-Mods/tools/test-manager/storage_accounting.py plan.json --replay-map replacements.json
```

```powershell
python -B -m unittest discover -s Enshrouded-Mods/tools/test-manager/tests -v
```
