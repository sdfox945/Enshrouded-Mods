# Configuration

Open **Embervale Reforged** in Kiln’s **Server** tab for host or admin changes on a dedicated server. In a solo or hosted world, the host uses the local Embervale Reforged settings page. Joining players cannot override the host's rules.

| Scope | File in the Kiln configuration directory | Controls |
| --- | --- | --- |
| Server or local host | embervale-reforged-server.json | The crucible object holds stage and Flame gates, Magic Chest access, rarity and reforge prices, tier recipes, Gem Forge progression, fusion requirements and Ascendant discounts. |
| Individual client | embervale-reforged-client.json | Gear Bench scale, Inventory only, and review preferences for each purchase action. |

The host generates a default file when needed. Start with the [server example](../config/embervale-reforged-server.example.json) or keep your existing file. Missing fields take their defaults. Invalid changes keep the last usable settings, or defaults on an invalid first load. The host validates the material names against its item catalog. Valid host edits refresh existing purchase quotes. Enhancement rates also use the world's native perk cost factor.

The [client example](../config/embervale-reforged-client.example.json) shows the standard scale. Gear Bench scale runs from 75% to 150%. Client preferences are personal and persist between sessions. Confirmations default to on for every operation except gem extraction. Optional confirmations can be disabled, which lets a deliberate press spend materials immediately. Ascendant fusion always requires review, and recycling always displays a destructive action warning.

See [configuration defaults, recipes and pricing](PROGRESSION.md).
