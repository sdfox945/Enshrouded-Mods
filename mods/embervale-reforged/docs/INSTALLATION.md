# Installing Embervale Reforged

Use Windows x64 and [Kiln](https://frostdev.io/kiln/wiki/install). The public support baseline is Kiln **0.2.0-dev.33.41 or later** on a compatible Enshrouded build. Companion **Ember Crucible Reforging 0.4.0** is included in the main ZIP. The managed archive alone is for updating an installation that already has the correct companion.

| Playing environment | Where to install the managed mod and native companion |
| --- | --- |
| Solo | The player's Windows game installation |
| Hosted co-op | The host and every joining client |
| Dedicated server | The server and every joining client |

Close each game or stop the intended server before replacing files. Use [Kiln’s import instructions](https://frostdev.io/kiln/wiki/install#mods-as-one-kiln-file) for the managed archive. For manual installation, merge the ZIP’s kiln folder into the corresponding game or server root. Preserve these paths relative to that root.

- kiln/mods/embervale-reforged-1.0.2.kiln
- kiln/native/ember-crucible-native/ember-crucible-native.dll
- kiln/native/ember-crucible-native/native.json

Keep the accompanying native LICENSE alongside the binary. Enable the managed mod in the intended Kiln profile. If you used a folder-based managed install, set it aside before switching to the archive because Kiln gives the folder precedence. Keep one matching managed copy and one companion in each location. Start the host or server and clients after all peers are updated.

The server or local host controls progression, materials, access and item changes. A matching client supplies the interface and custom presentation. Companion-dependent paid actions can be unavailable when the companion is missing. A client that lacks the managed mod cannot satisfy the server's required mod check.

To update from 1.0.0 or 1.0.1, replace the managed archive on the host or dedicated server and every playing client. Keep native companion 0.4.0 if it is already installed.

See [configuration](CONFIGURATION.md) and [updating, recovery and safe removal](MIGRATION.md).
