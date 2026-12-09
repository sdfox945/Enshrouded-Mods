# Vein Mining 0.6.1 release readiness

Status **Nexus draft. Public Nexus publication is pending.**

## Verified

- The pinned dev.32.28 SDK built the release and test fixture. A separate build against dev.32.25 verified the candidate compiles against API 0.2.49.
- All 14 automated fixtures passed on the isolated dev.32.29 dedicated server. The final package loaded in a separate run and the test manager restored the baseline.
- The ZIP contains a single .kiln package with the 0.6.1 manifest, managed mod, README, and root MIT software notice. The dev.32.25 CLI imported it, replaced 0.6.0, and rolled back in a private profile while preserving a test config.
- Kelaren tested Vein, Tunnel, Stair Up, and Stair Down in solo and dedicated gameplay on Enshrouded 1.0.2.3 with the earlier combined 0.6.0 build and Kiln dev.32.25. The release candidate carries forward the gameplay source.
- Kelaren also tested 0.6.1 in live solo and dedicated gameplay. The installed client and server packages matched the exact release candidate, and both logs showed zero Vein Mining faults on Kiln dev.32.25.
- Kelaren approved release with player-hosted co-op explicitly marked **unverified**. Real hosted gameplay with a guest remains a follow-up.
- The authenticated Kelaren inventory returned no existing Vein Mining listing. No earlier stable public files are eligible for archival.

## Open for Nexus publication and follow-up

- Verify saved settings migration explicitly. The installed candidate loaded on both sides, and private-profile package import and rollback preserved the test configuration.
- In Enshrouded's Nexus mod submission UI, prepare a draft titled **Vein Mining (Kiln)**. Use the prepared descriptions and preview their formatting. Use Gameplay as a tag and Miscellaneous as the proposed category. Add **Kiln - Universal Mod framework and Launcher** (Nexus mod 301) as a required dependency. The Keys add-on and XHL are outside the dependency list.
- Use **AI-Generated Content** for the Codex-generated C# and UI and **AI Media** for the Codex-written Nexus copy. The author reviews the required fork and AI-use fields and their consistency with the MIT software license.
- Record the draft's real listing IDs. Use the shared publisher to prepare and review the online plan. Obtain exact plan approval before public writes.
- After authorized publication, verify the listing, primary ZIP, dependency, scan, public download, changelog, and Git source association. Keep historical local builds intact.
