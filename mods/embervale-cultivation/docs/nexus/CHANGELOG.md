# Embervale Cultivation 0.4.3

## Added

- Set one growth speed for all planted crops and saplings in a world, including seedlings planted one at a time. Choose 0.25× to 20× from **Kiln → Server → Embervale Cultivation**. Enter 0 to use that world's usual rate. Each world saves its own override.
- Use the Airborne Architect Spark as the origin for grid checks. The preview adds 5 m of horizontal leeway and checks height separately. The game still validates each planting action.

## Improved

- Show spots that are clearly too far away when the seedling's placement reach is available.
- Check the result of a planting batch and make one extra pass over empty, reachable, suitable spots when the server can verify them.

## Fixed

- Corrected the growth settings field ID so the Kiln Server window opens and the save action can read the value.

## Important Notes

- Changes to growth speed apply when the game schedules a new growth stage. A stage already on a timer keeps its scheduled time.
- The author tested 0.4.3 in solo, player-hosted co-op and on a dedicated server. Update the host or dedicated server and clients that use the grid together.
