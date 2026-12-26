# Embervale HUD development history

## Independent preservation

The dev.18 feature snapshot is preserved under the new `embervale-hud` identity and placed on indefinite hold. The historical builds below describe the former private line. The independent build uses a fresh profile and the same pinned SDK.

## 1.0.0-dev.18+private Ã‚Â· Private consolidated review and qualified fallback behavior

## 1.0.0-dev.17+private Ã‚Â· Embervale layouts, native coexistence, combat frames and stacked gains

## 1.0.0-dev.16+private Ã‚Â· Integrated player nameplate, timed effect icons and opt-in character identity

## 1.0.0-dev.15+private Ã‚Â· Original Embervale atlas and reusable artwork renderer

## 1.0.0-dev.14+private Ã‚Â· Last observed object tracking and native menu protection

## 1.0.0-dev.13+private Ã‚Â· Consolidated private candidate

- Added independent meter text choices and a first-run guide. Examples stay confined to the editor.
- Limited optional sender requests and localized focus labels to keep the application payload below the provisional average bandwidth target under normal client scheduling.
- No changes to public identifiers, default access, Classic v2, production profiles or shared infrastructure.

## 1.0.0-dev.12+private Ã‚Â· Reliability and transition rehearsal

- Added an opt-in versioned upgrade bridge for disposable Classic copies with strict validation, automatic backups, interruption recovery and offline rollback verification.
- Bounded ranking storage, retained stable ties, reduced redundant UI work and throttled unavailable image retries. Reset readings during confirmed death and respawn.

## 1.0.0-dev.11+private Ã‚Â· Integrated layouts

- Added seven complete preset definitions, six visibility modes, opt-in warning pulses, passive keyboard and controller shortcuts, and current native HUD bounds where available.
- Preserved authored layouts on preset updates, native resource visibility and server authority.

## 1.0.0-dev.10+private Ã‚Â· Contextual object displays

- Added open storage and production summaries, surface labels and restricted inspection for crops, animals, survivors, harvest targets and native taming steps.
- Self channel v4 supports separate, opt-in focused reads. No mutation, global scan or Classic protocol change.

## 1.0.0-dev.9+private Ã‚Â· Combat and nearby panels

- Added opt-in annotations attached to current, eligible Classic targets and independent non-hostile and hostile frames.
- Added native per-hit styling, last event and observed statistics. No default permission expansion.
- The optional self channel advances to v3. Classic inspection stays on v2.

## 1.0.0-dev.8+private Ã‚Â· Self reply transport correction

- Accept exact wire lengths and Kiln's zero padding only at the correct four-byte boundary. Reject extra or nonzero trailing bytes. Use this version instead of dev.6 or dev.7 for testing personal data.

## 1.0.0-dev.7+private Ã‚Â· Effects and survival

- Added local contextual survival readings and a dedicated permission for the requesting player's effect timers. Added filter, order, timer and warning controls.
- Self channel v2 supports bounded typed effect data. Classic inspection v2 remains independent.

## 1.0.0-dev.6+private Ã‚Â· Live player panels

- Real local readings replace sample rendering in play. Editor examples remain labeled. Added persistent profile opt-in, session trial, independent placement, warning controls and eight presentation options.
- Added an optional, separately authorized self-service channel for own durability, points and item receipt. Classic inspection remains v2.
- Uses Kiln.Items and the existing service set on the private dev.33.2 pin.

## 1.0.0-dev.5+private Ã‚Â· Editor and layout recovery

- Added outlined high-DPI grids, palette swatches, named groups, panel selection, distribution, scaling, three levels of theme inheritance and draft status.
- Version 2 private books adopt dev.4 designs on Apply. The original book is retained for rollback. Preview data remains synthetic in this build.
- Updated only the private experiment to verified Kiln dev.33.2 and API 0.2.60.

## 1.0.0-dev.4+private Ã‚Â· Complete HUD Editor & Customization System

- Added a dockable inspector, exact controls, drag sizing, snapping to visible grid lines, guides, undo and redo.
- Added seven presets, named layouts, JSON exchange, backup recovery, group placement and theme overrides for two samples.
- Kept gameplay previews opt-in per session. Read legacy geometry and opacity without overwriting the legacy opacity file.
- Kept Classic and inspection v2, service requirements and admin decisions intact. Timing probes compile only into the lab build.

## 1.0.0-dev.3+private Ã‚Â· Managed panel prototype

- Added the Embervale HUD Editor for Player Resources and Character Information, both synthetic and off in gameplay by default.
- Drag, snap, anchor, scale, hide and adjust opacity per panel. Apply or cancel both drafts, or reset only the selected panel.
- Kept Classic visuals, inspection v2, client settings and server authorization intact.

## 1.0.0-dev.2+private Ã‚Â· Classic qualification

- Keep server combat events during menu, visibility and transport gaps. The 850 ms limit now applies only to stale display data.
- Withdraw inspection interest once when the master or both inspection displays are disabled. Preserve per-viewer authority, independent guest requests and v2 packet layout.
- Continue to suppress stale client replies after suspension. No new HUD features or native changes.

## 1.0.0-dev.1+private Ã‚Â· Classic parity

- Forked from published Enemy Weakness HUD 0.3.1 under its existing ID.
- Added an isolated profile guard, named settings, private builds and a client master switch.
- Separated Classic lifecycle, visibility and inspection transport. Added lab-only counters.
- Retained the existing appearance, server policies and protocol. Taming remains on the supported development track.

## Inherited history

## 0.3.1

- Server On/Off controls save and apply in one click. Numeric limits still have Apply buttons.
- Added **Show Player Health Overhead** for nearby players, including allies, independently of PvP.

## 0.3.0

- Added **Show PvP Opponents**, a server option that starts off. Shows hostile players' names, levels, and health in both HUD displays.
- Keep recent PvP opponents overhead for the configured combat target duration, subject to current hostility, distance, and visibility checks.

## 0.2.5

- Grouped and clarified client and server settings. Existing values are migrated and the original files are backed up.
- Split overhead damage icon scaling from the health, stun, level, and lock marker group. Both start at the saved overhead scale.
- Added independent health text modes for the overhead bar and the new optional crosshair panel health bar.
- Added an option to keep the crosshair panel on a locked target during combat. Panel pinning and the panel health bar default off.
- Added a server option to show aimed-at passive wildlife on both HUD displays.

## 0.2.4

- Added enemy level numbers beside the overhead health bar and in the crosshair panel.
- Added a client setting for the minimum level difference that turns the number green or red. It defaults to 5 and can be set from 1 to 10. Smaller differences appear off-white.
- Fixed HUD updates being discarded when Kiln pads dedicated-server network messages.

## 0.2.3

- Fixed the HUD disappearing after locking on in a solo world.
- Added eight placement options for the crosshair details panel.

## 0.2.2

- Updated the Fire, Poison, and Shroud symbols and the in-game legend.
- Added an optional, resizable center aim dot and a lock-on reticle beside the selected target's health bar.
- Let the server use camera aim for the detailed panel when the stock crosshair trace misses.

## 0.2.1

- Added a visual legend to the in-game pause menu with the damage symbols, effect markers, health bar, and stun gauge.

## 0.2.0

- Extended the supported display distance to 160 m, with a 100 m default for new configurations.
- Added ranged aim fallback for the overhead strip and made the two HUD size settings independent of Kiln's menu size.
- Added a stun gauge, a health-only strip for destructible enemy spawners, and health bars for enemies with neutral defenses.

## 0.1.1

- Changed package metadata so the launcher offers to add the client copy when installing the server copy.

## 0.1.0

- Added the aim panel, combat overhead health strip, weaknesses, resistances, and immunities.
- Added live dedicated-server readings and separate in-game settings for players and server administrators.
