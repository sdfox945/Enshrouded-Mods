# Glider & Updraft Tweaks settings guide

Use **Kiln menu → Server → Glider & Updraft Tweaks**, the host's `glider-updraft-server.json`, or an admin `/glide` command. See [configuration and commands](../README.md#configure-and-tune). These settings apply to the world being hosted. Test on the same glider, from the same ledge, and repeat each test with the same inputs.

## A small improvement to familiar gliding

1. Leave **Sprint Boost**, **Upward Steering**, and **Unlimited glide stamina** off. Keep **Sink** at `1.00`.
2. For a gentler descent, try **Vertical Drag** at `1.10` under **All gliders**. If you still want more time in the air, try **Sink** at `0.95` as a separate test. Restore the first change if you want to compare their effects directly. Keep both changes small.
3. For stronger Updraft, try **Vertical Lift** at `1.20` with duration and mana cost at `1.00`. Try **Mana Cost** at `0.80` separately if you want a cheaper cast.

These examples are starting points. Flight distance depends on both forward speed and time aloft. Vertical Drag resists existing vertical movement, including a descent or a climb. Lowering Sink reduces the gravity applied during the glide. Forward Drag can help preserve forward speed. Change one of those at a time to see which effect you prefer.

## All gliders and per-tier settings

`glider` applies to all four vanilla gliders. `tier1` through `tier4` apply on top for the selected tier, from the basic glider to the Ghost Glider. The effective multiplier is **shared × tier**. A shared `1.20` and a tier value of `1.10` give that tier `1.32×`. An unset change at `1.00` is neutral. Every row below uses a multiplier, with `1.00` as the default.

| Setting | JSON key | Range | What it changes |
| --- | --- | --- | --- |
| Acceleration | `acceleration` | 0.25–3 | How quickly the normal glide gains forward speed. Higher values can increase travel speed. |
| Forward Drag | `forwardDrag` | 0.5–3 | Resistance along the forward direction. Lower it to lose less forward speed. Increase it if normal gliding feels too fast. |
| Sideways Drag | `sidewaysDrag` | 0.5–3 | Resistance to sideways motion. Higher values reduce lateral drift during turns. |
| Vertical Drag | `verticalDrag` | 0.5–3 | Resistance to vertical motion. Higher values generally soften descent and may also damp a climb. The opening jolt and boosted path depend on other settings too. |
| Turn Speed | `turnSpeed` | 0.25–3 | Left/right heading response, or yaw. |
| Pitch Speed | `pitchSpeed` | 0.25–3 | Nose-up and nose-down response in the normal glide. |
| Bank Speed | `bankSpeed` | 0.25–3 | How quickly the glider rolls into a bank. |

## Updraft

These multipliers affect the **learned Updraft skill** on its next activation. All three default to `1.00`. Enshrouded's world settings control the separate Updraft charge timer.

| Setting | JSON key | Range | What it changes |
| --- | --- | --- | --- |
| Vertical Lift | `updraft.lift` | 0–4 | Strength of the upward push. `1.20` increases each existing impulse by 20%. |
| Push Duration | `updraft.duration` | 0.25–3 | How long each Updraft push lasts. `1.20` makes each push 20% longer. |
| Mana Cost | `updraft.manaCost` | 0–4 | Mana per activation, rounded to whole mana. `0.50` turns a 100-mana cost into 50. `0` makes it free. |

## Flight assists

These settings are optional and apply on top of the normal glider tuning. The server's Kiln rules can limit the speed or steering angle or block steering. The player's Kiln runtime needs the corresponding glide capabilities.

| Setting | JSON key under `assists` | Default | Range | What it changes |
| --- | --- | --- | --- | --- |
| Unlimited Glide Stamina | `unlimitedGliding` | Off | On/Off | Removes stamina drain during a glide. Gravity still applies. |
| Sink | `sink` | 1 | 0–1 | Gravity during a glide. `0.95` applies 95% of normal glide gravity. `0` removes it. Low values can produce very long glides. |
| Upward Steering | `upwardSteering` | Off | On/Off | The back input raises the glider's nose. Releasing pitch input holds the angle. Normal glider thrust can sustain a climb. |
| Climb Angle | `climbAngle` | 60° | 0–85° | Maximum pitch above level with Upward Steering enabled. |
| Sprint Boost | `sprintBoost` | Off | On/Off | Enables Kiln's alternate boost path or adds speed along the nose when Upward Steering is active. |
| Boost Delay | `boostDelaySeconds` | 0.60 s | 0–3 s | Wait after each glider opening, including when Sprint was held before jumping. `0` enables the boost rule immediately. |
| Boost Thrust | `boostThrust` | 15 m/s² | 0–50 m/s² | Acceleration added while holding Sprint. Lower it if boost feels too fast or sustains a climb too easily. |
| Boost Speed | `boostSpeed` | 35 m/s | 5–60 m/s | Speed that Sprint thrust can add up to. A dive can carry more speed, and server limits can lower this cap. |
| Boost Climb Rate | `boostClimb` | 15 m/s | 0–30 m/s | Upward speed limit in plane-style boost. `0` prevents climbing in that flight path. |
| Boost Coast | `boostCoast` | 8 m/s² | 0–30 m/s² | Deceleration of excess speed after releasing Sprint. Positive values can keep the alternate path engaged. With Upward Steering off, `0` returns to the game's own glide behavior while Sprint is released. |
| Boost Lift | `boostLift` | 0 m/s² | 0–15 m/s² | Extra upward acceleration in plane-style boost. Upward Steering ignores this setting. |

### Why boost can feel different

- **Boost off, Upward Steering off.** Normal glider controls and pose, with any handling, Sink, or stamina changes you chose.
- **Boost on, Upward Steering off.** Kiln can use a plane-style path. On the checked Kiln builds using movement input, forward (**W**) dives and back (**S**) climbs. The path can be shallower than the character's visible dive angle, so you can still travel forward while pointed down. A climb uses speed and a dive can regain it. To try this without added propulsion, use Boost Thrust `0` and Boost Lift `0`, and leave Sink near `1`. With Coast `0`, hold Sprint to use the boost path and release it to return to the normal glide.
- **Upward Steering on.** Pitch follows the glider's nose and stays where you leave it. You can keep climbing as game thrust allows. Sprint Boost can accelerate along that heading. Lower Climb Angle to limit pitch, or turn off Upward Steering to remove this sustained-climb mode.

### When flight feels wrong

- **I drop as soon as I open the glider.** Compare with Sprint Boost off first. If you keep boost enabled, try a positive Boost Delay such as `0.60` seconds and Boost Coast `0`. The delay gives the normal glide a head start. It can still be too short for a low ledge or a fast fall.
- **I keep moving forward when I try to dive.** Release Sprint and set Boost Coast to `0` to return to normal glide behavior while Sprint is released. Leave Sprint Boost off if you prefer the normal dive throughout.
- **I can climb for too long or float indefinitely.** Turn off Upward Steering and Sprint Boost, restore Sink to `1`, and keep Updraft Lift and Duration near their defaults. Reintroduce one assist at a time.
- **I get little or no height with Sprint.** With Upward Steering off, steer the boost path up using the back input and check that Boost Climb Rate is above zero. A steep climb can use up your speed. Gain speed in a dive, then try a shallower climb.

See [Kiln's glide-rule documentation](https://frostdev.io/kiln/wiki/player-rules) for framework controls and server limits.
