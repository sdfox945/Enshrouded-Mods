# Enemy Weakness HUD 0.2.5 release verification

- [x] Nexus lists 0.2.5 as primary [Main File 3699](https://www.nexusmods.com/enshrouded/mods/511?tab=files&file_id=3699) with a cleared security scan. The approved description and changelog match the listing.
- [x] Version 0.2.4 remains available under Old Files. [Rollback file 3681](https://www.nexusmods.com/enshrouded/mods/511?tab=files&file_id=3681)
- [x] The 0.2.5 ZIP passed isolated Kiln import. The package targets Mod API 0.2.49 and carries the MIT software notice and existing HUD graphics. Nexus reports 235,526 bytes, matching the approved ZIP. The published ZIP was verified by metadata.
- [x] All 586 compiled method bodies match the development build used on dev.32.36. The author verified passive wildlife on both HUD displays in solo. The same build completed a real dedicated join with zero HUD warnings or faults, with passive wildlife disabled there.
- [x] Offline checks covered grouped settings, preference migration, backups, independent sizing, pinning, health text, and network padding on dev.32.25 and dev.32.36.
- [ ] Dedicated passive wildlife rendering, player-hosted co-op, and an in-game 0.2.5 upgrade and rollback remain unverified.
