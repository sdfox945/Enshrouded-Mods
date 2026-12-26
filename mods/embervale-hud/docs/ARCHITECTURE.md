# Architecture and boundaries Â· dev.18

## Flow

1. The root mod checks the private test directory and marker files before registering. The inherited client, inspection authority, lock and 850 ms retention bound remain. Settings and storage are scoped to Embervale HUD. All new display behavior belongs to the private editor and its player feed. Classic keeps its old path when the extra HUD is inactive.
2. PanelEditor owns 46 stable IDs and the layout book. Canvas1080 transforms, groups and undo history remain with the existing editor. Preset choices and theme choices are independent. Older built-ins with saved changes retain their actual design even if their matching preset name changes. Samples are explicit editor inputs. Gameplay calls PlayerFeed with time and client-session checks.
3. PlayerFeed filters visible slots before requesting their providers. Active reads run at most every 80 ms, general inventory and attribute refresh on the slower 550 ms step. No panel activation means no client tick for the extra feed. Timers and equipment use existing bounded provider state. Disable, change profile, death and world transitions clear state. Certain open-menu reads intentionally continue to support recent chest and crafting recall or private loot while looting.
4. Layout and card painting share Editor/Nameplate.cs, Ornaments.cs, PanelDrawing.cs and Foundry.cs. World-space Classic markers reuse the new metal frame when a fantasy appearance is active. The texture is a single owned PNG, while actual item views remain owned by Kiln. The two 18-entry ItemArt buffers transfer item draw coordinates to RenderDraw.ImageTrimmed. A nine-slice image alone cannot resolve a deferred item view in this SDK. The bridge declines stale draws. A missing render path falls back to category artwork.
5. Coexistence disposes native replacement tokens on exit or loss of eligibility. Only an eligible, matched target can replace its original panel. Personal damage numbers keep the separate user controls. No global override of another modâ€™s settings. Independent Minimap is a test companion only.

## Transport

| Channel | Behavior |
|---|---|
| embervale-hud:inspect v2 | Existing requests, flags and target snapshots. The independent Classic harness compares drawing, schema and wire bytes to the historical fixture. |
| embervale-hud:self v4 | Unchanged requests, combat annotations, effect arrays and focused-object queries. The independent mod retains a one-receipt fallback for Embervale peers that lack the frame channel. |
| embervale-hud:frame v1 | Optional 512-byte maximum. IDs 1 and 2 carry a bounded name and XP exchange. IDs 3 and 4 carry item gains. Only the authenticated player can be addressed. World and sequence fields reject stale responses. |

The identity request has three nonzero combinations of two bits. At most one request per 3.5 seconds in steady use, with a longer backoff for empty responses. There is no character lookup by platform label. A gain poll uses eight payload bytes, a batch uses 12 plus 12 per row, at most 204 bytes before transport overhead. Poll cadence is 550 ms while eligible, with a 300 ms server minimum and a 1.9 second subscription window. Both links are demand-gated. These are codec limits, not packet captures. Hot-reload and disconnect retire subscriptions.

Repeated events merge by ID and kind in a bounded 16-entry pending list, then by ID in the visible 1â€“5 item list. An expired entry starts again. During ordinary play, missing or refused access clears data. A full pending list evicts its oldest distinct item. No general inventory diff, remote storage enumeration or continuous world search is used.

## Rendering and coexistence limits

- Kiln compositing puts both overlay layers over native UI. Keep clear of native notifications by layout and skip an overlapping panel when a drawn, localized notification or loot rectangle is measured. A missing, unlocalized, persistent or oversized game region cannot prove that a specific toast is on screen. The tutorial screenshot occurred on a factory screen. Gameplay panels now stop on those screens. This does not guarantee detection of every in-world tutorial.
- Per-target enemy bar replacement uses the visible focused entity. Boss, oxygen and Shroud have separate switches. Buff replacement requires a fresh, complete set of returned effects and the combined dock. Vitals replacement also requires that effect replacement because of the native parent relationship. Both require explicit selection and valid readings. There is no global pickup suppression or suppression of the hotbar, quests, chat or tutorials. The default profile keeps game elements enabled.
- The nameplate uses game typography at runtime. Name color follows the selected skinâ€™s text color. Independent meter controls are available by detaching. Gain and damage effects use visual interpolation, while the authoritative current fill stays immediate. Unused mana hiding means full mana. The two alternate emblems are decorative. There is no generated character likeness.
- One current example of a buff or combat state does not authorize a separate inspection. Combat frames show up to four non-neutral affinity emblems in the detailed treatment. Compact panels omit that line. The standard renderer retains existing multipliers, targeting, lock and authorized overhead details.
- In the illustrated layouts the older presentation modes are preserved as settings. These modes share the new renderer. They do not all produce distinct legacy bar geometries. The first three live styles share one material atlas. Native category and text changes, brightness, long translations, controller focus and nearby overhead alignment need human review.

## Independence boundaries

The manifest and assembly identify Embervale HUD as `embervale-hud` and `EmbervaleHud.dll`. Kilnâ€™s mod scope selects its own client, server and optional-access configuration. The marked root contains `config` and `data/embervale-hud`. The editor registers its own `embervale-hud.*` panel IDs inside that owner scope. Keybindings are `embervale-hud.reveal` and `embervale-hud.panels`. Both default to unassigned. The Server menu hosts distinct settings and access windows. Authorization still uses Kilnâ€™s existing server admin check. The mod registers no chat command or global service.

The test-root guard runs before settings, services or channels are registered. The historical settings transfer lives in [history/reference](history/reference/), as text outside compilation. Embervale registers its own settings directly. Existing layout-import and editor-version handling apply only to its own data. Native bars and geometry still belong to the game and to Kiln. Two HUDs can request the same native surface, so the managed coexistence result is limited to identity and ownership.
