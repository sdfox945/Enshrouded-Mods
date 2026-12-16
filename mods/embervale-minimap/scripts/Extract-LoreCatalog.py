# SPDX-License-Identifier: MIT
"""Join a verified Kiln map-art cache to journal requirements using locally installed game data."""

import argparse
import json
import struct
import sys
from collections import defaultdict
from pathlib import Path


GAME_DATA_BUILD = 1321983
CLIENT_HASH = "598f0973a2bc5752f0e9ce1f70a5fccbe1387f9b9a0a19100b8aa80dabdf21d6"


def main():
    args = argparse.ArgumentParser(description=__doc__)
    args.add_argument("--kfc-tools", type=Path, required=True, help="Kiln source tools/kfc directory")
    args.add_argument("--game", type=Path, required=True, help="Installed Enshrouded directory")
    args.add_argument("--markers", type=Path, required=True, help="Kiln's local game/markers.json")
    args.add_argument("--output", type=Path, required=True)
    args.add_argument("--game-data-build", type=int, default=GAME_DATA_BUILD)
    args.add_argument("--client-sha256", default=CLIENT_HASH)
    args.add_argument("--expected-matches", type=int)
    opts = args.parse_args()
    sys.path.insert(0, str(opts.kfc_tools))
    from kfc.archive import Kfc
    from kfc.blob import Decoder
    from kfc.mapmarkers import Offs, blob_array, blob_string, fnv1a32, guid_text, object_cat, r1, tag_id
    from kfc.refl import TypeDb

    catalog = json.loads(opts.markers.read_text(encoding="utf-8"))
    if int(catalog["build"]) != opts.game_data_build:
        raise ValueError("The map-art cache is for a different build.")
    category = next(i for i, row in enumerate(catalog["cats"]) if row["id"] == "lore")
    locations = {tuple(round(n * 10) for n in row[1:4]) for row in catalog["points"] if row[0] == category}

    types = TypeDb.from_exe(opts.game / "enshrouded.exe", cache=False)
    if types.dump["exe_sha256"] != opts.client_sha256.lower():
        raise ValueError("The client is for a different build.")
    archive = Kfc(opts.game / "enshrouded.kfc")
    if archive.version.partition("|")[0] != str(opts.game_data_build):
        raise ValueError("The active game archive is for a different build.")
    decode = Decoder(types)
    offset = Offs(types)

    def type_hash(name):
        return fnv1a32(name.encode("ascii"))

    def read_resource(name):
        key, = archive.resources_of_type(type_hash(name))
        return decode.decode(name, archive.read(key))

    journal = read_resource("keen::JournalRegistryResource")
    registry = read_resource("keen::GameKnowledgeResource")
    player_bools = {row["id"]["id"]["value"] for row in registry["playerKnowledge"]["values"] if row["type"] == "Bool"}
    by_title_and_text = defaultdict(list)
    by_text_and_voice = defaultdict(list)
    for collection in journal["collections"]:
        for entry in collection["entries"]:
            query = entry["knowledgeRequirement"]
            flag = query["knowledgeOrQueryId"]["value"]
            if (flag not in player_bools or query["type"] != "SimpleBool" or
                    query["compareOperator"] != "Equals" or query["compareValue"] != 1):
                continue
            item = flag, int(query["isExplicitPlayerKnowledgeQuery"])
            text = entry["text"]["value"]
            by_title_and_text[entry["name"]["value"], text].append(item)
            by_text_and_voice[text, entry["voiceover"]].append(item)

    template_type = "keen::ecs::TemplateResource"
    lore_type = "keen::ecs::LoreReading"
    name_offset = offset(template_type, "name")
    component_offset = offset(template_type, "components")
    title_offset = offset(lore_type, "entryName")
    text_offset = offset(lore_type, "description")
    voice_offset = offset(lore_type, "voiceover")
    lore_hash = type_hash(lore_type)
    templates = {}
    for key in archive.resources_of_type(type_hash(template_type)):
        data = archive.read(key)
        category = object_cat(blob_string(data, name_offset))
        if not category or category[0] != "lore":
            continue
        start, count = blob_array(data, component_offset)
        matches = []
        for component in range(start, start + count * 12, 12):
            kind, relative, _ = struct.unpack_from("<IiI", data, component)
            if kind != lore_hash:
                continue
            at = component + 4 + relative
            title = tag_id(guid_text(data[at + title_offset:at + title_offset + 16]))
            text = tag_id(guid_text(data[at + text_offset:at + text_offset + 16]))
            voice = guid_text(data[at + voice_offset:at + voice_offset + 16])
            matches = by_title_and_text[title, text] if title and text else []
            if not matches and text and not voice.startswith("00000000-"):
                matches = by_text_and_voice[text, voice]
        templates[key.guid] = matches[0] if len(matches) == 1 else None

    scene_type = "keen::SceneResource"
    chunk_count = offset(scene_type, "entityChunkCount")
    scenes = []
    for key in archive.resources_of_type(type_hash(scene_type)):
        width, height = struct.unpack_from("<II", archive.read(key), chunk_count)
        scenes.append((width * height, key.guid))
    count, world = max(scenes)
    chunk_type = "keen::SceneEntityChunkResource"
    entry_type = "keen::SceneEntityChunkSpawnEntry"
    entry_size = types.get(entry_type)["size"]
    transform = offset(entry_type, "transform")
    axes = [(transform + offset("keen::SceneEntityTransform", "position" + axis + "0"),
             transform + offset("keen::SceneEntityTransform", "position" + axis + "1")) for axis in "XZY"]
    templates_offset = offset(chunk_type, "templates")
    entities_offset = offset(chunk_type, "entities")
    placed = defaultdict(set)
    for key in archive.resources_of_type(type_hash(chunk_type)):
        if key.guid != world or key[2] > count:
            continue
        chunk = archive.read(key)
        start, n = blob_array(chunk, templates_offset)
        mapping = [templates.get(guid_text(chunk[i:i + 16]), False) for i in range(start, start + n * 16, 16)]
        start, n = blob_array(chunk, entities_offset)
        for entity in range(start, start + n * entry_size, entry_size):
            index, = struct.unpack_from("<H", chunk, entity)
            if index >= len(mapping) or mapping[index] is False:
                continue
            point = []
            for lower, upper in axes:
                fraction, = struct.unpack_from("<H", chunk, entity + lower)
                whole, = struct.unpack_from("<H", chunk, entity + upper)
                point.append(round(r1(whole + fraction / 65536) * 10))
            if tuple(point) in locations:
                placed[tuple(point)].add(mapping[index])
    rows = [point + next(iter(ids)) for point, ids in sorted(placed.items()) if len(ids) == 1 and None not in ids]
    expected = opts.expected_matches
    if expected is None and opts.game_data_build == GAME_DATA_BUILD:
        expected = 506
    if not 0 < len(rows) <= 640 or (expected is not None and len(rows) != expected):
        raise ValueError(f"Unexpected number of matches for this build: {len(rows)} (expected {expected}).")
    opts.output.write_text("".join("\t".join(map(str, row)) + "\n" for row in rows), encoding="ascii", newline="\n")
    print(f"Matched {len(rows)} of {len(locations)} lore locations.")


if __name__ == "__main__":
    main()
