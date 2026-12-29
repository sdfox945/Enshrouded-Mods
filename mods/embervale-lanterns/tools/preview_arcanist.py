"""Blender-only motion study using both Arcanist GLBs. Run after build_model.py."""

import math
import json
from math import sin, cos, tau
from pathlib import Path
import sys

import bpy
import bmesh
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from render_lanterns import STEPS, aim, load_mesh, setup


def empty(name, location):
    obj = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(obj)
    obj.location = location
    return obj


def extract_crystal(body, factor):
    crystal = body.copy()
    crystal.data = body.data.copy()
    bpy.context.collection.objects.link(crystal)
    for obj, keep in ((crystal, True), (body, False)):
        mesh = bmesh.new()
        mesh.from_mesh(obj.data)
        discard = [f for f in mesh.faces if (obj.material_slots[f.material_index].name == "arcanist.glow") != keep]
        bmesh.ops.delete(mesh, geom=discard, context="FACES")
        if keep:
            for vertex in mesh.verts:
                vertex.co.z += .111 * factor
        mesh.to_mesh(obj.data)
        mesh.free()
    crystal.parent = body.parent
    crystal.location.z = -1.11 * factor
    return crystal


def radiance(name, color):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    shader = nodes.new("ShaderNodeEmission")
    shader.inputs["Color"].default_value = (*color, 1)
    mat.node_tree.links.new(shader.outputs[0], nodes["Material Output"].inputs["Surface"])
    return mat


def stroke(parent, points, color, radius):
    shape = bpy.data.curves.new("Stroke", "CURVE")
    shape.dimensions = "3D"
    shape.bevel_depth = radius
    shape.bevel_resolution = 1
    line = shape.splines.new("POLY")
    line.points.add(len(points)-1)
    for p, xyz in zip(line.points, points):
        p.co = (*xyz, 1)
    obj = bpy.data.objects.new("Etching", shape)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(color)
    obj.parent = parent
    return obj


def cycle_key(obj, prop):
    obj.keyframe_insert(data_path=prop)


def lantern(mode, x, height, scale):
    part = "arcanist-ground" if mode == "ground" else "arcanist"
    step = next(s for s in STEPS if s["gltf"] == f"src/{part}.glb" and s["materialMap"]["glass"] == "arcanist.glow")
    pivot = empty(mode, (x, 0, height))
    body = load_mesh(step)
    body.parent = pivot
    crystal = extract_crystal(body, scale)
    bpy.ops.object.light_add(type="POINT")
    lamp = bpy.context.object
    lamp.parent = pivot
    lamp.location = (0, -.24 * scale, -1.11 * scale)
    lamp.data.shadow_soft_size = .32
    lamp.data.color = (.49,.20,1.)
    if mode == "worn":
        # The reference stays lit while the placed lantern switches off. Keep
        # the rune material on the cage and the crystal on the same local set.
        for index, slot in enumerate(crystal.material_slots):
            if slot.name in {"arcanist.glow", "arcanist.rune-glow"}:
                local = slot.material.copy()
                slot.material = local
                body.material_slots[index].material = local
        clip = load_mesh(next(s for s in STEPS if s["gltf"] == "src/clip.glb"))
        clip.location = pivot.location
        # A fixed horizontal strap supports the full-size bail in the reference view.
        bpy.ops.mesh.primitive_cube_add(location=(x+.73,.16,height+.03), scale=(1.17,.08,.17))
        leather = bpy.data.materials.new("Display strap")
        leather.diffuse_color = (.075,.029,.014,1)
        bpy.context.object.data.materials.append(leather)
        bevel = bpy.context.object.modifiers.new("Edge", "BEVEL")
        bevel.width = .035
        bevel.segments = 3
    return pivot, crystal, lamp


def eased(t):
    t = min(1., max(0., t))
    return t*t*(3-2*t)


def main():
    destination = Path(sys.argv[sys.argv.index("--")+1]).resolve()
    trace = json.loads(Path(sys.argv[sys.argv.index("--trace")+1]).read_text()) if "--trace" in sys.argv else None
    scene, floor = setup()
    floor.location.z = 0
    scene.world.color = (.034,.038,.06)
    for obj in scene.objects:
        if obj.type == "LIGHT":
            obj.location.z += 3.6
            obj.data.energy *= .58
            aim(obj, (0,0,2.5))
    scene.camera.location = (1.1, -15, 7.1)
    aim(scene.camera,(0,0,2.79))
    scene.camera.data.ortho_scale = 8.8
    scene.render.resolution_x, scene.render.resolution_y = 960, 720
    scene.render.fps = 20
    scene.frame_start, scene.frame_end = 1, 220
    scene.cycles.samples = 5
    scene.cycles.max_bounces = 2
    scene.render.image_settings.file_format = "FFMPEG"
    scene.render.ffmpeg.format = "MPEG4"
    scene.render.ffmpeg.codec = "H264"
    scene.render.ffmpeg.constant_rate_factor = "HIGH"
    scene.render.filepath = str(destination)
    worn, core, inner = lantern("worn", -2.1, 3.89, 1)
    placed, gem, pulse = lantern("ground", 1.44, 2.775, 1.5)
    glyph = radiance("Sigil", (.36,.13,.91))
    # Match the additive game sprite. Zero emission alone leaves opaque black curves.
    nodes = glyph.node_tree.nodes
    blend = nodes.new("ShaderNodeAddShader")
    clear = nodes.new("ShaderNodeBsdfTransparent")
    glyph.node_tree.links.new(clear.outputs[0], blend.inputs[0])
    glyph.node_tree.links.new(nodes["Emission"].outputs[0], blend.inputs[1])
    glyph.node_tree.links.new(blend.outputs[0], nodes["Material Output"].inputs["Surface"])
    orbit = [radiance("Violet", (.49,.20,1)), radiance("Ice", (.18,.54,1))]
    etching = empty("Anchored circle", (1.44,0,.009))
    for radius in (1.51,1.43,1.01):
        points = [(radius*cos(tau*i/100),radius*sin(tau*i/100),0) for i in range(101)]
        stroke(etching, points, glyph, .008)
    for i in range(12):
        a = i*tau/12
        stroke(etching, [(r*cos(a+d),r*sin(a+d),0) for r,d in
                         ((1.15,-.07),(1.35,0),(1.15,.07),(1.21,0),(1.15,-.07))],glyph,.012)
    for start in (0,1):
        stroke(etching,[(cos(tau*(2*i+start)/6), sin(tau*(2*i+start)/6),0) for i in range(4)],glyph,.008)
    dust = []
    for i in range(20):
        bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=1, radius=1)
        mote = bpy.context.object
        mote.data.materials.append(orbit[i%2])
        mote.parent = worn if i < 6 else placed
        dust.append(mote)
    wisps=[]
    for i in range(2):
        wisp = stroke(placed,[(1.02*cos(t*.055),1.02*sin(t*.055),-2.18+t*.042) for t in range(14)],orbit[i],.008)
        for j, point in enumerate(wisp.data.splines[0].points):
            point.radius = sin(math.pi*j/13)
        wisps.append(wisp)
    spin = 0.
    crystal_spin = 0.
    for frame in range(1,scene.frame_end+1):
        scene.frame_set(frame)
        t = (frame-1)/scene.render.fps
        pose = trace[frame-1] if trace else None
        light = pose["Fade"] if pose else eased((t-.45)/.9) * (1-eased((t-7.7)/1.45))
        lift = eased((t-.68)/1.9) * (1-eased((t-7.6)/2.05))
        swing = .035*sin(t*2.22)
        worn.rotation_euler = (0, .22+swing, -.13)
        cycle_key(worn, "rotation_euler")
        core.rotation_euler.z = pose["wornSpin"] if pose else t*.56
        core.location.z = -1.11+(10*pose["wornBob"] if pose else .022*sin(t*2.1))
        cycle_key(core, "rotation_euler")
        cycle_key(core, "location")
        placed.location.z = 2.775 + (10*pose["Height"] if pose else lift*(2.47 + .225*sin(1.62*t)))
        spin += .41 * lift / scene.render.fps
        placed.rotation_euler.z = pose["Yaw"] if pose else spin
        cycle_key(placed,"location")
        cycle_key(placed,"rotation_euler")
        crystal_spin -= .62 * light / scene.render.fps
        gem.rotation_euler.z = pose["Spin"] if pose else crystal_spin
        gem.location.z = -1.665 + (10*pose["Bob"] if pose else .038 * sin(2.2*t) * lift)
        cycle_key(gem,"rotation_euler")
        cycle_key(gem,"location")
        strength = 1 + .16*sin(2.5*t)
        for obj, active, power in ((core, 1, 7), (gem,light,12)):
            if pose:
                strength = pose["wornPulse"] if obj == core else (pose["Glow"]/light if light else 0)
            for slot in obj.material_slots:
                mat = slot.material
                if ".glow" in mat.name or "rune-glow" in mat.name:
                    socket = mat.node_tree.nodes["Principled BSDF"].inputs["Emission Strength"]
                    socket.default_value = active * strength * (1.75 if "rune" in mat.name else 3.25)
                    cycle_key(socket,"default_value")
            lamp = inner if obj == core else pulse
            lamp.data.energy = (1 if obj == core else int(pose["lit"]))*power if pose else active*strength*power
            cycle_key(lamp.data,"energy")
        etching.rotation_euler.z = math.radians(7.5)*t if pose else .16*t
        etching.scale = (1 if pose else max(.0001,light),)*3
        cycle_key(etching,"rotation_euler")
        cycle_key(etching,"scale")
        for i,mote in enumerate(dust):
            angle=i*2.39 + (.62+.06*(i%4))*t
            r=(.48 if i<6 else 1.00) + .13*sin(i+t)
            mote.location=(r*cos(angle),r*sin(angle),(-1.05 if i<6 else -1.64)+(.37 if i<6 else .93)*sin(i*5+t*.76))
            factor = 1 if i < 6 else light
            mote.scale=(.00001+(.012 if i<6 else .022)*factor*(.65+.35*sin(t*2+i)),)*3
            cycle_key(mote,"location")
            cycle_key(mote,"scale")
        for i, wisp in enumerate(wisps):
            wisp.rotation_euler.z=i*math.pi+t*1.12
            wisp.data.bevel_depth=.012*light*max(0,sin(1.85*t+i*math.pi))**3 + .000001
            if pose:
                wisp.rotation_euler.z = -pose["Yaw"] + i*math.pi + pose["Phase"]*tau*3/16
                wisp.data.bevel_depth = .013*light+.000001
                wisp.location.z = .36 + .39*sin(2*pose["Phase"]*tau*3/16+i*math.pi)
                cycle_key(wisp,"location")
            cycle_key(wisp,"rotation_euler")
            cycle_key(wisp.data,"bevel_depth")
        for i,mat in enumerate(orbit+[glyph]):
            socket=mat.node_tree.nodes["Emission"].inputs["Strength"]
            socket.default_value=4.5 if i<2 else (.47 if pose else .98)*light*strength
            cycle_key(socket,"default_value")
    if destination.suffix.lower() == ".blend":
        scene.frame_set(89)
        scene.render.filepath = "//Arcanist-motion-study.mp4"
        bpy.ops.file.pack_all()
        bpy.ops.wm.save_as_mainfile(filepath=str(destination), compress=True)
    elif "--still" in sys.argv:
        scene.frame_set(89)
        scene.cycles.samples = 18
        scene.render.resolution_percentage = 150
        scene.render.image_settings.file_format = "PNG"
        bpy.ops.render.render(write_still=True)
    else:
        bpy.ops.render.render(animation=True)


if __name__ == "__main__":
    main()
