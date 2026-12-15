# Changelog

## 0.2.5

- Set stock Kiln dev.33.3 as the minimum runtime, allowing newer releases such as dev.33.4.

## 0.2.4

- Check only targets seen by Kiln's grapple selector on the previous world step, removing the per-step scan of all loaded faction entities.
- Keep the existing skill gate, tame protection, native targeting, and all 20 anchor patches. Update the server and clients together for the new policy revision.

## 0.2.3

- Ported Grounding Hook Expanded to stock Kiln dev.33.3 using its `GrappleTargets` service.
- Kept the Grounding Hook skill requirement, live tame protection, and all 20 existing anchor patches.

## 0.2.2

- Rebuilt the matching mod and custom runtime on Kiln dev.33 for Enshrouded Hotfix #8.

## 0.2.1

- Rebuilt the matching mod and custom runtime on Kiln dev.32.38. The runtime includes Kiln's PlayerStorage fix for issue #268.

## 0.2.0

- Added native pull anchors for nine passive wildlife templates, including the Flightless Redtail. The wildlife test runtime checks the animal's live faction and tame state before offering the extended pull.
- Adopted the official name Grounding Hook Expanded and the identifier `grounding-hook-expanded`. Update the host or dedicated server and each participating client together when moving from the Grounded Grapple development package.

## 0.1.1

- Added a native Grounding Hook anchor to the Skeleton Flying Skull Dungeon variant, aligned with its usual target point.

## 0.1.0

- Enabled Grounding Hook for grounded enemies with native pull anchors and added anchors to ten Drak templates.
