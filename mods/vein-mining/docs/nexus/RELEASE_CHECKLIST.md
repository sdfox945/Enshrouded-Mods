# Vein Mining 0.6.2 release readiness

## Verified for the candidate

- The pinned Kiln dev.32.28 SDK built the combined package. It declares Mod API 0.2.49 and keeps the existing Kiln dependency and client installation scope.
- Kelaren tested the same gameplay source in `0.6.2-dev.settings` in solo and on a dedicated server on Enshrouded 1.0.2.4 with Kiln dev.32.36. The client and server logs recorded zero Vein Mining faults during those sessions.
- The fixture build passed 24 offline test cases across two simulated environments, with additional checks for the Server panel, administrator permissions, and config reload.
- The final ZIP contains one `.kiln` with the 0.6.2 manifest, managed assembly, README, and MIT notice. Import, upgrade from 0.6.1, and rollback passed in a disposable Kiln profile with the settings file preserved.
- The full description explains how to find both material pickers in the Server menu. The listing keeps the existing credits, AI disclosures, and branding.

## Before publication

- Confirm the release scope with player-hosted co-op and controller gameplay explicitly unverified. Extra tool-wear debit was unavailable in the tested solo runtime. At positive multipliers, dedicated extra wear still needs separate gameplay verification.
- Approve the exact package hashes, scoped source changes, GitHub operations, and authenticated Nexus plan before publication. The published 0.6.1 file is the rollback baseline.
- Verify the published listings and primary file after the authorized operations. Retain the previous stable version.
