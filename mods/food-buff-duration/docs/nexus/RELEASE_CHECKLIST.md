# Nexus Mods release checklist

## 0.4.1 — Dismiss individual buffs

- [x] The author verified **Pause → Buffs** and dismissed Sweet as the only player in a player-hosted co-op world.
- [x] The author verified offline solo. Dismissal queued while paused, and Sweet disappeared on returning to the game.
- [x] The exact release package dismissed Liquid on a dedicated server while three other active buffs continued counting down on the joined client.
- [ ] Verify the new feature with a co-op guest and from a dedicated client without the mod.
- [ ] Verify published Nexus formatting, download, and the GitHub release link after publication.

## 0.3.0 — Timed consumables

- [x] The exact package ran on a joined dedicated server. The in-game menu saved 2x and 4x, and the server applied each value to eight buff types. The author observed extended timers on several consumables.
- [x] Verify a clean import, replacement of 0.2.0, and rollback selection in disposable Kiln profiles. The pre-existing config stays intact.
- [x] Verify the shared ZIP, standalone `.kiln`, SHA-256 checksums, manifest, and MIT notice.
- [x] The author confirmed the new timed consumable multiplier works in solo play.
- [ ] Verify the new setting and a fresh consumable timer with a real guest in player-hosted co-op.
- [ ] Check the Nexus formatting preview and verify published links and assets after upload.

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
