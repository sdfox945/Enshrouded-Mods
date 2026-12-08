# Belt Lantern

Belt Lantern adds three craftable hands-free lanterns to Enshrouded. The dedicated server checks each equip, remove, and light request. Kiln's character storage keeps the equipped lantern with the character.

## Install and use

Both the dedicated server and every connecting client need Kiln and the same Belt Lantern payload.

| Kiln version | Belt Lantern 0.2.1 package |
| --- | --- |
| dev.32.25 | Import `belt-lantern-0.2.1.kiln` in the Kiln Launcher for the client profile. On the server, place the file directly in `kiln/mods`. |
| dev.32.21 or patched dev.32.23 | Import `belt-lantern-0.2.1.zip` in the Kiln Launcher for the client profile. For a manual install or a dedicated server, extract the `belt-lantern` folder into `kiln/mods`. |

1. Stop the game and dedicated server before changing packages. Use one Belt Lantern copy per installation. Kiln gives the folder copy priority if both formats are present. Restart the server and start the client through the Kiln Launcher so it cooks the models on first launch.
2. Open the backpack and select the empty **Lantern** cell to equip the highest-tier lantern you carry. The slot docks below or to the left where there is room. Press **Alt+L** to open the slot directly. Select the occupied cell to return the lantern to a free backpack cell.
3. Press **L** during gameplay or use **Off** and **On** in the Lantern panel. Rebind the toggle in **Kiln → Keys → Belt Lantern**. A newly equipped lantern starts lit. Rejoining with one equipped starts it lit as well.

See [Build and package](#build-and-package) to generate either archive from this checkout.

## Tiers and upgrades

| Tier | Lantern | Craft at | Ingredients | Light radius |
| --- | --- | --- | --- | --- |
| B1 | Scrap Belt Lantern | Hand crafting | 3 Metal Scraps, 2 Resin | 5 m |
| B2 | Copper Storm Lantern | Workbench | B1 lantern, 3 Copper Bars, 2 Resin | 8 m |
| B3 | Frosted Globe Lantern | Alchemist | B2 lantern, 4 Iron Bars, 2 Glass, 1 Ectoplasm Gem | 11 m |

Crafting an upgrade consumes the previous lantern. If you’re wearing it, return it to the backpack before crafting. Existing Belt Lanterns carry over as B1, including equipped copies.

B1 has a patched iron barrel and smoky glass. B2 has a vented copper frame, a latch, and amber panes. B3 has curved steel ribs and a frosted ivory globe. Each chamber glows when lit. All tiers hang from the fixed right-side clip and sway within the 20°–30° outward range.

Before disabling the mod, return the lantern to the backpack. Kiln parks unclaimed storage if its owning mod is disabled. Re-enable the mod to reach the slot again.

## Stuck new-item diamond

Version 0.2.1 adds per-character discovery tracking for all three lanterns and their recipes. Update the server and clients and restart both so Kiln can load the tracking entries. Inspect an existing lantern in the backpack, or highlight its recipe in the crafting menu, to let the game's normal seen behavior clear the mark.

## Verification

On disposable Kiln dev.32.25 installs, the `.kiln` package passed all five dedicated server tests, registered six tracking entries, and advertised the same mod content hash as the folder ZIP. The client cooked and loaded all seven models during bootstrap. Gameplay in a joined world still needs a check.

Version 0.2.1 registered all six tracking entries on the first disposable server boot and passed the five existing tests and ten hot reloads. The isolated client exited before gameplay, so the visual clearing of the mark in a joined world still needs a check.

Version 0.2.0 passed lint, five tests, and ten hot reloads on a disposable Kiln dev.32.21 server. The game registered all three items and recipes, including the predecessor inputs. The server also swapped lit and unlit bodies on a test character while keeping the same clip entity. The release ZIP cooked all seven model assets. Lit and unlit variants use identical geometry, and all three models preserve lower-body clearance across the sway range.

The disposable client accepted the models and pose program during bootstrap and exited before joining a world. Recipe interaction, the hotkey, and the live glow still need a joined-client check.

## Build and package

For development builds, use the current runtime and pinned SDK in the [collection compatibility guide](../../docs/standards/COMPATIBILITY.md). Published downloads retain their own requirements.

Use the .NET 10 SDK. From this directory, create `.kiln-feed` and place `Kiln.Sdk.0.2.0-dev.32.28.nupkg` and `Kiln.Api.0.2.0-dev.32.28.nupkg` in it. Both packages are available in the [Kiln dev.32.18 release assets](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.28). The project pins that SDK and declares mod API 0.2.50.

```sh
dotnet build -c Release
dotnet build -c Release -t:KilnPack -p:KilnPackageOutputPath=dist
```

The build writes the generated manifest to the release output. KilnPack creates the installable .kiln and a ZIP wrapper for distribution. Client cooking reads assets/cook.json and the included model, texture and icon sources. The old folder ZIP converter is retained for historical inputs.

To regenerate the source art, install Pillow and run `python tools/build_model.py`. To run the five `[KilnTest]` tests, install one archive on a private Kiln test server and run `test belt-lantern` from its Kiln console after startup. For asset checks on dev.32.25, run `kiln cook <package> --game <client-lab>` and repeat with `--check`.

## Release notes and credits

- [Development changelog](CHANGELOG.md)
- [Nexus Mods publishing materials](docs/nexus/)
- Belt Lantern by Kelaren. Thanks to Keen Games for Enshrouded and the Kiln contributors for the modding framework. AI assisted development and the procedural lantern artwork.
- [Repository license](../../LICENSE)
