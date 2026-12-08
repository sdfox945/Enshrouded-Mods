# AGENTS.md — Kelaren Enshrouded Mods

This is the public source repository for Kelaren's independently maintained Enshrouded mods. The root README is the catalog. The authoritative software license is the root MIT license, Copyright (c) 2026 sdfox945. Preserve independent mod versions, established attribution and the separate treatment of artwork and third-party material.

## Development

- Maintain one primary implementation per mod and target the current Enshrouded client and dedicated server with the latest suitable official Kiln release. Pin exact dependency versions. A release may ship different versions of its runtime, SDK and Mod API.
- [Compatibility and framework updates](docs/standards/COMPATIBILITY.md) defines how to select and verify targets and record exceptions. Keep known-working pins where a verified blocker exists. Retire classic workflows when current functionality is equivalent and validated. Preserve required custom framework and native functionality until a replacement is verified.
- Read the target mod's README, changelog, manifest, build scripts, tests and any nested instructions. Preserve IDs, defaults, save and config semantics, server authority, protocols and runtime asset requirements. Keep unrelated changes out of the task.
- Before editing, verify the repo, branch, remote and status. Treat staged, unstaged and untracked work from other sessions as user work. Keep changes narrowly scoped, pause unresolved overlaps and preserve existing Git history. Stage only independently reviewed files when authorized.
- Build with the mod's pinned dependencies. Validate packages, manifest dependencies, runtime assets and applicable tests. Keep build, offline, server, client and multiplayer results distinct. Use isolated processes, profiles, configs, caches and saves for runtime testing. Production worlds, characters, profiles and servers require explicit separate authorization.

## Release and repository safety

- Follow the [Nexus publishing standard](docs/standards/NEXUS_PUBLISHING_STANDARDS.md) for preparation, promotion and rollback. Prefer the current supported format after verifying install, upgrade and applicable runtime paths. Maintain only the latest stable release by default. Retain it and up to three previous successfully tested and published stable logical releases for rollback. Keep historical source, checksums, changelogs, credits and publication records.
- Verify provenance and redistribution rights for artwork, branding, native code and third-party content. Preserve original copyright and attribution. Include applicable software license and notices in distributable copies. The MIT software license and separate asset terms must be accurately scoped. Consult the author before changing license terms or publishing material with unresolved rights.
- Keep server settings, game installations and assets, private research, logs, saves, secrets, local dependencies, generated packages and evidence out of Git. Preserve required source, lockfiles, tests, build scripts, approved runtime assets and sanitized templates. Review package contents and the actual Git diff rather than relying only on ignore rules.
- Commit, push, create branches or tags, open pull requests, publish, archive public files or increment public versions only with authorization for that operation. Avoid destructive Git commands and history rewrites. Report unresolved issues and the exact scope verified at handoff.
