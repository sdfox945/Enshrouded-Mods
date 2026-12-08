# Nexus release checklist

- Build the Release ZIP using the pinned Kiln MDK. Check the manifest version and confirm the archive contains one Vein Mining mod.
- Verify the same ZIP in a private test profile for solo play, player-hosted co-op, and dedicated multiplayer. Check Hold and Toggle, mode selection, an actual strike, and a supported excavation target.
- Verify the split-package upgrade retains server settings, the saved keybinding, and the client preferences.
- Record the game and Kiln builds actually tested. The existing 0.6.0 checks cover dedicated-server loading and simulated client input.
- Review the description, file description, and changelog against the tested package before posting.
