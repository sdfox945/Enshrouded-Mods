"""Deterministic sRGB, relief, and emission maps for the three lantern bodies."""

import json
import math
import random

from PIL import Image


SIZE = 128
PALETTES = {
    "b1": ((96, 78, 64), (137, 103, 64), (98, 101, 63)),
    "b2": ((159, 94, 59), (120, 79, 46), (131, 88, 40)),
    "b3": ((63, 74, 85), (168, 127, 65), (159, 167, 161)),
}
OXIDES = {
    "b1": ((134, 74, 46), (75, 47, 25)),
    "b2": ((58, 108, 95), (61, 84, 72)),
    "b3": ((45, 51, 67), (74, 58, 36)),
}


def field(rng, samples):
    noise = Image.new("L", (samples, samples))
    noise.putdata([rng.randrange(256) for _ in range(samples * samples)])
    return noise.resize((SIZE, SIZE), Image.Resampling.BICUBIC).tobytes()


def byte(value):
    return int(min(255, max(0, value)))


def normal_map(height, scale):
    data = []
    for y in range(SIZE):
        for x in range(SIZE):
            dx = height[y * SIZE + (x - 1) % SIZE] - height[y * SIZE + (x + 1) % SIZE]
            dy = height[((y + 1) % SIZE) * SIZE + x] - height[((y - 1) % SIZE) * SIZE + x]
            normal = (dx * scale, dy * scale, 1)
            length = math.sqrt(sum(value * value for value in normal))
            data.append(tuple(byte(127.5 + 127.5 * value / length) for value in normal))
    return data


def maps(tier, index, seed):
    rng = random.Random(seed)
    cloud, hammer, grain = [field(rng, samples) for samples in (8, 30, 128)]
    albedo, height, emission = [], [], []
    base = PALETTES[tier][index]
    for i, (large, medium, fine) in enumerate(zip(cloud, hammer, grain)):
        u, v = i % SIZE / SIZE, i // SIZE / SIZE
        if index < 2:
            oxide = OXIDES[tier][index]
            blend = min(0.8, max(0, (large - 125) / 105))
            wear = (medium - 124) * 0.31 + (fine - 128) * 0.18
            colour = [byte(a * (1 - blend) + b * blend + wear) for a, b in zip(base, oxide)]
            height.append(medium * 0.78 + fine * 0.22)
        else:
            # The lower edge of each pane is sooty. The glow fades toward its metal frame.
            pane = 0.79 + 0.24 * math.sin(math.pi * v) + (large - 128) / 525
            grain_strength = .25 if tier == "b3" else .14
            colour = [byte(a * pane + (fine - 128) * grain_strength) for a in base]
            height.append(medium * 0.55 + fine * 0.45)
            core = math.exp(-9 * (v - 0.60) ** 2 - 1.8 * (u - 0.5) ** 2)
            emission.append(byte(248 * core * (0.86 + medium / 1700)))
        albedo.append(tuple(colour))
    return albedo, normal_map(height, .005 if index < 2 else .0028), emission


def build_surfaces(root):
    assets = root / "assets" / "src" / "textures"
    assets.mkdir(parents=True, exist_ok=True)

    def save(name, mode, pixels):
        path = assets / f"{name}.png"
        image = Image.new(mode, (SIZE, SIZE))
        image.putdata(pixels)
        image.save(path)
        return path.relative_to(root).as_posix()

    materials = {}
    for rank, tier in enumerate(PALETTES, 1):
        for index, material in enumerate(("iron", "trim", "glass")):
            albedo, normals, emission = maps(tier, index, rank * 100 + index)
            key = f"{tier}.{material}"
            material_def = {
                "kind": "metal" if index < 2 else "opaque",
                "albedo": save(key, "RGB", albedo),
                "normal": save(key + "-normal", "RGB", normals),
                "roughness": (.63, .46, .32)[rank - 1] if index < 2 else (.46, .32, .37)[rank - 1],
                "metallic": .73 if index < 2 else .03,
            }
            materials[key] = material_def
            if emission:
                # The same opaque chamber and geometry in both states, with emission only when lit.
                materials[f"{tier}.glow"] = {
                    **material_def,
                    "emissive": {
                        "map": save(tier + ".emissive", "RGB", [(strength,) * 3 for strength in emission]),
                        "color": ("#ffa446", "#ffd289", "#fff2dc")[rank - 1],
                        "strength": (0.65, 1.25, 1.7)[rank - 1],
                        "exposure": 0.7,
                    },
                }
    (root / "blocks" / "lantern-materials.json").write_text(
        json.dumps({"format": 1, "materials": materials}, indent=2) + "\n", encoding="utf-8",
    )
