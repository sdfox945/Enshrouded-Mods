"""Export a separate, offline Kiln animation test. Never modifies the live model recipe."""
from pathlib import Path
import json
import math
import struct
import sys


MOD = Path(__file__).resolve().parents[1]


def rig(ground):
    src = "arcanist-ground" if ground else "arcanist"
    data = (MOD / "assets/src" / (src + ".glb")).read_bytes()
    size, chunk = struct.unpack_from("<I4s", data, 12)
    assert chunk == b"JSON" and data[24 + size:28 + size] == b"BIN\0"
    doc = json.loads(data[20:20+size])
    assert len(doc["nodes"]) == len(doc["meshes"]) == len(doc["buffers"]) == 1
    buf = bytearray(data[28+size:][:doc["buffers"][0]["byteLength"]])

    def add(rows, fmt, kind, **bounds):
        buf.extend(b"\0" * (-len(buf) % 4))
        offset = len(buf)
        pack = struct.Struct("<" + fmt)
        for row in rows:
            buf.extend(pack.pack(*row))
        doc["bufferViews"].append(dict(buffer=0, byteOffset=offset, byteLength=len(buf)-offset))
        doc["accessors"].append(dict(bufferView=len(doc["bufferViews"])-1, count=len(rows),
                                     componentType=5121 if fmt=="4B" else 5126, type=kind, **bounds))
        return len(doc["accessors"])-1

    # Y-up in metres. The anchor never receives animation or root motion.
    scale = 1.5 if ground else 1.
    pivot = -.111 * scale
    doc["nodes"][0]["skin"] = 0
    doc["nodes"] += [dict(name="Anchor", children=[2]), dict(name="Cage", children=[3]),
                     dict(name="Crystal", translation=[0,pivot,0])]
    doc["scenes"][doc["scene"]]["nodes"].append(1)
    def inverse(y):
        return (1,0,0,0, 0,1,0,0, 0,0,1,0, 0,-y,0,1)
    bind = add([inverse(0), inverse(0), inverse(pivot)], "16f", "MAT4")
    doc["skins"] = [dict(joints=[1,2,3], skeleton=1, inverseBindMatrices=bind)]
    crystal_parts = 0
    for primitive in doc["meshes"][0]["primitives"]:
        attrib = primitive["attributes"]
        crystal = doc["materials"][primitive["material"]]["name"]=="glass"
        crystal_parts += int(crystal)
        count = doc["accessors"][attrib["POSITION"]]["count"]
        attrib["JOINTS_0"] = add([(2 if crystal else 1,0,0,0)]*count,"4B","VEC4")
        attrib["WEIGHTS_0"] = add([(1,0,0,0)]*count,"4f","VEC4")
    assert crystal_parts == 1

    doc["animations"] = []
    def clip(name, duration, envelope, cycle):
        anim = dict(name=name, samplers=[], channels=[])
        doc["animations"].append(anim)
        frames = duration * 30
        clock = add([(i/30,) for i in range(frames+1)],"f","SCALAR",min=[0.],max=[duration])
        def track(node, path, fn):
            values = [fn(i/frames) for i in range(frames+1)]
            n = len(values[0])
            out = add(values,f"{n}f",f"VEC{n}")
            anim["channels"].append(dict(sampler=len(anim["samplers"]), target=dict(node=node,path=path)))
            anim["samplers"].append(dict(input=clock,output=out,interpolation="LINEAR"))
        def yaw(turns):
            return (0,math.sin(math.pi*turns),0,math.cos(math.pi*turns))
        if ground:
            track(2,"translation",lambda u: (0,envelope(u)*(.25 + .02*math.sin(math.tau*4*u)*cycle),0))
            if cycle:
                track(2,"rotation",lambda u:yaw(u))
        if cycle:
            track(3,"translation",lambda u:(0,pivot+.002*scale*math.sin(math.tau*6*u),0))
            track(3,"rotation",lambda u:yaw((-2 if ground else 1)*u))
    def ease(u):
        return u*u*(3.-2.*u)
    if ground:
        clip("Rise",2,ease,False)
        clip("Land",2,lambda u:ease(1-u),False)
    clip("Hover" if ground else "Float",16,lambda u:1.,True)
    doc["buffers"][0]["byteLength"]=len(buf)
    header = json.dumps(doc,separators=(",",":")).encode()
    header += b" " * (-len(header)%4)
    return (struct.pack("<4sIII4s",b"glTF",2,28+len(header)+len(buf),len(header),b"JSON")
            + header + struct.pack("<I4s",len(buf),b"BIN\0") + buf)


def export(dest):
    if dest.is_relative_to(MOD):
        raise ValueError("Use an external scratch directory to avoid packaging test assets")
    src = dest/"assets/src"
    src.mkdir(parents=True,exist_ok=True)
    steps = []
    for name, clips in [("worn", ["Float"]), ("deployed", ["Hover","Rise","Land"])]:
        file = f"src/{name}.glb"
        (src/f"{name}.glb").write_bytes(rig(name=="deployed"))
        steps.append(dict(op="skeleton",name=name,gltf=file))
        steps.append(dict(op="clips",skeleton=name,gltf=file,
                          clips={c.lower():dict(animation=c,loop=c in ("Hover","Float")) for c in clips}))
        # The graph exercises idle playback only. Rise and Land require client transition control.
        steps.append(dict(op="graph",name=name,skeleton=name,
                          states=dict(idle=dict(engine="Idle",clip=clips[0].lower()))))
    recipe=dict(format=1,mod="arcanist-motion-probe",tool="animcook",steps=steps)
    (dest/"assets/cook.json").write_text(json.dumps(recipe,indent=2)+"\n",encoding="utf8")


if __name__=="__main__":
    export(Path(sys.argv[1]).resolve())
