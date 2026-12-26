# Embervale HUD · Player value review

The first two identifiers are containers. The next 44 are separately selectable readings. Saved IDs and ordering are stable. “Source” is also the condition for availability. Missing facts stay absent. Outcomes below describe the new presentation unless a limitation is specified. Old profile layouts stay editable.

| # / ID | dev.13 behavior | Native counterpart | Benefit and defect | Decision | Source | Result |
|---|---|---|---|---|---|---|
|1 · `embervale-hud.dev.resources`|Player Resources · Three stacked meters|Player bars|Read values together, free the recipe banner|Combine|Client vitals|Single portrait frame with textured fills|
|2 · `embervale-hud.dev.character`|Character Information · Tall progression card|Character sheet|See advancement without opening menus, remove empty space|Combine|Player attributes|Attached level, points and XP with detachable alternatives|
|3 · `embervale-hud.health`|Health · Current and max|HP strip|Read injury quickly, oversized card|Redesign|PlayerStates|Crimson priority bar|
|4 · `embervale-hud.stamina`|Stamina · Current and max|Stamina ring|Manage sprints, ring has no scale|Redesign|PlayerStates|Emerald meter|
|5 · `embervale-hud.mana`|Mana · Current and max|Mana line|See casting reserve, often unused|Redesign|PlayerStates|Optional sapphire meter|
|6 · `embervale-hud.xp`|Experience · XP fraction|Action bar XP|Read progress, absent on some joined clients|Combine|Attribute pair or host Progression|Thin track only for known bounds|
|7 · `embervale-hud.level`|Character level · Level number|Character|Long-lived reference, wasteful header|Combine|Level attribute|Medallion|
|8 · `embervale-hud.points`|Skill points · Unspent points|Skills|Know when to spend, blank when restricted|Combine|Own progression permission|Positive badge only|
|9 · `embervale-hud.regen`|Regeneration · Per five seconds|Stats sheet|See regeneration, noisy at rest|Offer as optional|Attributes|Compact text|
|10 · `embervale-hud.progress`|Progress alerts · XP or level delta|Level message|Transient awareness, avoid repeats|Make contextual|Measured progression|Short event|
|11 · `embervale-hud.held`|Held weapon or tool · Selected name and wear|Hotbar|Exact durability, logs mislabeled|Replace|Equipment and own wear permission|Selected item with conditional wear|
|12 · `embervale-hud.ranged`|Ranged weapon · Bow and wear|Equipment tooltip|See ranged wear on melee set|Offer as optional|Own equipment|Compact item|
|13 · `embervale-hud.shield`|Equipped shield · Shield and wear|Equipment tooltip|Notice impending break|Offer as optional|Own equipment|Compact item|
|14 · `embervale-hud.head`|Head armor · Helmet wear|Equipment tooltip|Check armor without menus|Offer as optional|Own equipment|Named item|
|15 · `embervale-hud.coat`|Chest armor · Chest wear|Equipment tooltip|Check armor without menus|Offer as optional|Own equipment|Named item|
|16 · `embervale-hud.arms`|Arm armor · Arms wear|Equipment tooltip|Check armor without menus|Offer as optional|Own equipment|Named item|
|17 · `embervale-hud.legs`|Leg armor · Leg wear|Equipment tooltip|Check armor without menus|Offer as optional|Own equipment|Named item|
|18 · `embervale-hud.feet`|Foot armor · Boot wear|Equipment tooltip|Check armor without menus|Offer as optional|Own equipment|Named item|
|19 · `embervale-hud.arrows`|Selected arrows · Arrow inventory|Ammo selector|Avoid opening inventory|Retain|Own selected stacks|Arrow count|
|20 · `embervale-hud.spell`|Selected spell · Spell inventory|Spell selector|Distinguish items from casts|Retain|Own selected stacks|Held quantity|
|21 · `embervale-hud.pack`|Backpack · Used and free cells|Backpack grid|Plan return trips without opening inventory, repeated heading|Redesign|Complete generic slots|Capacity emblem and warning|
|22 · `embervale-hud.received`|Last receipt · Last pickup only|Native loot log|Missed simultaneous drops and totals|Replace|Own receipt permission|Bounded stacked and accumulated gains|
|23 · `embervale-hud.food`|Food effects · Meal string|Food symbols|See time, count double-labels hunger|Redesign|Own effects|Individual icons|
|24 · `embervale-hud.rested`|Rested · Rested duration|Rest status|Decide when to return home|Redesign|Own effects|Timed campfire|
|25 · `embervale-hud.buffs`|Active buffs · Positive rows|Status icons|Compare expiry, fast road refresh|Redesign|Own effects|Sorted illustrated row|
|26 · `embervale-hud.debuffs`|Debuffs · Negative rows|Status icons|Distinguish threats quickly|Redesign|Own effects|Distinct harmful rim|
|27 · `embervale-hud.shroud`|Shroud timer · Shroud clock|Native clock|Independent positioning, risks duplicate|Make contextual|Exposure|Conditional meter|
|28 · `embervale-hud.oxygen`|Oxygen · Breath clock|Underwater gauge|Read seconds|Make contextual|Oxygen attributes|Conditional meter|
|29 · `embervale-hud.climate`|Conditions · Cold and wet|Environmental indicators|Plan shelter, units uncertain|Make contextual|Reported attributes|Only actual conditions|
|30 · `embervale-hud.flight`|Gliding · Flight stamina|Glider ring|See reserve|Make contextual|Glide state|Conditional gauge|
|31 · `embervale-hud.shelter`|Shelter · Comfort|Rest overlay|See shelter conditions|Make contextual|Player snapshot|Compact status|
|32 · `embervale-hud.environment`|Water depth · Water depth|Water context|Gauge depth without permanent footprint|Make contextual|Water probe|Metres only where reported|
|33 · `embervale-hud.target`|Combat target · Target summary|Enemy banner|See threat and status, duplicated header|Redesign|Classic selection and access|Compact focused frame|
|34 · `embervale-hud.boss`|Boss health · Boss summary|Boss strip|Readable encounter health, native conflict|Redesign|Authorized boss classification|Upper center ornament|
|35 · `embervale-hud.nearby`|Nearby • non-hostile · Visible non-hostiles|Overhead badges|Compare visible health, no party evidence|Offer as optional|Access and visible rows|Non-hostile stack|
|36 · `embervale-hud.opponents`|Visible opponents · Opponent summary|PvP names|Recognize eligible opponents, privacy|Offer as optional|PvP permissions|Restricted stack|
|37 · `embervale-hud.hit`|Hit feedback · Recent hit|Combat numbers|Read last event without permanent counters|Make contextual|Authorized event|Transient feedback|
|38 · `embervale-hud.totals`|Combat statistics · Session totals|No direct total|Useful for testing, distracting in play|Offer as optional|Authorized events|Off in recommended layouts|
|39 · `embervale-hud.storage`|Open storage · Occupancy over menus|Chest screen|Recall full chest without blocking transfers|Replace|Last authorized open|Aim at last viewed object, occupied cells only|
|40 · `embervale-hud.station`|Open production · Cycle over controls|Factory screen|Check time after closing, native duplication|Replace|ClientStations.Open|Selected recipe and estimated cycle, no remote inventory|
|41 · `embervale-hud.surface`|Surface material · Surface name|Mining prompt|Identify exposed material|Make contextual|Crosshair and material|Short range only|
|42 · `embervale-hud.crop`|Crop stage · Crop stage|Plant appearance|Plan harvest, no reliable growth ETA|Make contextual|Authorized focus|Stage and confirmed harvestability|
|43 · `embervale-hud.animal`|Farm animal · Animal flags|Animal prompt|Review hunger at a glance|Make contextual|Authorized focus|Young, hungry and pet flags|
|44 · `embervale-hud.survivor`|Survivor · NPC name|Interaction|Identify a known survivor|Make contextual|Authorized focus|Unlocked roster entry|
|45 · `embervale-hud.harvest`|Harvest target · Resource class|Harvest prompt|See class before collecting|Make contextual|Visible harvestable|No imagined yields|
|46 · `embervale-hud.taming`|Taming steps · Taming steps|Animal interaction|See confirmed progress|Make contextual|Wildlife and focus permission|Actual steps only|

## Other surfaces and boundaries

Retain Classic’s dot, lock, original health/stun, overhead, PvP restrictions, affinity symbols and legend as a compatibility route. Keep map, weather, time, quests, hints, tutorials and navigation with the game or independent Minimap. Defer a persistent remote station directory, automatic completion, unobserved chest reads, unidentified props and party rosters. No proof of ongoing per-object access after a transfer closes. A selected recipe can change while the previous one is still processing. The last local observation is consequently limited to one object, a fresh same-session reticle hit within six metres and 90 seconds. Distance loss, disconnect, a new viewed object or profile replacement discard it. Estimated expiry asks for a check. No network packet or scan was added for recall. See the final implementation report for qualifications and unsupported extensions.
