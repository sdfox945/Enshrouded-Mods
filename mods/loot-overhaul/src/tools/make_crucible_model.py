"""Build the original, rigid Ember Crucible model and its ember sprite."""
from collections import defaultdict
import json
import math
from pathlib import Path
import struct
import zlib

ROOT = Path(__file__).resolve().parents[1]
MODEL = ROOT / "models" / "ember-crucible.glb"
SPARK = ROOT / "vfx" / "crucible-ember.png"
faces = defaultdict(list)
colors = {
    "basalt": (0.12, 0.103, 0.095), "stone edge": (0.22, 0.18, 0.15),
    "iron": (0.13, 0.14, 0.15), "iron edge": (0.28, 0.265, 0.24),
    "copper": (0.65, 0.25, 0.075), "copper edge": (0.84, 0.41, 0.14),
    "coal": (0.34, 0.065, 0.012), "ember": (1, 0.34, 0.035),
    "ember core": (1, 0.72, 0.2), "cloth": (0.23, 0.075, 0.059),
}


def polygon(material, vertices):
    for i in range(1, len(vertices) - 1):
        faces[material].extend((vertices[0], vertices[i], vertices[i + 1]))


def band(sides, lower, upper, material, offset=(0, 0), caps=False):
    def perimeter(level):
        radius, height = level
        return [(offset[0] + radius * math.cos(i * 2 * math.pi / sides + math.pi / 6),
                 height, offset[1] + radius * math.sin(i * 2 * math.pi / sides + math.pi / 6))
                for i in range(sides)]
    a, b = perimeter(lower), perimeter(upper)
    for i in range(sides):
        j = (i + 1) % sides
        polygon(material, (a[i], b[i], b[j], a[j]))
    if caps:
        polygon(material, a)
        polygon(material, b[::-1])


def beam(start, end, width, depth, material):
    dx, dy = end[0]-start[0], end[1]-start[1]
    length = math.hypot(dx, dy)
    x, y = -dy * width / (2 * length), dx * width / (2 * length)
    def points(p):
        return [(p[0]+a*x, p[1]+a*y, p[2]+b*depth/2)
                for a,b in [(1,-1),(1,1),(-1,1),(-1,-1)]]
    lower, upper = points(start), points(end)
    polygon(material, lower[::-1])
    polygon(material, upper)
    for i in range(4):
        j = (i+1) % 4
        polygon(material, (lower[i], lower[j], upper[j], upper[i]))


def forge():
    band(6, (.49, .06), (.54, .13), "iron", caps=True)
    band(6, (.49, .12), (.46, .74), "basalt", caps=True)
    band(6, (.46, .72), (.58, .76), "stone edge")
    band(6, (.58, .76), (.58, .84), "basalt")
    band(6, (.58, .84), (.54, .88), "stone edge", caps=True)
    for x in (-.31, .31):
        for z in (-.25, .25):
            beam((x, 0, z), (x, .22, z), .15, .16, "iron")
            band(8, (.026, .21), (.025, .23), "iron edge", (x,z), caps=True)
    # Copper bowl, with the inner wall wound inward and a recessed bed of coals.
    band(24, (.27,.873), (.32,.93), "copper")
    band(24, (.32,.93), (.326,.955), "copper edge")
    band(24, (.326,.955), (.291,.954), "copper edge")
    band(24, (.291,.954), (.25,.884), "copper")
    band(24, (.249,.883), (.25,.887), "coal", caps=True)
    for side in (-1, 1):
        z = -.155
        a, b, c = (side*.40,.88,z), (side*.389,1.28,z), (side*.235,1.43,z)
        beam(a,b,.092,.115,"iron")
        beam(b,c,.085,.110,"iron")
        beam(c,(side*.132,1.43,z),.071,.099,"iron edge")
        beam((side*.365,1.16,z+.065),(side*.376,.99,z+.065),.073,.023,"cloth")
    # Suspended ember above the basin and small facets in the coals.
    band(5, (0,1.053), (.057,1.178), "ember")
    band(5, (.057,1.178), (0,1.285), "ember core")
    for x,z in [(-.10,.04),(.13,.05),(.065,-.13),(-.055,-.15),(-.146,-.04),(.006,.12)]:
        band(5, (.031,.888), (.016,.918), "ember", (x,z), caps=True)
    # Hot metal seams on the two front faces.
    for a,b,c in [((-.20,.24,.405),(-.13,.37,.453),(-.16,.52,.424)),
                  ((.19,.31,.409),(.24,.43,.378),(.218,.54,.39))]:
        beam(a,b,.013,.012,"ember")
        beam(b,c,.009,.012,"ember")
    beam((-.36,.89,.15),(-.15,.89,.29),.035,.035,"iron edge")
    beam((-.16,.89,.253),(-.085,.89,.23),.065,.071,"iron")


def glb():
    forge()
    data, views, accessors, primitives, materials = bytearray(), [], [], [], []
    def accessor(values, size, kind):
        start = len(data)
        for value in values:
            data.extend(struct.pack("<" + "f" * size, *value))
        views.append({"buffer": 0, "byteOffset": start, "byteLength": len(data) - start, "target": 34962})
        accessors.append({"bufferView": len(views)-1, "componentType": 5126, "count": len(values), "type": kind,
                          "min": [min(axis) for axis in zip(*values)], "max": [max(axis) for axis in zip(*values)]})
        return len(accessors)-1
    for name, vertices in faces.items():
        positions, normals, uvs = [], [], []
        for i in range(0,len(vertices),3):
            a,b,c = vertices[i:i+3]
            u, v = [y-x for x,y in zip(a,b)], [y-x for x,y in zip(a,c)]
            n = (u[1]*v[2]-u[2]*v[1], u[2]*v[0]-u[0]*v[2], u[0]*v[1]-u[1]*v[0])
            length = math.sqrt(sum(x*x for x in n))
            if length < 1e-8:
                continue
            positions += [a,b,c]
            normals += [tuple(x/length for x in n)] * 3
            uvs += [(0.,0.),(1.,0.),(1.,1.)]
        primitives.append({"attributes": {"POSITION": accessor(positions,3,"VEC3"), "NORMAL": accessor(normals,3,"VEC3"),
                                           "TEXCOORD_0": accessor(uvs,2,"VEC2")}, "material": len(materials)})
        material = {"name":name,"doubleSided":True,"pbrMetallicRoughness":{"baseColorFactor":[*colors[name],1],"roughnessFactor":.77}}
        if name.startswith("ember"):
            material["emissiveFactor"] = list(colors[name])
        materials.append(material)
    doc = {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0}],
           "meshes":[{"name":"Ember Crucible","primitives":primitives}],"materials":materials,
           "buffers":[{"byteLength":len(data)}],"bufferViews":views,"accessors":accessors}
    description = json.dumps(doc,separators=(",",":")).encode("utf-8")
    description += b" " * (-len(description) % 4)
    payload = struct.pack("<I4s",len(description),b"JSON") + description
    payload += struct.pack("<I4s",len(data),b"BIN\0") + data
    MODEL.parent.mkdir(parents=True,exist_ok=True)
    MODEL.write_bytes(struct.pack("<4sII",b"glTF",2,12+len(payload))+payload)


def sprite():
    def chunk(tag, data):
        return struct.pack(">I",len(data))+tag+data+struct.pack(">I",zlib.crc32(tag+data))
    n = 32
    rows = bytearray()
    for y in range(n):
        rows.append(0)
        for x in range(n):
            distance = math.hypot((x+0.5-n/2)/(n/2),(y+0.5-n/2)/(n/2))
            alpha = round(255 * max(0, 1-distance)**1.8)
            rows.extend((255,255,255,alpha))
    SPARK.parent.mkdir(parents=True,exist_ok=True)
    SPARK.write_bytes(b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">IIBBBBB",n,n,8,6,0,0,0))+
                      chunk(b"IDAT",zlib.compress(rows))+chunk(b"IEND",b""))


if __name__ == "__main__":
    glb()
    sprite()
