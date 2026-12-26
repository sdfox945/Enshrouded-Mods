# Using the private HUD

A fresh marked Embervale profile starts in Classic. Choose the bronze Embervale preset in the editor to try the integrated layout. Open **Embervale HUD Editor** from the main or pause menu. The editor shows examples. A reading that disappears during play might require a server permission, nearby target, equipped item or a specific game state.

## Profiles and controls

- Choose Profiles → **Embervale**, **Minimal**, or **RPG** on the Detailed row. **Split • legacy** is the earlier Embervale two-piece layout. Classic, Minimalist, Adventurer, Combat, Multiplayer and Detailed remain available. Switching profiles previews the selected layout. Save as new before customizing a preset.
- **Style** changes visual treatment without replacing positions. The global style applies first, then group and individual overrides. Clear an override to inherit again. Advanced exposes palette, spacing, borders and the face selector. Artwork uses its own material colors and fixed silhouettes. Some legacy panel options only affect the editor or particular presentations.
- **Layout** searches by name or intent, including arrows, health, XP, harvest and pickup. Drag a panel, resize with the lower corner, select a pivot or enter X and Y in Advanced. Use Group for linked moves, alignment, spacing, lock and visibility. Visible can detach an element from a combined readout. Use Recover selected for a lost panel.
- **View** includes grid, scene, scene plus grid, safe area, Minimap estimate and native bounds when available. The map guide is advisory. Game plus grid now uses full configured fine-line opacity and a stronger edge. The canvas uses a 1080-unit reference height.
- Apply commits the draft. Cancel discards draft changes. Trial is temporary. **Live HUD on startup** at the bottom of Layout persists. The editor resets the trial flag on a fresh process. The master remains in Kiln → Mods → Embervale HUD. Optional hold-to-reveal and pause bindings start unassigned. No Minimap key is claimed.

## Player and effects

Select Player Resources for name visibility, mirroring, reduced motion, XP figures and advanced controls. Select the name alignment, name size and level, guardian or ranger emblem. Use Style → Text for the inherited name color. The name is the character string supplied by the game. It can be blank. Positive available points attach to the medallion. A known level cap is marked MAX. Unknown XP bounds produce no fabricated track.

The frame supports adjustable bar width, thickness and gaps. Choose values, current only, maximum only, percent, values plus percent, or hidden numbers. A brief plus indicates a measured gain, not proof of regeneration source. Only the trailing animation interpolates damage. The main fill and value show the latest reading. Reduce Motion also removes the animated gain marker. Full-meter hiding, hiding full mana and fading outside combat are optional. No class or portrait is inferred.

For a separate bar, search its individual name, make it visible, and position it independently. Reattach in the advanced frame controls. A visible separate Character Information group owns progression. To hide an individual component altogether, turn off its Include option and hide its detached slot. Detached meters can follow measured native edges where available.

The Food effects slot can include Rested, active buffs and debuffs. Uncheck an attached category there to disable it, or show its separate slot for independent movement. Time order, filters, levels, timed-only selection, limit, wrap, growth direction, size and names are configurable. The server reports effect categories and remaining times. Category art and type-specific symbols are used where exact effect images are unavailable. A short refreshed road effect does not cause an urgent color flash in English. No invented food capacity, radial percentage or stack count.

## Other displays

- Equipment uses the selected item and real wear when known. The fallback for a non-durable held item is its name. Arrow and spell amounts are inventory counts. No inference of casts. The game resolves its own icons at render time, subject to client availability.
- Backpack can show used versus total, free, percentage or details. Its meter and warning-only mode are optional. The denominator is the complete observed generic slot count. Validate against the actual expanded inventory in play.
- Pickup history combines equal item IDs while visible and refreshes the expiry. Configure 2–12 seconds, 1–5 visible entries, direction, fade, world-only filtering and optional held totals. Totals are sampled from generic cells and can lag a transfer. Each panel has its own motion setting.
- Combat display controls include distance, level, state, effect, multipliers, compact view and retention up to the Classic visibility limit. Player rows sort by receipt order, distance or low health and can stack upward. Nearby means non-hostile, not party membership. Last hit, totals, damage recoloring and selective native number hiding are independent.
- The two former open-screen controls retain their searchable identifiers. Open a station or chest normally, close it and aim at the same object within 6 m. Seen means a previous measurement. Est. is time extrapolated from the observed cycle. Check station means verify output in the game. Remembering one object for up to 90 seconds avoids a directory of other players’ stations.
