"""Studio studies with the shipping deployed meshes, palettes and Kiln alpha maps.
Run with Blender 4.5 in background mode, passing -- <output directory> [resolution] [motion].
This renderer illustrates the High preset. Runtime exposure and particles vary in game.
"""
import json
import random
import sys
from pathlib import Path
from math import pi, sin, cos, atan2, exp
import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from render_lanterns import ROOT, STEPS, setup, load_mesh, aim

FX = json.loads((ROOT / "blocks/specialty.json").read_text())["vfx"]
LIGHTS = json.loads((ROOT / "blocks/light.json").read_text())["vfx"]
TIERS = {"camp": .75, "shroud": 1.155, "guardian": .915, "wayfarer": 1.08}


def linear(hex_color):
    return [(c / 255)**2.2 for c in bytes.fromhex(hex_color[1:])]


def curve(values, age):
    if not isinstance(values, list):
        return values
    value = age*(len(values)-1)
    i = min(int(value), len(values)-2)
    return values[i] + (values[i+1]-values[i])*(value-i)


def sprite(name, at, age=.5, gain=1., plane="camera", angle=0.):
    p = FX[name]["particles"][0]
    size = curve(p["size"], age)*10
    bpy.ops.mesh.primitive_plane_add(size=size, location=at)
    ob = bpy.context.object
    ob.name = name
    if plane == "camera":
        ob.rotation_euler = bpy.context.scene.camera.rotation_euler.copy()
        ob.rotation_euler.rotate_axis("Z", angle)
    elif plane == "vertical":
        ob.rotation_euler.y = pi / 2
    elif plane == "crest":
        ob.rotation_euler = (atan2(1,.49),0,angle)
    if plane != "camera":
        # The glTF forward axis runs toward -Y. Kiln puts V=0 at +Z.
        for uv in ob.data.uv_layers.active.data:
            uv.uv.y = 1-uv.uv.y
    if "flipbook" in p:
        frame = min(31, int(age*32))
        for uv in ob.data.uv_layers.active.data:
            uv.uv.x = (frame%8 + uv.uv.x)/8
            uv.uv.y = (3-frame//8 + uv.uv.y)/4
    ob.visible_shadow = ob.visible_glossy = ob.visible_diffuse = False
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    tree = mat.node_tree
    tex = tree.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(str(ROOT / p["texture"]), check_existing=True)
    alpha = tree.nodes.new("ShaderNodeMath")
    alpha.operation = "MULTIPLY"
    alpha.inputs[1].default_value = 1.65 * .75 * gain * curve(p["alpha"], age) * p["intensity"]
    tree.links.new(tex.outputs["Alpha"], alpha.inputs[0])
    glow = tree.nodes.new("ShaderNodeEmission")
    color = p["color"]
    if isinstance(color, list):
        color = color[round(age*(len(color)-1))]
    glow.inputs[0].default_value = (*linear(color), 1)
    tree.links.new(alpha.outputs[0], glow.inputs[1])
    add = tree.nodes.new("ShaderNodeAddShader")
    tree.links.new(tree.nodes.new("ShaderNodeBsdfTransparent").outputs[0], add.inputs[0])
    tree.links.new(glow.outputs[0], add.inputs[1])
    tree.links.new(add.outputs[0], tree.nodes["Material Output"].inputs[0])
    ob.data.materials.append(mat)
    return ob, alpha, glow, tex, p


def study(tier, path, size, motion=False):
    scene, floor = setup()
    floor.location.z = 0
    slate = floor.data.materials[0]
    slate.use_nodes = True
    graph = slate.node_tree
    stone = graph.nodes["Principled BSDF"]
    stone.inputs["Base Color"].default_value = (.024,.026,.034,1)
    stone.inputs["Roughness"].default_value = .56
    texture = graph.nodes.new("ShaderNodeTexNoise")
    texture.inputs["Scale"].default_value = 445
    texture.inputs["Detail"].default_value = 7
    bump = graph.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = .33
    bump.inputs["Distance"].default_value = .09
    graph.links.new(texture.outputs[0], bump.inputs["Height"])
    graph.links.new(bump.outputs[0], stone.inputs["Normal"])
    scene.world.color = (.075,.083,.109)
    for obj in scene.objects:
        if obj.type == "LIGHT":
            obj.location.z += 1.75
            obj.data.energy *= .38
            aim(obj, (0,0,1.2))
    step = next(s for s in STEPS if s.get("name") == f"embervale_lanterns_{tier}_ground_lit")
    body = load_mesh(step)
    body.location.z = 2.775
    h = TIERS[tier]
    bpy.ops.object.light_add(type="POINT", location=(0,-.675 if tier=="wayfarer" else 0,h))
    lamp = bpy.context.object
    lamp.data.color = linear(LIGHTS[tier+"-glow"]["light"]["color"])
    lamp.data.shadow_soft_size = .58
    lamp.data.energy = 112
    lamp.data.use_shadow = False
    camera = scene.camera
    camera.location = (3.7,-9,4.7)
    target = (0,0,1.88)
    camera.data.ortho_scale = 5.1
    if tier == "shroud":
        target = (0,0,2.04)
        camera.data.ortho_scale = 5.36
    if tier == "guardian":
        camera.location = (3.2,-7.3,6.9)
        target = (0,0,.71)
        camera.data.ortho_scale = 5.52
    if tier == "wayfarer":
        camera.location = (9,-7,4.4)
        target = (0,-1.5,1.12)
        camera.data.ortho_scale = 5.62
    aim(camera, target)
    rng = random.Random(2148)
    if motion:
        animate(tier, h)
    elif tier=="camp":
        for x in [-.405,.405]:
            for y in [-.705,.705]:
                sprite("camp-flame",(x,y,h))
        for i in range(11):
            a, t = i*2.4, rng.uniform(.12,.87)
            r = .39 + t*rng.uniform(.2,1.07)
            sprite("camp-embers",(r*cos(a),r*sin(a),1.815 + t*rng.uniform(2.2,3.25)),
                   t, 1.45, angle=sin(a))
        for i in range(3):
            sprite("camp-haze",(.18*sin(i*4),-.2,2.29+.5*i),.17+.3*i,angle=.21*i)
    if not motion and tier=="shroud":
        sprite("shroud-heart",(0,0,h))
        for i in range(5):
            a, t = i*2.4, [.24,.46,.62,.35,.79][i]
            r = .61 + .7*t
            sprite("shroud-wisp",(r*cos(a),r*sin(a),h+.6+2.22*t),t,1.4,angle=.41*sin(a))
        for i in range(5):
            a = i*2.4
            sprite("shroud-mist",(1.13*cos(a),1.13*sin(a),h+.16*i),.24+.11*i,angle=a)
    if not motion and tier=="guardian":
        sprite("guardian-ward",(0,0,.14),plane="floor")
        for i in range(4):
            sprite("guardian-crest",(.735*sin(i*pi/2),-.735*cos(i*pi/2),1.62),plane="crest",angle=i*pi/2)
        sprite("guardian-sparks",(.92,-.41,2.63),.31,1.55,angle=-.9)
        sprite("guardian-sparks",(-.88,.07,2.38),.63,1.55,angle=.8)
    if not motion and tier=="wayfarer":
        sprite("wayfarer-optic",(0,-.75,h))
        for plane in ["floor","vertical"]:
            sprite("wayfarer-shaft",(0,-4.035,h),plane=plane)
        for i in range(14):
            t = rng.uniform(.18,.9)
            d = rng.uniform(2.5,6)*t
            sprite("wayfarer-dust",((.11+d*.11)*cos(2.4*i),-.855-d,h+(.13+.09*d)*sin(i*2.4)),t,1.6)
    scene.cycles.samples = 20
    scene.cycles.transparent_max_bounces = 20
    scene.render.resolution_x = scene.render.resolution_y = size
    scene.use_nodes = True
    tree = scene.node_tree
    glare = tree.nodes.new("CompositorNodeGlare")
    glare.glare_type = "FOG_GLOW"
    glare.quality = "HIGH"
    tree.links.new(tree.nodes["Render Layers"].outputs["Image"], glare.inputs[0])
    tree.links.new(glare.outputs[0], tree.nodes["Composite"].inputs[0])
    if motion:
        scene.cycles.samples = 6
        scene.render.fps = 20
        scene.frame_start, scene.frame_end = 1, 120
        scene.render.image_settings.file_format = "FFMPEG"
        scene.render.ffmpeg.format = "MPEG4"
        scene.render.ffmpeg.codec = "H264"
        scene.render.ffmpeg.constant_rate_factor = "HIGH"
        scene.render.filepath = str((path / (tier+".mp4")).resolve())
        bpy.ops.render.render(animation=True)
    else:
        scene.render.filepath = str((path / (tier+".png")).resolve())
        bpy.ops.render.render(write_still=True)


def animate(tier, h):
    """Key the actual sprite planes in 3D. Time and distances use seconds and decimetres."""
    frames = list(range(1,121))
    rng = random.Random(824)

    def level(t):
        if tier == "camp":
            return 1 + .13*sin(9.7*t) + .085*sin(15.3*t) + .055*sin(23.9*t)
        if tier == "guardian":
            return 1 + .09*sin(1.9*t)
        if tier == "shroud":
            return 1 + .25*sin(1.45*t)
        return .94 + .06*sin(2.1*t) + .22*max(0,sin(1.2*t))**12

    def accent(name, point, plane="camera", angle=0):
        _, alpha, _, _, _ = sprite(name,point,plane=plane,angle=angle)
        link = alpha.inputs[1]
        original = link.default_value
        for frame in frames:
            link.default_value = level((frame-1)/20) * original
            link.keyframe_insert(data_path="default_value", frame=frame)

    def stream(name, count, origin, gain):
        for i in range(count):
            ob, alpha, glow, tex, p = sprite(name, origin, age=0)
            tree = ob.data.materials[0].node_tree
            if "flipbook" in p:
                offset = tree.nodes.new("ShaderNodeVectorMath")
                offset.operation = "ADD"
                coords = tree.nodes.new("ShaderNodeTexCoord")
                tree.links.new(coords.outputs["UV"],offset.inputs[0])
                tree.links.new(offset.outputs[0],tex.inputs[0])
            def sample(key):
                v = p[key]
                return rng.uniform(*v) if isinstance(v,list) else v
            lifetime = sample("lifetime")
            speed = 10*sample("speed")
            radius = 10*p.get("shape",{}).get("ring",p.get("spawnRadius",0))
            a = rng.uniform(0,2*pi)
            theta = (p["spread"]["cone"]*pi/180)*rng.uniform(.42,1)
            right, up = speed*sin(theta), speed*cos(theta)
            phase = i/count
            rate = p["rate"]*.75
            period = max(lifetime, count/rate)
            for frame in frames:
                time = (frame-1)/20
                dt = (time+phase*period)%period
                age = min(1,dt/lifetime)
                distance = (1-exp(-.43*dt))/.43 if name=="camp-embers" else dt
                r = radius+right*distance
                fall = 5*p.get("gravity",0)*dt*dt
                if tier == "wayfarer":
                    delta = (r*cos(a), -up*dt, r*sin(a)+fall)
                else:
                    delta = (r*cos(a),r*sin(a),up*distance+fall)
                ob.location = Vector(origin)+Vector(delta)
                ob.keyframe_insert(data_path="location",frame=frame)
                dim = 10*curve(p["size"],age)
                base = 10*curve(p["size"],0)
                ob.scale = (dim/base, (dim+p.get("stretch",0)*speed)/base, 1)
                ob.keyframe_insert(data_path="scale",frame=frame)
                ob.rotation_euler = bpy.context.scene.camera.rotation_euler.copy()
                roll = atan2(-right*cos(a),up+10*p.get("gravity",0)*dt) if tier=="guardian" else .38*sin(a+dt)
                ob.rotation_euler.rotate_axis("Z",roll)
                ob.keyframe_insert(data_path="rotation_euler",frame=frame)
                strength = curve(p["alpha"],age)*gain*1.65*.75*p["intensity"]
                alpha.inputs[1].default_value = strength*(level(time) if tier in ["shroud","wayfarer"] else 1)
                alpha.inputs[1].keyframe_insert(data_path="default_value",frame=frame)
                if isinstance(p["color"],list):
                    colors = [linear(v) for v in p["color"]]
                    glow.inputs[0].default_value = (*(curve(list(c),age) for c in zip(*colors)),1)
                    glow.inputs[0].keyframe_insert(data_path="default_value",frame=frame)
                if "flipbook" in p:
                    cell = min(31,int(age*32))
                    offset.inputs[1].default_value = (cell%8/8,-(cell//8)/4,0)
                    offset.inputs[1].keyframe_insert(data_path="default_value",frame=frame)

    if tier=="camp":
        for x in [-.405,.405]:
            for y in [-.705,.705]:
                accent("camp-flame",(x,y,h))
        stream("camp-embers",11,(0,0,h+1.065),1.45)
        stream("camp-haze",3,(0,0,h+1.23),1)
    elif tier=="shroud":
        accent("shroud-heart",(0,0,h))
        stream("shroud-wisp",6,(0,0,h+.6),1.4)
        stream("shroud-mist",6,(0,0,h-.135),1)
    elif tier=="guardian":
        for i in range(4):
            accent("guardian-crest",(.735*sin(i*pi/2),-.735*cos(i*pi/2),1.62),"crest",i*pi/2)
        accent("guardian-ward",(0,0,.14),"floor")
        stream("guardian-sparks",3,(0,0,h+1.275),1.55)
    else:
        accent("wayfarer-optic",(0,-.75,h))
        for plane in ["floor","vertical"]:
            accent("wayfarer-shaft",(0,-4.035,h),plane)
        stream("wayfarer-dust",14,(0,-.855,h),1.6)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--")+1:]
    dest = Path(args[0])
    dest.mkdir(parents=True, exist_ok=True)
    for name in TIERS:
        study(name, dest, int(args[1]) if len(args)>1 else 1600, "motion" in args)
