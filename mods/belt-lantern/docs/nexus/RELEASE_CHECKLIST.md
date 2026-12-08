# Belt Lantern (Kiln) 0.2.1 release checklist

## Verified release evidence

- The original folder ZIP and `.kiln` had identical mod payloads. The package’s client cook on Kiln dev.32.25 built seven models, and the client loaded them during bootstrap.
- The disposable dev.32.25 dedicated server registered six item and recipe discovery entries and passed all five mod tests.
- The existing package requires Belt Lantern on the server and all connecting clients. Build both archive formats from source using the steps in the [mod README](../../README.md).

## Before publishing

- [ ] Confirm the download filenames and version, and verify that archives contain the mod, authored assets, and cook recipe. Check that they contain no local configurations, cooked game assets, SDK packages, or logs.
- [ ] Smoke-test a joined client on the intended Enshrouded and Kiln builds. Check all three recipes, upgrade inputs, the slot, bindings, light and sway, and the yellow indicator after inspecting an item and recipe.
- [ ] Supply images that show the current lantern models and make the game and Kiln versions clear in the compatibility notes.
- [ ] Confirm the optional `.kiln` file is accepted before listing it. The ZIP is the main file.
- [ ] Review attribution and the AI assistance disclosure, then preview the BBCode. Add the Nexus mod-page URL to the repository once it is published.
