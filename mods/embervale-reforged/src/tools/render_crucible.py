"""Blender 4.5 background renderer. Pass -- OUTPUT_DIRECTORY [tier] [series|icon] after -P script."""
import bpy
import json
import math
from mathutils import Vector
from pathlib import Path
import sys

root = Path(__file__).resolve().parents[1]
args = sys.argv[sys.argv.index("--")+1:]
out = Path(args[0]).resolve()
out.mkdir(exist_ok=True, parents=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.engine = "CYCLES"
tier = int(args[1]) if len(args)>1 and args[1].isdigit() else 5
station = "celestium-still" if tier==10 else f"still-{tier}"
scene.cycles.samples = 5
scene.cycles.use_denoising = True
scene.cycles.max_bounces = 4
scene.render.threads_mode = 'FIXED'
scene.render.threads = 2
scene.render.image_settings.file_format = 'PNG'
scene.render.image_settings.color_mode = 'RGBA'
scene.world = bpy.data.worlds.new("Workshop")
scene.world.use_nodes=True
bg = scene.world.node_tree.nodes.get("Background")
scene.view_settings.view_transform='AgX'
scene.view_settings.look='AgX - Medium High Contrast'
bpy.ops.import_scene.gltf(filepath=str(root/"models"/(station+".glb")))
blocks=json.loads((root/"blocks/models_ember-crucible.materials.json").read_text())["materials"]


blocks.update(json.loads((root/"blocks/tiers.materials.json").read_text())["materials"])
blocks.update(json.loads((root/"blocks/ascendant.materials.json").read_text())["materials"])
mapping = next(s["materialMap"] for s in json.loads((root/"assets/cook.json").read_text())["steps"] if s["name"]=="models/"+station)

def linear(hexcode):
    return [pow(int(hexcode[i:i+2],16)/255, 2.2) for i in (1,3,5)] + [1]


for mat in list(bpy.data.materials):
    key=mapping.get(mat.name)
    if key not in blocks:
        continue
    spec=blocks[key]
    mat.use_nodes = True
    tree=mat.node_tree
    shader=tree.nodes.get("Principled BSDF")
    def tex(path, data=False):
        node=tree.nodes.new("ShaderNodeTexImage")
        node.image=bpy.data.images.load(str(root/path))
        if data:
            node.image.colorspace_settings.name="Non-Color"
        return node.outputs[0]
    def connect(output, input_name):
        tree.links.new(output,shader.inputs[input_name])
    if "albedo" in spec:
        connect(tex(spec["albedo"]), "Base Color")
        params=tree.nodes.new("ShaderNodeSeparateColor")
        tree.links.new(tex(spec["params"],True),params.inputs[0])
        connect(params.outputs[0],"Metallic")
        connect(params.outputs[1],"Roughness")
        normal=tree.nodes.new("ShaderNodeNormalMap")
        tree.links.new(tex(spec["normal"],True),normal.inputs["Color"])
        connect(normal.outputs[0],"Normal")
    else:
        shader.inputs["Base Color"].default_value=linear(spec["tint"])
        shader.inputs["Metallic"].default_value=spec.get("metallic",0)
        shader.inputs["Roughness"].default_value=spec["roughness"]
    if "emissive" in spec:
        e=spec["emissive"]
        shader.inputs["Emission Color"].default_value=linear(e["color"])
        shader.inputs["Emission Strength"].default_value=e["strength"]*3.6
        if "map" in e:
            mult=tree.nodes.new("ShaderNodeMath")
            mult.operation="MULTIPLY"
            tree.links.new(tex(e["map"], True),mult.inputs[0])
            mult.inputs[1].default_value=e["strength"]*1.25
            connect(mult.outputs[0],"Emission Strength")

focus = Vector((0,0,.94 if tier==11 else .805))
def light(pos, color, size, kind='AREA'):
    bpy.ops.object.light_add(type=kind,location=pos)
    obj=bpy.context.object
    obj.data.color=color
    obj.rotation_euler=(focus-obj.location).to_track_quat('-Z','Y').to_euler()
    if kind=='AREA':
        obj.data.shape='DISK'
        obj.data.size=size
    else:
        obj.data.shadow_soft_size=size
    return obj.data

key=light((-2,-2,3.1),(.84,.90,1),2.5)
rim=light((1,1.3,2.35),(1,.72,.44),1.4)
fill=light((2,-2,.9),(1,.89,.77),2.0)
fire=light((0,0,1.026),(1,.235,.025),.135,"POINT")
bpy.ops.object.camera_add()
cam=scene.camera=bpy.context.object
cam.data.type="ORTHO"
cam.data.ortho_scale=1.88
bpy.ops.mesh.primitive_plane_add(size=120, location=(0,0,-.002))
floor=bpy.context.object
floor_mat=bpy.data.materials.new("Backdrop")
floor_mat.diffuse_color=(.042,.037,.044,1)
floor.data.materials.append(floor_mat)

def render(name, angle, altitude, ambient, lights, icon=False):
    cam.location=focus+Vector((math.sin(angle)*4,-math.cos(angle)*4,altitude))
    cam.rotation_euler=(focus-cam.location).to_track_quat('-Z','Y').to_euler()
    bg.inputs[0].default_value=(.58,.67,1,1)
    bg.inputs[1].default_value=ambient
    key.energy, rim.energy, fill.energy, fire.energy = lights
    fire.energy *= .32
    scene.render.resolution_x=512 if icon else 540
    scene.render.resolution_y=512 if icon else 630
    scene.render.film_transparent=icon
    floor.hide_render=icon
    scene.render.filepath=str(root/"assets/icons"/(("ember-crucible" if tier==5 else f"ember-crucible-{tier}")+".png") if icon else out/(name+".png"))
    bpy.ops.render.render(write_still=True)


if "motion" in args:
    # Replay the very same quaternions and lift samples emitted by the managed motion checks.
    from mathutils import Quaternion
    frames=json.loads((out.parent/"layouts"/f"motion-{tier}.json").read_text())
    finishes={mat.name:mat for mat in bpy.data.materials}
    for obj in list(scene.objects):
        if obj.type=="MESH" and obj!=floor:
            bpy.data.objects.remove(obj,do_unlink=True)
    def part(key):
        bpy.ops.import_scene.gltf(filepath=str(root/"models"/(key+".glb")))
        obj=bpy.context.selected_objects[0]
        for slot in obj.material_slots:
            slot.material=finishes[slot.material.name.split(".")[0]]
        obj.rotation_mode="QUATERNION"
        return obj
    part(f"ember-crucible-{tier}")
    names=["orbit-heart","orbit-inner","orbit-outer","orbit-ice","orbit-sky"]
    names.extend(f"heart-{i}" for i in range(1,10))
    names.extend(["moon-8","moon-9","asc-heart","asc-sol","asc-luna","asc-dawn",
                  "asc-blue","asc-teal","asc-amber","asc-violet","asc-drive","asc-pulse"])
    actors=[part(names[entry["Mesh"]]) for entry in frames[0]]
    scene.render.resolution_x=448 if tier==11 else 320
    scene.render.resolution_y=512 if tier==11 else 344
    scene.render.use_persistent_data=True
    scene.cycles.samples=3
    scene.cycles.max_bounces=2
    focus=Vector((0,0,.95 if tier==11 else 1.19))
    cam.data.ortho_scale=2.17 if tier==11 else 1.32
    cam.location=focus+Vector((-.4,-4,1.0))
    cam.rotation_euler=(focus-cam.location).to_track_quat('-Z','Y').to_euler()
    bg.inputs[0].default_value=(.58,.67,1,1)
    bg.inputs[1].default_value=.26
    key.energy,rim.energy,fill.energy,fire.energy=(178,112,70,2.8)
    for index,frame in enumerate(frames):
        for actor,pose in zip(actors,frame):
            actor.location=(pose["X"],-pose.get("Z",0),pose["Height"])
            actor.rotation_quaternion=Quaternion(pose["Rotation"])
        scene.render.filepath=str(out/f"{tier}-{index:03d}.png")
        bpy.ops.render.render(write_still=True)
elif "draft" in args:
    if tier==11: cam.data.ortho_scale=2.2
    scene.cycles.samples = 3
    render(f"draft-{tier}",-.14,1.15,.38,(210,154,105,8))
elif "series" in args:
    cam.data.ortho_scale=2.20 if tier==11 else 1.88
    render("icon",-.195,1.22,.48,(310,192,126,10),True)
    cam.data.ortho_scale=2.20 if tier==11 else 1.88
    render(f"front-{tier}",0,1.05,.44,(235,145,94,8))
    render(f"day-{tier}",-.62,1.15,.58,(260,179,125,6))
    key.color=(1,.68,.42)
    render(f"warm-{tier}",-.21,1.15,.17,(115,90,36,12))
    render(f"night-{tier}",-.21,1.15,.045,(21,19,7,10))
    if tier in (1,4,6,8,9,10,11):
        key.color=(.84,.90,1)
        render(f"rear-{tier}",2.95,1.15,.36,(190,105,86,7))
        render(f"side-{tier}",1.17,1.48,.36,(190,105,86,7))
    if tier==11:
        render("elevated-11",.44,3.9,.38,(190,138,86,7))
        focus=Vector((0,0,1.34))
        cam.data.ortho_scale=.92
        render("detail-11",-.17,.66,.32,(175,113,70,6))
elif "icon" in args:
    cam.data.ortho_scale=2.20 if tier==11 else 1.88
    render("icon",-.195,1.22,.48,(310,192,126,10),True)
else:
    render("front",.02,1.10,.35,(230,150,80,7))
    render("side",1.12,1.52,.68,(310,184,155,5))
    render("rear",2.99,1.18,.32,(212,195,93,8))
    render("night",-.66,1.03,.066,(50,19,14,12))
    render("dark",.26,1.48,.04,(22,18,8,12))


if "icon" in args or "series" in args:
    import hashlib
    seal = root.parent / "tests/icon-sources.json"
    hashes = json.loads(seal.read_text()) if seal.exists() else {}
    icon_name = "ember-crucible" if tier==5 else f"ember-crucible-{tier}"
    materials = sorted([*root.glob("blocks/*.materials.json"), *root.glob("models/forge/*.png")])
    if tier!=11: materials=[p for p in materials if p.name not in ("ascendant.materials.json","asc-bronze.png")]
    hashes[str(tier)] = dict(
        icon=hashlib.sha256((root/"assets/icons"/(icon_name+".png")).read_bytes()).hexdigest(),
        model=hashlib.sha256((root/"models"/(station+".glb")).read_bytes()).hexdigest(),
        materials=hashlib.sha256(b"".join(path.read_bytes() for path in materials)).hexdigest())
    seal.write_text(json.dumps(hashes,indent=2)+"\n")
