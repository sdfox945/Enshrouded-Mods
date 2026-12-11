# Changelog

These entries track the development packages. Public release dates are recorded when available.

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
