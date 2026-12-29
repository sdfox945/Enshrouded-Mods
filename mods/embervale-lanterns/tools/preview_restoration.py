"""Blender 4.5 studio playback of the deployed GLBs and the actual runtime masks.
Use -- <out> [movie]. One Blender unit is 10 cm. Collection and recall times are shortened.
"""
from math import sin, cos, pi, exp
from pathlib import Path
import json
import random
import sys
import bpy
from mathutils import Vector

sys.path.insert(0,str(Path(__file__).resolve().parent))
from render_lanterns import ROOT, STEPS, setup, load_mesh, aim
from preview_specialties import FX, LIGHTS, TIERS, curve, linear, sprite

FX.update(json.loads((ROOT/"blocks/restoration.json").read_text())["vfx"])
FX.update(json.loads((ROOT/"blocks/arcane.json").read_text())["vfx"])
TIERS["arcanist"]=.2775*10-.111*15
args=sys.argv[sys.argv.index("--")+1:]
folder=Path(args[0])
folder.mkdir(exist_ok=True)
movie="movie" in args
start,take,recall=10,66,84

def key(o,prop,v,f):
    setattr(o,prop,v)
    o.keyframe_insert(data_path=prop,frame=f)

def flash(name,center,at):
    data=FX[name]["particles"][0]
    for i in range(data["burst"]):
        ob,node,em,_,_=sprite(name,center)
        a=2.4*i
        vel=.01*int(100*random.uniform(*data["speed"]))
        if name.startswith("take-"):
            dz=2*(i+.5)/data["burst"]-1
            d=Vector((cos(a)*(1-dz*dz)**.5,sin(a)*(1-dz*dz)**.5,dz))
        else:
            ang=random.uniform(.08,1)*data["spread"]["cone"]*pi/180
            d=Vector((sin(ang)*cos(a),sin(ang)*sin(a),cos(ang)))
        life=random.uniform(*data["lifetime"])
        for f in range(at-1,at+18):
            t=max(0,(f-at)/20)
            p=min(1,t/life)
            dist=(1-exp(-2.2*t))/2.2 if name.startswith("take-") else t
            key(ob,"location",Vector(center)+d*dist*vel*10,f)
            size=curve(data["size"],p)/curve(data["size"],.5)
            key(ob,"scale",(size,size,size),f)
            key(node.inputs[1],"default_value",0 if f<at else curve(data["alpha"],p)*5,f)
        key(node.inputs[1],"default_value",0,1)

def symbol(kind,origin,scene):
    img=bpy.data.images.load(str(ROOT/"vfx"/f"orb-{kind}.png"))
    bpy.ops.mesh.primitive_plane_add(size=3.1,location=origin)
    obj=bpy.context.object
    obj.rotation_euler=scene.camera.rotation_euler.copy()
    obj.visible_shadow=False
    mat=bpy.data.materials.new(kind)
    obj.data.materials.append(mat)
    mat.use_nodes=True
    g=mat.node_tree
    tex=g.nodes.new("ShaderNodeTexImage")
    tex.image=img
    mix=g.nodes.new("ShaderNodeMixShader")
    emit=g.nodes.new("ShaderNodeEmission")
    emit.inputs[1].default_value=1.9
    g.links.new(tex.outputs[0],emit.inputs[0])
    g.links.new(tex.outputs[1],mix.inputs[0])
    g.links.new(g.nodes.new("ShaderNodeBsdfTransparent").outputs[0],mix.inputs[1])
    g.links.new(emit.outputs[0],mix.inputs[2])
    g.links.new(mix.outputs[0],g.nodes["Material Output"].inputs[0])
    for f in range(1,108):
        t=f/20
        key(obj,"location",Vector(origin)+Vector((0,0,.36*sin(2.8*t+1))),f)
        k=1 if start<=f<take else .00001
        key(obj,"scale",(k,k,k),f)
    for i in range(7):
        name="motes-"+kind
        ob,node,em,_,data=sprite(name,origin)
        for f in range(1,108):
            a=i*2.4
            t=(f/24+i/7)%1
            r=1.16+.2*t
            key(ob,"location",Vector(origin)+Vector((r*cos(a),r*sin(a),t*1.3+.36*sin(2.8*f/20+1))),f)
            key(node.inputs[1],"default_value",5*curve(data["alpha"],t) if start<=f<take else 0,f)
    flash("take-"+kind,origin,take)

def scene_for(name,kind):
    scene,floor=setup()
    random.seed(475)
    scene.world.color=(.038,.047,.079)
    floor.location.z=0
    mat=floor.data.materials[0]
    mat.use_nodes=True
    g=mat.node_tree
    sh=g.nodes["Principled BSDF"]
    sh.inputs["Base Color"].default_value=(.021,.023,.041,1)
    sh.inputs["Roughness"].default_value=.57
    noise=g.nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value=211
    noise.inputs["Detail"].default_value=6
    bump=g.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value=.46
    bump.inputs["Distance"].default_value=.15
    g.links.new(noise.outputs[0],bump.inputs["Height"])
    g.links.new(bump.outputs[0],sh.inputs["Normal"])
    for lamp in scene.objects:
        if lamp.type=="LIGHT":
            lamp.location.z+=2.9
            lamp.data.energy*=.59
            aim(lamp,(0,0,1.8))
    scene.camera.location=(3,-33,8.5)
    scene.camera.data.ortho_scale=13.35 if name=="arcanist" else 12.95
    aim(scene.camera,(3,-6.6,3.0 if name=="arcanist" else 2.25))
    # Actual 1.45 m separation viewed obliquely.
    center=(6,-(14.5*14.5-36)**.5,5)
    meshes=[]
    parts=["cage","core"] if name=="arcanist" else ["lit"]
    for part in parts:
        body=load_mesh(next(s for s in STEPS if s.get("name")==f"embervale_lanterns_{name}_ground_{part}"))
        meshes.append(body)
        body.location.z=2.775
        key(body,"hide_render",False,recall-1)
        key(body,"hide_render",True,recall)
    bpy.ops.object.light_add(type="POINT",location=(0,0,TIERS[name]))
    light=bpy.context.object
    light.data.color=linear(LIGHTS[name+"-glow"]["light"]["color"])
    light.data.shadow_soft_size=.46
    light.data.use_shadow=False
    key(light.data,"energy",148,recall-1)
    key(light.data,"energy",0,recall)
    if name=="guardian":
        ring=sprite("guardian-ward",(0,0,.14),plane="floor")[0]
    if name=="arcanist":
        ring=sprite("arcanist-circle",(0,0,.14),plane="floor")[0]
        for f in range(1,recall):
            t=f/20
            lift=2.5+.2*sin(t*1.83)
            for i,obj in enumerate(meshes):
                key(obj,"location",(0,0,2.775+lift+.03*i*sin(2.3*t)),f)
                key(obj,"rotation_euler",(0,0,t*pi/8*(1-2*i)),f)
            key(light,"location",(0,0,TIERS[name]+lift),f)
            key(ring,"rotation_euler",(0,0,t*pi/8),f)
    if name!="camp":
        key(ring,"hide_render",False,recall-1)
        key(ring,"hide_render",True,recall)
    else:
        for i in range(8):
            ember,node,_,_,data=sprite("camp-embers",(0,0,2))
            for f in range(1,108):
                t=(f/31+i/8)%1
                key(ember,"location",((.33+t*.47)*cos(2.4*i),.5*sin(2.4*i),1.81+2.75*t),f)
                key(node.inputs[1],"default_value",5*curve(data["alpha"],t) if f<recall else 0,f)
    flash("return-"+name+"-glow",center,start)
    symbol(kind,center,scene)
    flash("return-"+name+"-glow",(0,0,1.2),recall)
    scene.render.resolution_x=896 if movie else 1792
    scene.render.resolution_y=560 if movie else 1120
    scene.cycles.samples=6 if movie else 24
    scene.cycles.transparent_max_bounces=22
    scene.use_nodes=True
    tree=scene.node_tree
    glare=tree.nodes.new("CompositorNodeGlare")
    glare.glare_type="FOG_GLOW"
    glare.quality="HIGH"
    tree.links.new(tree.nodes["Render Layers"].outputs["Image"],glare.inputs[0])
    tree.links.new(glare.outputs[0],tree.nodes["Composite"].inputs[0])
    if movie:
        scene.render.fps=20
        scene.frame_end=106
        scene.render.image_settings.file_format="FFMPEG"
        scene.render.ffmpeg.format="MPEG4"
        scene.render.ffmpeg.codec="H264"
        scene.render.ffmpeg.constant_rate_factor="HIGH"
        scene.render.filepath=str((folder/(kind+".mp4")).resolve())
        bpy.ops.render.render(animation=True)
    else:
        scene.frame_set(39)
        scene.render.filepath=str((folder/(kind+".png")).resolve())
        bpy.ops.render.render(write_still=True)

for pair in [("camp","endurance"),("guardian","vitality"),("arcanist","arcane")]:
    scene_for(*pair)
