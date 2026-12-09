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

```powershell
python -B -m unittest discover -s Enshrouded-Mods/tools/test-manager/tests -v
```
