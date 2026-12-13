# SPDX-License-Identifier: MIT
"""Extract a local HAL4 floor cache from the game's one-metre baked terrain."""

import argparse
import functools
import struct
from collections import defaultdict
from pathlib import Path

from kfc.archive import Kfc
from kfc.mapmarkers import Offs, blob_array, blob_string
from kfc.refl import TypeDb
from kfc.util import fnv1a32
from kfc.voxeltile import decode_block, parse_column, parse_tile, uniform_fill
from kfc.voxelworld import load


# BigDungeon playable-area coordinates, in HAL4 Hall order. Reference:
# Greeneye0/hollow-halls-progression-enshrouded, src/halls.h (MIT).
# These are extraction bounds, not a copy of the floor or beacon data.
BOUNDS = (
    (0, 359, 134, 8767, 1410, 335, 9068),
    (1, 59, 115, 9003, 609, 315, 9604),
    (1, 26, 106, 8655, 326, 327, 9015),
    (1, 595, 156, 9078, 1165, 306, 9529),
    (2, 1418, 163, 9679, 1818, 463, 10080),
    (2, 36, 62, 9700, 437, 343, 10151),
    (2, 422, 62, 9753, 1423, 343, 10240),
    (3, 1224, 530, 7938, 1825, 881, 8839),
    (4, 466, 527, 8101, 1187, 778, 9352),
    (5, 359, 298, 9421, 1160, 448, 9771),
    (5, 1139, 249, 9226, 1440, 493, 9768),
    (5, 275, 412, 9473, 676, 613, 9973),
    (5, 1390, 47, 8939, 1961, 448, 9640),
)
WORLD_SIDE = 10240
CEILING_RANGE = 96


def contains(box, x, y, z):
    _, left, bottom, south, right, top, north = box
    return left <= x < right and bottom <= y < top and south <= z < north


@functools.lru_cache(maxsize=2048)
def occupied_block(blob):
    cells = decode_block(blob)
    masks = [0] * 64
    for i, voxel in enumerate(cells):
        if voxel >> 8 >= 64 and voxel & 255:
            masks[(i & 7) + (i >> 6) * 8] |= 1 << ((i >> 3) & 7)
    return cells, masks


def column_surfaces(data, low, high, visit):
    """Decode the height band once per 8x8 column and visit its sheltered floors."""
    column = parse_column(data)
    masks = [0] * 64
    uniform_mask = 0
    values = {}
    y = material = fill = 0
    for run in column.runs:
        if run[0] == "u":
            _, count, new_material, new_fill = run
            if new_material is not None:
                material = new_material
                fill = uniform_fill(material) if new_fill is None else new_fill
            first, end = max(low, y), min(high, y + count)
            if first < end and material and fill >= 64:
                uniform_mask |= ((1 << ((end - first) * 8)) - 1) << ((first - low) * 8)
                for block in range(first, end):
                    values[block] = material
        else:
            compressed = run[1]
            count = len(compressed)
            for block in range(max(low, y), min(high, y + count)):
                cells, occupancy = occupied_block(compressed[block - y])
                values[block] = cells
                shift = 8 * (block - low)
                for i, bits in enumerate(occupancy):
                    masks[i] |= bits << shift
        y += count
        if y >= high:
            break

    for i, partial in enumerate(masks):
        solid = partial | uniform_mask
        floors = solid & ~(solid >> 1) & ~(solid >> 2)
        while floors:
            bit = floors & -floors
            floors ^= bit
            index = bit.bit_length() - 1
            if not (solid >> (index + 2)) & ((1 << CEILING_RANGE) - 1):
                continue
            y = low * 8 + index
            value = values[y // 8]
            if not isinstance(value, int):
                value = value[(i >> 3) * 64 + (y & 7) * 8 + (i & 7)] & 255
            visit(i & 7, i >> 3, y + 1, 2 if value >= 128 else 1)


def make_floors(archive):
    world = load(archive)
    level = world.levels[5]
    if world.origin != (0, 0, 0) or world.size[0] != WORLD_SIDE or world.size[2] != WORLD_SIDE:
        raise ValueError("Unrecognized world bounds")
    sx, sz = level.tile_size
    tiles = defaultdict(list)
    for box in BOUNDS:
        _, x0, _, z0, x1, _, z1 = box
        for tz in range(z0 // sz, (z1 - 1) // sz + 1):
            for tx in range(x0 // sx, (x1 - 1) // sx + 1):
                tiles[tx, tz].append(box)

    floors = defaultdict(lambda: defaultdict(set))
    for (tx, tz), boxes in sorted(tiles.items(), key=lambda item: (item[0][1], item[0][0])):
        tile = parse_tile(archive.read_content(level.tiles[level.tile_index(tx, tz)].hash))
        if (tile.blocks_x, tile.blocks_z) != level.tile_blocks(tx, tz):
            raise ValueError("Unexpected terrain tile shape")
        for bx in range(tile.blocks_x):
            x = tx * sx + bx * 8
            for bz in range(tile.blocks_z):
                z = tz * sz + bz * 8
                active = [box for box in boxes if x < box[4] and x + 8 > box[1] and z < box[6] and z + 8 > box[3]]
                if not active:
                    continue
                low = max(0, (min(box[2] for box in active) - 2) // 8)
                high = (max(box[5] for box in active) + CEILING_RANGE + 8) // 8

                def visit(dx, dz, y, kind):
                    xx, zz = x + dx, z + dz
                    for box in active:
                        if contains(box, xx, y, zz):
                            floors[zz][y, kind, box[0]].add(xx)
                            break

                column_surfaces(tile.column(bx, bz), low, high, visit)
    return floors


def find_beacons(archive, executable):
    types = TypeDb.from_exe(executable, cache=False)
    offset = Offs(types)
    template = "keen::ecs::TemplateResource"
    name_at = offset(template, "name")
    template_ids = {
        key[0] for key in archive.resources_of_type(fnv1a32(template))
        if blob_string(archive.read(key), name_at) == "Prop_OpenWorld_SavePoint"
    }
    scene_keys = archive.resources_of_type(fnv1a32("keen::SceneResource"))
    chunk_count = offset("keen::SceneResource", "entityChunkCount")
    scenes = []
    for key in scene_keys:
        width, height = struct.unpack_from("<II", archive.read(key), chunk_count)
        scenes.append((width * height, key.guid))
    count, world = max(scenes)

    entry = "keen::SceneEntityChunkSpawnEntry"
    chunk_type = "keen::SceneEntityChunkResource"
    stride = types.get(entry)["size"]
    transform = offset(entry, "transform")
    axes = [(transform + offset("keen::SceneEntityTransform", "position" + axis + "0"),
             transform + offset("keen::SceneEntityTransform", "position" + axis + "1")) for axis in "XYZ"]
    templates_at = offset(chunk_type, "templates")
    entities_at = offset(chunk_type, "entities")
    beacons = [set() for _ in range(6)]
    for key in archive.resources_of_type(fnv1a32(chunk_type)):
        if key.guid != world or key[2] > count:
            continue
        chunk = archive.read(key)
        start, length = blob_array(chunk, templates_at)
        matching = {i for i in range(length) if chunk[start + i * 16:start + i * 16 + 16] in template_ids}
        if not matching:
            continue
        start, length = blob_array(chunk, entities_at)
        for at in range(start, start + length * stride, stride):
            if struct.unpack_from("<H", chunk, at)[0] not in matching:
                continue
            point = tuple(struct.unpack_from("<H", chunk, at + whole)[0] +
                          struct.unpack_from("<H", chunk, at + fraction)[0] / 65536
                          for fraction, whole in axes)
            for box in BOUNDS:
                if contains(box, *point):
                    beacons[box[0]].add(point)
                    break
    return beacons


def write_layout(path, floors, beacons):
    if not floors:
        raise ValueError("No Hall floors found")
    z0, z1 = min(floors), max(floors)
    row_starts, runs, owners = [0], bytearray(), bytearray()
    found = set()
    for row in range(z0, z1 + 1):
        for (y, kind, hall), xs in sorted(floors.get(row, {}).items()):
            found.add(hall)
            xs = sorted(xs)
            first = last = xs[0]
            for x in xs[1:] + [WORLD_SIDE + 1]:
                if x != last + 1:
                    runs.extend(struct.pack("<HHH", first, last - first + 1, y | kind << 12))
                    owners.append(hall)
                    first = x
                last = x
        row_starts.append(len(owners))
    if found != set(range(6)) or any(not points or len(points) > 255 for points in beacons):
        raise ValueError("Couldn't extract floors and Return Beacons for all six Hollow Halls")
    headers, points = bytearray(), bytearray()
    for hall, room_beacons in enumerate(beacons):
        boxes = [box for box in BOUNDS if box[0] == hall]
        headers.extend(struct.pack("<6f2I", min(b[1] for b in boxes), min(b[3] for b in boxes),
                                   max(b[4] for b in boxes), max(b[6] for b in boxes), 0, 0,
                                   len(points) // 12, len(room_beacons)))
        for point in sorted(room_beacons):
            points.extend(struct.pack("<3f", *point))
    header = struct.pack("<4s5I", b"HAL4", z0, len(row_starts) - 1, len(owners), 6, len(points) // 12)
    row_table = struct.pack(f"<{len(row_starts)}I", *row_starts)
    path.write_bytes(b"".join((header, bytes(1024), headers, points, row_table, runs, owners, bytes(len(owners)))))
    print(f"Generated {len(owners)} floor runs and {len(points) // 12} beacons from local terrain.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", required=True, type=Path)
    parser.add_argument("--out", required=True, type=Path)
    args = parser.parse_args()
    index = args.game / "enshrouded.kfc"
    archive = Kfc(index)
    beacons = find_beacons(archive, args.game / "enshrouded.exe")
    print(f"Found {[len(points) for points in beacons]} Return Beacons by Hall.", flush=True)
    if any(not points for points in beacons):
        raise ValueError("Couldn't extract Return Beacons for all six Hollow Halls")
    write_layout(args.out, make_floors(archive), beacons)


if __name__ == "__main__":
    main()
