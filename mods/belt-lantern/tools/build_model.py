"""Generate the lantern's source mesh and its inventory icon."""

import json
import math
import struct
from collections import defaultdict
from pathlib import Path

from lantern_surfaces import PALETTES, build_surfaces


ASSETS = Path(__file__).resolve().parents[1] / "assets"
OUTWARD_TILT = math.radians(-20)  # Outward is negative X in the source mesh.
MATERIALS = ("iron", "trim", "glass")
TRIANGLES = defaultdict(list)


def difference(a, b):
    return tuple(x - y for x, y in zip(a, b))


def normal(a, b, c):
    (x, y, z), (u, v, w) = difference(b, a), difference(c, a)
    n = (y * w - z * v, z * u - x * w, x * v - y * u)
    length = math.sqrt(sum(x * x for x in n))
    return tuple(x / length for x in n) if length else None


def quad(material, a, b, c, d):
    for points in ((a, b, c), (a, c, d)):
        if n := normal(*points):
            TRIANGLES[material].append((points, n))


def rings(material, profile, sides, center=(0, 0), phase=0):
    """Spin a bottom-to-top (height, radius) profile around the vertical axis."""
    ox, oz = center
    for (lower_y, lower_r), (upper_y, upper_r) in zip(profile, profile[1:]):
        for i in range(sides):
            a, b = (phase + math.tau * step / sides for step in (i, i + 1))

            def point(angle, height, radius):
                return (ox + radius * math.cos(angle), height, oz + radius * math.sin(angle))

            quad(material, point(a, lower_y, lower_r), point(a, upper_y, upper_r),
                 point(b, upper_y, upper_r), point(b, lower_y, lower_r))


def plate(material, x0, x1, y0, y1, z0, z1, turn=0):
    """Closed plate in the front panel's plane, optionally rotated around the lantern."""
    s, c = math.sin(turn), math.cos(turn)

    def point(x, y, z):
        return c * x + s * z, y, c * z - s * x

    corners = [point(x, y, z) for z in (z0, z1) for y in (y0, y1) for x in (x0, x1)]
    for indices in ((0, 2, 3, 1), (4, 5, 7, 6), (0, 4, 6, 2), (1, 3, 7, 5), (0, 1, 5, 4), (2, 6, 7, 3)):
        quad(material, *(corners[i] for i in indices))


def rivet(material, x, y, z, turn=0, radius=.0025):
    # Low tapered heads, above the plane of the band or latch.
    s, c = math.sin(turn), math.cos(turn)
    for i in range(6):
        a, b = math.tau * i / 6, math.tau * (i + 1) / 6

        def point(angle, r, depth):
            px, pz = x + r * math.cos(angle), z + depth
            return c * px + s * pz, y + r * math.sin(angle), c * pz - s * px

        quad(material, point(a, radius, 0), point(b, radius, 0),
             point(b, radius * .68, .0018), point(a, radius * .68, .0018))
        quad(material, point(a, radius * .68, .0018), point(b, radius * .68, .0018),
             point(a, 0, .0018), point(a, 0, .0018))


def stave(profile, angle, width, trim=False):
    c, s = math.cos(angle), math.sin(angle)

    def corners(y, radius):
        return [
            (c * r - s * w, y, s * r + c * w)
            for r, w in ((radius - .003, -width), (radius, -width), (radius, width), (radius - .003, width))
        ]

    for (ay, ar), (by, br) in zip(profile, profile[1:]):
        a, b = corners(ay, ar), corners(by, br)
        for j in range(4):
            k = (j + 1) % 4
            quad(1 if trim and j == 1 else 0, a[j], b[j], b[k], a[k])


def handle():
    """A forged oval bail with its upper surface at the clip's contact point, y=0."""
    width, height, thickness = 0.025, 0.027, 0.004
    for ring in range(32):
        a, b = (2 * math.pi * step / 32 for step in (ring, ring + 1))
        for section in range(10):
            c, d = (2 * math.pi * step / 10 for step in (section, section + 1))

            def point(angle, around):
                dx, dy = math.cos(angle), math.sin(angle)
                return (dx * (width + thickness * math.cos(around)),
                        dy * (height + thickness * math.cos(around)) - height - thickness,
                        thickness * math.sin(around))

            quad(0, point(a, c), point(b, c), point(b, d), point(a, d))


def belt_clip():
    """A folded spring clip, from the inner belt lip to the curled hook in the bail."""
    # The cooker mirrors X, so positive source X reaches inward from the right hip.
    path = [
        (.055, -.018), (.058, .015), (.055, .024), (.049, .028),
        (.036, .028), (.030, .023), (.028, .012), (.019, .006),
        (.004, .003), (.002, -.008), (-.004, -.013), (-.011, -.009), (-.013, -.001),
    ]
    half_thickness, half_width = .0025, .010
    sections = []
    for i, (x, y) in enumerate(path):
        start = path[max(0, i - 1)]
        end = path[min(len(path) - 1, i + 1)]
        dx, dy = difference(end, start)
        length = math.hypot(dx, dy)
        ox, oy = -dy * half_thickness / length, dx * half_thickness / length
        sections.append((
            (x + ox, y + oy, -half_width), (x - ox, y - oy, -half_width),
            (x - ox, y - oy, half_width), (x + ox, y + oy, half_width),
        ))

    quad(0, *sections[0])
    for start, end in zip(sections, sections[1:]):
        for i in range(4):
            j = (i + 1) % 4
            quad(0, start[i], end[i], end[j], start[j])
    quad(0, *reversed(sections[-1]))


def scrap():
    """B1. A smoky barrel under hammered bands and a riveted repair plate."""
    n = 10
    phase = math.pi / n
    rings(2, [(-.171, 0), (-.171, .034), (-.148, .043), (-.123, .046),
              (-.096, .043), (-.074, .034), (-.074, 0)], n, phase=phase)
    rings(0, [(-.184, 0), (-.184, .034), (-.178, .040), (-.163, .041),
              (-.159, .043), (-.157, .043)], n, phase=phase)
    rings(0, [(-.133, .047), (-.116, .047), (-.116, .045)], n, phase=phase)
    rings(0, [(-.086, .043), (-.077, .042), (-.071, .035), (-.056, .018), (-.056, 0)], n, phase=phase)
    rings(1, [(-.086, .043), (-.083, .044), (-.077, .043)], n, phase=phase)
    # Narrow staves frame the horn panes. The asymmetric repair is larger than a normal fastener.
    for i in range(n):
        turn = math.tau * i / n
        stave([(-.165, .039), (-.148, .045), (-.123, .048), (-.096, .045), (-.083, .040)],
              math.pi / 2 - turn, .0017)
        for y, z in ((-.172, .038), (-.127, .045), (-.082, .041)):
            rivet(1, 0, y, z, turn)
    plate(1, .010, .031, -.143, -.113, .044, .048)
    rivet(0, .014, -.138, .048)
    rivet(0, .026, -.118, .048)


def copper():
    """B2. A square copper storm lantern with vents and a shutter latch."""
    phase = math.pi / 4
    rings(2, [(-.171, 0), (-.171, .044), (-.089, .044), (-.089, 0)], 4, phase=phase)
    rings(0, [(-.185, 0), (-.185, .044), (-.181, .050), (-.171, .050), (-.168, .045)], 4, phase=phase)
    rings(0, [(-.092, .046), (-.087, .051), (-.081, .050), (-.069, .029)], 4, phase=phase)
    rings(1, [(-.069, .030), (-.065, .029)], 8)
    rings(0, [(-.061, .028), (-.055, .027), (-.054, .015), (-.054, 0)], 8)
    for direction in range(4):
        turn = direction * math.pi / 2
        for x in (-.029, .029):
            plate(0, x - .003, x + .003, -.171, -.087, .029, .036, turn)
            rivet(1, x, -.175, .035, turn)
            rivet(1, x, -.087, .036, turn)
        for x in (-.018, 0, .018):
            plate(0, x - .0024, x + .0024, -.070, -.059, .018, .024, turn)
    for y in (-.157, -.104):
        plate(1, -.032, -.023, y - .005, y + .005, .034, .038)
        rivet(0, -.028, y, .038, radius=.002)
    plate(1, .020, .033, -.134, -.122, .034, .038)
    plate(0, .011, .034, -.130, -.126, .038, .041)
    rivet(1, .026, -.128, .041)


def globe():
    """B3. An ivory globe held by bowed blue-steel ribs and bronze collars."""
    rings(2, [(-.171, 0), (-.169, .021), (-.163, .031), (-.148, .043),
              (-.131, .047), (-.116, .046), (-.100, .039), (-.086, .029),
              (-.079, .019), (-.079, 0)], 20)
    rings(1, [(-.185, 0), (-.185, .014), (-.181, .023), (-.174, .027),
              (-.169, .032), (-.165, .035), (-.162, .035)], 16)
    rings(0, [(-.171, .031), (-.170, .034), (-.167, .035)], 16)
    rings(1, [(-.085, .031), (-.081, .031), (-.074, .026)], 16)
    rings(0, [(-.074, .025), (-.067, .022), (-.057, .017), (-.057, 0)], 16)
    profile = [(-.166, .032), (-.149, .045), (-.131, .049), (-.115, .048),
               (-.100, .041), (-.084, .030)]
    for i in range(6):
        angle = i * math.tau / 6
        stave(profile, angle, .0024, trim=True)
        turn = math.pi / 2 - angle
        rivet(0, 0, -.078, .029, turn)
        rivet(0, 0, -.170, .031, turn)


def mesh(design):
    handle()
    design()
    rings(0, [(-.059, 0), (-.059, .009), (-.053, .008), (-.053, 0)], 10)

    # Rotate around the bail's contact point at the origin. The clip keeps its belt-facing shape.
    sine, cosine = math.sin(OUTWARD_TILT), math.cos(OUTWARD_TILT)

    def tilt(point):
        x, y, z = point
        return (x * cosine - y * sine, x * sine + y * cosine, z)

    for material, faces in TRIANGLES.items():
        TRIANGLES[material] = [(tuple(map(tilt, points)), tilt(n)) for points, n in faces]


def surface_uv(point, n):
    x, y, z = point
    if abs(n[1]) > .72:
        return (x + .06) * 8, (z + .06) * 8
    return ((z if abs(n[0]) > abs(n[2]) else x) + .06) * 8, -y * 5


def write_glb(filename, name, triangles, tier):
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
        faces = triangles[material]
        points = [p for triangle, _ in faces for p in triangle]
        count = len(points)
        position = accessor(b"".join(struct.pack("<3f", *p) for p in points), "VEC3", 5126, count, 34962,
                            min=[min(axis) for axis in zip(*points)], max=[max(axis) for axis in zip(*points)])
        normals = accessor(b"".join(struct.pack("<3f", *n) * 3 for _, n in faces), "VEC3", 5126, count, 34962)
        uv = accessor(b"".join(struct.pack("<2f", *surface_uv(p, n)) for triangle, n in faces for p in triangle),
                      "VEC2", 5126, count, 34962)
        indices = accessor(struct.pack(f"<{count}H", *range(count)), "SCALAR", 5123, count, 34963)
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
                        "metallicFactor": .75 if i < 2 else .03, "roughnessFactor": .5}}
                      for i in material_indices],
        "buffers": [{"byteLength": len(binary)}],
        "bufferViews": views,
        "accessors": accessors,
    }
    encoded = json.dumps(document, separators=(",", ":")).encode()
    encoded += b" " * (-len(encoded) % 4)
    chunks = struct.pack("<I4s", len(encoded), b"JSON") + encoded
    chunks += struct.pack("<I4s", len(binary), b"BIN\0") + binary
    (ASSETS / "src").mkdir(parents=True, exist_ok=True)
    (ASSETS / "src" / filename).write_bytes(struct.pack("<4sII", b"glTF", 2, 12 + len(chunks)) + chunks)


def write_icon(tier, triangles, clip):
    from PIL import Image

    size = 512
    image = Image.new("RGBA", (size, size))
    pixels = image.load()
    depth_buffer = [-math.inf] * (size * size)

    def project(p):
        x, y, z = p
        horizontal = .91 * x - .41 * z
        depth = .41 * x + .91 * z
        return (256 + horizontal * 1825, 103 - (y * .98 - depth * .17) * 1825, depth + y * .17)

    surfaces = [(tier, material, faces) for material, faces in triangles.items()]
    surfaces.append(("b1", 0, clip[0]))
    for texture_tier, material, faces_for_material in surfaces:
        key = f"{texture_tier}.{MATERIALS[material]}"
        texture = Image.open(ASSETS / "src" / "textures" / f"{key}.png").convert("RGB")
        texture_pixels = texture.load()
        normal = Image.open(ASSETS / "src" / "textures" / f"{key}-normal.png").convert("RGB")
        normal_pixels = normal.load()
        emission_pixels = None
        if material == 2:
            emission = Image.open(ASSETS / "src" / "textures" / f"{tier}.emissive.png").convert("L")
            emission_pixels = emission.load()
        for points, n in faces_for_material:
            if .41 * n[0] + .17 * n[1] + .91 * n[2] <= 0:
                continue
            a, b, c = map(project, points)
            uvs = [surface_uv(point, n) for point in points]
            ab, ac = difference(b, a), difference(c, a)
            area = ab[0] * ac[1] - ac[0] * ab[1]
            if abs(area) < 0.001:
                continue
            y0, y1 = sorted((min(a[1], b[1], c[1]), max(a[1], b[1], c[1])))
            x0, x1 = min(a[0], b[0], c[0]), max(a[0], b[0], c[0])
            shade = .47 + .53 * max(0, sum(x * y for x, y in zip(n, (-.43, .74, .52))))
            for y in range(max(0, int(y0)), min(size, math.ceil(y1))):
                for x in range(max(0, int(x0)), min(size, math.ceil(x1))):
                    dx, dy = x + .5 - a[0], y + .5 - a[1]
                    wb = (dx * ac[1] - dy * ac[0]) / area
                    wc = (ab[0] * dy - ab[1] * dx) / area
                    wa = 1 - wb - wc
                    if min(wa, wb, wc) < 0:
                        continue
                    depth = wa * a[2] + wb * b[2] + wc * c[2]
                    i = y * size + x
                    if depth <= depth_buffer[i]:
                        continue
                    u, v = [wa * uvs[0][j] + wb * uvs[1][j] + wc * uvs[2][j] for j in (0, 1)]
                    tx, ty = int(u * texture.width) % texture.width, int(v * texture.height) % texture.height
                    colour = texture_pixels[tx, ty]
                    nu, nv, _ = normal_pixels[tx, ty]
                    relief = 1 + (nu - nv) / 540
                    glow = 0 if emission_pixels is None else emission_pixels[tx, ty] / 255 * (.22 if tier == "b1" else .44)
                    colour = tuple(min(255, int(channel * shade * relief * (1 - glow) + target * glow))
                                   for channel, target in zip(colour, (255, 199, 136) if tier != "b3" else (255, 236, 205)))
                    pixels[x, y] = (*colour, 255)
                    depth_buffer[i] = depth
    image.resize((256, 256), Image.Resampling.LANCZOS).save(ASSETS / "src" / f"{tier}.png")


if __name__ == "__main__":
    build_surfaces(ASSETS.parent)
    belt_clip()
    clip = dict(TRIANGLES)
    write_glb("clip.glb", "Belt clip", clip, "b1")
    for tier, design in (("b1", scrap), ("b2", copper), ("b3", globe)):
        TRIANGLES.clear()
        mesh(design)
        write_glb(f"{tier}.glb", f"Belt lantern {tier.upper()}", TRIANGLES, tier)
        write_icon(tier, TRIANGLES, clip)
