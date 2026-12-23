# Vein Mining 0.6.5 release readiness

## Validation

- The combined 0.6.5 package uses the official Kiln dev.33.3 SDK and declares Mod API 0.2.61.
- Kelaren confirmed 0.6.5 gameplay in solo and on a dedicated server on Windows with Kiln dev.33.26 and Enshrouded 1.0.2.5. The client and server logs showed zero Vein Mining faults and no repeat of the oversized aim-ray error in those sessions.
- The matching TestKit passed 34 offline checks in dedicated-server and hosting-client fixtures, including the reported oversized aim ray. Real player-hosted gameplay with a guest and positive extra wear remain unverified for 0.6.5.
- The release copy covers the aim-ray fix and retains existing attribution, AI disclosures, and media.

## Publication review

- Approve the exact source diff, package hashes, GitHub operations, and authenticated Nexus plan before publication.
- Verify the 0.6.5 file's version-specific Kiln requirement on Nexus. Preserve the prior files for rollback.
- Verify the public GitHub asset digests, Nexus primary Main File and scan, description and changelog. Keep the published 0.6.1, 0.6.2 and 0.6.4 files available.
