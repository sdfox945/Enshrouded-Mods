"""Build Kiln surface maps. Metal UV lanes follow fabrication details, glass uses its own unwrap."""

import json

import sys
if '--clip-only' not in sys.argv:
    import numpy as np
from PIL import Image, ImageDraw


# Source colors in sRGB. The names also bind the GLB primitives in assets/cook.json.
MATERIALS = ("iron", "trim", "glass", "runes")
PALETTES = {
    "b1": ((85, 89, 93), (132, 122, 104), (102, 72, 45)),
    "b2": ((188, 97, 61), (219, 137, 78), (142, 87, 43)),
    "b3": ((66, 85, 111), (218, 166, 86), (178, 193, 202)),
    "camp": ((151, 93, 52), (215, 161, 85), (178, 120, 64)),
    "shroud": ((68, 48, 44), (91, 111, 115), (40, 104, 111)),
    "guardian": ((80, 85, 96), (172, 112, 65), (148, 66, 32), (193, 122, 67)),
    "wayfarer": ((102, 53, 33), (209, 157, 83), (128, 156, 169)),
    "arcanist": ((49, 63, 100), (222, 192, 133), (113, 77, 174), (154, 127, 200)),
}
ROUGHNESS = {"b1": (.55, .48, .34), "b2": (.43, .35, .28), "b3": (.34, .33, .42)}
ROUGHNESS.update({"camp": (.43, .33, .43), "shroud": (.61, .41, .33),
                  "guardian": (.42, .36, .35, .34), "wayfarer": (.57, .32, .19),
                  "arcanist": (.33, .28, .22, .32)})
EMISSION = {"b1": ("#ff962f", 1.7), "b2": ("#ffb64d", 2.4), "b3": ("#ffdfab", 2.9)}
EMISSION.update({"camp": ("#ffb34b", 2.5), "shroud": ("#69ebe4", 2.1),
                 "guardian": ("#ff7729", 2.75), "wayfarer": ("#ffdda4", 3.4),
                 "arcanist": ("#c494ff", 3.35)})

# Pads keep bilinear filtering and small mip levels within each finish.
LANES = {
    "plate": (.015, .435),
    "edge": (.465, .555),
    "seam": (.585, .735),
    "recess": (.765, .84),
    "stud": (.87, .985),
}


def field(rng, size, width, height):
    """Band-limited, centered random field. Larger cells describe slow surface variation."""
    values = rng.random((height, width), dtype=np.float32) - .5
    return np.asarray(Image.fromarray(values).resize((size, size), Image.Resampling.BICUBIC))


def color_mix(a, b, factor):
    return a + (np.asarray(b) - a) * factor[..., None]


def normal_map(relief):
    dy, dx = np.gradient(relief)
    normal = np.stack((-dx, dy, np.ones_like(dx)), axis=-1)
    return .5 + .5 * normal / np.linalg.norm(normal, axis=-1, keepdims=True)


def metal_maps(tier, index, rng, size):
    # The plate has shallow hammer strikes. Long, finer file marks follow the rolled edges.
    coords = (np.arange(size, dtype=np.float32) + .5) / size
    u, v = np.meshgrid(coords, coords)
    rolling = field(rng, size, 6, 8)
    hammer = field(rng, size, 39, 21)
    brush = field(rng, size, 15, size)
    fine = field(rng, size, size, size)
    scuffs = Image.new("L", (size, size))
    draw = ImageDraw.Draw(scuffs)
    for _ in range(size // 3):
        px, py = rng.integers(size, size=2)
        length = int(rng.uniform(.007, .055) * size)
        draw.line((px, py, px + length, py + int(rng.normal(0, 1.5))), fill=int(rng.integers(18, 85)))
    scratches = np.asarray(scuffs, dtype=np.float32) / 255

    def lane(name):
        bottom, top = LANES[name]
        return np.clip((v - bottom) / (top - bottom), 0, 1)

    edge = (v > .45) & (v < .57)
    seam = (v >= .57) & (v < .75)
    recess = (v >= .75) & (v < .855)
    stud = v >= .855
    seat = np.exp(-((lane("stud") - .13) / .19) ** 2) * stud
    fold = np.exp(-((lane("seam") - .17) / .25) ** 2) * seam
    damage = np.exp(-((u - .28 + hammer * .025) / .041) ** 2) * edge
    interrupted = np.clip((field(rng, size, 21, 10) + .10 + hammer * .32 + fine * .15) * 2, 0, 1)
    oxidation = np.clip((fold + seat + .35 * damage) * interrupted, 0, 1)
    age = {"b1": .78, "b2": .55, "b3": .06, "camp": .32, "guardian": .19}.get(tier, .11) * oxidation
    oxide_color = {"b1": (133, 68, 35), "b2": (53, 104, 91), "camp": (65, 89, 78)}.get(tier, (98, 79, 59))
    # A highlight on a bevel should move with the camera. Polish the metal, with a small color lift.
    polish = edge * (.78 + .22 * np.sin(np.pi * lane("edge"))) + .45 * stud * lane("stud")
    strikes = {"b1": 1., "b2": .45, "camp": .38, "guardian": .33}.get(tier, .22)
    shade = 1 + rolling * .08 + hammer * .09 * strikes + brush * .045 + fine * .034 + scratches * .24
    shade *= 1 - .68 * recess - .18 * (seat + fold)
    color = np.asarray(PALETTES[tier][index]) * shade[..., None]
    color = color_mix(color, (243, 225, 192), polish * (.26 if tier == "b1" else .16))
    color = color_mix(color, oxide_color, age)
    height = hammer * .65 * strikes + brush * .045 + fine * .038 - scratches * .26 - age * .14
    rough = ROUGHNESS[tier][index] + .052 * rolling + .046 * hammer + .04 * brush
    rough += .22 * age + .16 * recess - .12 * polish - .12 * scratches
    metallic = .93 - .74 * age - .23 * recess
    ao = 1 - .47 * recess - .29 * (fold + seat) - .09 * age
    if index == 0 and tier in ("shroud", "wayfarer"):
        # Dark stained grain and burnished leather have distinct dielectric responses.
        if tier == "shroud":
            grain = np.sin(115 * u + 3 * rolling + 1.1 * np.sin(v * 24)) + field(rng, size, 89, 9)
        else:
            grain = field(rng, size, 135, 104) + .45 * fine
        color *= (1 + .085 * grain)[..., None]
        height += .16 * grain
        metallic = np.full_like(u, .015)
    return color / 255, normal_map(height), np.stack((metallic, rough, ao), axis=-1), None


def glass_maps(tier, rng, size):
    uv = (np.arange(size, dtype=np.float32) + .5) / size
    u, v = np.meshgrid(uv, uv)
    fine = field(rng, size, size, size)
    waviness = field(rng, size, 18, 11)
    if tier == "arcanist":
        # Pale core and darker tips, with colour bands running along the crystal facets.
        core = np.exp(-((v-.53)/.34)**2 - 2.5*(u-.5)**2)
        facet = np.abs(np.cos(np.pi * (u + .18*v)))
        shade = .61 + .40 * facet + .12 * core
        emission = (.04 + .96*core) * (.28 + .72 * np.sin(np.pi * u)**2)
        relief = .006 * fine
    elif tier == "wayfarer":
        radius = np.hypot(u - .5, v - .5) * 2
        rings = .5 + .5 * np.cos(22 * np.pi * radius)
        shade = .94 - .35 * radius + .10 * rings
        emission = (.16 + .84 * np.exp(-2.4 * radius**2)) * (.83 + .17 * rings)
        relief = .12 * rings
    elif tier in ("camp", "shroud", "guardian"):
        center = np.sin(np.pi * u) * np.sin(np.pi * v)
        if tier == "camp":
            # Amber seeded glass.
            relief = .15 * field(rng, size, 12, 16) + .025 * fine
            shade = .73 + .24 * center + relief
            emission = .32 + .60 * center + relief
        elif tier == "shroud":
            vein = field(rng, size, 19, 4)
            relief = .06 * vein
            shade = .54 + .29 * center + .30 * vein
            emission = (.18 + .74 * center**.55) * (1 + .28 * vein)
        else:
            relief = .07 * waviness
            shade = .64 + .34 * center
            emission = .12 + .8 * np.exp(-6*(v-.68)**2 - 3*(u-.5)**2)
    elif tier == "b3":
        # A seamless longitudinal wrap. Both poles darken where the collars cover the glass.
        latitude = np.sin(np.pi * v)
        core = .14 + .86 * np.exp(-10.5 * (v - .58) ** 2)
        # Light fades gently beside each meridian and through the thicker frosted shoulders.
        ribs = .9 + .10 * np.sin(8 * np.pi * u) ** 2
        transmitted = (.65 + .35 * latitude) * (1 + .045 * waviness + .047 * fine)
        shade = (.65 + .35 * latitude) * ribs
        relief = .024 * fine + .045 * waviness
        emission = core * transmitted * ribs
    else:
        # Each window is unwrapped separately so the edge falloff follows its frame.
        border = np.clip(np.sin(np.pi * u) * np.sin(np.pi * v), 0, 1) ** .38
        shade = .44 + .56 * border
        relief = .09 * waviness + .028 * fine
        wick = np.exp(-((u - .48) / (.07 + .11 * v)) ** 2 - ((v - .66) / .19) ** 2)
        bloom = np.exp(-4 * (u - .5) ** 2 - 4.8 * (v - .61) ** 2)
        emission = (.08 + .45 * bloom + .47 * wick) * (.46 + .54 * border)
        emission *= 1 + .055 * waviness
    color = np.asarray(PALETTES[tier][2]) * (shade + .035 * waviness + .019 * fine)[..., None]
    rough = ROUGHNESS[tier][2] + .025 * fine + .025 * waviness + .08 * (1 - shade)
    params = np.stack((np.zeros_like(u), rough, .7 + .30 * shade), axis=-1)
    return color / 255, normal_map(relief), params, np.repeat(emission[..., None], 3, axis=2)


def build_surfaces(root):
    folder = root / "assets" / "src" / "textures"
    folder.mkdir(parents=True, exist_ok=True)

    def save(name, pixels):
        path = folder / f"{name}.png"
        Image.fromarray(np.rint(np.clip(pixels, 0, 1) * 255).astype(np.uint8)).save(path)
        return path.relative_to(root).as_posix()

    materials = {}
    for rank, tier in enumerate(PALETTES, 1):
        for index, material in enumerate(MATERIALS[:len(PALETTES[tier])]):
            rng = np.random.default_rng(100 * rank + index)
            if index == 3:
                # A separate inlaid metal primitive can be pulsed without tinting the frame.
                albedo, normals, params, _ = metal_maps(tier, index, rng, 128)
                emission = np.full_like(albedo, .84)
            elif index == 2:
                albedo, normals, params, emission = glass_maps(tier, rng, 256)
            else:
                albedo, normals, params, emission = metal_maps(tier, index, rng, 512 if index == 0 else 256)
            key = f"{tier}.{material}"
            block = {
                "kind": "opaque" if index == 2 or (index == 0 and tier in ("shroud", "wayfarer")) else "metal",
                "albedo": save(key, albedo),
                "normal": save(key + "-normal", normals),
                "params": save(key + "-params", params),
            }
            materials[key] = block
            if emission is not None:
                color, strength = EMISSION[tier]
                glow_key = "glow" if index == 2 else "rune-glow"
                map_name = tier + (".emissive" if index == 2 else ".rune-emissive")
                materials[f"{tier}.{glow_key}"] = {
                    **block,
                    "emissive": {"map": save(map_name, emission), "color": color,
                                 "strength": strength if index == 2 else 1.65, "exposure": .7},
                }
    (root / "blocks" / "lantern-materials.json").write_text(
        json.dumps({"format": 1, "materials": materials}, indent=2) + "\n", encoding="utf-8",
    )
