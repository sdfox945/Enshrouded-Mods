# Enemy Weakness HUD 0.3.1 release verification

- [x] Nexus lists 0.3.1 as primary [Main File 3765](https://www.nexusmods.com/enshrouded/mods/511?tab=files&file_id=3765) with a cleared security scan. The approved description and changelog match the listing.
- [x] Version 0.2.5 remains available under Old Files. [Rollback file 3699](https://www.nexusmods.com/enshrouded/mods/511?tab=files&file_id=3699)
- [x] The ZIP contains the same standalone .kiln attached to the [GitHub release](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/enemy-weakness-hud-v0.3.1). GitHub reports the approved hashes for all three assets. The package targets Mod API 0.2.49 and includes the MIT software notice. Isolated Kiln import passed.
- [x] The release DLL is byte-identical to the development DLL tested in-game by the author. The latest client and dedicated server ran the same package on Kiln dev.32.37. The join succeeded with zero HUD warnings, decode errors or sampled faults.
- [x] Offline checks covered server On/Off persistence, independent player and PvP settings, HUD drawing, and older network requests.
- [ ] Individual PvP rule transitions, player-hosted co-op, and a live 0.3.1 archive upgrade and rollback remain unverified.
