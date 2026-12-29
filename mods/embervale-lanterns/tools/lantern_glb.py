"""Serialize the source meshes using Kiln's named rigid material slots."""

import json
import struct

from lantern_surfaces import MATERIALS, PALETTES, ROUGHNESS


def write_glb(path, name, triangles, tier, *, scale=1.0):
    binary = bytearray()
    views, accessors, primitives = [], [], []

    def accessor(data, kind, component, count, target, **bounds):
        binary.extend(b"\0" * (-len(binary) % 4))
        views.append({"buffer": 0, "byteOffset": len(binary), "byteLength": len(data), "target": target})
        binary.extend(data)
        accessors.append({"bufferView": len(views) - 1, "componentType": component,
                          "count": count, "type": kind, **bounds})
        return len(accessors) - 1

    material_indices = sorted(triangles)
    for index, material in enumerate(material_indices):
        # Share vertices within smooth strips. Splits along creases and the UV seam are intentional.
        vertices = {}
        indices = []
        for triangle in triangles[material]:
            for vertex in triangle:
                indices.append(vertices.setdefault(vertex, len(vertices)))
        count = len(vertices)
        if count > 65535:
            raise ValueError(f"{name} exceeds the u16 vertex limit for {MATERIALS[material]}")
        points = [(x / 1000 * scale, y / 1000 * scale, z / 1000 * scale)
                  for (x, y, z), n, uv in vertices]
        position = accessor(b"".join(struct.pack("<3f", *p) for p in points), "VEC3", 5126, count, 34962,
                            min=[min(axis) for axis in zip(*points)], max=[max(axis) for axis in zip(*points)])
        normals = accessor(b"".join(struct.pack("<3f", *n) for p,n,tex in vertices), "VEC3", 5126, count, 34962)
        uv = accessor(b"".join(struct.pack("<2f", *tex) for p,n,tex in vertices), "VEC2", 5126, count, 34962)
        indices = accessor(struct.pack(f"<{len(indices)}H", *indices), "SCALAR", 5123, len(indices), 34963)
        primitives.append({"attributes": {"POSITION": position, "NORMAL": normals, "TEXCOORD_0": uv},
                           "indices": indices, "material": index})

    binary.extend(b"\0" * (-len(binary) % 4))
    document = {
        "asset": {"version": "2.0"},
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [{"name": name, "mesh": 0}],
        "meshes": [{"primitives": primitives}],
        "materials": [{"name": MATERIALS[i], "pbrMetallicRoughness": {
                        "baseColorFactor": [*((c / 255) ** 2.2 for c in PALETTES[tier][i]), 1],
                        "metallicFactor": .93 if i < 2 else 0, "roughnessFactor": ROUGHNESS[tier][i]}}
                      for i in material_indices],
        "buffers": [{"byteLength": len(binary)}],
        "bufferViews": views,
        "accessors": accessors,
    }
    encoded = json.dumps(document, separators=(",", ":")).encode()
    encoded += b" " * (-len(encoded) % 4)
    chunks = struct.pack("<I4s", len(encoded), b"JSON") + encoded
    chunks += struct.pack("<I4s", len(binary), b"BIN\0") + binary
    path.write_bytes(struct.pack("<4sII", b"glTF", 2, 12 + len(chunks)) + chunks)
    print(f"{name}: {sum(len(f) for f in triangles.values())} triangles, {len(primitives)} primitives, {path.stat().st_size} bytes")
