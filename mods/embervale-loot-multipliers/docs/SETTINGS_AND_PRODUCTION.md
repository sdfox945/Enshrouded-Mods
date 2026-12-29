# Settings and production

## Live production diagnostics

Open **Production → Animal production** or **Fruit trees**, then select **Live Diagnostics**. It reports the game’s current refill quantity, interval, countdown, and stored amount versus capacity for loaded supported producers. It distinguishes paused or due refills and producer-specific cycle overrides. The snapshot also goes to the host log, even when drop-count logging is off. Select **Live Diagnostics** again for an updated snapshot.

## Production capacity and safe edits

Production edits that cannot fit a full batch from empty are refused for verified templates. The warning shows the batch, configured capacity and the highest minimum storage multiplier among affected items. Reduce yield if the required storage exceeds 10×. A producer that is already holding items may temporarily have insufficient room for a valid batch, which follows native refill behavior. A capacity of zero remains unlimited.

The host keeps file-edited and existing requested values in JSONC. An incompatible animal or fruit setting uses the previous safe factors for that category when they still fit the verified templates, or the underlying template behavior otherwise. A category with no verified template data cannot accept new non-1× changes in the UI. With partial template data, the UI identifies the preview coverage and later templates are validated when available. Production previews separate an uninterrupted hour with collection from output accumulated from empty without collection.

Resets use the values from the administrator’s displayed page, including advanced and tier settings that an area reset also changes. A conflict refuses the complete save. Discard clears the draft and shows current values. **Refresh** restores the displayed form from the current draft so an invalid entry does not block navigation.

Before loading a preset, choose **Entire gameplay preset**, **Drop quantities only**, **Production only**, or **Mining only**. Drop quantities covers enemy, wildlife, fishing and wild beehive multipliers. Production covers the six animal and fruit settings. Preview shows the proposed scope, number of changed settings and current/proposed values. Loading a partial preset preserves other saved and pending settings. Apply runs the normal conflict and production checks.

## Editing the host settings

The enhanced editor opens **Overview**, with clickable summaries for the host’s current configuration. **Loot Quality** holds the rarity master, chest, enemy and boss quality, nine tier distributions and original advanced table rules. **Drop Multipliers** puts enemy, wildlife, fishing and wild beehives on one page. **Mining** shows seven terrain groups. **Production** places the animal and fruit settings and their previews on one page. **Personal Rewards** holds all eight bonus sources in one editable form. **Presets** offers preset and scope choices. **Advanced** holds drop logging, diagnostic access and runtime status.

The Kiln **Settings** entry opens a centered, resizable window for the local host or a permitted connected administrator. Wide layouts use a sidebar and paired panels. Narrow layouts use a category dropdown and stack panels. Use Kiln’s keyboard or controller navigation, the quantity steppers or dropdowns, and Ctrl-click a percentage slider for direct entry. The header contains **Close** and **Appearance**, with save actions and status in the footer. The standard Kiln **Server** menu keeps its dropdown-based forms and explicit previews. [Installation and permissions](../README.md#installation-model)

**Appearance** in the header or **Advanced** applies on this device and is available without host permissions. **Follow Kiln** uses Kiln’s interface percentage. **Custom** replaces that percentage for ELM, from 75% through 150%, while retaining the game’s display and UI scale. ELM text size applies a separate 80%–140% adjustment relative to Kiln’s text setting, with a minimum font size for readability. The editor remembers size and position independently. Restore the defaults in the editor, or use **Reset ELM appearance** on the Kiln Settings entry. The local preference file lives under the active profile’s `config/appearance/embervale-loot-multipliers.json`.

In the enhanced editor, **Back** preserves the draft. **Cancel**, **Close** and **Refresh** confirm before discarding edits. Cancel reloads the host values and returns to the parent view. **Apply Changes** saves the whole draft atomically and keeps the category open. A timed-out save requires a refresh to confirm the host’s state. In the standard Server menu, **Refresh** clears invalid unsent inputs while retaining staged changes and **Reset Defaults** stages the category defaults. Different administrators can save unrelated settings independently. Writes based on stale values for the same setting are refused. Authority sessions expire after five idle minutes, are capped at 32 viewers per editor, and clear on disconnect or shutdown. Both editors share the host’s validation, permission and config file.

The rarity editor shows the current total and shares Gold & Boss between both categories. Where resolved tables have one consistent ratio, it uses that ratio as the editable starting point. Otherwise the editable split is explicitly illustrative (5/10/20/35/30). Choosing custom odds is an explicit edit. Auto balance uses largest remainders with rarity order as the tie-break and refuses an all-zero input. A valid custom distribution always totals 100%. **Restore inherited balance** stages an empty custom list.

Select a producer to compare standard and configured yield, interval, capacity and output per hour. The enhanced comparison follows draft edits using verified template data from the host. ServerUi calculates a preview when requested. **Set storage to …** stages a capacity correction when the batch can fit at an allowed multiplier. **Live Diagnostics** requests a separate snapshot of the loaded world. [Mining projections and active rates](MINING_091.md)

## Production scope and safety

| Supported template group | Documented vanilla producers |
| --- | --- |
| Eight documented farm placement templates | Goats (milk), frizzy goats (Frizzy Goat Milk), fae deer (Uncooked Fae Deer Milk), turkeys (eggs), desert birds (feathers), yaks (raw wool), capybaras (bristles), and farm sanddiggers (scales) |
| Five documented `Scatter_Loot_*_PlayerPlanted_Refill` templates | Date palm (dates), banana plant (bananas and plantains), coconut palm (coconuts), coffee tree (coffee beans) and hazelnut tree (hazelnuts) |

The 13 GUIDs match Kiln’s local game-data catalog for build 1326332. The eight farm templates have both `IsTame` and `InteractionLootRefill`. The five tree templates have `InteractionLootRefill` and are explicitly player-planted refill stages. The runtime also checks for a positive interval and actual item rows before applying a layer. Wild templates, naturally tamed animals that still use a shared wild template, ordinary crops, test refill chests, natural versions of fruit trees, unfinished templates and unrelated `Other` producers remain on their existing behavior. See [the exact allowlist](../src/Production.cs) and the per-entity proposal in [gathering feasibility](GATHERING_FEASIBILITY.md). [Kiln’s producer data survey](https://github.com/frostdev-ops/kiln/blob/v0.2.0-dev.33.34/docs/re/taming.md#10-farm-animal-produce-the-refill-loop-020-dev3237)

ELM changes only the requested template properties through `AnimalProduce`. Yield and finite capacity multiply with overflow protection. Zero capacity retains unlimited storage. Cycle time divides by the speed factor and stays positive. Existing stored items, needs, ownership, active timers and independent per-entity cycle overrides stay with the game. ELM never clears inventory to make it fit a smaller capacity. It leaves fields with 1× settings unwritten. On a multiplier change it removes its own layer before reading the remaining template and applies from that value. Other mods can independently edit the template. Overlapping writes to the same fields still follow Kiln’s layer precedence. Template edits normally take effect on the next refill and apply to new instances of the same template. A 45-second refresh checks only the 13 known templates without scanning world entities. Removal and reset use owner-scoped Kiln cleanup. [Kiln AnimalProduce API](https://frostdev.io/kiln/api/api/services/Kiln.Taming.html)

The preview compares base and configured batch size, interval, capacity and an hour from empty. It assumes no collection, pauses or physical inventory constraints beyond the template, and limits output to whole batches. If a whole batch will not fit, the game waits. For the documented goat (one milk per ten minutes, eight stored), 3× yield, 5× capacity and 2× speed gives three milk every five minutes, up to 40 stored and 36 after an uninterrupted hour.

## Presets

Each entire gameplay preset starts from ELM Defaults and then applies its overrides. A scoped load changes only the chosen category’s draft values. Pick **Entire gameplay preset**, **Drop quantities only**, **Production only**, or **Mining only**, select **Preview**, then **Load into draft** and **Apply Changes**. Diagnostics retain their saved values. Mining changes in the preview carry a restart indicator. [Exact mining values](MINING_091.md#mining-presets)

| Preset | Overrides to ELM Defaults |
| --- | --- |
| Vanilla | Master rarity tuning off. All quantities, capacity and speed are 1× and bonus gear is off. |
| ELM Defaults | No overrides. Enhanced rarity enabled and chest, enemy and boss quality are 100%. |
| Vanilla Plus | Enemy drops and wildlife 2×. |
| Balanced | Enemy, wildlife, fishing and wild hive yields 2×. Animal and fruit yield and capacity 2×. |
| Farmer | Animal and fruit yield and capacity 3×. |
| Adventurer | Chest, enemy and boss quality 150%. Enemy drops 2×. |
| Builder | Mining overrides only. |
| Abundance | Enemy, wildlife, fishing and wild hive yields 5×. Animal and fruit yield and capacity 5×. |

Speed stays at 1× in all presets. Existing users keep their existing settings until they explicitly apply a draft.
