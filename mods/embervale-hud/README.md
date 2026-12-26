# Embervale HUD

> Work in Progress — Development On Hold

Embervale HUD is an experimental, unsupported heads-up display for Enshrouded. It began as a private exploration of a configurable fantasy-styled HUD, using the Enemy Weakness HUD 0.3.1 inspection code as its starting point. It now has its own mod ID, settings, data and network channels. Enemy Weakness HUD continues as a separate active project, and Embervale HUD has no planned role as its replacement.

Development is paused indefinitely. No public release is planned. This source is kept here so work can resume in the future.

## Preserved features

- Configurable player nameplate with health, stamina, mana, level and skill-point indicators.
- Layout editor with 46 slots, profiles, themes, snapping, grouping, undo and recovery.
- Classic enemy inspection and optional encounter, combat and nearby-player readouts.
- Equipment, pickup history, effects and survival displays, plus contextual inspection and short-lived estimates for previously viewed production stations.
- Server controls for optional readings and a local managed rendering and regression harness.

![Managed editor preview with synthetic readings](docs/editor-preview.png)

The editor preview uses synthetic readings from the preserved managed harness. It shows implemented artwork and layout. Live behavior under the independent ID is pending qualification.

## Manual development

Use Windows x64, the .NET 10 SDK, Python 3.11 or later, and the pinned Kiln dev.33.2 SDK. The project is listed outside the active collection. Build and test it from this directory using its own script. [Build and validation](docs/BUILD.md)

The runtime requires a marked test profile. Ordinary settings and legacy Enemy Weakness HUD profiles stay under their existing owner. See the framework limits, deferred features and scope of the historical tests before using the preserved build. [Development status](DEVELOPMENT_STATUS.md) · [Architecture](docs/ARCHITECTURE.md) · [Artwork and credits](docs/ARTWORK.md)
