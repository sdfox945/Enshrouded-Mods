# Backpack Upgrade Sizes 0.1.0 release checklist

## Release package

- Kelaren published the initial public release as [Nexus Mods listing 507](https://www.nexusmods.com/enshrouded/mods/507). Verified the 0.1.0 main file, checksum, description, changelog, gallery and AI disclosures on the published listing.
- Main file is the rebuilt folder ZIP, `backpack-upgrade-sizes-0.1.0.zip`. Its manifest targets mod API 0.2.30 and declares both sides, matching mod required for joining clients, and required startup.
- The historical scrolling prototype remains available as source and a local build recipe. The release ZIP contains the managed mod, its manifest, the README and the MIT license.
- Use the repository's existing MIT license. Its terms were preserved, and Kiln's original attribution accompanies the prototype patch.

## Verification

- Built the integrated release and lab configurations with .NET SDK 10.0.404 and Kiln SDK dev.31.33. Both built with zero warnings and errors.
- The integrated lab build passed the template, equipped-capacity, smaller swap, and saturated overflow cases on a disposable stock dev.32.25 Windows dedicated server. The Large Backpack was set to +128.
- The exact player ZIP loaded on the same disposable stock dedicated server and applied both Large Backpack capacity fields at +128.
- Reassembled the optional client bundle with the portable packer and passed `kilnctl bundle verify`. The earlier dev.32.25 runtime test is the mouse, controller, and hotbar evidence. This integration did not repeat the graphical client test.
- Compared the seven shipping defaults and the 8–128 range with the source. The default template is documentation. Kiln generates the actual settings file.
- The published player ZIP has SHA-256 `354fdf3a9a0c82b927f1ca05c5b78dbbd2a8586c4e2783dc74bd951d727543b2`. Keep the older 0.1.0 archive variants as local evidence.
- Verified +128 gameplay on official dev.32.30 (Mod API 0.2.51) on Windows Steam client build 27093864 and dedicated server build 27094742. The client logged 152 native Backpack cells in 19 rows and the server read 168 generic inventory slots including both hotbars. Mouse wheel scrolling reached the final row with both hotbars visible. Mouse drag-and-drop moved the 17-log stack from the final slot to hotbar slot 2 and back. Server reads confirmed that all 22 logs remained in inventory.

## Publication and follow-up

- [x] Publish the 0.1.0 main file on Nexus, with its file description and initial changelog.
- [x] Verify the rendered desktop listing and both AI disclosures for the mod code and promotional media. [Nexus AI policy](https://help.nexusmods.com/article/180-ai-policy-changes-2026)
- [x] Complete the stock dev.32.30 dedicated-server mouse gameplay check at +128. Capture the final row and both hotbars in an actual gameplay screenshot.
- [x] Limit the published stock-runtime gameplay claim to the verified Windows dedicated-server mouse test. Controller, solo and actual player-hosted co-op qualification remain pending.
- [ ] Verify physical controller focus scrolling reaches the last row before retiring the custom client runtime from the shared lab.
