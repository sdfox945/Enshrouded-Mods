"""Render the shipping GLBs and Kiln maps with Blender 4.5 in background mode."""

import argparse
import json
import sys
from pathlib import Path

import bpy
from mathutils import Vector


ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "assets"
BLOCKS = json.loads((ROOT / "blocks/lantern-materials.json").read_text())["materials"]
STEPS = json.loads((ASSETS / "cook.json").read_text())["steps"]


def material(name):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    block = BLOCKS[name]
    result = bpy.data.materials.new(name)
    result.use_nodes = True
    graph = result.node_tree
    shader = graph.nodes.get("Principled BSDF")

    def texture(path, colorspace):
        node = graph.nodes.new("ShaderNodeTexImage")
        node.image = bpy.data.images.load(str(ROOT / path), check_existing=True)
        node.image.colorspace_settings.name = colorspace
        return node.outputs["Color"]

    def connect(node, socket, output):
        graph.links.new(output, node.inputs[socket])

    packed = graph.nodes.new("ShaderNodeSeparateColor")
    connect(packed, "Color", texture(block["params"], "Non-Color"))
    connect(shader, "Metallic", packed.outputs["Red"])
    connect(shader, "Roughness", packed.outputs["Green"])
    diffuse = graph.nodes.new("ShaderNodeMixRGB")
    diffuse.blend_type = "MULTIPLY"
    diffuse.inputs[0].default_value = 1.
    connect(diffuse, 1, texture(block["albedo"], "sRGB"))
    connect(diffuse, 2, packed.outputs["Blue"])
    connect(shader, "Base Color", diffuse.outputs["Color"])
    normal = graph.nodes.new("ShaderNodeNormalMap")
    connect(normal, "Color", texture(block["normal"], "Non-Color"))
    connect(shader, "Normal", normal.outputs["Normal"])
    if "emissive" in block:
        glow = block["emissive"]
        tint = graph.nodes.new("ShaderNodeMixRGB")
        tint.blend_type = "MULTIPLY"
        tint.inputs[0].default_value = 1.
        connect(tint, 1, texture(glow["map"], "Non-Color"))
        rgb = bytes.fromhex(glow["color"][1:])
        tint.inputs[2].default_value = [*((v / 255.) ** 2.2 for v in rgb), 1.]
        connect(shader, "Emission Color", tint.outputs[0])
        shader.inputs["Emission Strength"].default_value = glow["strength"]
    return result


def load_mesh(step):
    bpy.ops.import_scene.gltf(filepath=str(ASSETS / step["gltf"]))
    obj, = [o for o in bpy.context.selected_objects if o.type == "MESH"]
    obj.scale = (10, 10, 10)
    for slot in obj.material_slots:
        key = slot.material.name.split(".")[0]
        slot.material = material(step["materialMap"][key])
    return obj


def aim(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


def area_light(position, color, power, width, height):
    bpy.ops.object.light_add(type="AREA", location=position)
    lamp = bpy.context.object
    lamp.data.shape = "RECTANGLE"
    lamp.data.size = width
    lamp.data.size_y = height
    lamp.data.color = color
    lamp.data.energy = power
    aim(lamp, (0, 0, -1.1))


def setup():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 4
    scene.cycles.seed = 73
    scene.render.use_persistent_data = True
    gpu = bpy.context.preferences.addons["cycles"].preferences
    if any(d.type == "OPTIX" for d in gpu.get_devices_for_type("OPTIX")):
        gpu.compute_device_type = "OPTIX"
        for device in gpu.devices:
            device.use = device.type == "OPTIX"
        scene.cycles.device = "GPU"
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.world = bpy.data.worlds.new("Studio")
    scene.world.color = (.27, .285, .32)
    bpy.ops.object.camera_add(location=(3.25, -8, 1.08))
    scene.camera = bpy.context.object
    scene.camera.data.type = "ORTHO"
    bpy.ops.mesh.primitive_plane_add(size=200, location=(0, 0, -1.851))
    floor = bpy.context.object
    slate = bpy.data.materials.new("Honed slate")
    slate.diffuse_color = (.037, .036, .035, 1)
    slate.roughness = .75
    floor.data.materials.append(slate)
    area_light((-3.4,-3.8,3.6), (1.,.82,.63), 420, 3.4, 2.7)
    area_light((2.8,-2.4,1.), (.72,.85,1.), 155, 1.15, 3.5)
    area_light((-1.8,2.7,1.9), (1.,.72,.46), 310, 1.4, 2.6)
    area_light((.8,2.2,3.8), (.71,.85,1.), 210, 3.1, 1.25)
    return scene, floor


def render(scene, path, size, icon=False):
    scene.render.film_transparent = icon
    scene.render.resolution_x = scene.render.resolution_y = size
    scene.camera.data.ortho_scale = 2.43 if icon else 2.18
    aim(scene.camera, (.04, 0, -.82) if icon else (0, 0, -.98))
    scene.render.filepath = str(path.resolve())
    bpy.ops.render.render(write_still=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--review-dir", type=Path)
    parser.add_argument("--size", type=int, default=768)
    parser.add_argument("--samples", type=int, default=32)
    parser.add_argument("--tiers", nargs="+", default=["b1", "b2", "b3", "camp", "shroud", "guardian", "wayfarer", "arcanist"])
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    scene, floor = setup()
    scene.cycles.samples = args.samples
    clip = load_mesh(next(step for step in STEPS if step["gltf"] == "src/clip.glb"))
    if args.review_dir:
        args.review_dir.mkdir(parents=True, exist_ok=True)
    for tier in args.tiers:
        variants = [step for step in STEPS if step["gltf"] == f"src/{tier}.glb"]
        for step in variants:
            lit = step["materialMap"]["glass"].endswith(".glow")
            obj = load_mesh(step)
            if args.review_dir:
                clip.hide_render = True
                floor.hide_render = False
                state = "lit" if lit else "extinguished"
                render(scene, args.review_dir / f"{tier}-{state}.png", args.size)
            if lit:
                clip.hide_render = False
                floor.hide_render = True
                render(scene, ASSETS / "src" / f"{tier}.png", 256, icon=True)
            bpy.data.objects.remove(obj, do_unlink=True)


if __name__ == "__main__":
    main()
