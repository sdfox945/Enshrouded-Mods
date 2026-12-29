# Ember Crucible progression

## Stations

Craft the first tier at Oswald Anders under **Production Place**. At the bench, choose **Upgrade Crucible**, inspect the next tier, review its price and confirm. You need building rights and an eligible carried or equipped piece with an enhancement track. The host uses that piece as the reference for Kiln’s payment-only transaction. The reference keeps its level, enhancements and other properties.

| Tier | Station | Flame | Gear base level limit | Five unlocks | Recipe or upgrade |
| --- | --- | ---: | ---: | ---: | --- |
| I | Primitive Ember Crucible | 1 | 5 | 10 | 20 Stone, 10 Metal Scraps, 5 Charcoal, 5 Shroud Spores |
| II | Reinforced Ember Crucible | 2 | 10 | 15 | 8 Metal Sheets, 10 Charcoal, 5 Shroud Liquid, 1 Shroud Core |
| III | Copper Ember Crucible | 3 | 15 | 20 | 10 Copper Bars, 5 Amber, 2 Shroud Core |
| IV | Bronze Ember Crucible | 4 | 20 | 25 | 10 Bronze Bars, 10 Fossilized Bone, 3 Shroud Core |
| V | Iron Ember Crucible | 5 | 25 | 30 | 10 Iron Bars, 10 Sulfur, 4 Shroud Core |
| VI | Tempered Iron Ember Crucible | 6 | 30 | 35 | 20 Iron Bars, 10 Lapislazuli, 5 Shroud Core |
| VII | Steel Ember Crucible | 7 | 35 | 40 | 10 Steel Bars, 10 Obsidian, 6 Shroud Core |
| VIII | Silver Ember Crucible | 8 | 40 | 45 | 10 Silver Bars, 10 Obsidian, 7 Shroud Core |
| IX | Gilded Ember Crucible | 9 | 45 | 50 | 10 Gold Bars, 10 Aquamarine, 8 Shroud Core |
| X | Celestium Ember Crucible | 10 | 50 | 55 | 10 Celestium Bars, 10 Moonstone, 10 Shroud Core |
| XI | Ascendant Crucible | 10 | 50 | 55 | 1 Placeable Gem Forge, 5 Celestium Bars, 25 Archaic Essence VII, 3 Shroud Cores |

The final column covers one transition from the preceding tier. Tier I uses Oswald’s fixed recipe. The five-unlock column assumes enough character level and native headroom. Every tier allows Legendary gear.

A single placed station is shared by its users. Its tier belongs to the game’s prop template and matching dismantle item. The old block `ember-crucible` and item `0xe47f8eb6` are Tier V, including old inventory and storage copies. Tiers I–IV and VI–XI have distinct, deterministic item and template IDs. The game reports a stack size of 50 per tier. The mod issues no extra pickup or dismantling drops. Only tier I has a crafting recipe. Keep your existing upgraded pieces when changing worlds. Each world applies its own progression limits.

The native tooltip shows default progression because station names and descriptions are registered before world rules arrive. The bench uses the current host schedule. The selected station's cap is its capacity. The header gives the effective gear base level limit for the current visit. An individual item's maximum can be lower. Changing station appearance preserves its template, interaction, floor placement and pickup item.

## Gear

Kiln’s base level is the displayed level minus already unlocked level-granting enhancements. Locked slots confer no levels. The cap on base level is the lowest of character level, Flame Strength × 5, permitted station cap, native type maximum and the schedule maximum of 50. A custom tier’s Flame requirement must also be met. The Flame value is the world’s Mother Flame. Individual altar upgrade levels affect bases separately.

Guardian Trousers at level 19 with four unlocked slots have base 15, requiring tier III. Becoming Legendary gives a fifth locked slot. Unlocking it takes the trousers to level 20. A level 32 weapon with five unlocks has base 27 and requires tier VI. Existing gear keeps its power if the player travels to a less advanced world.

Rarity upgrades use the current base level. Common gear needs a real enhancement track and room for another slot.

| Step | Regional material | Archaic Essence |
| --- | ---: | ---: |
| Common → Uncommon | 2 | 5 |
| Uncommon → Rare | 3 | 10 |
| Rare → Epic | 5 | 20 |
| Epic → Legendary | 8 | 40 |

Reforging uses each destination base level. Each row gives the metal and Rune cost to gain **one** level. Essence applies only to rarity upgrades.

| Base level | Regional material | Essence grade | Reforge material | Runes |
| --- | --- | --- | ---: | ---: |
| 1–5 | Metal Scraps | I | 1 | 2 |
| 6–10 | Metal Sheets | I | 1 | 3 |
| 11–15 | Copper Bars | II | 1 | 4 |
| 16–20 | Bronze Bars | III | 1 | 5 |
| 21–25 | Iron Bars | IV | 1 | 6 |
| 26–30 | Iron Bars | IV | 2 | 8 |
| 31–35 | Steel Bars | V | 1 | 10 |
| 36–40 | Silver Bars | V | 1 | 12 |
| 41–45 | Gold Bars | VI | 1 | 15 |
| 46–50 | Celestium Bars | VII | 1 | 20 |

Going from 13 to 23 costs 2 Copper Bars, 5 Bronze Bars, 3 Iron Bars and 51 Runes. Going from base 27 to 30 costs 6 Iron Bars and 24 Runes. With five unlocks, the latter changes displayed level 32 to 35.

Use **By region** to inspect the breakdown. **Affordable** selects the highest reachable target with current stock. Each payment can use eight distinct item types and eight contributing inventories. For example, a 1 to 50 request needs ten distinct ingredients. With the default schedule the first transaction can reach base 40, then a separate confirmed transaction can reach 50. Consolidating stacks can help when the quantity is sufficient but spread across too many chests.

The server writes the original item in place. A weapon can cross bands only if its own level range permits it. The installed game’s Bronze Sword (`Weapon_T1_1H_SwordEpic_01`) has a 1–55 range. Tier IV crafted copies of Dragon Sword, Wolf’s Hydra, Hailscourge and Wailing Blade have a fixed base 21. Their scalable counterparts use different item definitions. Soldier Shields have base 20. Armor can gain rarity and craftsman or Crucible enhancements, with level reforging reserved for supported non-armor gear.

## Administration

Use the Ember Crucible page in Kiln’s Server menu or the host’s local Crucible tab. Only authorized editors can change the world settings. File defaults are in the [example](../config/embervale-reforged-server.example.json). Existing settings files can omit the entire `crucible` object.

- `enabled` controls equipment tier gates. Off allows all ten bands subject to character, native and separately configured Flame limits. Station upgrades and earned tiers remain available.
- `requireFlame` controls both station and equipment Flame checks. `allowMagicChests` applies to all three bench operations. Native Blacksmith crafting uses the game’s own stock rules.
- `stationCost`, `rarityMetal`, `rarityEssence`, `reforgeMetal` and `reforgeRunes` use 0.10–10.00 in 0.01 increments. The UI displays 10–1000%. Each station ingredient, rarity ingredient or single destination level rounds up independently. Zero-cost purchases are disabled.
- `tiers` contains ten ordered entries. Names must be unique and are shown at the bench. The native item names are fixed. Caps must increase to 50. Flame requirements rise or stay equal, from 1 to 10. Tier I materials match the fixed Blacksmith recipe. Subsequent recipes support 1–8 distinct stack materials.
- `bands` contains up to ten consecutive ranges covering levels 1–50. `metal` and `essence` are game names. `bars` and `runes` are per gained base level. `rarity` contains the four transition prices in ascending order. Each base quantity is 1–10,000, subject to the 100,000 combined limit per material. Copy whole arrays when customizing them.
- The host validates identifiers against its item catalog. Use the exact names below. Invalid schedules retain the previous working values, or built-in defaults on first load. Settings changes expire old reviews.

## Interrupted upgrades

Kiln accepts a single multi-inventory charge. Installing a new prop is a separate synchronous world edit. A protected station records an order before submission and marks it paid after receiving an exact receipt. An interrupted installation with a paid marker can be confirmed again without another charge. Keep the original station in place until installation completes.

An interrupted process between charging stock and recording the receipt can leave an unresolved order. The bench blocks further charging. Administrators can inspect loaded orders with `/lootforge orders`. Match the full order ID, payment ticket and log timestamps against the saved inventory. After verifying the debit, use `/lootforge resolve <order> paid` to resume or `/lootforge resolve <order> declined` only after confirming the payment was refused. Leave ambiguous cases locked pending review. These commands require admin permission. The station uses Kiln's world-bound entity attachments for outstanding orders, so restore the matching Kiln world data with the game save.

## Verified materials

Server data build 1326332. All 29 names resolved to plain stacks. The game spells the Celestium identifier with an extra h.

| Display name | Game identifier | Item ID | Stack |
| --- | --- | --- | ---: |
| Stone | `Build_TerrainMaterial_T1_Stone` | `0x25a43c2f` | 1000 |
| Metal Scraps | `Material_T1_Metal_Scraps` | `0x07e67b5b` | 250 |
| Charcoal | `Material_T1_Charcoal` | `0x162cb6d2` | 250 |
| Shroud Spores | `Material_T1_Fog_Essence01_ShroudSpores` | `0x98946174` | 250 |
| Metal Sheets | `Material_T1_Metal_Sheets` | `0xfe9ff6a2` | 250 |
| Shroud Liquid | `Material_T1_MushroomDrop_ShroudLiquid` | `0x334c64a4` | 250 |
| Shroud Core | `Material_T1_Fog_Core01_ShroudCore` | `0x5b1c6f3a` | 250 |
| Copper Bars | `Material_T2_Copper_Bar` | `0x0a2c835d` | 250 |
| Amber | `Material_T2_Amber` | `0x6f0139e1` | 250 |
| Bronze Bars | `Material_T3_Bronze_Bar` | `0x26442eb9` | 250 |
| Fossilized Bone | `Material_T3_Fossilized_Bone` | `0xb8841be2` | 250 |
| Iron Bars | `Material_T4_Iron_Bar` | `0x097be3ae` | 250 |
| Sulfur | `Material_T4_Sulfur` | `0xa811bd6e` | 250 |
| Lapislazuli | `Material_T4_Lapislazuli` | `0xb57ce1c6` | 250 |
| Steel Bars | `Material_T5_Steel_Bar` | `0xbc1d395a` | 250 |
| Obsidian | `Material_T5_Obsidian` | `0xc944e0e9` | 250 |
| Silver Bars | `Material_T5_Silver_Bar` | `0xa3b498fe` | 250 |
| Gold Bars | `Material_T6_Gold_Bar` | `0x1eaacb52` | 250 |
| Aquamarine | `Material_T6_Aquamarine` | `0x57fa3bcd` | 250 |
| Celestium Bars | `Material_T7_Celesthium_Bar` | `0xac78b933` | 250 |
| Moonstone | `Material_T7_Moonstone` | `0xd19987d6` | 250 |
| Archaic Essence I | `Material_T1_Fognest_Ressource` | `0x6a40e93a` | 500 |
| Archaic Essence II | `Material_T2_Fognest_Ressource` | `0x4ee19490` | 500 |
| Archaic Essence III | `Material_T3_Fognest_Ressource` | `0xea2beb3f` | 500 |
| Archaic Essence IV | `Material_T4_Fognest_Ressource` | `0xd4480073` | 500 |
| Archaic Essence V | `Material_T5_Fognest_Ressource` | `0xe5256405` | 500 |
| Archaic Essence VI | `Material_T6_Fognest_Ressource` | `0x18e4eb33` | 500 |
| Archaic Essence VII | `Material_T7_Fognest_Ressource` | `0x7f4ab528` | 500 |
| Runes | `Material_T1_Token_WeaponUpgrade_Rune01` | `0x41a792dc` | 5000 |

## Craftsmen and gemstones

The enhancement tab follows the vanilla workshop categories and survivor unlocks. It uses the current level for each next slot and the host's perk cost factor. Legendary items can require Legendary Runes from the fourth unlock onward under default settings. Existing rarity, reforging and station schedules remain independently configurable.

## Progressive Gem Forge

By default rescue the Alchemist and reach Reinforced II and Mother Flame Strength 2. Tier I stays locked. A local altar’s building radius has no effect. The effective limit is the lower of station and world capacity, further restricted by the gem’s own maximum. A Tier X or XI station at Flame 6 allows level 30. Character level continues to limit equipment independently.

| Tier | Default gem capacity | Essence for that level range |
| --- | ---: | --- |
| I | Locked | — |
| II | 10 | I for 1–10 |
| III | 15 | II for 11–15 |
| IV | 20 | III for 16–20 |
| V | 25 | IV for 21–25 |
| VI | 30 | IV for 26–30 |
| VII | 35 | V for 31–35 |
| VIII | 40 | V for 36–40 |
| IX | 45 | VI for 41–45 |
| X and XI | 50 | VII for 46–50 |

Insertion and recycling use the actual gem level. Upgrades use the destination level for region and limits and the current level for native pricing. Reforged selects the lowest standard native cap covering that band (10, 15, 20, 30, 35, 45, 50). The 36–40 range uses the 40-cap mountain variant with the ordinary price modifier. Each grade follows that region’s material. A higher station can still perform low-level work at the same price. Extract remains free after access unlocks, even above the cap. The game’s original forges remain usable.

## Permanent fusion

At Tier X, Flame 10, Loraine Crim and the game’s actual Placeable Gem Forge recipe requirement are mandatory. Carry the genuine forge and at least one piece of enhanceable gear to authorize payment. The gear stays with you. The forge is consumed once. Supporting materials can use authorized Magic Chests. A chest containing a second Placeable Gem Forge is excluded from the entire fusion payment. Fusion costs are exact and independent of the station multiplier. The source Tier X is replaced in place. An already fused station retains its benefits after the source forge is spent.

## Settings and rounding

All keys live under `crucible`. Earlier ten-tier and equipment schedules keep their original meaning.

| Keys | Defaults and effect |
| --- | --- |
| `gemForging`, `gemMinimumTier`, `requireAlchemist` | true, 2 (range 2–10), true |
| `gemProgression`, `requireFlame` | Both true. The first controls the station cap. The second controls the world cap and the initial Flame requirement. The minimum station and permanent fusion gates are separate. |
| `allowMagicChests` | true. Eligible merged-base stock and loose gems follow permissions. |
| `allowFusion` | true. Controls new purchases. Existing XI stations and paid-order recovery remain available. |
| `fusionBars`, `fusionEssence`, `fusionCores` | 5, 25, 3. Positive counts up to 250, 500 and 250 respectively. |
| `enhanceDiscount`, `rarityDiscount`, `reforgeDiscount` | 20, 15, 20 percent, each 0–90 |
| `gemDiscount` | 25 percent. Valid choices are 0, 10, 20, 25, 30 and 40. |
| `freeInsertion` | true at XI. Keep a backpack slot free for Kiln’s native free action. |

At XI the configured ordinary multipliers and per-step rules run first. Combine each material and round its discounted total to the nearest whole unit, halves upward, minimum one for each positive cost. Both Rune types, reforge metals and Runes, and both rarity ingredients qualify. Native gem upgrades use one price modifier before native rounding. The regional premium modifier and XI savings never stack. Standard recycling receives no bonus. If a customized salvage setting would produce a net profit the bench refuses that upgrade. No proximity bonuses apply.

## Using the Gem Forge

For upgrades choose **Next**, **Affordable**, **Max**, or adjust the target with minus and plus. **Affordable** stops at the first step you cannot pay. **Max** shows the permitted target and full bill even when you are short of Essence. The destination level selects the region, and the current level determines the price rounded for each step. Essence V uses a cap of 35 for destinations 31–35 and 40 for destinations 36–40. Open **By region** or **Details** for the breakdown.

A standard level 15 to 22 upgrade costs 680 Archaic Essence III and 260 Archaic Essence IV. The host checks the entire quote and runs consecutive native purchases. If materials, the gem, the visit or permissions change, the sequence stops and lists confirmed payments. Completed steps stay with the gem. If the last receipt is uncertain, check the gem and materials before another order.

**Inventory only** hides chest gems from the selection lists. Your socketed gems and authorized Magic Chest materials remain available. The effect card displays the selected gem’s description. Exact level-dependent effect values are shown only if available from the native description. Verified English summaries cover the stock gems when the tooltip’s values are unresolved.

**Recycle Gem** destroys the selected gem and displays the expected Essence grade and return. Socketed recycling preserves the carrier. The game’s recycling rate and region determine the result at every tier, including Ascendant. If the rate is unavailable, recycling and gem upgrades wait for the host to verify the return and rule out profitable cycles.

## Personal Gear Bench settings

Under **Insert → Settings → Embervale Reforged**, **Purchase Confirmations** covers equipment enhancements, rarity upgrades, level reforging, each of the four Gem Forge actions, and Crucible upgrades. Only gem extraction defaults to immediate action. Enable all, disable optional reviews, or restore defaults. Ascendant fusion always requires review. Recycling always displays a destructive action warning.

The confirmations, Inventory only and Gear Bench scale are stored in the local embervale-reforged-client.json. Host pricing and permissions still apply. Existing client files need no edits.

### Gem statistics and purchase readiness

The Gem Forge shows the native statistic rows that can be resolved from the current gem definition and game balance. Upgrades compare the current and target level. Green highlights a verified beneficial change. Hover over a gem or use Details to inspect its effect. Upgrade Details also shows the regional Essence totals. Back dismisses the open details or confirmation first.

The bench shows the current action while processing and **Refreshing** while checking the result. It re-enables purchasing when the host has a fresh quote. A delayed reply triggers a read-only result check. Review the item and materials after an uncertain result before purchasing again.

The confirmation settings are organized by Equipment, Gem Forge and Crucible. Existing choices carry over automatically.
