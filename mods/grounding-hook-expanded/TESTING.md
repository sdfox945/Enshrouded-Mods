# Grounding Hook Expanded testing notes

## 0.2.5 stock runtime compatibility

- Stock Kiln dev.33.3 and dev.33.4 loaded the 0.2.5 package in their official offline test harnesses. On dev.33.4, the same harness reproduced the version refusal for 0.2.4.
- Dev.33.4 lint passed with zero diagnostics. Its CLI imported the package and resolved it in both client and server profile load orders. The runtime floor rejects dev.33.2.
- The gameplay source and all 20 boot anchor patches match 0.2.4.

## 0.2.5 live dev.33.4 check

- On December 14, 2026, Kelaren confirmed successful pulls in a limited gameplay test. The Windows client log shows 0.2.5 loading and registering `GrappleTargets` on stock Kiln `0.2.0-dev.33.4+20261214.875e624` (Mod API `0.2.62`). The welcome and lifecycle logs identify the session as a locally hosted world, and the mod logged zero faults.
- A separate Windows dedicated server on the same Kiln runtime also loaded 0.2.5 and registered the policy with zero mod faults. Joined dedicated-server gameplay, remote hosted guests, Steam Offline Mode, and wider creature coverage remain open for 0.2.5.

## 0.2.4 live client and dedicated server

On December 14, 2026, Kelaren upgraded both the Windows dedicated server and the joining Windows client to Grounding Hook Expanded 0.2.4. Both used stock Kiln `0.2.0-dev.33.3+20261214.a53359a` (Mod API `0.2.61`) and Enshrouded Hotfix #8 (game data 1321983, Steam client 27234833 and Steam dedicated server 27235125).

- Both logs record 0.2.4 loading, `GrappleTargets` registering, the same advertised mod digest, and a successful Kiln join at 3:20:53 p.m. Eastern. Both logs report zero Grounding Hook Expanded faults, with no warnings or errors attributed to the mod or its Kiln grapple channel.
- Kelaren confirmed successful pulls on several creatures while joined to the dedicated server. Creature-by-creature outcomes come from player observations. The logs record startup and timing evidence. The earlier 0.2.3 run specifically covered Fell, Scavengers, Flightless Redtails, and Vukah.
- Across 92 complete reporting intervals while the player was joined, the mod's median server pre-tick time was 0.0072 ms per step. The slowest interval averaged 0.0705 ms per step. The server averaged about 59.2 steps per second over its roughly 39-minute running window, calculated from the logged step counts. The 0.2.3 gameplay sample recorded around 12.5–19.0 ms per step for the mod and 40–50 server steps per second.
- The test server also logged an InventoryLock schema rejection at startup and a Kiln PlayerStorage park-freeze error during shutdown. Both entries were attributed to those services.

## Build and offline verification

- The stock SDK built without warnings or errors. The stock linter accepted the manifest and all three anchor files with zero diagnostics. All 20 boot anchor patches match 0.2.3 byte for byte.
- The official Kiln CLI imported the package into an isolated client profile and placed a byte-identical copy in a disposable dedicated-server layout.
- Fifteen stock-SDK harness checks passed, including per-player skill gating, a tame transition, target removal, world-session reset, and concurrent collection and drain of 32,000 candidate requests.
- In an offline fixture with about 2,500 actors and 12 offered targets, the median sampler time over 50 iterations fell from 5.096 ms on 0.2.3 to 0.037 ms on 0.2.4. The versions agreed for all 12 offered targets.

## Retest checklist

1. Stop the client and server. Install the same `grounding-hook-expanded-0.2.4.kiln` in the client profile and on the dedicated server, then fully restart both. For a manually managed server, replace the previous package in `kiln/mods/`.
2. Verify the mod version and `GrappleTargets policy registered` in both Kiln logs, then join the dedicated server.
3. With Grounding Hook unlocked, repeat pulls on eligible grounded enemies and wild animals. Check the prompt and completed pull when first approaching, switching targets, and reconnecting. Check a locked skill, a tamed animal, and a normal traversal anchor.
4. Compare `stats: grounding-hook-expanded` in the server's `kiln/logs/kiln.log` and the observed rate in `kiln/logs/tick-stats.jsonl` during a comparable session.

Solo, Steam Offline Mode, and player-hosted co-op with a guest still need live 0.2.4 checks. A live tame transition was previously verified on a custom-runtime build and exercised in the 0.2.4 harness.
