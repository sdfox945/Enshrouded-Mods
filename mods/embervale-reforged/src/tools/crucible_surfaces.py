"""Authored surface fields in glTF UV space. NumPy is included with Blender 4.5."""
import json
from pathlib import Path
import struct
import zlib

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
FOLDER = ROOT / "models" / "forge"
PREFIX = "models_ember-crucible."


def png(path, image):
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))
    h, w, _ = image.shape
    rgb = np.clip(np.rint(image), 0, 255).astype(np.uint8)
    scanlines = b"".join(b"\0" + row.tobytes() for row in rgb)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">2I5B", w, h, 8, 2, 0, 0, 0))
                     + chunk(b"IDAT", zlib.compress(scanlines, 9)) + chunk(b"IEND", b""))


def surface(name, base, metal, roughness, size, seed):
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[:size, :size] / size

    def field(w, h):
        values = rng.uniform(-1, 1, (h, w))
        ix, iy = (x*w).astype(int), (y*h).astype(int)
        tx, ty = x*w - ix, y*h - iy
        tx, ty = tx*tx*(3-2*tx), ty*ty*(3-2*ty)
        a = values[iy, ix]*(1-tx) + values[iy, (ix+1) % w]*tx
        b = values[(iy+1) % h, ix]*(1-tx) + values[(iy+1) % h, (ix+1) % w]*tx
        return a*(1-ty) + b*ty

    def hammer(cells):
        # Overlapping shallow hammer strikes, with a narrow raised lip at each impression.
        cx, cy = rng.uniform(.13, .87, (2, cells, cells))
        u, v = x*cells, y*cells
        i, j = u.astype(int), v.astype(int)
        dist = np.full_like(u, 4.)
        for dx in range(-1, 2):
            for dy in range(-1, 2):
                ix, iy = (i+dx) % cells, (j+dy) % cells
                dist = np.minimum(dist, (u-i-dx-cx[iy, ix])**2 + (v-j-dy-cy[iy, ix])**2)
        return 1 - np.exp(-dist*3.2) + .12*np.exp(-((dist-.32)/.085)**2)

    polished = name in ("brass", "copper")
    wide = field(7, 9)
    patina = .46*wide + .34*field(18, 15) + .2*field(48, 64)
    grain = field(7, size) + .45*field(42, size)
    marks = hammer(27 if polished else 43)*.46 + hammer(77)*.32 + hammer(15)*.22
    grit = rng.standard_normal(x.shape)
    scratches = np.zeros_like(x)
    for _ in range(445 if not polished else 135):
        px, py = rng.integers(0, size, 2)
        length = int(size*rng.uniform(.012, .14))
        a = rng.normal(-.27, .44)
        t = np.arange(length)
        sx = (px + np.cos(a)*t).astype(int) % size
        sy = (py + np.sin(a)*t).astype(int) % size
        scratches[sy, sx] += np.sin(t*np.pi/length) * rng.uniform(.28, 1)
    edge = np.minimum.reduce([x, 1-x, y, 1-y])
    wear = np.exp(-edge*96) * np.clip(.6 + .36*field(59, 53), .1, 1.)
    relief = (.09 if polished else .33)*(marks-.43) + .14*patina + .018*grain - .17*scratches + .014*grit
    value = (marks-.43)*(6 if polished else 17) + patina*19 + grit*2 + grain*4 + scratches*54 + wear*50
    color = np.array(base) + value[..., None]
    rough = roughness + patina*.14 - wear*.15 + grain*.019 - scratches*.16
    ao = np.clip(.92 + .16*(marks-.4) + patina*.07, .66, 1)
    metalness = metal + .05*patina
    if name == "stone":
        rock = .6*field(9,9)+.3*field(24,32)+.1*field(55,65)
        color = np.array(base)+(rock*43+grit*6+marks*13+wear*20)[...,None]
        relief = rock*1.35+marks*.38+grit*.07
    if name == "deck":
        radius = np.hypot(x-.5, y-.5)
        rings = np.sin(radius*1600 + field(9,9)*1.7)
        heat = np.exp(-((radius-.282)/.062)**2)
        color += rings[..., None]*3 + heat[..., None]*np.array([21, 4, -12])
        ao *= .68+.32*np.clip((radius-.253)*21, 0, 1)
        rough -= .08*heat
    if name == "rim":
        hot = y + .06*wide + .028*grain
        color += np.exp(-((hot-.28)/.18)**2)[..., None]*np.array([2, 23, 57])
        color += np.exp(-((hot-.55)/.17)**2)[..., None]*np.array([36, 12, 4])
        color *= (1-.37*y)[..., None]
        rough += .17*y
    if name == "coal":
        seam = np.clip((marks-.60)*5, 0, 1)
        color = 15 + color*.38 + seam[..., None]*np.array([120, 30, 4])
        relief *= 3
        png(FOLDER / "coal-glow.png", np.repeat((16+seam*239)[..., None], 3, axis=-1))
    dy, dx = np.gradient(relief)
    normal = np.stack((-dx, dy, np.ones_like(dx)), axis=2)
    normal /= np.linalg.norm(normal, axis=2)[..., None]
    png(FOLDER / f"{name}.png", color)
    png(FOLDER / f"{name}-normal.png", (normal+1)*127.5)
    png(FOLDER / f"{name}-params.png", np.stack([metalness, rough, ao], axis=2)*255)
    return dict(kind="metal" if metal>.5 else "opaque", albedo=f"models/forge/{name}.png",
                normal=f"models/forge/{name}-normal.png", params=f"models/forge/{name}-params.png",
                metallic=1, roughness=1)


def build():
    FOLDER.mkdir(parents=True, exist_ok=True)
    mats = {
        "steel": surface("steel", (67, 71, 83), .77, .53, 1024, 951),
        "deck": surface("deck", (104, 105, 110), .79, .40, 1024, 103),
        "rim": surface("rim", (81, 78, 84), .84, .38, 512, 17),
        "brass": surface("brass", (204, 143, 66), .88, .36, 512, 411),
        "copper": surface("copper", (185, 85, 42), .78, .43, 512, 153),
        "coal": surface("coal", (96, 56, 43), .09, .81, 256, 765),
        "recess": dict(kind="opaque", tint="#211910", roughness=.86),
        "edge": dict(kind="metal", tint="#a49e94", metallic=.83, roughness=.33),
    }
    mats["coal"]["emissive"] = dict(map="models/forge/coal-glow.png", color="#ff650d", strength=1.65)
    for name, tint, power in [("rune","#ff901e",1.15), ("amber","#ff9a09",.94),
                              ("honey","#ff6706",.69), ("light","#ffcf54",1.25)]:
        mats[name] = dict(kind="emissive", tint=tint, roughness=.29, metallic=.12,
                          emissive=dict(color=tint, strength=power, exposure=.75))
    blocks = {PREFIX+k: v for k,v in mats.items()}
    (ROOT/"blocks/models_ember-crucible.materials.json").write_text(
        json.dumps({"format": 1, "materials": blocks}, indent=2)+"\n", encoding="utf-8")
    path = ROOT/"assets/cook.json"
    recipe = json.loads(path.read_text(encoding="utf-8"))
    next(s for s in recipe["steps"] if s["name"] == "models/ember-crucible")["materialMap"] = {key:PREFIX+key for key in mats}
    path.write_text(json.dumps(recipe, indent=2)+"\n", encoding="utf-8")
    return mats
