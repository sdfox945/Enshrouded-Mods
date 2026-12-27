# Nexus Mods Publishing Standards — Kelaren

Use this reference when preparing a Nexus Mods release, updating publishing documentation or auditing a release. Follow the root `AGENTS.md` and [development version rules](TESTING_STANDARDS.md#development-packages). Routine development increments are part of implementation. Public releases require consolidated approval.

## 1. Repository and release analysis

Identify the target mod, intended release version, and whether this is an initial release, an update, or a documentation-only refresh. Inspect source code, mod README, changelog, project/manifest metadata, config schema/defaults/validation, dependencies, build and packaging scripts, actual release archives when available, existing Nexus descriptions and permission settings, Git history/tags, and test records. Find the previous **published release for this mod** (not simply the previous repository commit). Use reliable publication records or artifact comparisons; do not treat unrelated mod changes as release changes.

Use the implemented and packaged behavior as evidence, and report discrepancies. Distinguish implemented, verified, expected but untested, planned, and known limitations. Do not describe planned or unreleased features as part of the published build. If archives or the previous-release baseline are missing, identify what cannot be confirmed. For a documentation-only update, document the currently published version rather than unreleased work.

## 2. Branding and writing

- Author: Kelaren. Game: Enshrouded. Framework: Kiln when applicable.
- GitHub source: https://github.com/sdfox945/Enshrouded-Mods
- Nexus profile: https://www.nexusmods.com/profile/Kelaren/mods?gameId=5811
- Official Kelaren Ko-fi: https://ko-fi.com/kelaren
- Use established mod names, typically `Mod Name (Kiln)` for Nexus listings of Kiln-based mods. Do not rename published listings, mod IDs, directories, or package filenames solely to enforce a naming style.
- Write in clear American English. Be professional, approachable, concise, technically accurate, and useful to first-time mod users as well as dedicated-server administrators. Use established Enshrouded and Kiln terminology. Avoid exaggerated claims, redundant explanations, excessive marketing, emojis, and decorative separators.
- Use the same organization and visual style across the collection, while omitting sections and statements that do not apply.

## 3. Nexus formatting and field limits

Use Nexus-compatible BBCode for the full description. Preserve the established visual identity:

- Primary headings: Ember Gold `#D5AD66`.
- Secondary emphasis/requirements line: Shroud Blue `#79AFC4`.
- Normal text: default Nexus color; keep contrast and readability on mobile.
- Use bold for important notes, setting names, and paths, consistent spacing, bullet lists for features, and numbered lists for instructions. Use monospace only where supported.
- Avoid repeating the page title at the top. Use a clear warning label for important risks; do not rely on color alone.

Example (illustrative content only):

```bbcode
A concise explanation of what the mod does and why it is useful.

[b][color=#79AFC4]Requires Kiln | Dedicated server | Configurable[/color][/b]

[b][color=#D5AD66]Features[/color][/b]
[list]
[*]First verified feature.
[*]Second verified feature.
[/list]

[b][color=#D5AD66]Installation[/color][/b]
[list=1]
[*]First verified step.
[*]Second verified step.
[/list]
```

Use proven tags such as `[b]`, `[color=#D5AD66]`, `[url=...]`, `[list]`, `[list=1]`, and `[*]` with matching closing tags as applicable. Do not assume Markdown tables, HTML, or arbitrary BBCode extensions render in Nexus. Use Markdown in GitHub documentation, not in a raw Nexus BBCode field. Check links, nesting, escaping, and preview in the actual Nexus editor when available. Do not claim the preview was checked when it was not.

Verify applicable character limits and formatting for the actual Nexus editor fields; the short description's editorial target is fewer than 200 characters, not an asserted platform maximum. Count the exact final text, excluding a trailing file newline. Keep file descriptions concise and within the applicable field limits. If platform limits or formatting cannot be verified, report a manual preview/length check before publication.

## 4. Short description

Provide one plain-text description that immediately explains the mod's main function, player benefit, distinguishing feature where helpful, and Kiln requirement or server-only scope where relevant. Do not duplicate the title, invent features, include BBCode, or add filler. Give the exact character count separately from the paste-ready text.

## 5. Full description — standard section order

Start with a short introduction and a compact, accurate blue requirements/scope line (e.g., `Requires Kiln | Client & Server | Configurable`). Distinguish client-only, server-only, required on both, and optional components. Do not use the example mechanically. Place critical warnings about data loss, persistent world/character changes, or incompatible multiplayer configurations near the beginning, before installation instructions.

Use the following sections in order when relevant. The introduction need not have a heading. For simple mods, omit genuinely irrelevant sections or combine closely related ones without hiding important information. Prefer consistent heading names to creative variations.

### Features

List implemented player-facing functionality and customization options. Explain benefits without overstating outcomes; identify optional features separately when needed.

For each exact release, state which of **Solo**, **Player-hosted co-op** and **Dedicated server** are supported in the relevant sections below. Keep the [development compatibility matrix](COMPATIBILITY.md#gameplay-environment-matrix) separate from published support. Use the [gameplay-mode testing standard](TESTING_STANDARDS.md#gameplay-mode-validation) to substantiate claims.

### Requirements

List verified game/framework/dependency requirements and versions with working official links. Clearly separate minimum requirements from versions tested. Identify required components for clients, local hosts, and dedicated servers. Do not assume a dependency is required on every installation. Include Nexus dependency metadata recommendations separately from the description.

### Installation

Provide numbered, archive-specific installation steps for supported methods, including Kiln Launcher, manual installation, and dedicated-server installation as applicable. State whether the game/server must stop, which archive to choose, correct directories and manifest layout, activation, first-run configuration, and restart steps. Distinguish `.kiln` packages, ZIP wrappers, and optional components using their actual contents. Avoid invented paths or claims about unsupported installation methods.

### Configuration

Explain the graphical settings path first. Give the actual Kiln menu navigation for client preferences and, where applicable, the Kiln Server menu path and required administrator permissions. Explain how solo players and hosted co-op hosts access their settings. Identify which values are shared, which are local, and when changes apply or require a restart.

Then document configuration files for advanced editing and dedicated-server automation. Give the actual filename and location, keys, defaults, ranges, units and examples where useful. Distinguish vanilla values from mod defaults and explain how file edits and the UI stay in sync, including reload or restart behavior. Verify paths and examples against the release. If a Kiln limitation prevents a setting from appearing in the appropriate UI, state the specific limitation and give the supported file-based method.

### Controls

For interactive mods, cover default and configurable keybindings, modifiers, UI/mouse interactions, and how to open, dismiss, or navigate the interface. Omit when not applicable.

### Multiplayer

Explain single-player, local hosting, and dedicated servers separately where relevant. Identify where the mod/framework must be installed, whether unmodded clients can join, which components are optional, matching version/protocol or configuration requirements, server authority, synchronization, and known limitations. Distinguish manifest declarations or expected behavior from actual end-to-end tests.

In Requirements and Installation, identify what the solo player, co-op host, dedicated server and joining player each install. In Multiplayer, distinguish unmodded, Kiln-only and individually modded clients. State authoritative configuration and synchronization, compatible versions, optional components and any approved environment limitation.

### Compatibility & Testing

Summarize separately which of the three modes were actually tested for this release and with what configuration. Keep expected or pending support explicit and avoid advertising unverified solo or hosted co-op.

State verified Enshrouded version and game data build, Kiln/framework and Mod API versions, mod version, platforms, test environments, and scenarios, where known. Report meaningful known conflicts and untested scenarios. Do not extrapolate successful builds, lab checks, simulated clients, or server startup to live gameplay. Do not guarantee compatibility with future game updates.

### Important Notes

Include applicable limitations and risks: inventory/item loss, progression or save changes, configuration synchronization, performance, overlapping game-system modifications, conflicts, and framework constraints. Avoid boilerplate warnings unrelated to the mod. Repeat an especially important warning here only if additional explanation is useful.

### Updating & Uninstalling

Explain update, config preservation/migration, safe removal, restart, and rollback or vanilla restoration as supported. Identify persistent effects and any data that cannot be restored merely by removing the mod. Recommend backups where appropriate; distinguish tested behavior from expectations.

### Support

Direct users to the Nexus Bugs or Posts tab as applicable. Request mod/game/Kiln versions, environment, installation method, relevant sanitized settings, reproduction steps, and useful sanitized log excerpts. Keep donations and endorsements out of technical support. Use the separate Support My Work section for the standard voluntary donation notice. Do not request credentials or private server information.

### Community Feedback & Mod Requests

Use the following text verbatim immediately after Support and before License & Source Code. Send enhancement ideas to Posts. Keep reproducible technical problems in Support or Bugs.

```bbcode
[b][color=#D5AD66]Community Feedback & Mod Requests[/color][/b]

I'm always looking for ways to improve my mods and enhance the Enshrouded experience. Community feedback, suggestions, and new ideas are always welcome!

If you have an idea for any of the following, feel free to share it in the Posts section:

[list]
[*]New features or enhancements.
[*]Gameplay and quality-of-life improvements.
[*]Additional customization options.
[*]User interface and usability improvements.
[*]Ideas for entirely new Enshrouded mods.
[/list]

If you have a specific mod idea that you'd like to see developed, I'd love to hear about it. Please describe what you have in mind and how it would improve your gameplay experience.

While I can't guarantee every suggestion will be implemented, I'll consider ideas based on their feasibility, available Kiln capabilities, and overall benefit to the community.

[b][color=#79AFC4]Thank you for sharing your ideas and helping shape the future of my mods![/color][/b]
```

### License & Source Code

Link to the verified public GitHub mod directory and the root license. Explain the actual software license, separate artwork terms, and relevant third-party exceptions. Follow root `AGENTS.md` licensing instructions; do not label a mixed-license package simply as all MIT. If licensing scope or asset provenance is unresolved, flag it for author review before publication. Do not create or change license terms in a release description. Identify the mod as unofficial and not endorsed by Keen Games.

### Credits & AI Disclosure

Preserve all required attribution and existing credits. Name actual contributors, third-party developers/libraries/assets, and framework/game creators as appropriate. For derivatives, include the original creators and verified original source links, including the relevant credit chain. Credit external assets with direct source links when required. Do not invent permissions, authors, or acknowledgments.

Follow the current Nexus AI policy (section 8). Provide a clear, truthful disclosure for actual AI involvement in code, in-game UI/assets, promotional artwork, descriptions, or other content, as applicable. Do not reduce substantial AI-generated work to a generic assisted-development claim. Keep the author's confirmed disclosure consistent across descriptions, repository documentation, and required Nexus tags. Update it when the nature of AI involvement changes.

### More Mods by Kelaren

Include a concise list of other verified published Enshrouded mods by Kelaren, optionally with a short purpose for each, or a single collection link when a list would be excessive. Exclude the current mod, unverified or unpublished releases, and invented URLs. Use the Nexus collection URL above. Keep the section informational, not an advertisement for unrelated services.

### Support My Work

Place this section exactly once at the bottom of the full description, immediately after More Mods by Kelaren. Include it in first publications, in each existing mod's next public update, and in description-only updates when the author specifically requests them. Do not initiate a collection-wide description update solely to add it. Keep it separate from technical support and Community Feedback & Mod Requests.

Kelaren mods remain free and open source under their applicable licenses. Donations are voluntary and confer no preferential treatment. Downloads, updates, new features, early access, beta builds, technical support, feature requests and mod functionality are available independently of donations. Do not imply that continued development depends on donations or offer paid mod content, commissions or modding services through Ko-fi. The standard section is permitted as a voluntary support notice. Active solicitation of donations or endorsements remains prohibited.

Use this BBCode verbatim:

```bbcode
[b][color=#D5AD66]Support My Work[/color][/b]

Creating, testing, and maintaining mods is something I genuinely enjoy. I use paid AI development tools as part of my workflow, and voluntary donations help offset those expenses.

My [url=https://ko-fi.com/kelaren]Ko-fi page[/url] is available for anyone who wishes to show their appreciation for my work. Every contribution, no matter the amount, is appreciated.

All my mods and updates remain completely free for everyone, regardless of donations.

[b][color=#79AFC4]Thank you for supporting my work and being part of the Enshrouded modding community![/color][/b]
```

## 6. Release file entries

Inspect each intended distributable file and record:

- Nexus display name, exact archive filename, version, and proposed file category (e.g., Main Files, Optional Files, Miscellaneous Files; Old Files only when appropriate and supported).
- Ready-to-paste description explaining contents, intended audience/installation scope, where it goes, required dependencies or other files, and whether it replaces or supplements an existing file.
- Identify alternative downloads vs cumulative requirements. Use actual manifest and archive contents, not assumptions based on extensions. Keep naming consistent with previously published files unless authorized to change it.

Provide one entry per upload, including applicable main packages, client/server components, relay components, presets, and compatibility patches. Do not recommend redistributing developer or test artifacts, secrets, proprietary data, or unauthorized dependencies/assets. Verify license notices in each relevant distribution. Record hashes/sizes only if calculated from actual artifacts and useful for verification. If an artifact was not available for inspection, mark the entry provisional and report it; do not assert it is upload-ready.

## 7. Changelog and version history

Publish the latest validated development version. A publication request alone never triggers another increment. Verify the previous publicly published version of the same mod with Nexus publication records, prior artifacts, tags or trustworthy release notes. Report an unavailable or ambiguous baseline. Consolidate player-facing outcomes across intermediate development versions. Omit fixes for regressions that arose and were resolved entirely in unpublished builds. For an initial release, describe the available functionality without assuming an earlier release.

### Public changelogs and release notes

Write for players, server administrators and users updating the mod. This applies to every current and future collection mod and all public release types, including initial, stable, maintenance, feature, hotfix and experimental releases. Keep the facts consistent across GitHub release notes, Nexus changelogs, public repository release entries and version-specific drafts such as `docs/nexus/CHANGELOG.md`.

Describe what's new, improved or fixed, what changed in gameplay or balance, and what existing users need to know or do. Use concise, natural language that conveys the practical effect. Keep exact setting names, useful identifiers and numbers, and relevant dependency versions. A hotfix can be one entry. Give substantial changes the detail they warrant and add a short introduction only when it provides new context. Skip filler, repeated entries and unchanged installation instructions.

Use conventional Markdown headings and bullets for GitHub and repository release entries. The preferred category order is What's New, Improvements, Bug Fixes, Balance Changes, Compatibility, then Important Notes. Include only populated categories. Simple releases can omit headings. For Nexus, prepare one meaningful plain-text entry per line. Nexus supplies the bullets. Omit Markdown, redundant list markers, blank lines and standalone category entries. Use an inline category prefix when it helps readers scan a larger release.

Keep routine in-game, automated, offline, lab, build, package and publication verification in the development and release evidence. Omit test scenarios, fixture details, test and assertion counts, compiler counts, package import or integrity results, file comparisons, logs, internal paths, implementation mechanics and milestone reports from public entries. Edit development changelogs and completion reports before using any of their contents as public copy. Include concise technical details only when they affect installation, gameplay, configuration, compatibility, multiplayer, migration, troubleshooting or safe upgrading. A dedicated-server crash fix or a new minimum Kiln version belongs in the public notes. The test sessions and versions used to verify them belong in the evidence.

Follow the [shared testing evidence requirements](TESTING_STANDARDS.md#required-evidence). Keep detailed results in development records, verification reports, private release evidence, the [compatibility matrix](COMPATIBILITY.md#gameplay-environment-matrix) and completion reports as applicable. Distinguish verified behavior from expected or untested behavior and disclose material limitations. Keep required release metadata, assets, checksums, legal notices, credits and attribution in their existing publication locations.

Apply this standard to future public entries. Preserve published notes and historical changelog entries. A repository changelog that doubles as development history can retain meaningful development versions alongside concise public release entries. Keep each Nexus draft focused on the intended release, with its version clear. Do not invent versions, dates or release status. A description-only refresh keeps the current published version.

## 8. Nexus policies, AI tags, permissions, and metadata

Consult current official guidance when preparing a release, particularly when platform rules have changed:

- File Submission Guidelines: https://help.nexusmods.com/article/28-file-submission-guidelines
- Donation Options & Guidelines: https://help.nexusmods.com/article/77-donation-options-guidelines
- [Keen Games Enshrouded Fan Project Guidelines](https://seafile.keengames.com/f/fb6dd5e1ca764daf9a99/?dl=1)
- AI Policy Changes 2026: https://help.nexusmods.com/article/180-ai-policy-changes-2026
- Best Practices for Mod Authors: https://help.nexusmods.com/article/136-best-practices-for-mod-authors

As of December 7, 2026, Nexus has announced a transition ending January 2, 2027 for updated AI and fork/AI permission requirements. New uploads during the transition must complete the updated fields. Basic AI disclosure and copyright obligations already apply. Recheck current requirements before publication rather than treating this dated note as permanent policy.

- Determine the applicable AI tags from actual provenance: `AI-Generated Content` when AI produced the majority of relevant mod content (e.g., code or UI, as defined by Nexus); `AI Media` for AI-created promotional media or page text; `AI Assisted` for genuinely human-led work with qualifying limited AI involvement. Apply the appropriate tag(s) in accordance with the current form. Codex-written publishing copy is relevant to the AI Media classification even when mod code is classified differently.
- For an AI Assisted classification, document the tools/models used, the specific AI contributions present in the final mod, and required evidence of human-led development and understanding. Use actual records; ask the author to confirm uncertain provenance. Do not invent a model, claim human authorship unsupported by history, or use one generic disclosure for every release.
- Recommend accurate Nexus categories, dependency entries, tags, and explicit fork/parallel-version and AI-use/training permission settings. Verify the author's intended permissions against actual software and artwork licenses. Nexus hosting rules are separate from rights already granted by a software license. Do not silently change permissions, assert platform restrictions revoke MIT rights, or extend artwork terms to MIT source code. Flag mixed-license conflicts that need an author or platform decision.
- Keep public copy and required metadata accurate, lawful, and attributable. Use the standard Support My Work notice for voluntary donations. Do not actively solicit donations or endorsements. Verify relevant platform/game distribution requirements and rights for each upload. If external access is unavailable, mark the relevant checks as pending manual verification.

## 9. Required deliverables and file locations

Preserve any existing publishing-documentation layout. Otherwise use the target mod's `docs/nexus/` directory:

```text
mods/<mod-slug>/
  README.md
  CHANGELOG.md
  docs/nexus/
    SHORT_DESCRIPTION.txt
    DESCRIPTION.bbcode
    FILE_DESCRIPTIONS.md
    CHANGELOG.md
    RELEASE_CHECKLIST.md
```

Keep the following internal reference files as applicable for repository documentation, publisher inputs and release history. Reuse existing release copy and evidence that still describe the exact release. For manual first publication, use these authoritative inputs to populate the single guide below.

1. **Release summary** — mod name, intended version, initial/update/documentation-only status, known game/framework requirements, installation scope, and readiness.
2. **Short description** — `SHORT_DESCRIPTION.txt`, plain text, with character count outside the copyable text.
3. **Full description** — `DESCRIPTION.bbcode`, raw Nexus BBCode without Markdown fences in the file, internal commentary, or unresolved placeholders.
4. **Release file entries** — `FILE_DESCRIPTIONS.md`, one distinct entry per intended archive, with metadata and a separately copyable description.
5. **Current release changelog** — `docs/nexus/CHANGELOG.md`, clean player-facing copy for the intended version. Preserve the historical mod changelog independently.
6. **Release readiness** — record applicable evidence and decisions in the existing checklist or private plan. Use `RELEASE_CHECKLIST.md` where useful for first publication or a release with new requirements. Keep sensitive or non-public details out of the repository and public copy.

For a partial request, generate only the relevant deliverables; do not force a full release. If a required fact is unknown, complete the supported portions and put the gap in the readiness report. Mark affected copy as a draft/not ready outside its paste-ready content. Do not place placeholders or unverified assertions in text represented as ready for publication.

### Workspace package locations

Stage final publication artifacts under `releases/<mod-slug>/<version>/` at the workspace root, the parent of this checkout. Keep exact published archives, checksum sidecars and publication records there. Use `dist/<mod-slug>/` for current installable development packages. Never overwrite a published archive or distribute changed contents under an already published version. Verify the approved upload paths and retain the independent versions of unchanged components.

Keep plans, reviews, logs and supporting evidence under `workspace-docs/` and link to the package locations. Preserve any existing package path required by active publishing manifests, approvals, journals or recovery. The four-version stable retention policy still governs historical releases.

### Complete release workflow

A complete release covers the mod's GitHub and Nexus destinations. Honor an explicitly limited scope such as Nexus-only or GitHub-only. Before approval, verify the intended version, prepare the README release and download links using the intended mod-specific tag and final asset names, and build and validate the actual release artifacts. Reuse existing validation, publication records and approved copy where they still apply.

Review the exact public text during the existing release preparation and approval workflow. Check that each entry describes a meaningful change or required action against the verified public baseline. Consolidate repeated changes, keep routine verification in the evidence, retain material warnings and upgrade steps, and check destination formatting. Link to the full description or installation guide when needed. Include the exact reviewed copy in the existing approval.

Present one concise approval with the mod and version, approved source and documentation scope, exact file names and SHA-256 checksums by destination, changelog, public metadata, GitHub repository and branch, intended tag and Nexus listing or manual first upload. List the Git operations, publication operations and any unresolved decisions. Include the target's authenticated Nexus plan digest and explicitly identify any experimental Nexus writes. Approval of this plan supplies the author opt-in for those writes. This policy takes precedence over older separate-confirmation instructions for routine operations within the approved scope. Required execution permissions still apply.

Once approved, complete the included operations without further conversational confirmations:

1. Finalize the approved version and release docs. Use the validated artifacts for that source. If another build is needed, check its artifacts against the approved hashes. Stage and commit only the approved mod source and documentation and push to the approved destination.
2. Create and push the version-specific tag on the exact source commit represented by the approved packages. Verify the remote tag resolves to that commit. Publish the GitHub release for the tag with the approved ZIPs, applicable .kiln packages and checksums. Use the approved release notes and asset names.
3. Publish the approved Nexus update with the shared publisher. For a first Nexus publication, hand off the prepared materials for the author to upload. Proceed with the other approved steps while the manual upload is pending, then verify and record the Nexus listing after the author confirms publication.
4. Verify both requested destinations. On GitHub, check the tag and published release, expected asset names and sizes, and compare published SHA-256 asset digests with the approved checksums when exposed. Record when an asset digest is unavailable. Use targeted Nexus file and listing metadata. Avoid archive downloads solely to rehash uploaded bytes. [GitHub release asset metadata](https://docs.github.com/en/rest/releases/assets#list-release-assets)
5. Update the private release inventory and publication records. Complete needed scoped release documentation follow-ups and push any included follow-up commits. Keep the release tag attached to the approved source commit.

Use the order appropriate to the release and group related operations within required environment permissions. Continue through routine steps and safely recoverable failures under the same approval. If an actual blocker, unexpected remote conflict, unresolved licensing decision, destructive action or material scope change requires the author's attention, stop the affected operation and complete independent approved work. Keep unrelated mod and infrastructure changes out of release commits. Close with one concise report giving the version, Nexus and GitHub links, publication status and unresolved issues.

### First publication handoff

For every manual first publication of a Kelaren mod or completion of its first unpublished listing, prepare one self-contained private `releases/<mod-slug>/<version>/FIRST_PUBLICATION.md` at the workspace root. The author performs the website upload and publication. Use the browser to fill or submit the form only when the author specifically requests it.

- Prepare a **1300 × 372 pixel** banner, supporting promotional images that show the mod's features, relevant actual gameplay screenshots where appropriate, and any additional artwork required by the current form. Use consistent Kelaren and Enshrouded visual styling and give the mod a recognizable identity. Check the exported dimensions, visual quality, readability at display size, file formats and applicable Nexus upload limits. Treat the banner size as a Kelaren deliverable and verify the current form's upload requirements separately.
- Keep generated promotional artwork clearly identified and present gameplay screenshots only as captures from the game. Verify permissions and attribution, and prepare the applicable AI disclosure and tags. For published mods, reuse approved artwork unless an update is necessary or requested. [Nexus submission guidelines](https://help.nexusmods.com/article/28-file-submission-guidelines) · [Nexus AI policy](https://help.nexusmods.com/article/180-ai-policy-changes-2026)
- Follow the field labels, choices and sequence in the current Nexus form or verified information from the most recent successful publication. Record when those fields were verified. Include the actual value for every applicable field and its precise dropdown, checkbox or other selection:
  - Mod name, version, short description, full BBCode description, category and tags.
  - Installation, requirements and dependencies, compatibility, credits and attribution, permissions and redistribution, AI disclosures and tags, donation settings and the complete changelog.
  - Each file's display name, complete description, category and primary selection. Include media captions and any other required fields.
- Give each text field its own copy-ready code block, including the short description, complete raw BBCode, each file description and the complete plain-text Nexus changelog. Apply the same changelog formatting as the publisher before approval. Inline the complete approved values and choices so the author can complete the form from the guide alone. Reuse applicable approved permissions and metadata. Mark unverified selections and genuine author decisions outside the paste-ready content.
- Give direct absolute local paths to all exact release archives, the banner and supporting media. Record the archive SHA-256 checksums and verify that the packages, documentation and form values describe the same release. File links for uploads belong in the guide. Keep the guide and machine-specific paths outside the public checkout.
- When the materials are ready, give the mod name and version, one direct link to the completed FIRST_PUBLICATION.md and any issue that needs the author's attention.
- After the author confirms publication, verify the live listing, ownership or authorized access, displayed version and uploaded file records using targeted read-only checks. Record the mod ID and verified file and update-chain identifiers where available, identify the primary download, and update the public-safe collection mapping and private release inventory. Use the reconciled listing as the baseline for supported API updates. Further public writes require authorization.

## 10. Final release validation checklist

Before representing a release as ready, check applicable items that affect the release. Reuse the relevant build, compatibility and gameplay evidence when the implementation and dependencies it covers are unchanged. Reuse approved artwork, licenses, permissions, attribution and metadata unless a relevant change calls for review.

- [ ] Correct mod name, independent version, release type, and verified prior published baseline.
- [ ] Source/project, generated manifest, archive, config/defaults, dependencies, and descriptions agree.
- [ ] Actual archive filenames, file category/description, package contents/layout, required files, and install scope match.
- [ ] Installation and configuration steps, multiplayer rules, controls, migrations, and uninstall behavior are accurate. Configuration documents graphical access before manual editing and identifies applicable authority, restart requirements and UI limitations.
- [ ] Build/test results and versions are supported by evidence; untested scenarios and meaningful risks are disclosed.
- [ ] No unreleased features, unsupported promises, internal notes, secrets, prohibited assets, or unintended lab/build artifacts are included.
- [ ] The standard Community Feedback & Mod Requests section appears exactly once after Support and before License & Source Code. Technical support and enhancement suggestions have their correct destinations.
- [ ] Where applicable, Support My Work appears verbatim at the bottom after More Mods by Kelaren. Verify the official Ko-fi link and confirm the public page still offers only voluntary support with no paid mod content, access, perks or services under the applicable Nexus and Keen Games guidelines.
- [ ] MIT and any separate artwork/third-party licenses are accurately scoped; applicable license notices and credits/source links are included in the repository, descriptions, and archives as required.
- [ ] AI disclosures, tags, fork/AI-use permissions, categories, dependencies, and other Nexus metadata are prepared accurately and conflicts flagged.
- [ ] Short/file description lengths, BBCode, links, and actual editor preview are verified or explicitly pending author verification.
- [ ] The [public changelogs and release notes](#public-changelogs-and-release-notes) pass editorial review. Exact destination text, including the formatted Nexus submission when applicable, is included in the approval. Historical notes are retained.
- [ ] First publication includes one private, self-contained guide in verified form order, with complete copy-ready fields, archive hashes, absolute paths to the verified uploads and media captions. Unverified choices and author decisions are called out.
- [ ] No unrelated mods or files changed; final diff and requested Git operations follow root `AGENTS.md`.

Use checked items only for verified evidence, leave unresolved items unchecked, and identify non-applicable checks separately. Report whether the release is **ready**, **ready pending identified manual publishing checks**, or **blocked/draft**. Do not present a release with unresolved rights, technical, safety, or version conflicts as ready. Preparing a release does not publish it; only perform external uploads or Git publication when explicitly authorized.

## 11. Current compatibility, promotion and retention

Apply the [workspace storage standard](WORKSPACE_STORAGE_STANDARDS.md) to disposable staging and development builds. Preserve exact release files, plans, approvals, journal paths and recovery dependencies. The development window never shortens stable release retention.

- Select the latest suitable official Kiln runtime and current game builds using [Compatibility and framework updates](COMPATIBILITY.md). Record distinct SDK, runtime, API, CLI, native ABI and game builds. Document verified exceptions and the functionality they preserve.
- Prefer one primary supported distribution per mod. Keep separate relay, client, server and native components when required. Preserve intermediate build files where needed. Qualify the replacement through current import, clean installation, update, cooking and applicable runtime behavior before retiring a distribution. Keep changelogs, notices, package hashes and historic source for classic editions.
- Before promotion, verify the intended independent mod version, exact dependency digests, reproducible build, applicable automated and runtime tests, gameplay and multiplayer scenarios, archive and manifest contents, config migration and rollback, and licensing and attribution for every distributable. Inspect outer ZIPs, nested Kiln files and native payloads as applicable. Confirm the published logical release is available and has no known release-blocking regression. Development and validation builds or candidates cannot displace a stable release.
- Retain the latest successfully tested and published stable logical release plus up to three earlier eligible stable versions per mod. Only the newest stable is actively maintained by default. Keep each retained version's compatible managed, native, relay and required optional components and notices together. Packaging variants and retired editions do not create separate retention slots. Keep all eligible versions when fewer than four exist.
- After verified promotion, update the target mod's release record with its Nexus file identifiers and local archive hashes. Consider retirement only when the target has more than four eligible stable releases. Use existing history and investigate gaps that affect the proposal. Check proposed older files for dependencies and unresolved ownership, publication or recovery questions. Obtain approval for the exact local cleanup or public archival scope.
- Keep the newest stable as the primary Nexus download and its retained predecessors available for rollback where supported. In Nexus [submission management](https://help.nexusmods.com/article/71-how-do-i-edit-or-remove-content-that-ive-submitted), confirm the exact mod and file entries and the current archive action before an authorized change. Verify the remaining download and rollback links, then update the release inventory and log. An archive action does not imply permanent deletion or authorize removal of source, history, research, backups or validation evidence.

## 12. Efficient API-assisted publishing

Use the shared publisher for supported operations on existing published listings. Give the author concise manual steps and copy-ready values for unsupported operations. Browser submission requires a specific author request.

- Build and package the intended release. Validate the local archive and record its size and SHA-256 during one preparation pass. Use one authenticated read-only plan for the target mod and relevant file records. An offline dry run is useful when working offline or diagnosing a problem. Routine publication needs no collection-wide inventory.
- Include the exact Nexus plan digest in the [consolidated release approval](#complete-release-workflow). For an explicitly Nexus-only release, present that same approval with operations limited to Nexus. Use the [API publishing guide](NEXUS_API_PUBLISHING.md) for execution and recovery.
- Treat a description-only update as its own plan for the verified current public version. Preserve the published compatibility and actual available download options. Review the existing live copy, change only required description fields and do not attach a package, append a changelog, change versions or archive a file.
- Review the publisher's exact `metadata_payload` with the consolidated plan. Prefer original raw BBCode, preserve literal text and formatting, and withhold ambiguous fields for manual handling. Skip equivalent text. Upload only the approved bytes with the required execution flags. Verify file records, scans and approved public changes through targeted metadata.
- Continue interrupted work under the same approval using the [publisher recovery workflow](../../tools/nexus-publisher/README.md#recovery). Reconcile accepted and pending operations, finish independent approved work and record verified results in the private inventory. Keep unresolved conflicts and uncertain writes locked for review.
- Use targeted metadata to confirm the intended listing, displayed version, uploaded file record and filename, primary download, available processing and scan status, and approved descriptions or changelog. If processing or verification remains pending, report that status. Request signed download URLs or download and compare CDN archive bytes only to investigate an actual integrity issue or at the author's explicit request.
- State changelog submission acceptance, authenticated text readback, and public visibility separately in the completion report. Distinguish missing entries, incorrect text, conflicting rows, and unavailable evidence. Use a bounded public check for the intended version. A delayed or inaccessible public view does not justify another submission. If the author editor disagrees, record that separately and check the authenticated version and entries before advising any manual correction or resuming a write. Edit an existing changelog in the Nexus website when authorized.
- Keep the private journal for technical evidence. Report the mod and published version, listing link, published filename, result and any issue that needs author attention. The publisher leaves automatic predecessor archival off.
- Use the [testing standard](TESTING_STANDARDS.md) for shared resource locking and current runtime qualification. Verify launcher import, upgrade/replacement, isolated client bootstrap, relevant UI and native components, joined-client and real multiplayer behavior, configuration/save persistence, uninstall and rollback as applicable. Keep unsupported or unverified scenarios explicit.
