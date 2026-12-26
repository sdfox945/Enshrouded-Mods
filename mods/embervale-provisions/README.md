# Embervale Provisions

**1.0.0 · Kelaren · Enshrouded for Windows · `embervale-provisions`**

Keep up to 24 stacks of eligible food and drink in a character reserve. Grab a drink from the wheel, apply your favorites or repeat the last meal you finished. You can keep a separate set of meals for each world.

> **Before changing worlds** — Back up your character, world and associated Kiln data together. A final storage update can miss the departing player. Avoid transferring food immediately before leaving. If you see a pairing warning, stop moving items and preserve both copies. See [Travel and recovery](#travel-and-recovery).

## Install

Use [official Kiln](https://github.com/frostdev-ops/kiln/releases) **0.2.0-dev.33.33** or later compatible with your game. Prefer [dev.33.35](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.33.35) or a compatible successor on both ends for the newer return-visit handling. The mod targets API 0.2.78. No additional equipment manager, custom Kiln build or companion mod is required. [Food Buff Duration](https://www.nexusmods.com/enshrouded/mods/517) is an independent mod. Either works on its own.

1. Close the game and stop the server before installing. Save matching backups, including settings.
2. Choose `embervale-provisions-1.0.0.kiln` or extract that single file from `embervale-provisions-1.0.0.zip`. Keep the inner package intact. Install only one copy.
3. **Solo or hosting** — In Kiln Launcher, use **Play → Add mods**, select the package and enable it in your active profile. The host needs one copy. Every **joining player** does the same in their own profile.
4. **Dedicated** — Install the same package on the server through **Servers → your server → Mods** or place the intact `.kiln` in the server's `kiln/mods`. A profileless manual client uses the game's `kiln/mods`. Start the server first, then launch each game with Kiln.
5. Check that Embervale Provisions appears once at 1.0.0. The manifest requires the mod on clients. Vanilla and Kiln-only guests are unsupported. Use matching packages even when two builds share a protocol. The host validates all moves, effects and saved meal changes.

## Pack a bag

Craft **Provisions Bag** by hand with **2 Resin** and **1 Metal Scraps**, then equip it under **Accessories**. Open **Ctrl+F8**. The left pane shows eligible backpack provisions. Drag to the other pane to auto-place, **Shift+click** for a stack or **Ctrl+click** for one. Right-click opens actions, including marking a favorite. Move hotbar items into the backpack before depositing.

The reserve belongs to the character. Unequipping the bag blocks new deposits. You can still withdraw and use paired stock. Another bag opens the same reserve. The reserve uses Kiln's keep-on-death policy. A full backpack can prevent withdrawals or bag consumption. Leave room for one provision in an ordinary backpack slot. If use is interrupted, check there before retrying.

## Use the wheels

- Hold **Ctrl+F7**, point at a food or drink and release. Release in the center or press **Esc** to cancel. Choose a click or toggle mode in settings if you prefer to select separately.
- **Tab** switches between provisions and meals. Choose **Apply Favorites**, **Repeat Last** or a named meal. **Page Up / Page Down** changes pages. Each meal wheel page holds six saved meals.
- **R** on a provision requests a replacement where allowed. Review the target and confirm **Replace** deliberately. **The old timer can be lost even if the new item fails.** Turning off ordinary review preserves this confirmation. Batch use never removes a buff for you.
- Open **Manage Meals** or **Favorites & Meals** from the bag. Star up to eight items and use **Save Favorites As**. Type a name or use the on-screen keyboard. Press **Enter** to save or **Esc** to cancel. With a controller, Y opens the keyboard from the name field and X saves from that field. Use up to 32 characters. Some symbols take two spaces. Names must be nonblank and exclude control characters and `#`.
- Store up to 48 loadouts. Select one to eat, rename, update from the current favorites or delete it. Updating replaces its saved ingredients. Removing a star leaves saved meals intact.
- The meal book belongs to this character **in this world**. It stores references to food. Missing items stay listed so you can restock. Meals run in order and may be partial. Already active or missing items can be skipped. Uncertain use can stop a meal. Only a fully confirmed meal replaces **Repeat Last Meal**.

### Controls

Under **Kiln → Keys**, rebind the wheel or bag and assign a controller button to open them. **Meal wheel**, **Apply favorites**, **Repeat last meal** and **Manage favorites and meals** start unassigned.

| Action | Keyboard or mouse | Controller |
| --- | --- | --- |
| Aim or navigate | Pointer or arrows | Left stick on the wheel, D-pad to navigate |
| Select in click or toggle mode | Click or Enter | A |
| Back or cancel | Esc | B |
| Switch wheels or cycle focus | Tab | Y |
| Open bag from wheel or quick transfer in bag | Bag button or Shift+click | X |
| Browse pages or adjust amount | Page Up / Page Down or amount controls | LB / RB |
| Request replacement on wheel | R | Right stick click |
| On-screen keyboard | Select keys or use the text field | D-pad and A, X erases, Y inserts a space, LB changes case |

## Settings

Open **Kiln → Mods → Embervale Provisions → Config** for local preferences. Use **Keys** for bindings. The solo player or local host controls the server rule in the host profile. A dedicated server operator can use **Kiln Launcher → Servers → your server → Configs** offline. The mod registers standard Kiln settings and supplies no separate remote admin panel. Changing a joining client's files cannot override host policy.

Kiln creates settings on first use. Use the active profile's `config` folder or `kiln/config` for a profileless game or dedicated server. Kiln watches files for edits and validates values. For offline changes close the relevant instance, edit its generated file, restart and reopen the wheel. See [Kiln config](https://github.com/frostdev-ops/kiln/blob/v0.2.0-dev.33.35/docs/kiln/config.md).

| `embervale-provisions-client.json` | Default | Accepted values |
| --- | --- | --- |
| `layout.globalScale` | 100 | 75–125% |
| `layout.wheelScale` / `inventoryScale` / `mealsScale` / `dialogScale` | 80 / 85 / 85 / 75 | 50–150% each |
| `readability.textScale` | 100 | 85–130% |
| `readability.tooltipScale` / `notificationScale` | 100 / 100 | 75–125% |
| `appearance.wheelOpacity` / `inventoryOpacity` | 70 / 95 | 35–100% / 65–100% |
| `interaction.activation` | HoldAndRelease | HoldAndRelease, HoldAndClick, ToggleAndSelect |
| `interaction.reviewBeforeUse` / `consumptionNotifications` | false / true | true or false |
| `interaction.prompts` | Automatic | Automatic, Keyboard, Controller |
| `interaction.analogThreshold` | 46 | 30–85% stick travel |

In `embervale-provisions-server.json`, `allowGuidedReplacement` defaults to `true`. Set it to `false` on the host to disable deliberate buff replacement for everyone.

## Travel and recovery

- A pairing warning means the framework could not verify the inventory and character storage together. Treat the contents as unavailable. **Refresh** rereads the current state and cannot force a match. Avoid further world switches or recovery writes. Preserve both histories and ask the server operator to check the last successful pairing.
- [Kiln #436](https://github.com/frostdev-ops/kiln/issues/436) was closed after successful travel tests. [Kiln #456](https://github.com/frostdev-ops/kiln/issues/456) covers a different risk. The departing client can miss the last save. Even with the newer return handling, a last-second withdrawal followed by a world switch can leave inconsistent quantities. Play in one world per character if you need to avoid that risk.
- When reporting a problem, include versions, mode, action, relevant settings and sanitized log lines. Remove player IDs, server details and personal paths.

## Upgrade, rollback and removal

For `0.2.0-dev.1`, replace the package on all peers with the game and server stopped. Keep the same profile, character, world, Kiln data and configuration. The item IDs, `reserve`, `provisions-bag`, `meals-v1` and network v7 are unchanged. Existing review preferences survive. Recognized earlier flat preferences migrate with a local `.before-m2.bak` copy. The experimental M1 reader is unnecessary for this upgrade.

For rollback, stop all instances, preserve the current data separately, select the previous package everywhere and use the corresponding matched backup if data recovery is needed. Restoring older saves can discard newer progress. A package change alone cannot reconcile divergent saves.

Before removal, withdraw the entire reserve on each character, unequip the bag and remove custom bags from inventories and storage while the mod is present. Check the result, save normally and back up again. Stop all instances, disable or remove the package everywhere and restart. Leave Kiln data intact. Removing the mod hides its gear and meal records.

## Compatibility evidence

The 1.0.0 package passed isolated Windows dedicated startup and fixtures on stock dev.33.33 and dev.33.35, with API 0.2.78 and 0.2.79 respectively, using the Enshrouded 1.0.2.3 lab target (server 27094742, data 1317040). Client, host and server logic also ran in TestKit. The preceding gameplay build received extended dedicated multiplayer use and solo travel checks. Recent Windows sessions used client 27410447 and server 27410843. Exact 1.0.0 joined play, remote hosted co-op guests, other platforms and uninterrupted cross-world transfers remain unverified.

## Build and check

From a checkout of the full collection, use PowerShell 7 and the .NET 10 SDK on Windows. Run from this directory.

```powershell
./build.ps1
```

The script verifies SHA-256 for the two pinned [official Kiln SDK and API packages](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.33.33), runs the managed checks and builds both archives in `artifacts/package`. For an offline build use `./build.ps1 -Feed <folder>` containing those two .nupkg files. Use `-Output` for a separate artifacts directory or `-Dotnet` for a specific SDK executable. Build timestamps can change archive hashes. No game files, private SDK, launcher installation or cooking step are needed.

[Changelog](CHANGELOG.md) · [MIT software license](../../LICENSE) · [Artwork and attribution](ARTWORK.md)

Kelaren directed the implementation and gameplay testing. OpenAI Codex generated substantial code and UI and helped prepare the documentation. ChatGPT image generation produced the two bag illustrations and promotional artwork. Thanks to the Kiln team and Keen Games. Enshrouded belongs to Keen Games GmbH. This unofficial community mod has no affiliation with or endorsement from Keen Games.
