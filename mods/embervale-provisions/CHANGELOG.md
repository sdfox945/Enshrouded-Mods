# Embervale Provisions changelog

## 1.0.0

Initial public release for matching Kiln clients and hosts.

- Carry up to 24 stacks of food and drink in a craftable Provisions Bag.
- Move a stack or a single item between your backpack and bag.
- Eat or drink from the Provisions wheel with a mouse, keyboard or controller.
- Apply favorites, repeat the last complete meal or pick a named loadout from the Meals wheel.
- Save, rename and update meals with a physical keyboard or on-screen keys.
- Adjust controls, prompts, size and opacity. Hosts can allow or disable confirmed buff replacement.

Requires Kiln 0.2.0-dev.33.33 or later. Existing 0.2.0-dev.1 storage, equipment, meal records and settings carry forward. See the [travel precautions](README.md#travel-and-recovery) before moving a character between worlds.

## Earlier development builds

The notes below describe behavior and open issues at the time of each build.

## 0.2.0-dev.1

Private engineering candidate. Requires matching v7 peers.

- Reads the reserve once for slot mapping. Background reads can return a small receipt when all displayed state is unchanged.
- Revalidates selected meal contents, favorites and replacement targets. Preserves unreadable meal records and previous complete meals on interruption.
- Keeps the selected meal visible when ordering changes across pages. Reuses wheel geometry and labels while preserving the existing controls.
- Migrates valid retired flat preference keys with a backup. Reduces routine logging and removes obsolete staged command paths.
- Preserves the existing bag and storage format. Kiln #436 remains a framework limitation for cross-world travel.

## 0.1.0-dev.4

Private mitigation for unavailable storage. Shows a protected status panel and preserves backpack access. Rechecks an existing view after a holder restoration. Requires matching view channel v6 on both peers. No storage conversion or pairing bypass. The underlying cross-world mismatch remains under investigation.

## 0.1.0-dev.3

Aligns the native meal editor with the dialog, adds a QWERTY keyboard with a measured cursor, separates key hints from buttons and shows additional ingredients and availability. Uses a smooth favorite star. Keeps quantity controls available at large scales. Storage, server authority and the existing M1.6 settings are unchanged.

## 0.1.0-dev.2

Adds quick eating and drinking, three wheel modes, direct favorites and meals, compact replacement, physical name entry, quick transfers, pane-level dragging and per-screen settings. Preserves M1.5 reserve and character keys. Committed actions survive panel closure. Inventory changes no longer route to another screen. Requires matching dev.2 peers on Kiln dev.33.26 or compatible newer. Private gameplay qualification pending.

## 0.1.0-dev.1

First private build under the permanent ID. Adds the eight-sector wheel, two inventory grids, 24-slot character storage, bag and empty-slot artwork, single and partial transfers, native consumption, guided replacement, favorites, meal loadouts and repeat. Revalidates the selected stack when the player acts. Excludes action-bar pages from staging and checks both inventories after each move.

The experimental M1 releases used another ID. Recovery requires the matching private reader. Food Buff Duration has its own version history.
