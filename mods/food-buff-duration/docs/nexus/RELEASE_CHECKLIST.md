# Nexus Mods release checklist

## 0.2.0 — Keep food buffs on death

- [x] Dedicated server: a food buff applied after enabling the toggle survived death and respawn. A buff already active when the toggle was enabled did not survive.
- [x] Solo: a food buff gained after enabling the toggle survived death and respawn.
- [x] Include in the proposed Nexus description: **Enable Keep food buffs on death before eating or drinking. The toggle applies only to buffs gained after it is enabled.**
- [ ] Verify player-hosted co-op with a real guest and a vanilla-client join in separate tests.

## 0.1.0 first publication

- [x] Match the version, archive, manifest, install scope, and changelog.
- [x] Verify the release ZIP contains the tested `.kiln` and the package includes the MIT software notice.
- [x] Verify startup and settings tests on the isolated dev.32.29 dedicated server, including ten hot reloads with zero leaked contexts.
- [x] Verify in-game 6.25× edits applied live and saved in solo and dedicated-server sessions on dev.32.36.
- [x] Observe extended food timers on a joined client in the earlier dev.32.36 gameplay check.
- [ ] Verify an actual player-hosted co-op session and a dedicated join using a vanilla client. Keep those claims out of first-release copy until tested.
- [ ] Confirm the signed-in Nexus form's current field labels, previews, permission choices and tags.
- [x] Verify the first public [Nexus listing](https://www.nexusmods.com/enshrouded/mods/517) and its cleared [0.1.0 primary Main File](https://www.nexusmods.com/enshrouded/mods/517?tab=files&file_id=3698).
