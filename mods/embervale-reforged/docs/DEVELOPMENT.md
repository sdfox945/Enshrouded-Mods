# Building Embervale Reforged

The managed project pins Kiln SDK dev.33.35 and declares Mod API 0.2.79. The Windows x64 native companion is separately versioned. Build it only when its code or dependency contract changes.

- Run scripts/build.ps1 with a fresh artifact directory and the pinned SDK dependency feed. The script checks the package hashes from scripts/kiln-dependencies.json.
- Run scripts/package-windows.ps1 after staging the managed archive and licensed native companion. The script verifies the archives and writes SHA-256 checksums.
- The managed bench, stock and asset checks are under tests. The pinned SDK’s offline bake needs the game's gameplay.build service. Cookable asset inputs are distributed in the managed package for Kiln to prepare locally.

Preserve the stable content IDs, per-world settings, server authority and exact-payment checks. See [installation](INSTALLATION.md) and [migration](MIGRATION.md) for player-facing compatibility.
