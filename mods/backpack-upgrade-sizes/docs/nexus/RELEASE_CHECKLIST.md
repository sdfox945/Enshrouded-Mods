# Backpack Upgrade Sizes 0.1.0 release checklist

## Candidate

- Initial public release candidate for Kelaren. No existing Backpack Upgrade Sizes public listing or release tag was found during preparation.
- Main file is the rebuilt folder ZIP, `backpack-upgrade-sizes-0.1.0.zip`. Its manifest targets mod API 0.2.30 and declares both sides, matching mod required for joining clients, and required startup.
- The native scrolling prototype stays available as source and a local build recipe. Hold the historical custom runtime binaries out of this Nexus upload until redistribution and corresponding source obligations for the bundled runtime components have been reviewed.
- Use the repository's existing MIT license. Its terms were preserved, and Kiln's original attribution accompanies the prototype patch.

## Verification

- Built the integrated release and lab configurations with .NET SDK 10.0.404 and Kiln SDK dev.31.33. Both built with zero warnings and errors.
- The integrated lab build passed the template, equipped-capacity, smaller swap, and saturated overflow cases on a disposable stock dev.32.25 Windows dedicated server. The Large Backpack was set to +128.
- The exact player ZIP loaded on the same disposable stock dedicated server and applied both Large Backpack capacity fields at +128.
- Reassembled the optional client bundle with the portable packer and passed `kilnctl bundle verify`. The earlier dev.32.25 runtime test is the mouse, controller, and hotbar evidence. This integration did not repeat the graphical client test.
- Compared the seven shipping defaults and the 8–128 range with the source. The default template is documentation. Kiln generates the actual settings file.
- A historical top-level ZIP and the smaller runtime-paired ZIP both identify as 0.1.0 but differ in size and digest. The rebuilt player ZIP is the upload candidate, with a narrow file list, no PDB, and the existing repository license. Keep the older archives as local evidence.
- The native grid limits on stock clients, including at large values, are disclosed. Newer game and framework builds and other platforms need their own confirmation.

## Before publishing

- [ ] Confirm that version 0.1.0 is the intended initial public release and select the matching Nexus file.
- [ ] Review the BBCode in the Nexus preview, including the mobile layout and the 167-character summary.
- [ ] Set the Nexus AI disclosure for Codex-generated mod code and listing text, and review the relevant permission and page-description fields with the current upload form. [Nexus AI policy](https://help.nexusmods.com/article/180-ai-policy-changes-2026)
- [ ] Review the Nexus rights and permission selections for this mod. Copy the main file description and initial changelog.
- [ ] Verify that the public GitHub companion link resolves before making the page visible.
