# Enemy Weakness HUD 0.2.5

## Added

- Show health as a percentage, current and maximum health, or both. The overhead HUD and crosshair panel have separate health text settings.
- Enable Keep Panel on Locked Target and Show Panel Health Bar to use the crosshair panel as a combat nameplate. Both options start off.
- One server setting, Allow Passive Wildlife Inspection, shows aimed-at passive wildlife in both displays. Use Show Overhead HUD Outside Combat for its overhead readout while aiming outside combat.

## Changed

- Client and server settings are grouped and have clearer names and descriptions. Existing preferences migrate, and the original settings files are backed up.
- Set the crosshair panel scale and aim dot diameter separately. Overhead damage icons now have their own scale, and both overhead scales start at your saved overhead size.

## Compatibility

- Requires Kiln Mod API 0.2.49 or later on a supported Windows game build. Use the same version on the dedicated server and on clients that need the HUD.
- Passive wildlife was verified on both HUD displays in solo. The same gameplay code also passed a dedicated-server join on Kiln dev.32.36. Player-hosted co-op remains unverified.
