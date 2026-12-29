# Mining yields

## Configure the host

Open **Mining** in either settings editor. Each group uses a whole multiplier from 1× to 10×, defaulting to 1×. Apply saves the requested values in the existing `embervale-loot-multipliers-server.json` under `mining`. Missing mining settings default to 1×. Restart the dedicated server process or quit and restart the game when hosting solo or co-op. Switching worlds in the same process does not apply mining edits.

In ServerUi, **Effective Yields** opens a group selector and **Refresh yields** fetches the host’s observations. In the enhanced editor, select a group from Mining to compare its stock rate, saved and draft factor, and active observation. The projection follows draft edits using the stock rate. The active column shows the exchange rate observed in the host catalog and the ratio relative to stock. A missing observation is marked unavailable. Matching stock projections can occur at more than one saved multiplier. Other registry edits may also change a reported rate.

## Calculation and placement safety

Kiln’s server-only `terrainMaterials.blocksPerLoot` is an integer conversion rate. For an underlying rate `R` and requested factor `M`, ELM sets `ceil(R / M)`, with a minimum of one. The effective base factor is `R / adjustedRate`. Copper starts at 8 cells per item. Its 1×, 2×, 3×, 4×, 5×, 8× and 10× choices produce rates of 8, 4, 3, 2, 2, 1 and 1 respectively. The corresponding base boosts are 1×, 2×, about 2.67×, 4×, 4×, 8× and 8×. Salt plateaus at 3×. A rate of one cannot be increased. The game still accumulates partial terrain and owns bonuses, yield timing and delivery, so a specific strike or inventory count may differ from the projection. [Kiln terrain registry](https://github.com/Kiln-Team/kiln/blob/v0.2.0-dev.33.40/docs/kiln/modding/registries/terrainMaterials.md)

At GameStart, ELM reads the active profile’s host config and writes only a changed rate for an exact cell and loot identity. Kiln composes the startup registry, including its cached plan keyed by config and other inputs. ELM does not reapply mining during WorldLoad or ordinary config refresh, and performs no mining grants or pickup adjustments. Other mods editing the same field can affect the underlying or composed rate. Tool behavior and the separate construction registry keep their own definitions.

The conversion applies to every voxel of a selected identity. If a player can place that identity for fewer resources than boosted removal returns, repeating that placement and removal can create resources. ELM has no placement-provenance filter at this registry stage. Each allowlisted vanilla cell passed a static check for no stock placement item. This excludes the separate stock placeable variants of stone and soil, and placeable limestone, sandstone and granite cells. Unknown cells, including cell 102, stay out. Decorative blocks, private node drops, ground pickups, gathering, woodcutting and mods’ custom materials also stay out. The safety check covers the stock game data; mods or future game versions that add a route to place an allowlisted identity need compatibility validation. Baking a deposit into an ordinary building mesh and breaking that mesh is outside this registry.

## Material coverage

Verified against Enshrouded build **1326332**. The terrain efficiency resource `15506ca1-f0b2-8a43-a087-75a7c83d5596` established the cell and base conversion, joined by identity to the Kiln stock voxel/item catalog for loot and placement. Cell `N` maps to `game:terrain_` plus eight hexadecimal digits. Every included cell belongs to one group and has a stock rate above one. The maximum for each row at the supported settings is `R / ceil(R / 10)`. Each included cell needs the same initial gameplay checks of native throughput and recovery. [Authoritative allowlist](../src/MiningCatalog.cs)

| Group or material | Cell | Stock cells per item | Stock loot item |
| --- | ---: | ---: | --- |
| **Terrain Materials** | | | |
| Springlands Dirt | 15 | 16 | Build_TerrainMaterial_T1_Dirt_Grassland |
| Rubble | 23 | 8 | Build_TerrainMaterial_T1_Rubble |
| Kindlewastes Rubble | 36 | 8 | Build_TerrainMaterial_T4_Desert_Rubble |
| Springlands Dirt | 37 | 40 | Build_TerrainMaterial_T1_Dirt_Grassland |
| Rubble | 43 | 8 | Build_TerrainMaterial_T1_Rubble |
| Cinder's Cradle Rubble | 44 | 8 | Build_TerrainMaterial_T7_AncientLand_Rubble |
| Rubble | 61 | 8 | Build_TerrainMaterial_T1_Rubble |
| Granite Rubble Road Block | 62 | 16 | Build_TerrainMaterial_T5_Road_Granite_Rubble |
| Springlands Dirt | 73 | 40 | Build_TerrainMaterial_T1_Dirt_Grassland |
| Veilwater Basin Rubble | 92 | 8 | Build_TerrainMaterial_T6_Wetlands_Rubble |
| **Stone and Quarry** | | | |
| Stone | 3 | 16 | Build_TerrainMaterial_T1_Stone |
| Stone | 4 | 8 | Build_TerrainMaterial_T1_Stone |
| Red Marble Fragment | 60 | 16 | Material_T1_Red_Marble_Fragment |
| **Metal Ores** | | | |
| Copper Ore | 26 | 8 | Material_T2_Ore_Copper |
| Tin Ore | 27 | 10 | Material_T3_Ore_Tin |
| Iron Ore | 29 | 12 | Material_T4_Ore_Iron |
| Silver Ore | 63 | 10 | Material_T5_Silver_Ore |
| Gold Ore | 89 | 10 | Material_T6_Gold_Ore |
| Celestium Ore | 115 | 10 | Material_T7_Celesthium_Ore |
| **Common Minerals** | | | |
| Coal | 6 | 8 | Material_T5_Coal |
| Salt | 17 | 3 | Material_T1_Salt |
| Flintstone | 19 | 6 | Material_T1_Stone_Flint |
| Sulfur | 30 | 12 | Material_T4_Sulfur |
| **Gemstones** | | | |
| Obsidian | 7 | 10 | Material_T5_Obsidian |
| Amethyst | 24 | 10 | Material_T5_Amethyst |
| Lapislazuli | 31 | 20 | Material_T4_Lapislazuli |
| Aquamarine | 96 | 15 | Material_T6_Aquamarine |
| Diamond | 113 | 10 | Material_T7_Diamond |
| **Crafting Deposits** | | | |
| Mycelium | 14 | 16 | Material_T1_FogTerrain_Mycelium |
| Amber | 18 | 20 | Material_T2_Amber |
| Lump of Clay | 25 | 6 | Material_T2_Clay |
| Active Mycelium | 33 | 16 | Material_T1_FogTerrain_ActiveMycelium |
| Fossilized Bone | 38 | 16 | Material_T3_Fossilized_Bone |
| Mycelium | 65 | 16 | Material_T1_FogTerrain_Mycelium |
| Acidic Mycelium | 71 | 16 | Material_T3_FogTerrain_AcidicShroud |
| Mycelium | 72 | 16 | Material_T1_FogTerrain_Mycelium |
| Shroud Sand | 76 | 16 | Material_T4_FogTerrain_ShroudSand |
| Shroud Slime | 94 | 16 | Material_T6_FogTerrain_ShroudSlime |
| Mother-Of-Pearl | 97 | 10 | Material_T6_MotherOfPearl |
| **Archaic Essence** | | | |
| Archaic Essence I | 68 | 5 | Material_T1_Fognest_Ressource |
| Archaic Essence II | 82 | 5 | Material_T2_Fognest_Ressource |
| Archaic Essence III | 83 | 5 | Material_T3_Fognest_Ressource |
| Archaic Essence IV | 84 | 5 | Material_T4_Fognest_Ressource |
| Archaic Essence V | 85 | 5 | Material_T5_Fognest_Ressource |
| Archaic Essence VI | 98 | 5 | Material_T6_Fognest_Ressource |
| Archaic Essence VII | 116 | 5 | Material_T7_Fognest_Ressource |

## Mining presets

| Preset | Terrain | Stone | Metals | Minerals | Gems | Crafting | Essence |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Vanilla | 1 | 1 | 1 | 1 | 1 | 1 | 1 |
| ELM Defaults | 1 | 1 | 1 | 1 | 1 | 1 | 1 |
| Vanilla Plus | 1 | 1 | 2 | 2 | 1 | 1 | 1 |
| Balanced | 1 | 2 | 2 | 2 | 2 | 2 | 1 |
| Farmer | 1 | 1 | 1 | 1 | 1 | 1 | 1 |
| Adventurer | 1 | 1 | 1 | 1 | 1 | 1 | 1 |
| Builder | 3 | 5 | 3 | 3 | 1 | 3 | 1 |
| Abundance | 3 | 5 | 5 | 5 | 5 | 5 | 3 |

These factors are provisional. **Mining Only** loads only these seven values, retaining unrelated draft edits and saved settings.

## Vein Mining

Vein Mining reads the Kiln voxel material catalog when it samples a target and retains the material rate in the accepted strike’s aim snapshot. Its original swing goes through native terrain mining. Its powered chain checks the original strike and then plans additional terrain writes. The dry run floors planned fill divided by `255 × exchangeRate`. The actual grant floors verified committed fill by that same denominator; for example, 8 equivalent full copper cells at an observed rate of 3 produce two extra items, and 9 produce three. It uses all-or-nothing delivery after verifying writes, and restores the cut when the chain is canceled or delivery fails under its existing rules. Vein Mining’s excavation-only mode issues no chain reward. [Target and rate lookup](../../vein-mining/src/VeinMining/VeinMiningMod.cs#L529) · [Capacity and verified payout](../../vein-mining/src/VeinMining/VeinMiningMod.cs#L712)

If the live Kiln voxel catalog reflects the new rate, both routes use the adjustment once. Whether that catalog observes GameStart edits on the official runtime remains a gameplay check. If it retains the stock rate, vein chains continue using the stock rate while native strikes use the edited rate. Confirm with plain and chained copper at 1× and 3×, including partial fill and a nearly full inventory. No mod dependency is needed for the shared-data path. If native and catalog values diverge, the preferred fix is official Kiln readback of the composed exchange rate. A future optional, versioned exchange-rate service should be considered only if direct readback remains unavailable and both projects agree. Avoid another payout multiplier in either mod.

The requested native post-modifier gathering API remains open and would allow exact source-aware adjustment plus cases outside voxel terrain. [Kiln #496](https://github.com/Kiln-Team/kiln/issues/496)
