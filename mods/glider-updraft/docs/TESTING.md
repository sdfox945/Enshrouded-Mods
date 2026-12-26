# Testing Glider & Updraft Tweaks

Build and check the .kiln package using the [build instructions](../README.md#build-and-package). Run server checks in a disposable installation with game data that matches its build. Keep the lab's runtime, writable indexes, loader state, configs, saves, and logs private. Confirm the ZIP wrapper contains the same .kiln file. Install the intact package into the qualified test server's `kiln/mods` folder.

## Server checks

1. Start with the [default example](../config/glider-updraft-server.example.json) or let Kiln generate a fresh config. Confirm the load in `kiln.log` and verify the default values with `/glide status`.
2. As an admin, change a single setting and confirm the running value and the saved config agree. For example, `/glide set updraft.manaCost 0.8` updates the existing ability cost so a normal 100-mana activation costs 80 mana. Reset the setting and verify the default is restored.
3. With a compatible Kiln client, open **Kiln menu → Server → Glider & Updraft Tweaks**. Check that a player without `/glide` permission has no settings entry. As an admin, open a decimal and a boolean directly from their settings buttons. Save a decimal, toggle a boolean, and try an out-of-range value. Use **Back** to return from the editor to the same section and from the section to the section list. Check that Back discards an unsaved draft and that the section shows new values after saving. Check that the invalid value does not persist.
4. Have two admins open the same setting. After one saves a different value, the second editor should show the newer value and require another save.
5. Hot-reload the mod and confirm the window, commands, and configured values return. Restart the disposable server and confirm it reads the same config file.

## Glider zoom (1.3.2)

- Install the package on the test client and verify that an existing glider zoom binding carries forward. On a clean profile, bind **Toggle zoom while gliding** in Kiln Keys.
- In standard and assisted glides, toggle zoom on and off. Land while zoomed and check that the view resets. Check that the key does nothing outside a glide.
- On the dedicated server's **Mods** page in Kiln Launcher, add the 1.3.2 .kiln and check that the install dialog offers to add it to your client profile. Check that a Kiln guest without the package can still join under default mod-sync rules. Check solo and hosted play separately.

## Joined-client flight checks

- With Sprint Boost and Upward Steering off, compare takeoff and diving at the default drag with a small increase to Vertical Drag.
- Change Updraft lift or mana cost, then activate Updraft again and check the resulting motion or mana use.
- With Sprint Boost enabled and a positive delay, open the glider while holding Sprint. Check that there is a short delay before boost applies. Close and reopen the glider to verify that the delay starts again.
- Test the menu's appearance and controls in a joined game, including with another player connected.

The dedicated-server lab used simulated clients to verify editor operations and permissions. The joined-client flight and visual checks are manual.

## One-pass co-op steering check (1.3.3)

Use Kiln dev.33.33 on both PCs and install 1.3.4 in the test host profile. In the test world turn on Upward Steering with a positive Climb Angle and leave Sprint Boost off. Have both players open the same glider tier from the same ledge, hold keyboard S briefly, then release it. Compare whether each nose rises and holds.

From the host, run `/glide diagnose @s` and `/glide diagnose <guest name>`. Both results go to the host log. Compare the requested steering, Kiln's rule snapshot and the guest's rules channel. For a failure, check the host's `glider steering on` or `held back` line for that guest before requesting a client log. If both players can steer and the problem concerns the learned Updraft instead, compare one activation per player after each has the skill, charge and mana.

## Solo and player-hosted co-op

Use the approved client and the designated Local test character and world. Verify the package imports in Kiln Launcher and replaces the previous install while preserving the host's config. In solo, confirm the mod loads when the world opens, the config and registry values agree, the menu can save and restore a setting, and the setting persists when the world reopens. Repeat the flight checks above.

For player-hosted co-op, use an actual authorized guest with compatible Kiln. Check the host's controls and settings permissions, guest flight behavior and synchronization, and guest reconnect. Record dedicated, solo, and hosted-co-op results separately. Use the [shared testing standard](../../../docs/standards/TESTING_STANDARDS.md) for environment selection and leases.
