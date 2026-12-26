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

Private runners can call `lease.results(workspace, run)` instead of creating the fresh result directory. Register a pinned overlay with `storage.installed(tx, bundle)` immediately after installation. Pass `storage=storage` into server and cook calls where deployment copies are disposable. Keep all normal checks. Only on the successful path, after restoration, evidence and marker closure but before lease release, call `storage.finish(result_path, passed=verdict)`. Never finalize unreviewed interactive results or call this from a recovery block.

Keep `storage.json` with the input and installer receipts for reconstruction. Verify the archive digest and restore just the recorded members to a fresh isolated target. `housekeeping.json` reports released **logical** bytes and holds. Missing completion evidence means review the retained files. No job sweeps earlier runs. `BundleScratch` applies the same exact-copy rule to new private bundle stages and installer fixtures. Call `check_space` once before substantial work as described in the [storage standard](../../docs/standards/WORKSPACE_STORAGE_STANDARDS.md).

```powershell
python -B -m unittest discover -s Enshrouded-Mods/tools/test-manager/tests -v
```
