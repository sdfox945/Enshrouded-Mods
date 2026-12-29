"""Ascendant model, moveable pieces, content identities and placement preview."""
from copy import deepcopy
from math import sin, cos, pi, tau
import uuid
import numpy as np
import celestium as c
import make_crucible_model as m
from celestium import load, dump, add, export, tube, jewel, hoop
from workshop import guid, blade, PREFIX

NAMESPACE = uuid.UUID("6f6d2a44-53c1-5c52-9d51-0a3c6e1f2b77")
STATION = 'ember-crucible-11'
MOD = 'embervale-reforged'


def identity(kind, key):
    return str(uuid.uuid5(NAMESPACE, f"{MOD}:{kind}:{key}"))


def item_id(value):
    result=0x811c9dc5
    for octet in uuid.UUID(value).bytes_le:
        result=((result ^ octet)*16777619) & 0xffffffff
    return result


def interaction_tag(prop):
    # Same template-local prompt key as Kiln FurnitureCompiler.LocaTag.
    a,b=0xcbf29ce484222325,0x84222325cbf29ce4
    for byte in uuid.UUID(prop).bytes_le+b"kiln:verb":
        a=((a ^ byte)*0x100000001b3) % (1<<64)
        b=((b ^ (byte+0x5b))*0x100000001b3) % (1<<64)
    raw=bytearray(a.to_bytes(8,'little')+b.to_bytes(8,'little'))
    raw[7]=(raw[7]&15)|64
    return item_id(str(uuid.UUID(bytes_le=bytes(raw))))


def circle(x,y,z,radius,wire,metal,segments=40):
    tube([(x+radius*cos(t),y+radius*sin(t),z) for t in np.linspace(0,tau,segments+1)],wire,metal,6)


def roundel(x,y,z,r,material,sign=1):
    for size,depth,width,metal in [(1,.0,.004,'gold'),(.77,.004,.003,'midnight')]:
        circle(x,y,z+sign*depth,r*size,width,metal,16)
    edge=[(x+r*.68*cos(a),y+r*.68*sin(a),z+sign*.003) for a in np.arange(12)*tau/12]
    for j in range(12):
        m.face(material,[edge[j-1],edge[j],(x,y,z+sign*r*.57)],outward=(0,0,sign))


def ancient_arch():
    for sign in (-1,1):
        def path(scale, start=0, stop=1, n=25):
            return np.array([[sign*scale*cos(a),1.176+.47*sin(a)] for a in
                             np.linspace(-.63+start*2.2,-.63+stop*2.2,n)])
        spine=path(.439)
        widths=np.interp(np.arange(25),[0,4,8,14,19,24],[.069,.048,.071,.065,.049,.052])
        blade(spine,widths,.066,"bronze","gold",-.07)
        for z,face in [(-.004,1),(-.136,-1)]:
            for side in (-1,1):
                edge=[]
                for i,(x,y) in enumerate(spine):
                    a=-.63+2.2*i/24
                    edge.append((x+side*sign*widths[i]*.79*cos(a),y+side*widths[i]*.79*sin(a),z-face*.006))
                tube(edge,.006,'gold',6)
            for index in [2,8,14,20]:
                x,y=spine[index]
                roundel(x,y,z+face*.003,.026,'gold',face)
            for i in [3,9,15]:
                points=[]
                for j,t in enumerate(np.linspace(i,i+4,15)):
                    a=-.63+2.2*t/24
                    d=.026*sin(j*pi/7)
                    points.append((sign*(.439+d)*cos(a),1.176+(.47+d)*sin(a),z+face*.002))
                tube(points,np.linspace(.002,.005,15),"gold")
                for j in [3,7,11]:
                    x,y,h=points[j]
                    tube([(x,y,h),(x+sign*.014,y+.013,h)], [.004,.001],"gold",4)
        foot=spine[0,0]
        for scale,y1,y2 in [(.088,.878,.912),(.078,.911,.937)]:
            m.section(m.ring(12,scale,y1,(foot,-.07)),m.ring(12,scale*.91,y2,(foot,-.07)),'gold')
            m.face("bronze",m.ring(12,scale*.91,y2,(foot,-.07))[::-1])
    for radius,wire,metal in [(.265,.012,"gold"),(.243,.009,"bronze"),(.226,.005,"gold")]:
        tube([(radius*cos(a),1.599+radius*sin(a),-.115)
              for a in np.linspace(.04,pi-.04,36)],wire,metal,6)
    # Crown with concentric shoulders, a turned ferrule, two studded masks and a crest.
    m.profile(32,[(.075,1.522,None),(.096,1.531,'gold'),(.093,1.555,'bronze'),
        (.123,1.577,'gold'),(.151,1.62,'bronze'),(.142,1.699,'bronze'),(.105,1.776,'gold'),
        (.066,1.811,'bronze'),(.067,1.823,'gold'),(.026,1.839,'gold'),(.022,1.887,'bronze'),
        (.034,1.894,'gold'),(.001,1.945,'gold')],"midnight","gold")
    for side in (-1,1):
        def oval(width,height,z):
            return [(width*sin(a),1.667+height*cos(a),side*z) for a in np.linspace(0,tau,33)]
        ring=oval(.096,.131,.151)
        m.section(ring[:-1],oval(.096,.131,.069)[:-1],"bronze")
        m.face("bronze",ring[:-1],outward=(0,0,side))
        tube(ring,.007,"gold",6)
        tube(oval(.078,.112,.154),.0035,"gold")
        for y in [1.617,1.691]:
            roundel(0,y,side*.158,.028,'ruby',side)
        for a in np.linspace(-1.1,1.1,9):
            tube([(r*sin(a),1.684+r*cos(a),side*.156) for r in (.05,.074)],[.003,.005],"midnight",5)


def crystal():
    # A stepped sapphire core visible between the two pale, gold-edged terminal cuts.
    rings=[]
    for i,(y,r) in enumerate([(-.153,0),(-.071,.051),(0,.082),(.067,.054),(.153,0)]):
        rings.append(np.array(m.ring(9,r,y,phase=i*.23)))
    for i,(a,b) in enumerate(zip(rings,rings[1:])):
        for j in range(9):
            color="sapphire" if i in (1,2) else "ivory" if j%3 else "gold"
            for tri in [[a[j-1],b[j-1],b[j]],[b[j],a[j],a[j-1]]]:
                m.face(color,tri,[(.01,.08),(.49,.99),(.98,.03)],np.mean(tri,axis=0))
            if j%2==0 or i in (0,3):tube([a[j],b[j]],.00135,"gold",4)
    for points in rings[1:-1]:
        tube([*points,points[0]],.0015,'ivory',4)


def build_ascendant():
    cook=load("assets/cook.json")
    assets=load("assets/assets.json")
    data=load("content/crucibles.json")
    fx=load("blocks/ember-crucible.json")
    placement=load("CruciblePlacement.json")
    effects=fx['vfx']
    effect=deepcopy(effects['orrery-stars'])
    fire,sparks,motes=effect['particles']
    fire.update(color=['#ffb039','#99dcff','#387cff'],intensity=1.6,rate=19)
    sparks.update(rate=8,color=['#fff8c4','#ffb456','#8eecff'])
    motes.update(rate=5,maxCount=8,lifetime=[1.08,1.62],speed=[.25,.41],color=['#54bdff','#fff6d5'])
    effect['light'].update(color='#ffad55',flicker=.18)
    effects['ascendant-fire']=effect
    dump("blocks/ember-crucible.json",fx)
    mats={}
    for name,shade,power in [('ruby','#d12d24',.42),('amethyst','#ba60ff',1.17),('ivory','#ffdd93',.63)]:
        mats[PREFIX+name]=dict(kind="metal",tint=shade,roughness=.23,metallic=.28,
                               emissive=dict(color=shade,strength=power,exposure=.75))
    # Dark patinated recesses carry the specular edge of the gold leaf.
    antique=deepcopy(c.mats[PREFIX+'bronze'])
    antique['albedo']='models/forge/asc-bronze.png'
    from PIL import Image
    original=np.asarray(Image.open(c.src/c.mats[PREFIX+'bronze']['albedo']).convert('RGB'),float)
    Image.fromarray(np.clip(original*[.56,.50,.48],0,255).astype('uint8')).save(c.src/antique['albedo'])
    mats[PREFIX+'antique']=antique
    dump("blocks/ascendant.materials.json",dict(format=1,materials=mats))
    steps={s['name']:s for s in cook['steps']}
    resources={r['file']:r for r in assets['entries']}
    templates={t['name']:t for t in data["templates"]["add"]}
    items={t['name']:t for t in data["items"]["add"]}

    def model(name,moving=False):
        key='models/'+name
        stem='models_'+name
        model_id=guid(key)
        steps[key]=dict(op="model",gltf="../"+key+".glb",guid=model_id,mode="new",name=key,stem=stem,
                        materialMap={k:PREFIX+k for k in m.faces})
        blob='cooked/'+stem+'.blob'
        binary='cooked/'+stem+'.bin'
        resources[blob]=dict(kind='blob',file=blob)
        resources[binary]=dict(kind='resource',guid=model_id,type='keen::RenderModel',part=0,
                               file=binary,mode='new',patch=[dict(offset=272,blob=blob)])
        if moving:
            template='Orrery_'+name.replace('-','_')
            templates[template]=dict(name=template,guid=guid("part/"+name),base="Visuals_Sword_03_noglow",
                removeComponents=["SlotAttachment"],fields={"ModelResource.model":model_id})
        if len(m.faces)>12:raise ValueError(list(m.faces))
        return export(name)

    c.steel='gold'
    c.body(ascendant=True)
    ancient_arch()
    for old,new in [('rim','bronze'),('bright','bronze'),('honey','amber'),('azure','glint')]:
        m.faces[new].extend(m.faces.pop(old,[]))
    m.faces['antique']=m.faces.pop('bronze')
    base=model(STATION)
    crystal()
    parts=[(model('asc-heart',True),(0,1.265,0))]
    for key,r,tilt,count in [('sol',.154,21,19),('luna',.186,-32,22),('dawn',.218,37,26)]:
        hoop(r,tilt,'ivory',count)
        m.faces['antique']=m.faces.pop('midnight')
        parts.append((model('asc-'+key,True),(0,1.265,0)))
    for key,mat,x,y in [('blue','sapphire',-.251,1.409),('teal','aqua',.251,1.409),
                        ('amber','amber',-.277,1.143),('violet','amethyst',.277,1.143)]:
        jewel((0,0,0),.081,.024,small=True)
        if mat!='sapphire':m.faces[mat]=m.faces.pop('sapphire')
        parts.append((model('asc-'+key,True),(x,y,0)))
    m.profile(28,[(.057,-.015,None),(.076,-.01,'gold'),(.076,.01,'antique'),(.066,.014,'gold')],'gold','gold')
    for angle in np.arange(12)*tau/12:
        tube([(.076*cos(angle),-.009,.076*sin(angle)),(.076*cos(angle),.009,.076*sin(angle))],.003,'glint')
    parts.append((model('asc-drive',True),(0,1.516,0)))
    for sign in (-1,1):
        tube([(0,sign*.181,0),(0,sign*.216,0)],[.001,.005],'ivory',6)
    parts.append((model('asc-pulse',True),(0,1.265,0)))
    add(base)
    for part,position in parts:add(part,position)
    model("still-11")

    key=MOD+'.'+STATION
    station=deepcopy(templates['loot-overhaul.ember-crucible-10.prop'])
    station.update(name=key+'.prop',guid=identity('template',STATION+'.prop'))
    body=station['fields']
    body['InteractionOfferRuntime.defaultVerbId']=interaction_tag(station['guid'])
    body['ModelResource.model']=guid("models/"+STATION)
    body['VfxComponentResource.vfx']=identity("vfx","ascendant-fire")
    current=items['loot-overhaul.ember-crucible-10']
    current['description']=current['description'].replace("Maximum Crucible tier","Next · Ascendant Crucible XI")
    item=deepcopy(current)
    item.update(name=key,guid=identity('item',STATION),displayName="Ascendant Crucible XI",
        description="Celestium and Ancient craft united. Imbues workshop actions with Ascendant efficiency.")
    item['refs'].update({'iconModel':guid('models/still-11'),'equipment.cursorModel':guid('models/still-11'),
                         'equipment.placedEntity':station['guid']})
    placement['itemdata'][key]=deepcopy(placement['itemdata']['loot-overhaul.ember-crucible-10'])
    body['ColliderResourceComponent.colliders[0].joltObjects[0].hash']=item_id(station['guid'])
    placement['itemdata'][key]['equipment.placementColliders[0].joltObjects[0].hash']=item_id(item['guid'])
    item['fields']['equipment.placementAABBmax.y']=1.95
    placement['itemdata'][key]['equipment.placementColliders[0].dataArray[0].offset.y']=.975
    placement['itemdata'][key]['equipment.placementColliders[0].dataArray[0].shape.halfSize.y']=.975
    items[key]=item
    templates[station['name']]=station
    resources['icons/'+STATION+'.png']=dict(kind='icon',guid=item['guid'],file='icons/'+STATION+'.png')
    assets['entries']=list(resources.values())
    cook['steps']=list(steps.values())
    data['templates']['add']=list(templates.values())
    data['items']['add']=list(items.values())
    dump("assets/assets.json",assets)
    dump("assets/cook.json",cook)
    dump("CruciblePlacement.json",placement)
    dump("content/crucibles.json",data)


if __name__=="__main__":
    build_ascendant()
