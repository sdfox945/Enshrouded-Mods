# Enemy Weakness HUD 0.4.2

This release adds optional taming progress and alert warnings, fixes a HUD shutdown during Kindlewastes Sporehead fights, and lets connected players see the server's active HUD settings.

## Changes since 0.3.1

- **Taming progress.** Enable **Wildlife → Show Taming Progress** to see hearts and completed steps overhead and the animal's action in the crosshair panel. The setting defaults to off. Passive wildlife also requires **Allow Passive Wildlife Inspection** on the server.
- **Taming alerts.** A yellow `?` means Alert and a red `!` means Danger. The crosshair panel shows Calm, Alert, or Danger alongside the animal's current action.
- **Sporehead fix.** When a creature part has no resistance data, the HUD can resolve the aim to its parent. Standalone creatures with missing resistance data can still show health.
- **Server settings sync.** Connected players can see the server's current settings as read-only in Kiln. Changes propagate during the session when Kiln config sync is enabled.

## In-game verification

- **0.4.2 on Kiln dev.33.26.** The author saw the new taming alert indicator in a live dedicated-server session. Both the client and dedicated server loaded 0.4.2 and reported zero HUD faults in the logs reviewed.
- **0.4.1 on Kiln dev.33.26.** The author confirmed the HUD stayed visible during a Kindlewastes Sporehead fight and still worked on another enemy. With the client still connected, the author changed Maximum HUD Distance from 160 to 150 m and confirmed that 150 appeared under **Set by the server**. The author also confirmed that the taming HUD showed the animal's action. Those fixes and the taming readout are included in 0.4.2.

## Automated verification

- 14 lab checks and 8 additional offline checks passed on each of Kiln dev.32.25, dev.33.11, and dev.33.26. These covered the alert display and clearing, taming round trips, settings sync and persistence, and compatibility with older requests.
- The Sporehead fixture reproduced the resistance exception on 0.4.0 and verified the fix on the packaged 0.4.1 build with six consecutive reads. The same fix is included in 0.4.2.
- The 0.4.2 package compiled without warnings or errors and imported into an isolated Kiln library. The ZIP contains the same standalone .kiln provided on GitHub.

## Installation

Import the ZIP or standalone .kiln through Kiln. The package targets Mod API 0.2.49 on supported Windows builds. Use 0.4.2 on the dedicated server and on each client that wants the new taming alerts. The gameplay checks above cover dedicated play. Solo and player-hosted co-op remain unverified for 0.4.2.
