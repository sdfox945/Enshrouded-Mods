# Glider & Updraft Tweaks 1.3.4

## Fixed

- Server settings now use plain Back labels, so the button no longer displays a question mark in fonts that lack the arrow glyph.

## Improved

- Added the admin command `/glide diagnose <player>` to show the host's steering request, Kiln's rule snapshot, and the selected player's connection status. The report also appears in the host log.

## Compatibility

- Requires Kiln dev.33.33 or newer and Mod API 0.2.78.
- Tested in Windows player-hosted co-op on Kiln dev.33.35. The 1.3.4 test confirmed that Back renders and navigates correctly, the host can use Upward Steering, and Kiln enables steering for a joined guest after the guest confirms its hook. Both players were observed steering in the preceding 1.3.3 test with the same flight code.
