# Changelog

These entries track the development packages. Public release dates are recorded when available.

## 1.3.4

- Fixed the Back labels in Kiln Server settings on fonts that lack the arrow glyph. Verified navigation and host steering in co-op, and confirmed that Kiln enabled steering for a guest after the hook handshake.

## 1.3.3 (development)

- Targeted Kiln dev.33.33 (Mod API 0.2.78) for the current game and its joined-world fixes.
- Added the admin command `/glide diagnose <player>` to compare the host's steering request, Kiln's rule snapshot and the player's connection. The result also goes into the host log.

## 1.3.2

- Click a server setting to edit it and use the Back arrows to return to its section or the section list. The existing glider and Updraft tuning settings carry forward.
- Added an optional local zoom toggle for standard and assisted gliding, with the same keybind ID so assigned keys carry forward. Kiln Launcher can offer to add the package to your client profile when you install it on a server.

## 1.2.0

- Added the admin settings window under **Kiln menu → Server → Glider & Updraft Tweaks**.
- Added editors for shared glider settings, individual tiers, Updraft, and flight assists, with validation and per-setting resets.
- The window uses the existing `/glide` permission and config file. If another admin changes a setting while it is open, the editor shows the latest value before accepting another save.

## 1.1.0

- Added a per-glide Sprint Boost delay, defaulting to 0.6 seconds. Set it to 0 for immediate boost.
- Added the delay to the server config and `/glide` editor. Each glider opening starts its own timer.

## 1.0.0

- Added shared and per-tier tuning for vanilla glider acceleration, drag, turn speed, pitch response, and banking.
- Added controls for Updraft lift, push duration, and mana cost.
- Added optional Kiln flight assists, a dedicated-server config, and admin commands for live changes.
