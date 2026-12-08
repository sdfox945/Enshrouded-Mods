# Testing Glider & Updraft

Build and check the ZIP using the [build instructions](../README.md#build-and-package). Run server checks in a disposable installation with game data that matches its build. Keep the lab's runtime, writable indexes, loader state, configs, saves, and logs private. Install the packaged mod into that lab's `kiln/mods` folder.

## Server checks

1. Start with the [default example](../config/glider-updraft-server.example.json) or let Kiln generate a fresh config. Confirm the load in `kiln.log` and verify the default values with `/glide status`.
2. As an admin, change a single setting and confirm the running value and the saved config agree. For example, `/glide set updraft.manaCost 0.8` updates the existing ability cost so a normal 100-mana activation costs 80 mana. Reset the setting and verify the default is restored.
3. With a compatible Kiln client, open **Kiln menu → Server → Glider & Updraft**. Check that a player without `/glide` permission has no settings entry. As an admin, save a decimal, toggle a boolean, and try an out-of-range value. Check that the invalid value does not persist.
4. Have two admins open the same setting. After one saves a different value, the second editor should show the newer value and require another save.
5. Hot-reload the mod and confirm the window, commands, and configured values return. Restart the disposable server and confirm it reads the same config file.

## Joined-client flight checks

- With Sprint Boost and Upward Steering off, compare takeoff and diving at the default drag with a small increase to Vertical Drag.
- Change Updraft lift or mana cost, then activate Updraft again and check the resulting motion or mana use.
- With Sprint Boost enabled and a positive delay, open the glider while holding Sprint. Check that there is a short delay before boost applies. Close and reopen the glider to verify that the delay starts again.
- Test the menu's appearance and controls in a joined game, including with another player connected.

The dedicated-server lab used simulated clients to verify editor operations and permissions. The joined-client flight and visual checks are manual.
