# Grounding Hook Expanded

**More Targets. Same Hook. New Possibilities.**

By Kelaren. The Nexus listing title is **Grounding Hook Expanded (Kiln)**.

Use your regular grappling hook input to pull eligible grounded enemies toward you after unlocking **Grounding Hook**. The mod uses existing native pull anchors, including the one on the Fell Archer, and adds anchors to ten Drak templates and the Skeleton Flying Skull Dungeon variant. The game handles the rope, range, line of sight, and stamina costs.

Nine wild animal templates have added anchors, covering Flightless Redtails, desert birds, goats, mountain goats, rabbits, Coldheights rabbits, fae deer, yaks, and capybaras. The wildlife eligibility check verifies the animal’s live faction and tame status.

## Install

Version 0.2.5 requires stock Kiln `0.2.0-dev.33.3` or newer with a compatible Mod API and game build. It targets Mod API `0.2.61` on Windows x64 and Enshrouded Hotfix #8 (game build 1321983, Steam client 27234833 and dedicated server 27235125). [Nexus download](https://www.nexusmods.com/enshrouded/mods/531) · [GitHub download](https://github.com/sdfox945/Enshrouded-Mods/releases/tag/grounding-hook-expanded-v0.2.5)

1. Stop the game or server. In the Kiln launcher, select the test installation and use an official runtime at dev.33.3 or newer. For a manually managed dedicated server, use `kilnctl bundle install --dir <server folder> <official runtime ZIP>`.
2. Import and enable `grounding-hook-expanded-0.2.5.kiln` in the test profile, replacing the earlier version. For a manually managed dedicated server, replace the older package in `kiln/mods/`.
3. Fully restart so Kiln applies the anchor patches. Equip a grappling hook and unlock Grounding Hook. Approach a Fell Archer or a wild Flightless Redtail and use your normal grapple input.

Offline solo needs one client installation. For hosted co-op or a dedicated server, update the host or server and every participating client together. Kiln's `GrappleTargets` service matches the policy revision between the server and joining clients. Upgrading to 0.2.5 keeps the same mod ID and requires no save or configuration migration.

## Migrate from Grounded Grapple

The ID changed from `grounded-grapple` to `grounding-hook-expanded` at version `0.2.0`. Kiln imports these as separate entries and refuses to load Grounding Hook Expanded if the old package is enabled alongside it.

1. Stop the host, server, and clients. In each Kiln profile, disable Grounded Grapple and any earlier Grounding Hook Runtime Probe or Grounding Hook Anchor Test Fixture. For manual installs, move the old `grounded-grapple` package or folder out of `kiln/mods/`. Keep it for rollback if needed.
2. Install the stock runtime and current mod. Update any explicit mod-ID references in server configuration, deployment scripts, and modpacks. Re-export any server modpack that included the old ID.
3. Bring the host or server and all joining clients onto the new ID together before restarting.

The mod has no player settings or mod-owned save data to convert. Existing character skills and game keybinds still govern the hook. Kiln regenerates its package cache under the new ID. Keep the old cache and original packages if you want a rollback. To roll back, disable the renamed entry and restore the earlier package and runtime across the same set of installations.

## Verify and build

Look for `GrappleTargets policy registered` under `[mod:grounding-hook-expanded]` in `kiln/logs/kiln.log`. Kelaren successfully pulled several creatures in a live Windows dedicated-server session with 0.2.4 installed on the server and joining client. The median server pre-tick cost was 0.0072 ms per step across 92 full intervals, with zero mod faults on either side. [Live and offline testing notes](TESTING.md)

Use these checks when retesting the package.

1. Try an eligible grounded enemy with Grounding Hook locked, then unlock the skill and repeat. Confirm the pull becomes available after unlocking.
2. Pull a wild Flightless Redtail or rabbit. Try a tamed animal of the same species and confirm the mod does not offer it as a pull target.
3. Check the Skeleton Flying Skull Dungeon, a Drak with an added anchor, and a normal traversal grapple point.
4. On the dedicated server, compare the mod's `pre … ms/step` entries in `kiln/logs/kiln.log` during play and the observed step rate in `kiln/logs/tick-stats.jsonl`.

When Kiln's selector first encounters a target, the mod checks its live faction and tame state on the next world step. The Grounding Hook skill check and the game's own pull mechanics still apply.

To build from a fresh checkout, use .NET 10. Put the `Kiln.Sdk` and `Kiln.Api` NuGet packages for `0.2.0-dev.33.3` in `.kiln-feed/` next to `GroundingHookExpanded.csproj`. Run `dotnet build -c Release -t:KilnPack` from this directory to produce the mod and its ZIP wrapper. [Kiln dev.33.3 release](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.33.3)

## Credits

Kelaren led the mod's design and live testing. OpenAI Codex generated most of the implementation and drafted the release materials. The grounded-enemy feature was inspired by [Yoink (Greeneye) by chucklesthesillypiggy](https://www.nexusmods.com/enshrouded/mods/316). Thanks to the Kiln team for the framework and its `GrappleTargets` API.

Grounding Hook Expanded is an unofficial Enshrouded fan project. Enshrouded and its content belong to Keen Games GmbH.
