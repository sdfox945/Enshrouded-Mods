# Vein Mining 0.6.4

- Updated the minimum runtime to Kiln dev.33.3 and Mod API 0.2.61.
- Keyboard and controller can share the mining activation action. Existing remaps carry over. Hold mode stays armed until the last active input is released.
- Reduced temporary allocations during strike checks, Whole Vein searches, and excavation. Exact terrain selection and protections carry forward.
- Reduced duplicate server preview messages during held input. Clients can still request the current preview.
