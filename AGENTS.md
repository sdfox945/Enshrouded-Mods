# AGENTS.md — Kelaren Enshrouded Mods

## 1. Repository identity and scope

- Repository: https://github.com/sdfox945/Enshrouded-Mods
- Default branch: `main` (verify current branch and remote before Git writes).
- Public mod author: **Kelaren**. GitHub repository owner: **sdfox945**.
- Game: Enshrouded. Modding framework: Kiln, where applicable.
- Nexus Mods collection: https://www.nexusmods.com/profile/Kelaren/mods?gameId=5811
- Root `LICENSE`: MIT; preserve the existing copyright notice, `Copyright (c) 2026 sdfox945`.

This is a monorepo of independently maintained mods, not a single application. The root `README.md` is the mod catalog; each `mods/<mod-slug>/` directory owns its source, configuration, build, tests, assets, documentation, version, and release history.

These are persistent instructions, not a request to perform a release on every task. Follow the user's current request and applicable nested `AGENTS.md` files. Read the instructions for the target mod before editing it. Keep mod-specific rules close to the mod; do not duplicate repository-wide standards unnecessarily.

## 2. Task routing and scope

| Requested task | Required workflow |
| --- | --- |
| Feature, bug fix, or refactor | Inspect the target mod, implement the requested change, run relevant verification, and update affected documentation. |
| Review, investigation, or question | Inspect and report findings; do not edit files unless asked. |
| Nexus release preparation or publishing-documentation update | Read and follow `docs/standards/NEXUS_PUBLISHING_STANDARDS.md`. Validate the target release and produce only the requested deliverables. |
| Integrate a new mod | Follow the repository layout, public-repository hygiene, licensing, and Git rules below. Update the root catalog without removing other entries. |
| Commit and/or push | Follow section 7. Perform only the Git operations the user authorizes. |

A request to prepare a release is not permission to publish it, change gameplay, increment versions, create tags, commit, or push. A request to commit and push explicitly authorizes those two operations for the requested changes, subject to the Git safeguards below. Do not automatically expand a task into a full release workflow.

Work independently within the requested scope. For substantial changes, identify the affected components, compatibility risks, and intended verification first. Ask only when missing information, ownership uncertainty, or conflicting requirements prevent safe completion. Report unresolved issues rather than guessing.

## 3. Repository organization and source of truth

- Start with the target mod's `README.md`, `CHANGELOG.md`, project files, configuration schema, existing tests, and relevant source. Inspect the actual Git status and applicable instructions.
- Use the implementation, project/manifest metadata, and packaged release contents as evidence; reconcile differences explicitly. Preserve existing mod IDs, public names, config keys, protocol identifiers, paths, and documented compatibility unless a change is requested and its impact is addressed.
- New mods belong in `mods/<lowercase-kebab-case-slug>/`. Preserve existing build layouts; do not move project files, tests, or assets simply to match an example.
- Maintain an accurate mod `README.md` with usage, dependencies, installation, configuration, multiplayer scope, build/test/package instructions, limitations, credits, and license links as applicable. Keep each mod's historical `CHANGELOG.md` intact.
- For Nexus-specific publishing files, preserve the established layout or use the mod's `docs/nexus/` directory. Shared standards belong in the root `docs/standards/` directory.
- Update the root `README.md` catalog when a mod is added or its cataloged description, installation scope, or version changes. Preserve the existing table structure and all unrelated entries. Do not present a development version as a published Nexus release.
- Do not impose one universal game version, Kiln version, dependency version, build command, or release format across the collection. Read the target mod's actual files and README. Do not assume every local workspace is the monorepo: verify before copying or changing remotes.

## 4. Development and compatibility

- Match the target mod's existing C#/.NET, PowerShell, and other language conventions, project SDK, and build system. Current C# projects use .NET and pinned Kiln SDK/API dependencies; use the versions required by the target project rather than blindly upgrading them.
- Prefer small, focused changes and supported Kiln APIs. Avoid unrelated refactors, speculative work, duplicate implementations, unnecessary dependencies, and game-build assumptions. Verify API availability against the pinned dependency and game build. Do not bypass licensing, access controls, or game/platform restrictions.
- Preserve existing default behavior and saved settings unless the requested change requires otherwise. Keep configuration defaults, validation, units, bounds, and examples synchronized. Handle missing or invalid settings predictably; document migration, restart, and live-reload behavior accurately.
- Keep client, local host, and dedicated-server responsibilities explicit. Determine actual installation and network requirements, configuration authority, compatibility with unmodded clients, and protocol/version matching. Do not assume client and server behavior are identical.
- Validate network inputs and server-authoritative settings. Keep expensive work out of hot UI/render/update paths where practical. Clean up hooks, handlers, subscriptions, timers, and resources on unload/reload as applicable. Avoid logging sensitive data or flooding logs.
- For changes that affect persistent data, inventories, progression, world settings, or saved configuration, assess migration, rollback/uninstall behavior, and backup requirements. Do not promise restoration of vanilla behavior unless verified.
- Keep each mod's version independent. Preserve established versioning and published artifact naming conventions; do not invent or increment versions without an authorized release/versioning task. Update related project metadata, manifests (including generated manifests), documentation, and packaging consistently when a version change is authorized.

## 5. Build, test, and verification

- Read the mod's README and build/test scripts for exact prerequisites, commands, pinned package feeds, output paths, and lab checks. Existing mods use different layouts (e.g., `src/` project for Food Buff Duration; root project and `scripts/build.ps1` for Enemy Weakness HUD). Do not assume a universal `dotnet test` command or that tests can run without Kiln or the game.
- Run relevant build, tests, and static checks after code changes when available. Add or update focused regression tests when practical. Inspect the actual output and exit status; do not mark skipped or failed checks as passed.
- For release packaging, use the project's existing tooling, produce the intended archive(s) only when requested, and inspect their layout, generated manifest, version, dependencies, file contents, and runtime/test separation. Do not include lab-only code or development artifacts unintentionally.
- Test game/server behavior only in a disposable or explicitly designated test environment with the user's authorization. Never deploy to, restart, reconfigure, or run destructive tests on a live server or real character/world saves without explicit approval. Keep backups for risky tests and do not disclose local paths, server addresses, player details, or secrets in public reports.
- Distinguish code inspection, compilation, automated tests, test-server startup, simulated clients, live gameplay, and multiplayer validation. Record observed game/build, Kiln/API versions, platform, scenarios, and results. A successful build or server startup is not proof of live gameplay compatibility.
- If the SDK, game, test environment, or other prerequisite is unavailable, complete the safe checks you can and report the exact validation gap. Do not invent results, download from unverified sources, or change dependency pins to hide environment failures.
- Before handoff, inspect the relevant diff, run `git diff --check` (when in a Git working tree), and confirm no unrelated changes or unwanted generated files are included.

## 6. Public repository hygiene, licensing, and attribution

### Public repository safety

- Never commit secrets, tokens, passwords, private keys, `.env` contents, server IPs/connection details, private configs, player data, saves, logs/dumps, or personal machine paths. Use sanitized examples and placeholders instead.
- Exclude generated binaries, build/cache output (`bin/`, `obj/`, `dist/`, `.kiln-sdk/`, `.lab/`, `TestResults/`), local SDK/NuGet packages, game installations/data, and generated release archives by default. Respect existing mod-level `.gitignore` rules; add narrowly scoped exclusions when needed. Keep required source, project/lock files, legitimate assets, and sanitized configuration templates.
- Do not redistribute proprietary game files, extracted assets, data dumps, reverse-engineered proprietary source, or third-party content without verified rights. Check applicable licenses, platform/game terms, and distribution restrictions; report concerns before committing or publishing the affected material.
- Review staged and packaged contents, not just file extensions. `.gitignore` does not remove previously tracked files. If a secret or unauthorized asset has already been committed, report it privately; do not rewrite history or assume removing it from the latest commit is sufficient. Recommend appropriate remediation (including credential rotation for exposed secrets).

### Software and artwork licenses

- The intended policy is MIT for original software, build scripts, configuration templates, and associated original technical documentation, except where an explicit valid separate license applies. The root `LICENSE` is the authoritative MIT text; keep its existing copyright notice unchanged. Do not alter it or impose extra restrictions on MIT-covered material.
- Keep original mod icons, banners, logos, promotional artwork, and Kelaren branding under their separately established artwork terms, including applicable existing Nexus restrictions on commercial reuse. Do not assume every image, in-game UI asset, or third-party file has the same rights, and do not assert copyright ownership of AI-generated or third-party material without a basis.
- When adding or releasing artwork, verify provenance, ownership, existing permissions, and rights for GitHub hosting and redistribution. An explicit public notice (e.g., root `ARTWORK_LICENSE.md`, with exact covered paths and terms), a root README scope statement, and asset-specific notices where appropriate must distinguish excluded artwork from MIT software. Include relevant notices in archives. An internal AGENTS.md instruction alone does not establish or change a public license.
- The repository currently contains artwork and an MIT root license. Do not silently assign retroactive restrictions to previously published material; earlier valid MIT grants cannot generally be withdrawn. Flag any ambiguity or conflict for author review. If the terms or rights cannot be verified, do not newly distribute the affected asset or declare it cleared. Never invent new terms or grant permissions beyond the author's authorization.
- Preserve all third-party licenses, notices, credits, and source links. Maintain `THIRD-PARTY-NOTICES.md` or established per-mod notices when needed; verify dependencies and transitive redistribution obligations. Include the applicable software license and third-party/artwork notices with distributable copies as required. Check the actual package, not just the repository.
- Identify mods as unofficial community projects; do not imply affiliation with or endorsement by Keen Games or Kiln. Credit actual contributors and preserve accurate AI disclosures. Nexus permission settings and license statements must be consistent with rights already granted; flag conflicts rather than changing permissions automatically.
- Do not change licenses, author copyright notices, Nexus permissions, or third-party attribution without authorization. Report ownership, licensing, or policy uncertainties as release blockers.

## 7. Git and GitHub workflow

- Verify the repository root, `git status`, current branch, and remote. The intended remote is `https://github.com/sdfox945/Enshrouded-Mods.git` (or its equivalent SSH URL). Do not reconfigure an unrelated checkout or overwrite local work. If importing from another Git repository, use a separate clone/worktree or a safe copy; do not include nested `.git` directories or submodules unless authorized.
- Preserve user and other agents' changes. Limit staging to the target mod and explicitly necessary shared files (e.g., the root catalog). Never stage the entire monorepo blindly or bundle unrelated work. Inspect staged and unstaged diffs.
- Commit only when requested; push only when requested. Fetch and inspect upstream changes before pushing, integrate them safely, and revalidate if they affect the task. Use the requested branch or existing repository workflow; respect branch protections. If direct pushes are prohibited, push an appropriately named branch only when authorized and report the PR workflow. Open or merge a PR only when authorized.
- Do not force push, rewrite history, run destructive reset/clean operations, delete branches, discard changes, bypass protections, or silently resolve uncertain conflicts. Stop and report if safe integration is blocked. Avoid unnecessary merge commits; do not rebase commits belonging to others or already published history.
- Prefer descriptive Conventional Commits with a mod-specific scope, such as `fix(food-buff-duration): preserve saved multiplier` or `docs(enemy-weakness-hud): update installation notes`. For shared standards, use a suitable shared scope or no scope.
- Before committing, review relevant changes, ignore rules, licensing, and available verification results. Before pushing, review all outgoing commits and ensure they contain only authorized work. Verify the resulting remote commit or branch after a successful push.
- Do not publish to Nexus Mods, create GitHub Releases, tag releases, change repository visibility/settings, or modify external services without explicit authorization. Preparing copyable release text is not publication.

## 8. Nexus publishing workflow

For any request to prepare or update Nexus Mods release content, read the complete `docs/standards/NEXUS_PUBLISHING_STANDARDS.md` before generating deliverables. It owns the branding, BBCode, section order, descriptions, per-file metadata, changelog, AI disclosures, and release readiness checklist. Apply it only to the requested target mod(s).

If the standards file is missing, report that fact; do not invent a competing standard. If a policy or platform limit cannot be verified, mark it as a manual publishing check. Use the latest applicable policy rather than relying on stale copied requirements.

## 9. Final handoff

Report the requested result, files changed, actual tests/checks and their outcomes, compatibility implications, assumptions, and unresolved blockers. For authorized Git operations, include branch, commit message/hash, link if verified, and push status. For release preparation, provide the publishing outputs and a distinct readiness report; never present draft/unverified content as published or ready when blockers remain.
