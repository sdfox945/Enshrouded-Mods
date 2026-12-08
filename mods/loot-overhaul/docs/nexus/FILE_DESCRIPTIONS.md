# Nexus file descriptions

Proposed listing title follows the Kelaren convention **Loot Overhaul (Kiln)**. The mod manifest keeps its established name and ID.

## Loot Overhaul 0.5.0

| Field | Value |
| --- | --- |
| File | `loot-overhaul-0.5.0.kiln` |
| Version | `0.5.0` |
| Category | Main Files |
| Installation | Dedicated server, host, and joining clients |
| Requirements | Kiln 0.2.0-dev.32.25 or newer and the matching Ember Crucible native companion |

**File description**

> Managed Loot Overhaul package for Kiln. Adds per-tier rarity settings, optional personal bonus gear, and the Ember Crucible Gear Bench. Replace the previous Loot Overhaul package and retain your server settings and installed Ember Crucible native companion.

## Ember Crucible native companion

The repository build produces `artifacts/kiln/native/ember-crucible-native/` containing `native.json` and `ember-crucible-native.dll` at companion version `0.2.0`. The managed package uses this component on the server and matching clients. This is the same native companion version used by the previous Windows bundle. For a separate archive, preserve the `kiln/native/ember-crucible-native/` directory hierarchy and identify it as a required companion in the main file description. The final archive name should reflect the file selected for publication.

**Companion description**

> Required Windows x64 companion for the Ember Crucible's paid level reforging. Install alongside the Loot Overhaul main package. Players who already have the matching Ember Crucible companion can keep it installed.
