"""Build the nine hearths, shared moving cuts and fully assembled cursor models."""
from math import cos, sin, pi, tau
import uuid
import numpy as np
import celestium as art
import make_crucible_model as m
from craftsmanship import escutcheon
from celestium import bez, tube, unit, export, load, dump, add, jewel

A = np.array
PREFIX = 'models_ember-crucible.'
# Body, mouldings, inset, engraved numeral, gemstone, light.
FINISHES = [
    (),
    ('stone','rim','stone','chalk','citrine','amber'),
    ('stone','steel','rim','pewter','citrine','amber'),
    ('steel','copper','rim','redInlay','citrine','amber'),
    ('rim','bronze','steel','brassInlay','topaz','amber'),
    ('steel','rim','brass','brassInlay','topaz','amber'),
    ('tempered','burnished','brass','pewter','topaz','amber'),
    ('steel','bright','silver','pewter','topaz','sun'),
    ('midnight','silver','bright','moon','polar','star'),
    ('obsidian','gold','bronze','goldInlay','aqua','ice')
]
# Cubic profiles go from the root to the throat, then taper into the crown.
PROFILES = [
    (),
    [(.393,.869),(.397,1.00),(.478,1.12),(.431,1.244),(.386,1.37),(.287,1.43),(.242,1.512)],
    [(.408,.864),(.367,1.01),(.478,1.09),(.457,1.238),(.442,1.36),(.294,1.469),(.218,1.53)],
    [(.424,.87),(.335,1.01),(.448,1.12),(.46,1.257),(.462,1.393),(.355,1.5),(.206,1.548)],
    [(.42,.87),(.327,1.017),(.461,1.086),(.481,1.252),(.48,1.403),(.333,1.45),(.24,1.572)],
    [(.41,.868),(.366,1.072),(.46,1.081),(.473,1.236),(.491,1.371),(.275,1.51),(.218,1.58)],
    [(.422,.87),(.317,.98),(.37,1.11),(.454,1.267),(.421,1.411),(.26,1.477),(.202,1.602)],
    [(.409,.87),(.295,.989),(.479,1.094),(.484,1.287),(.483,1.433),(.289,1.52),(.246,1.615)],
    [(.426,.87),(.317,.997),(.512,1.097),(.487,1.29),(.462,1.473),(.318,1.54),(.19,1.609)],
    [(.415,.87),(.31,1.048),(.512,1.086),(.476,1.264),(.447,1.46),(.264,1.50),(.213,1.643)]
]


def blade(path, widths, depth, metal, edge, z=-.065):
    """Diamond-section ribbon with a forged spine and chamfered edges."""
    previous = None
    for i, (x,y) in enumerate(path):
        dx,dy = unit(path[min(i+1,len(path)-1)] - path[max(0,i-1)])
        w = widths[i]
        h = min(depth, w*1.7)
        centre = A([x,y,z])
        row = [centre + [dy*w*u,-dx*w*u,h*v] for u,v in
               [(-1,-.55),(-.78,-.87),(0,-1),(.78,-.87),(1,-.55),(1,.55),(.78,.87),(0,1),(-.78,.87),(-1,.55)]]
        if i:
            for j in range(len(row)):
                m.face(edge if j in (1,4,6,9) else metal,
                       [previous[j-1],row[j-1],row[j],previous[j]],
                       [(0,(i-1)/10),(0,i/10),(.32,i/10),(.32,(i-1)/10)],row[j]+row[j-1]-2*centre)
        else:
            m.face(edge,row,outward=(-dx,-dy,0))
        previous = row
    m.face(edge,row,outward=(dx,dy,0))


def supports(tier, body, trim, detail, crystal, glow):
    metal = 'rim' if tier <= 2 else trim if tier in (3,4,8,9) else body
    edge = detail if tier in (5,7) else trim
    for side in (-1,1):
        nodes = A(PROFILES[tier])*[side,1]
        spine = np.vstack([bez(nodes[:4])[:-1],bez(nodes[3:])])
        w = [0,.029,.037,.042,.048,.055,.063,.066,.041,.043][tier]
        widths = np.interp(range(25),[0,4,9,12,16,21,24],[.06,w*.64,w*.74,w,w*.66,w*.4,.003])
        if tier == 1:
            widths *= np.random.default_rng(17+side).uniform(.85,1.12,len(widths))
        blade(spine,widths,.047,metal,edge)
        if tier >= 3:
            for sign in (-1,1):
                line = [(x,y,-.065+sign*min(.047,1.7*widths[i])) for i,(x,y) in enumerate(spine) if 1<=i<=22]
                tube(line,np.linspace(.007,.002,len(line)),detail if tier!=6 else 'rim')
                if tier>=5:
                    tube([(x,y,z+sign*.004) for x,y,z in line[:14]],.0027,glow)
        if tier>=6:
            for sign in (-1,1):
                art.steel,art.blue = trim,body
                art.diamond(A([*spine[12],-.065+sign*.049]),w*.59,.078,(0,0,sign))
        if tier in (4,5,7,8,9):
            root = bez([nodes[0]+[side*.046,0],[side*.545,.963],[side*.344,1.067],spine[11]])
            blade(root,np.linspace(.024,.005,13),.03,trim,detail)
        if tier>=7:
            arch = bez([spine[12],[side*.568,1.419],[side*.326,1.59],spine[-1]])
            blade(arch,np.linspace(.016,.002,13),.015,trim,trim)
        if tier==9:
            for start,dx,dy in [(1,.125,.164),(4,.123,.125),(7,.131,.085),(14,.071,.153),(17,.077,.122),(20,.055,.097)]:
                point = spine[start]
                leaf = bez([point,point+[side*.018,dy*.8],point+[side*dx,dy*.45],point+[side*dx,dy]],9)
                blade(leaf,[.012,.019,.023,.023,.022,.017,.012,.006,.001],.018,'gold','bronze',-.034)
                tube([(x,y,-.016) for x,y in leaf[:6]],np.linspace(.004,.001,6),'gold')


def stonework(tier):
    rng = np.random.default_rng(41+tier)
    for layer in range(3):
        for i in range(8):
            start = i*pi/4+layer*pi/8
            r = rng.uniform(.475,.51) if tier==1 else .482
            y = .13+layer*.206
            bevel = rng.uniform(.012,.032) if tier==1 else .012
            def row(radius,height,cut):
                return [(rad*sin(a),height,rad*cos(a)) for a,rad in
                        [(start+cut,.287),(start+cut,radius),(start+pi/4-cut,radius),(start+pi/4-cut,.287)]]
            bottom = row(r-bevel,y,bevel*2)
            low = row(r,y+bevel,.006)
            high = row(r,y+.205-bevel,.008)
            top = row(r-bevel,y+.205,bevel*2)
            for a,b in ((bottom,low),(low,high),(high,top)):
                for k in range(4):
                    m.face('stone',[a[k-1],a[k],b[k],b[k-1]],outward=A(a[k])+a[k-1]-[0,2*y+.2,0] if k==2 else None)
            m.face('stone',top,outward=(0,1,0))
            m.face('stone',bottom,outward=(0,-1,0))


def pedestal(tier,body,trim,detail,glow):
    n = [0,8,8,8,10,8,8,8,10,8][tier]
    phase = pi/n
    waist = [0,.421,.428,.382,.404,.425,.397,.428,.355,.385][tier]
    ledge = 'stone' if tier<3 else trim
    rim = 'stone' if tier==1 else trim
    layers = [(0,.48,body),(.027,.512,ledge),(.075,.512,body),(.105,.51,rim),(.14,.462,ledge),
              (.173,.441,body),(.421,waist,body),(.66,.444,body),(.72,.468,body),(.745,.49,rim),
              (.766,.544,body),(.784,.566,ledge),(.849,.566,ledge if tier<3 else body),
              (.871,.565,ledge),(.888,.538,ledge),(.888,.332,'stone' if tier<=2 else 'deck')]
    for index,(y,r,material) in enumerate(layers):
        row = m.ring(n,r,y,phase=phase)
        if index: m.section(last,row,material)
        else: m.face(body,row)
        last = row
    m.face(body,last[::-1])
    if tier<3:
        stonework(tier)
        if tier==2:
            for h in (.23,.645):
                for lower,upper in [((.45,h),(.532,h+.006)),((.532,h+.006),(.532,h+.041)),((.532,h+.041),(.45,h+.048))]:
                    m.section(m.ring(8,*lower,phase=phase),m.ring(8,*upper,phase=phase),trim)
    # Faceted arches and incised decoration along each face, including the rear.
    for i in range(n):
        a = i*tau/n
        normal = A([sin(a),0,cos(a)])
        across = A([cos(a),0,-sin(a)])
        vertex = A([sin(a+phase),0,cos(a+phase)])
        def pt(x,y,offset=.003):
            r = np.interp(y,[v[0] for v in layers],[v[1] for v in layers])
            return normal*(r*cos(phase)+offset)+[0,y,0]+across*x
        if tier>=2:
            post = [vertex*(r if tier>2 else .48)+[0,y,0] for y,r,_ in layers[4:10]]
            width = [0,0,.031,.015,.023,.042,.024,.048,.016,.025][tier]
            tube(post,[width*1.42,width,width*.81,width,width*1.25,width],trim,7)
            if tier in (5,6,7):
                tube([p+vertex*width*.79 for p in post],.006,detail,5)
        if tier>=3:
            for sign in (-1,1):
                for y,direction in [(.15,1),(.714,-1)]:
                    line = [(sign*x,y+direction*v) for x,v in ((.01,.013),(.103,.014),(.132,.047),(.136,.155))]
                    tube([pt(x,h) for x,h in line],.005 if tier<5 else .009,trim)
                    if tier>=8:
                        curve = bez([(0,y),(sign*.029,y+direction*.122),(sign*.112,y+direction*.043),(sign*.132,y+direction*.164)],10)
                        tube([pt(x,h,.008) for x,h in curve],np.linspace(.012,.002,len(curve)),trim,6)
                        if tier==9:
                            for amount in (.052,.096):
                                curve=bez([(0,y),(sign*.015,y+direction*amount),(sign*amount,y+direction*.032),(sign*amount,y+direction*.101)],8)
                                tube([pt(x,h,.011) for x,h in curve],[.005,.009,.011,.014,.011,.008,.005,.001],trim)
            if i:
                glyph=[(-.041,.527),(.021,.439),(-.031,.33)]
                if tier>=4: glyph += [(0,.424),(-.041,.527)]
                if tier>=5: glyph += [(.05,.421),(-.031,.33)]
                if tier>=7: glyph += [(0,.288),(.002,.579)]
                for radius,depth,mat in [(.012,.006,'recess'),(.004,.017,glow if tier>=5 else trim)]:
                    tube([pt(x,y,depth) for x,y in glyph],radius,mat,5)
            if tier>=4:
                for y in ([.816,.053] if tier>=7 else [.816]):
                    wave = [(x,y+.016*cos(2*pi*x/.14)) for x in np.linspace(-.15,.15,17)]
                    tube([pt(x,h,.006) for x,h in wave],.005,trim)
                    if tier==9:
                        tube([pt(x,2*y-h,.006) for x,h in wave],.004,'gold')
    escutcheon(m,tier)


def make_station(tier):
    body,trim,detail,mark,crystal,glow = FINISHES[tier]
    m.forge(tier)
    for name in list(m.faces):
        if name not in ('coal','amber','honey','rim'): del m.faces[name]
    # The old primitive uprights used the basin finish too.
    if tier == 1:
        rim = m.faces['rim']
        m.faces['rim'] = [vertex for i in range(0,len(rim),3)
                           if max(pt[1] for pt in rim[i:i+3]) < .96 for vertex in rim[i:i+3]]
    pedestal(tier,body,trim,detail,glow)
    supports(tier,body,trim,detail,crystal,glow)
    if tier>=2:
        for h in ([.947,.902] if tier>=4 else [.947]):
            ring=m.ring(40,.319,h)
            tube(ring+[ring[0]],.006 if tier<6 else .008,trim,6)
    if tier==2:
        for i in range(8):
            for y in (.251,.666):
                v=A([sin(i*pi/4),0,cos(i*pi/4)])
                tube([v*r+[0,y,0] for r in (.488,.503)],[.014,.009],'edge',8)
    # Merge the inscription and inlays into the matching physical finishes.
    aliases={'arm':body,'brass':trim,'mark':mark,'edge':detail,'sapphire':crystal,'glint':glow}
    for key in list(m.faces):
        if key in aliases and aliases[key]!=key:
            m.faces[aliases[key]].extend(m.faces.pop(key))
    if tier>=6:
        m.faces[body].extend(m.faces.pop('deck',[]))


def guid(key):
    return str(uuid.uuid5(uuid.NAMESPACE_URL,'embervale-reforged/'+key))


def generate():
    cook=load('assets/cook.json')
    assets=load('assets/assets.json')
    content=load('content/crucibles.json')
    steps={s['name']:s for s in cook['steps']}
    templates={t['name']:t for t in content['templates']['add']}
    resources={r['file']:r for r in assets['entries']}
    def register(name, moving=False):
        key='models/'+name
        stem='models_'+name
        identity=steps[key]['guid'] if key in steps else guid(key)
        steps[key]=dict(op='model',gltf='../'+key+'.glb',guid=identity,mode='new',name=key,
                        stem=stem,materialMap={k:PREFIX+k for k in m.faces})
        blob='cooked/'+stem+'.blob'
        res='cooked/'+stem+'.bin'
        resources[blob]=dict(kind='blob',file=blob)
        resources[res]=dict(kind='resource',guid=identity,type='keen::RenderModel',part=0,
                            file=res,mode='new',patch=[dict(offset=272,blob=blob)])
        if moving:
            template='Orrery_'+name.replace('-','_')
            templates[template]=dict(name=template,guid=guid('part/'+name),base='Visuals_Sword_03_noglow',
                                     removeComponents=['SlotAttachment'],fields={'ModelResource.model':identity})
        if len(m.faces)>12: raise ValueError((name,list(m.faces)))
        return export(name)
    from crucible_surfaces import surface
    art.mats[PREFIX+'tempered']=surface('tempered',(68,76,110),.82,.36,512,801)
    dump('blocks/tiers.materials.json',dict(format=1,materials=art.mats))
    for tier in range(1,10):
        name='ember-crucible' if tier==5 else f'ember-crucible-{tier}'
        make_station(tier)
        base=register(name)
        crystal,glow=FINISHES[tier][-2:]
        height=[0,.29,.304,.321,.334,.344,.363,.372,.394,.409][tier]
        jewel((0,0,0),height,height*(.235 if tier<=2 else .209),small=tier<=2)
        m.faces[crystal]=m.faces.pop('sapphire')
        if 'glint' in m.faces:m.faces[glow].extend(m.faces.pop('glint'))
        centre=register('heart-'+str(tier),True)
        if tier>=8:
            jewel((0,0,0),.096,.02,small=True)
            m.faces[crystal]=m.faces.pop('sapphire')
            moon=register('moon-'+str(tier),True)
        add(base)
        add(centre,(0,1.29+.004*tier,0))
        for side in (-1,1):
            if tier>=8: add(moon,(side*.204,1.235,0))
            if tier==9: add(moon,(side*.243,1.423,0))
        preview='still-'+str(tier)
        register(preview)
        item=next(x for x in content['items']['add'] if x['name']=='loot-overhaul.'+name)
        for field in ('iconModel','equipment.cursorModel'):
            item['refs'][field]=guid('models/'+preview)
    cook['steps']=list(steps.values())
    assets['entries']=list(resources.values())
    content['templates']['add']=list(templates.values())
    dump('assets/cook.json',cook)
    dump('assets/assets.json',assets)
    dump('content/crucibles.json',content)
