# Nexus release preparation

| Item | Value |
| --- | --- |
| Title | Loot Overhaul (Kiln) |
| Author | Kelaren |
| Version | 0.5.0 |
| Scope | Dedicated server or host and joining clients |
| Verified baseline | Windows x64, Kiln dev.32.25, mod API 0.2.49, game data build 1317040 |

- [x] Confirm the managed mod ID, version, requirements, and native companion ID against the sources and package manifests.
- [x] Verify settings saves, the real server gear catalog, and hot reload on the isolated dedicated dev.32.25 lab.
- [x] Verify the managed package cooks the Crucible model and passes Kiln lint on the same release.
- [x] Prepare the [short description](SHORT_DESCRIPTION.txt), [BBCode description](DESCRIPTION.bbcode), [file descriptions](FILE_DESCRIPTIONS.md), and [version notes](CHANGELOG.md).
- [ ] Check a fresh install with both components on the host and a matching client. Verify a personal chest reward, a boss reward for an eligible contributor, and a Gear Bench reforge using a test character.
- [ ] Confirm the exact native companion distribution file for fresh installs and review its archive paths and hashes alongside the managed package.
- [ ] Confirm the Nexus listing URL or create the initial listing in a separately authorized publishing session. Use that verified URL in project documentation.
- [ ] Review the published description's formatting and download requirements when publishing is authorized.

The release verification used simulated players for settings and automated checks for bonus selection. A human-controlled multiplayer reward pickup and reforge still need a live check. The drafts use Kelaren's author profile from the project guidance until the mod's listing is confirmed.
