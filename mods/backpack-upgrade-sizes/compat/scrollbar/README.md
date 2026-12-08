# Native Backpack scrollbar prototype

This separate client runtime prototype supports Windows Steam Enshrouded client build 27093864 (game data 1317040), with Kiln dev.32.25. It scrolls the native Backpack grid while keeping both action bars visible and allows the native inventory model to expose every configured cell. The default Kiln dedicated server runtime and matching capacity mod remain the server setup.

## Build locally

1. Check out [Kiln commit 4b32177](https://github.com/frostdev-ops/kiln/tree/4b3217720fc62a3e5907b076a4e098fb0d6c60f9) in a separate directory.
2. Run `git apply --check` and then `git apply` on `backpack-scroll-dev.32.25.patch` in that checkout. The patch already adds the signature fragment. The standalone JSON is the identical fragment used by the packer.
3. Set the separate checkout's `VERSION` to `0.2.0-dev.32.25`. Use Kiln's Windows native build with MSVC and Ninja to build the `kiln-ui` target.
4. Run the packer from this mod directory with Python 3 and the [official dev.32.25 Windows bundle](https://github.com/frostdev-ops/kiln/releases/tag/v0.2.0-dev.32.25).

   ```text
   python scripts/pack-scroll-runtime.py <official-runtime.zip> <built-kiln-ui.dll> dist
   ```

5. Verify the output with `kilnctl bundle verify`, then import it from the client's **Runtime** page with the game closed. Keep the capacity mod and its config. Restore stock dev.32.25 through the same page to roll it back.

At +128, the tested Windows client rendered 152 Backpack grid cells in a dedicated-server session. The player navigated the grid with a controller and mouse, kept both action bars in view, and moved a 17-log stack to the action bar and back. The dedicated server confirmed its final row and kept the 22-log total. The earlier dev.32.23 test also captured server inventory at each step.

Prototype upstream request [Kiln issue #206](https://github.com/frostdev-ops/kiln/issues/206). The patch modifies Kiln source. Its original attribution and license are reproduced in [KILN-LICENSE.txt](KILN-LICENSE.txt).
