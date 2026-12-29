# Embervale Lanterns 1.0.0 user guide

## Install and update
Install the same embervale-lanterns-1.0.0.kiln on the dedicated server and every player's Kiln profile. Stop each participant before replacing its mod. Import through Kiln Launcher, or place one package in kiln/mods. Extract the install ZIP first. Keep one copy of the mod, including folder copies, to avoid shadowing. First client launch cooks the models from that player's installed game.

The release target is official Kiln dev.33.42, Mod API 0.2.82. The package uses API 0.2.63 and protocol 15. See the compatibility matrix for the actual minimum-runtime checks. Integrated Equipment Manager is optional. In solo and hosted play the host performs the server role. Its applicable settings are in Kiln → Server.

## Equipment and controls
The official Character slot is the default. Equip through the Lantern cell on the Character equipment tab. Backpack mode remains available as a server option. Drag a lantern into the Lantern cell in Backpack, or click the empty cell to choose the highest tier in your bag. Click an occupied cell to return it to a free bag slot. Alt+L opens the alternate Backpack window. Character mode uses Kiln's official extra equipment slot and a ghosted empty icon. The server selects this mode. Empty affected slots on every relevant character before an intentional provider change and restart all participants. The two providers keep separate ownership contracts.

Tap L to toggle illumination. Hold L for about half a second to deploy or recall. Recall works anywhere in the same world. Shift+L opens the fitting editor and seven quick sections. The keybindings can be changed in Kiln. Controller bindings can be assigned there where the framework accepts them. There is no promised default controller chord for this mod.

## Position and local settings
Automatic fitting and outfit memory default on. The mounting button contacts the garment while two links accommodate the housing. Shift+L provides live preview, Apply, Cancel, reset, forgetting this outfit and confirmed character-wide clearing. Individual lamp corrections override a shared outfit correction. Changing armor during editing discards the stale draft. Appearance overrides affect fitting across outfits. Automatic uses equipped/vanity gear and available Kiln visibility information. Visible or Hidden overrides are indicated.

The player sections are Lantern Position & Outfit Adjustments, Personal Preferences, Warmth Dome & Particles and Lantern Visual Effects. Server gameplay and lighting follow them, then Advanced Diagnostics. The native form still appends some action rows below its fields. Use Shift+L for direct access.

Dome opacity defaults to 10% and particle density to 100%. Density choices run from Off to 200%. Quality, distance, animation, perimeter and other-player visibility are local visual preferences. They do not change the server's warmth radius or rewards. Fitting and Wayfarer diagnostics default off.

## Crafting and all eight lanterns
Return a deployed lantern and move it into the backpack before crafting an upgrade. The upgrade consumes its predecessor. Every Tier IV branch requires one Frosted Globe. Craft another Globe for another specialty. Recipe discovery remains subject to the game's progression. Lanterns appear under Lanterns at the corresponding station.

| Lantern | Crafting | Default light radius |
| --- | --- | --- |
| Scrap Belt Lantern, Tier I | Hand crafting, 3 Metal Scraps and 2 Resin | 5 m |
| Copper Storm, Tier II | Workbench, Scrap Lantern, 3 Copper Bars and 2 Resin | 8 m |
| Frosted Globe, Tier III | Alchemist, Copper Lantern, 4 Iron Bars, 2 Glass and 1 Ectoplasm Gem | 11 m |
| Camp, Tier IV | Carpenter, Frosted Globe, 4 Bronze Bars, 2 Linen and 2 Resin | 12 m worn, 14 m deployed |
| Shroud, Tier IV | Alchemist, Frosted Globe, 3 Shroud Sacks, 4 Shroud Liquid and 1 Shroud Core | 9 m |
| Guardian, Tier IV | Blacksmith, Frosted Globe, 5 Iron Bars, 2 Bronze Bars and 4 Nails | 10 m |
| Wayfarer, Tier IV | Hunter, Frosted Globe, 3 Leather, 2 Glass and 2 Linen | 15 m |
| Arcanist, Tier IV | Alchemist, Frosted Globe, 3 Lapislazuli, 2 Glass and 2 Ectoplasm Gems | 11 m |

Scrap has muted amber sparks, Copper has rising warm embers and Frosted Globe has ivory motes. Camp uses golden embers, Shroud uses spectral cyan, Guardian uses protective amber, Wayfarer uses champagne light and Arcanist uses violet/blue orbiting particles. The Arcanist retains levitation and a rotating crystal. A deployed model is 1.5 times its worn size.

| Tier IV specialty | Owner passive while equipped or deployed | Default orb |
| --- | --- | --- |
| Camp | +5 stamina regeneration | Endurance, 25% of maximum, every 30 s |
| Shroud | +30 s maximum Shroud time | Up to 20 s Shroud time in ordinary Shroud, every 30 s |
| Guardian | +3 percentage points physical resistance | Vitality, 25% of maximum, every 60 s |
| Wayfarer | 10% sprint stamina efficiency | Endurance, 15% of maximum, every 20 s |
| Arcanist | +1 mana regeneration | Arcane, 25% of maximum, every 30 s |

The server can configure bonuses. Check its current values before comparing results. Owner passives and deployed orb generation do not require illumination. Frost resistance requires a lit deployment.

## Warmth, projection and orbs
A dome marks the configured frost-resistance radius. It does not block attacks, guarantee freezing immunity or restore native campfire body heat. Overlapping sources normally use the strongest bonus. The server can enable stacking up to 10 resistance points. Source radii and colors are independent of local visual preferences.

Wayfarer uses three point lights with progressive obstruction checks and a maximum 12 m forward projection. Captured deployment direction controls the projection. Corridors, ceilings, stairs and blocked terrain can shorten it. Re-deploy after changing terrain or direction. A visible beam accompanies the light approximation.

Walk through an orb to collect it. Collection is single-use, clamps to the resource maximum and refuses a full bar. Nearby players can collect when sharing is enabled. Shroud Time restoration refuses deadly Shroud and other unsafe conditions. The interval starts after collection. Automatic recall defaults to beyond 50 m, with Leave deployed as the personal opt-out. An existing orb persists 30 s after automatic recall. Manual recall removes it immediately.

A registration warning means some passives or deployed frost resistance are unavailable. Check Gameplay in the Kiln Server menu for counts and the native reason, then preserve the startup log. Restart at a convenient time and verify the next native registry result. Lighting, crafting, equipment, deployment and recall remain available when their services are available independently.

An application warning identifies a player's suspended bonus after supported recovery failed. Rejoining starts a new eligible player session. Check the bonus and server log before treating recovery as complete. The original mod keeps one bounded retry, then suspends that player's affected bonus.

If storage is still loading or unpaired, keep the character, settings and existing item records. Reconnect to the original server and inspect Kiln's pairing, parked and quarantined records. Avoid creating replacements, clearing storage or switching providers. If access remains blocked, keep logs and backups for a deliberate recovery review. A full bag requires a free backpack cell before unequipping.

## Common questions
Do I need the mod on both sides? Yes, matching packages and Kiln are required.
Can I change my own dome appearance? Yes, in local controls.
Can I use the official Character slot? Yes. It is enabled by default for fresh settings. Empty all affected lantern slots and restart everyone before deliberately switching an existing Backpack installation.
Does the Equipment Manager have to be installed? It is optional.
Why is my Wayfarer projection short? Use the diagnostics to identify obstruction, clearance and source count.
Why does a bonus look unavailable after a successful definition lookup? Native registration and actual attribute application are checked separately.
Does this release prove every outfit or every server combination? Use the qualification matrix and retained playtest scope.

## Compatibility
Dedicated multiplayer and solo are qualified on the accepted baseline. Player-hosted co-op and rendered administrator warnings have no separate live qualification. Exact 12 m telemetry remains optional. Historical allocation risk is monitored, and successful recovery must be verified.

## Build
Use .NET 10 and the pinned Kiln SDK dev.33.42 with verified local packages. Build in isolated outputs, run KilnPack and inspect the generated .kiln and ZIP. Models cook from the installed game. Numeric fitting profiles are generated from local game data; no proprietary geometry is redistributed.

## Credits and license
Embervale Lanterns by Kelaren. Software is MIT licensed, Copyright (c) 2026 sdfox945. Retain original art terms and credits. Thanks to Keen Games and Kiln. AI assisted development and procedural artwork.

For a clean removal, recall and unequip, then dispose of mod lantern items from character inventories and world storage before removing their definitions. If you choose to keep records for reinstalling later, preserve backups and expect missing-content or parked records. Removing the package does not convert its items to vanilla items.


## Initial release and optional integrations
Embervale Lanterns starts with independent default settings. It requires official Kiln on every participant. Equipment Manager, Quivers & Tomes and other collection mods are optional. Preserve configuration before future updates. Dedicated multiplayer and solo are accepted on the legacy functional baseline; hosted co-op has no separate live qualification. The renamed package is validated independently through offline and isolated engine tests.
