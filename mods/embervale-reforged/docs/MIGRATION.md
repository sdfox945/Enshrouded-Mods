# Updating, recovery and removal

## Update an existing Reforged world

Back up the Enshrouded world and associated Kiln world data together. Also back up the characters and config files. Keep the matching previous package. Update the managed mod on the host and all clients together. Keep native companion 0.4.0 if it is already installed. Same-generation updates preserve the saved item and station IDs, settings keys and pending orders.

A package from before Ascendant support cannot resolve Tier XI items or placements. To return to such a build after fusion, restore a matching pre-fusion backup of the world, Kiln data, characters and settings.

## Move from combined Loot Overhaul

Test the switch on a copy of the world. Reconcile any outstanding station debits with the original combined mod before switching. Its pending orders belong to its own Kiln data scope. Disable the combined package before enabling Embervale Reforged. It preserves the original Crucible IDs used by existing items and placed stations. Some IDs retain the original namespace for this reason.

Use the Reforged host file and review the server settings before loading the migrated world. Use the [Reforged server example](../config/embervale-reforged-server.example.json) as a template for any custom Crucible prices. Embervale Loot Multipliers is optional and keeps a separate configuration.

## Recover an interrupted upgrade

The host charges materials before replacing the station. A confirmed paid order can finish installation without charging again. If the outcome is uncertain, leave the station and its save data in place. An admin can use **/lootforge orders** to locate the pending order and correlate it with the payment ticket and inventory evidence.

Use **/lootforge resolve &lt;order&gt; paid** only after confirming the debit and confirming that a replacement station does not already exist. Use **/lootforge resolve &lt;order&gt; declined** only after confirming the payment was refused. If the result remains unclear, keep the order locked and preserve the backups and log. A failed replacement or a crash does not automatically refund a confirmed payment.

## Remove safely

1. Back up the world, Kiln data, characters and settings as a matched set.
2. While the mod is active, resolve all pending station orders. Dismantle placed Crucibles and clear their item copies from player inventory and containers before removing the mod.
3. Test removal on a copy of the save. Stop the game or server and remove both components from the host and clients. Keep the previous package available for recovery.

A world loaded without the mod cannot reliably resolve its custom stations or items. Removal does not provide an automatic conversion or refund. If a save or item comes back with missing content, restore the matching backups and packages together.
