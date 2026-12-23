# Vein Mining 0.6.5

- Fixed a fault caused by invalid camera aim rays. Vein Mining skips samples over Kiln's 256 m ray limit and keeps the configured mining reach.

## Vein Mining 0.6.4

- Updated the minimum runtime to Kiln dev.33.3 and Mod API 0.2.61.
- Keyboard and controller can share the mining activation action. Existing remaps carry over. Hold mode stays armed until the last active input is released.
- Reduced temporary allocations during strike checks, Whole Vein searches, and excavation. Exact terrain selection and protections carry forward.
- Reduced duplicate server preview messages during held input. Clients can still request the current preview.
