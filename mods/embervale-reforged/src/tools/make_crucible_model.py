"""Regenerate the ten Ember Crucible GLBs and Kiln surface maps. Run with Python + NumPy."""
from collections import defaultdict
import json
import math
import struct
import sys
import zlib

import numpy as np
from crucible_surfaces import ROOT, build

MODEL = ROOT / "models/ember-crucible.glb"
SPARK = ROOT / "vfx/crucible-ember.png"
faces = defaultdict(list)


def face(material, points, uv=None, outward=None):
    p = np.array(points, dtype=float)
    if outward is not None and np.dot(np.cross(p[1]-p[0], p[2]-p[0]), outward) < 0:
        p = p[::-1]
        if uv is not None:
            uv = uv[::-1]
    if uv is None:
        axis = np.argmax(abs(np.cross(p[1]-p[0], p[2]-p[0])))
        uv = np.delete(p, axis, axis=1)*1.8 + .25
    for i in range(1, len(p)-1):
        ids = [0, i, i+1]
        a, b, c = p[ids]
        coords = np.array(uv)[ids]
        e, f = b-a, c-a
        normal = np.cross(e, f)
        if np.linalg.norm(normal) < 1e-10:
            continue
        normal /= np.linalg.norm(normal)
        (du, dv), (su, sv) = coords[1:] - coords[0]
        det = du*sv - dv*su
        if abs(det) < 1e-10:
            raise ValueError(f"Degenerate UV on {material}")
        tangent = (sv*e - dv*f) / det
        tangent /= np.linalg.norm(tangent)
        for point, tex in zip((a,b,c), coords):
            faces[material].append([*point, *normal, *tex, *tangent, np.sign(det)])


def ring(n, radius, height, offset=(0,0), phase=math.pi/6):
    return [(offset[0] + radius*math.cos(i*math.tau/n+phase), height,
             offset[1] + radius*math.sin(i*math.tau/n+phase)) for i in range(n)]


def section(a, b, material, tiled=False, v=(1,0)):
    n = len(a)
    for i in range(n):
        j = (i+1) % n
        lo, hi = (i*4/n, (i+1)*4/n) if tiled else (0,1)
        if not tiled and i%2:
            lo, hi = hi, lo
        face(material, [a[i],b[i],b[j],a[j]], [(lo,v[0]),(lo,v[1]),(hi,v[1]),(hi,v[0])])


def profile(n, steps, bottom=None, top=None):
    previous = None
    for radius, y, material in steps:
        points = ring(n, radius, y)
        if previous is not None:
            section(previous, points, material, n>8)
        elif bottom:
            face(bottom, points)
        previous = points
    if top:
        face(top, points[::-1], [(.5+x/1.08, .5-z/1.08) for x,_,z in points[::-1]])


def bevel_box(center, size, metal, chamfer=.006, angle=0, trim=None):
    # Each face has a flat centre, four chamfers and common corner triangles.
    trim = trim or metal
    rot = np.array([[math.cos(angle),-math.sin(angle),0],
                    [math.sin(angle),math.cos(angle),0],[0,0,1]])
    ext = np.array(size)/2
    def point(sign, axis):
        dims = ext-chamfer
        dims[axis] += chamfer
        return np.array(center) + rot @ (dims*np.array(sign))
    for axis in range(3):
        j,k=(axis+1)%3,(axis+2)%3
        for side in (-1,1):
            normal = rot[:,axis]*side
            quad = [point(np.roll([side,u,v],axis), axis) for u,v in [(-1,-1),(1,-1),(1,1),(-1,1)]]
            face(metal, quad, [(0,1),(1,1),(1,0),(0,0)], normal)
            for second in (-1,1):
                sa,sb = (np.roll([side,second,f],axis) for f in (-1,1))
                face(trim,[point(sa,axis), point(sb,axis), point(sb,j), point(sa,j)],
                     [(0,.1),(1,.1),(1,.15),(0,.15)], normal+rot[:,j]*second)
                if axis == 0:
                    for sign in (sa,sb):
                        face(trim,[point(sign,a) for a in range(3)], outward=rot @ sign)


def stud(x,y,z,side):
    def arc(r, d):
        return [(x + r*math.cos(i*math.pi/6), y + r*math.sin(i*math.pi/6), z+side*d) for i in range(12)]
    for ra, da, rb, db, metal in [(.016,0,.015,.004,"recess"),(.015,.004,.012,.010,"brass"),(.012,.010,.006,.014,"brass")]:
        a,b=arc(ra,da),arc(rb,db)
        for i in range(12):
            j=(i+1)%12
            face(metal,[a[i],a[j],b[j],b[i]],outward=(0,0,side))
    face("brass",arc(.006,.014),outward=(0,0,side))


def forge(tier=5):
    profile(6, [(.503,.051,None),(.526,.061,"brass"),(.526,.082,"brass"),(.504,.094,"brass"),
                (.505,.113,"steel"),(.49,.12,"edge"),(.46,.74,"steel"),(.566,.759,"recess"),
                (.58,.77,"steel"),(.58,.847,"steel"),(.555,.873,"brass"),(.539,.881,"brass")],
            "steel","deck")
    for x in ((-.31,.31) if tier>1 else ()):
        for z in (-.25,.25):
            bevel_box((x,.113,z),(.15,.226,.16),"steel",.009,trim="edge")
            bevel_box((x,.074,z),(.161,.027,.168),"brass",.004)
    profile(48, [(.279,.879,None),(.312,.887,"recess"),(.321,.898,"rim"),(.321,.948,"rim"),
                 (.317,.955,"edge"),(.296,.955,"rim"),(.292,.95,"edge"),(.283,.895,"rim")], top="coal")
    rng = np.random.default_rng(337)
    for r,n in [(0,1),(.084,6),(.173,12),(.246,17)]:
        for i in range(n):
            t = math.tau*i/n + r*5
            pos = r*math.cos(t), r*math.sin(t)
            h = rng.uniform(.928,.972)
            phase = rng.uniform(0,1)
            foot = ring(6,.052,.896,pos,phase)
            crown = ring(6,.032,h-.013,pos,phase+.25)
            section(foot,crown,"coal")
            for j in range(6):
                face(rng.choice(["coal"]*(6 if tier==1 else 4 if tier==2 else 2)+["honey","amber"]),
                     [crown[j], (pos[0],h,pos[1]), crown[(j+1)%6]])
    for sign in (-1,1):
        z = -.155
        if tier==1:
            bevel_box((sign*.392,1.034,z),(.084,.326,.091),"rim",.006)
            bevel_box((sign*.331,1.231,z),(.075,.199,.092),"rim",.006,sign*.7854)
            continue
        # Recessed joint with a narrower diagonal bar under the brass end cap.
        bevel_box((sign*.396,1.082,z),(.097,.41,.117),"arm",.006,trim="edge")
        bevel_box((sign*.315,1.352,z),(.095,.235,.114),"arm",.005,sign*math.pi/4,"edge")
        bevel_box((sign*.201,1.427,z),(.157,.084,.112),"brass",.008)
        bevel_box((sign*.396,1.084,z),(.111,.19,.13),"copper",.006)
        for y in (.993,1.175):
            bevel_box((sign*.396,y,z),(.122,.019,.144),"brass",.003)
        for y in ((1.032,1.136) if tier>2 else ()):
            for side in (-1,1):
                stud(sign*.396,y,z+side*.065,side)
    from craftsmanship import decorate
    decorate(tier, sys.modules[__name__])
    # A short tool bar at the front of the plate, aligned to the angled edge.
    axis = np.array([.866,0,.5])
    right = np.array([-.5,0,.866])
    a = np.array([-.367,.897,.198])
    b = a+axis*.256
    cross = [(-.016,-.016),(.016,-.016),(.016,.016),(-.016,.016)]
    def corners(center):
        return [center+right*u+np.array([0,v,0]) for u,v in cross]
    start, end = corners(a), corners(b)
    face("edge", start, outward=-axis)
    face("edge", end, outward=axis)
    for i in range(4):
        j=(i+1)%4
        face("steel", [start[i],start[j],end[j],end[i]],outward=start[i]+start[j]-2*a)


def glb(materials, geometry_ready=False):
    if not geometry_ready:
        forge()
    data, views, accessors, primitives = bytearray(), [], [], []
    def accessor(values, kind):
        start = len(data)
        data.extend(values.tobytes())
        views.append(dict(buffer=0, byteOffset=start, byteLength=len(data)-start, target=34962))
        accessors.append(dict(bufferView=len(views)-1, componentType=5126, count=len(values), type=kind,
                              min=values.min(axis=0).tolist(),max=values.max(axis=0).tolist()))
        return len(accessors)-1
    for i, name in enumerate(materials):
        verts=np.asarray(faces[name], dtype="<f4")
        attributes = {"POSITION": accessor(verts[:,:3],"VEC3"), "NORMAL": accessor(verts[:,3:6],"VEC3"),
                      "TEXCOORD_0": accessor(verts[:,6:8],"VEC2"), "TANGENT": accessor(verts[:,8:],"VEC4")}
        primitives.append(dict(attributes=attributes, material=i))
    doc = {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0}],
           "meshes":[{"name":"Ember Crucible","primitives":primitives}],"materials":[{"name":k} for k in materials],
           "buffers":[{"byteLength":len(data)}],"bufferViews":views,"accessors":accessors}
    description = json.dumps(doc,separators=(",",":")).encode("utf-8")
    description += b" " * (-len(description) % 4)
    payload = struct.pack("<I4s",len(description),b"JSON") + description
    payload += struct.pack("<I4s",len(data),b"BIN\0") + data
    MODEL.write_bytes(struct.pack("<4sII",b"glTF",2,12+len(payload))+payload)
    print(f"{len(data)//144} triangles, {len(materials)} materials")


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
    build()
    from build_tiers import build as build_series
    build_series()
    if "--sprite" in sys.argv:
        sprite()
