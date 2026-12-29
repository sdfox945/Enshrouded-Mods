"""Regenerate the Tier X workshop and its parts with Python, NumPy and Pillow."""
import copy
import json
from math import *
from pathlib import Path

import numpy as np
from PIL import Image

import make_crucible_model as m

src = Path(__file__).resolve().parents[1]


def load(path):
    return json.loads((src / path).read_text(encoding="utf8"))


def dump(path, obj):
    (src / path).write_text(json.dumps(obj, indent=2, ensure_ascii=False) + "\n", encoding="utf8")


mats = load("blocks/tiers.materials.json")["materials"]


def export(key):
    assert len(m.faces) <= 12
    m.MODEL = src / "models" / (key + ".glb")
    m.glb(list(m.faces), geometry_ready=True)
    result = copy.deepcopy(m.faces)
    m.faces.clear()
    return result


def materials():
    # Opaque sapphire. The optical layers and edge highlights share facet UVs.
    rng=np.random.default_rng(721)
    n=512
    y,x=np.mgrid[:n,:n]/n
    def noise(w):
        return np.asarray(Image.fromarray(rng.standard_normal((w,w)).astype('f')).resize((n,n),Image.Resampling.BICUBIC))
    turbulence=noise(6)*.024+noise(25)*.007+noise(90)*.002
    veins=np.zeros_like(x)
    for j in range(14):
        a=rng.uniform(0,tau)
        d=x*cos(a)+y*sin(a)-rng.uniform(-.9,1.1)+turbulence
        veins+=np.exp(-abs(d)*rng.uniform(160,570))*rng.uniform(.2,1)
    edge=np.exp(-np.minimum.reduce([x,1-x,y,1-y])*100)
    core = np.exp(-((x-.46)**2*8+(y-.48)**2*5))
    gleam = np.exp(-abs(x*.88+y*.36-.62+turbulence*.22)*35)
    light=np.clip(.16+.46*core+.078*noise(4)+.04*noise(12)+.31*veins+.55*edge+
        .22*gleam+.28*(rng.random(x.shape)>.9985),0,1)
    path='models/forge/'
    def save(name,data):Image.fromarray(np.clip(data,0,255).astype('uint8')).save(src/(path+name+'.png'))
    def stone(name,low,mid,high,emission):
        rgb=np.stack([np.interp(light,[0,.52,1],c) for c in zip(low,mid,high)],axis=-1)
        save(name,rgb)
        save(name+'-glow',np.repeat(np.clip(28+light**2.1*227,0,255)[:,:,None],3,axis=2))
        save(name+'-params',np.stack([58+light*60,52-22*light,0*x],axis=2))
        save(name+'-normal',np.stack([128+noise(16)*1.4,128+noise(16)*1.4,255+x*0],axis=2))
        mats['models_ember-crucible.'+name]=dict(kind='metal',albedo=path+name+'.png',normal=path+name+'-normal.png',
            params=path+name+'-params.png',metallic=1,roughness=1,
            emissive=dict(color=emission,strength=1.44,exposure=.75,map=path+name+'-glow.png'))
    stone('sapphire',(4,12,85),(12,93,244),(168,250,255),'#167cff')
    stone('citrine',(79,16,4),(233,89,7),(255,235,128),'#ff710e')
    stone('topaz',(101,34,1),(238,138,8),(255,249,175),'#ffac17')
    stone('polar',(4,45,92),(54,159,243),(201,250,255),'#69ceff')
    stone('aqua',(1,44,48),(3,165,142),(139,255,228),'#02dfb4')
    steel=np.asarray(Image.open(src/(path+'steel.png')).convert('RGB'),float)
    save('midnight',(steel.mean(axis=2)[:,:,None]+24)*[.21,.495,.71])
    mats['models_ember-crucible.midnight']=dict(load('blocks/models_ember-crucible.materials.json')['materials']['models_ember-crucible.steel'],albedo=path+'midnight.png')
    for k,col,s in [('glint','#90ecff',1.06),('azure','#218bff',.86)]:
        mats['models_ember-crucible.'+k]=dict(kind='emissive',tint=col,roughness=.24,emissive=dict(color=col,strength=s,exposure=.75))


A=np.array
F=m.face
steel='silver'
blue='midnight'
def unit(a):return a/np.linalg.norm(a)
def tube(pts,r,mat=steel,n=5):
    p=A(pts,float)
    rs=np.broadcast_to(r,len(pts))
    prev=None
    for j,q in enumerate(p):
        tangent=unit(p[min(j+1,len(p)-1)]-p[max(j-1,0)])
        if j==0:up=np.eye(3)[np.argmin(abs(tangent))]
        axis=unit(np.cross(tangent,up))
        up=unit(np.cross(axis,tangent))
        row=[q+rs[j]*(cos(a)*up+sin(a)*axis) for a in np.arange(n)*tau/n]
        if prev is None:F(mat,row,outward=-tangent)
        else:
            for k in range(n):
                F(mat,[prev[k-1],row[k-1],row[k],prev[k]],[(0,0),(0,1),(1,1),(1,0)],row[k]+row[k-1]-2*q)
        prev=row
    F(mat,row,outward=tangent)

def jewel(origin,h,r,axis=(0,1,0),small=False):
    v=unit(A(axis,float))
    a=unit(np.cross(v,[0,0,1]))
    b=np.cross(a,v)
    p=A(origin)
    N=6 if small else 9
    def row(y,w,s):
        return [p+h*y*v+w*r*(cos(t+s)*a+sin(t+s)*b) for t in np.arange(N)*tau/N]
    bands=[row(-.5,0,0),row(-.16,.79,.27),row(.03,1,0),row(.27,.61,.29),row(.5,0,0)]
    for i,(lo,hi) in enumerate(zip(bands,bands[1:])):
        for j in range(N):
            for k,tri in enumerate(([lo[j-1],hi[j-1],hi[j]],[hi[j],lo[j],lo[j-1]])):
                if (i==0 and k==1) or (i==3 and k==0):continue
                u=(j*7+i*3+k)%9
                uv=[(.002,.002),(.995,.005),(.49,.993)] if u%3 else [(.12,.24),(.88,.61),(.62,.94)]
                if u%2:uv=uv[::-1]
                F('sapphire',tri,uv,np.mean(tri,axis=0)-p)
            if not small and (j+i)%3==0:
                tube([lo[j],hi[j]],.00077,'glint',3)
def diamond(o,w,h,normal):
    n=unit(A(normal,float))
    a=np.cross([0,1,0],n)
    b=A([0,1,0])
    points=[o+a*w,o+b*h,o-a*w,o-b*h]
    tube(points+[points[0]],.0057,steel)
    for i in range(4):
        F(blue,[points[i],points[i-1],o-n*.034],outward=(points[i]+points[i-1]-2*o)-n*.025)
    for i in range(4):
        F('sapphire',[points[i-1],points[i],o+n*.021],[(0,0),(1,0),(.45,.93)],n)
    tube([o-b*h*.61+n*.009,o+n*.022,o+b*h*.61+n*.009],[.0007,.004,.0007],'glint',4)

def bez(p,n=13):
    a,b,c,d=map(A,p)
    return A([(1-t)**3*a+3*t*(1-t)**2*b+3*t*t*(1-t)*c+t**3*d for t in np.linspace(0,1,n)])
def body(ascendant=False):
    m.forge(10)
    for key in list(m.faces):
        if key not in ['coal','amber','honey','rim']:del m.faces[key]
    levels=[(.49,0,None),(.519,.024,steel),(.519,.086,blue),(.524,.095,steel),(.52,.109,steel),
        (.461,.145,blue),(.451,.161,steel),(.418,.241,blue),(.403,.43,blue),(.418,.64,blue),
        (.458,.72,blue),(.476,.734,steel),(.558,.763,blue),(.565,.776,steel),(.565,.852,blue),
        (.571,.865,steel),(.557,.882,steel),(.36,.889,blue),(.339,.896,steel),(.33,.887,blue)]
    for i,(r,y,mat) in enumerate(levels):
        row=m.ring(8,r,y,phase=pi/8)
        if i:m.section(prev,row,mat)
        else:F(blue,row)
        prev=row
    F(blue,row[::-1])
    for i in range(8):
        t=i*pi/4
        n=A([sin(t),0,cos(t)])
        side=A([cos(t),0,-sin(t)])
        def pt(x,y,depth=0):
            radius=np.interp(y,[v[1] for v in levels[:-1]],[v[0] for v in levels[:-1]])
            return side*x+n*(radius*cos(pi/8)+depth)+[0,y,0]
        corner=A([sin(t+pi/8),0,cos(t+pi/8)])
        tube([corner*r+[0,y,0] for r,y,_ in levels[5:12]],[.026,.023,.019,.018,.019,.026,.033],steel,7)
        for s in [-1,1]:
            for y,sgn in [(.154,1),(.716,-1)]:
                curve=bez([(s*.009,y),(s*.17,y+sgn*.017),(s*.13,y+sgn*.085),(s*.146,y+sgn*.22)],10)
                tube([pt(x,z,.003) for x,z in curve],np.linspace(.014,.003,10),steel,5)
                curve=bez([(s*.056,y),(s*.13,y+sgn*.07),(s*.102,y+sgn*.09),(s*.148,y+sgn*.134)],8)
                tube([pt(x,z,.005) for x,z in curve],np.linspace(.009,.002,8),'bright',4)
            for y in (.06,.815):
                tube([pt(s*x,y+delta,.004) for x,delta in [(.021,0),(.081,.017),(.128,.014),(.176,-.009)]],
                     [.004,.006,.004,.0015],steel,4)
        if i==0:
            m.bevel_box((0,.433,.384),(.245,.208,.033),blue,.008,trim=steel)
            frame=[(-.088,-.091),(.088,-.091),(.108,-.065),(.108,.065),(.088,.091),(-.088,.091),(-.108,.065),(-.108,-.065),(-.088,-.091)]
            tube([(x,.433+y,.405) for x,y in frame],.0058,steel)
            if ascendant:
                for sign in [-1,1]:
                    tube([(-.023-sign*.041,.37,.408),(-.023+sign*.041,.496,.408)],.008,steel,7)
                tube([(.063,.37,.408),(.063,.496,.408)],.008,steel,7)
                for h in (.37,.496):
                    for x in (-.065,.018,.063):
                        tube([(x-.019,h,.408),(x+.019,h,.408)],.004,steel)
            for s in ([] if ascendant else [-1,1]):
                tube([(-s*.049,.372,.408),(s*.049,.494,.408)],.009,steel,7)
                for y in (.372,.494):tube([(s*.049-.023,y,.408),(s*.049+.023,y,.408)],.004,steel)
        else:
            for y in (.38,.486):
                tube([pt(x,y+dy,.005) for x,dy in [(0,-.063),(.039,0),(0,.063),(-.039,0),(0,-.063)]],.0034,'glint',4)
            for s in (-1,1):tube([pt(0,.433+s*.116,.006),pt(0,.433+s*.177,.006)],[.004,.0006],'azure',4)
        if i%2==0:
            diamond(pt(0,.815,.014),.051,.081,n)
            diamond(pt(0,.068,.014),.044,.065,n)
    if not ascendant:
        for s in (-1,1):arm(s)

def arm(s):
    # Loft a lenticular blade along a pair of cubic splines, with a forked root and open crown.
    def path(rows):
        return A([[s*x,y,-.054] for x,y in bez(rows,16)])
    spine=np.vstack([path([(.403,.885),(.331,1.01),(.516,1.052),(.493,1.252)])[:-1],
        path([(.493,1.252),(.47,1.41),(.357,1.534),(.283,1.609)])])
    widths=np.interp(np.arange(len(spine)),[0,4,9,14,19,24,30],[.043,.022,.029,.053,.039,.021,.01])
    last=None
    for i,q in enumerate(spine):
        tangent=unit(spine[min(i+1,30)]-spine[max(i-1,0)])
        cross=A([s*tangent[1],-s*tangent[0],0])
        ring=[q+cross*widths[i]*cos(k*pi/4)+[0,0,min(.05,widths[i]*1.2)*sin(k*pi/4)] for k in range(8)]
        if last is None:F(steel,ring,outward=-tangent)
        else:
            for k in range(8):
                F(steel if k%4 in (0,1) else blue,[last[k-1],ring[k-1],ring[k],last[k]],
                  [(0,0),(1,0),(1,1),(0,1)],ring[k-1]+ring[k]-2*q)
        last=ring
    F(steel,ring,outward=tangent)
    for controls in [[(.36,.89),(.5,.94),(.405,1.07),(.486,1.199)],
        [(.449,.887),(.354,1.03),(.585,1.008),(.531,1.25)],
        [(.475,1.21),(.323,1.36),(.391,1.486),(.284,1.607)],
        [(.506,1.244),(.546,1.405),(.393,1.517),(.283,1.61)]]:
        tube(path(controls),np.linspace(.014,.004,16),steel,7)
    for z in (-1,1):
        for j,k in [(1,12),(19,30)]:
            tube([spine[i]+[0,0,z*min(.05,widths[i]*1.2)] for i in range(j,k)],.0033,'azure',5)
        diamond(A([s*.485,1.227,-.054+z*.051]),.034,.076,(0,0,z))
    jewel((s*.254,1.639,-.054),.126,.025,(-s,1.12,0),True)
    m.bevel_box((s*.405,.898,-.054),(.095,.036,.107),blue,.013,trim=steel)
def hoop(r,angle,color,N):
    u=radians(angle)
    yaw=radians(55 if angle>0 else 43)
    def polar(t,d=0,h=0):
        z=(r+d)*sin(t)
        x=(r+d)*cos(t)
        d=z*cos(u)+h*sin(u)
        return A([x*cos(yaw)+d*sin(yaw),h*cos(u)-z*sin(u),d*cos(yaw)-x*sin(yaw)])
    for j in range(N*4):
        t=j*tau/(N*4);v=t+tau/(N*4)
        for s in [-1,1]:
            F(blue,[polar(t,s*.003,-.009),polar(v,s*.003,-.009),polar(v,s*.003,.009),polar(t,s*.003,.009)],
                [(0,0),(1,0),(1,1),(0,1)],s*polar(t))
            F(steel,[polar(t,-.003,s*.009),polar(v,-.003,s*.009),polar(v,.003,s*.009),polar(t,.003,s*.009)],
                [(0,0),(1,0),(1,1),(0,1)],(s*sin(u)*sin(yaw),s*cos(u),s*sin(u)*cos(yaw)))
        if j%4:continue
        for side in [-1,1]:
            pts=[(0,-.006),(-.005,0),(0,.006),(.005,0),(0,-.006)] if j%12==0 else [(-.004,-.004),(0,.005),(.005,-.003)]
            tube([polar(t+x/r,side*.0035,h) for x,h in pts],.00132,color,4)
            if j%12==0:tube([polar(t+.012/r,side*.0035,-.004),polar(t+.012/r,side*.0035,.004)],.001,color,3)
        if j%16==0:
            for s in (-1,1):tube([polar(t-.051,0,s*.009),polar(t,0,s*.014),polar(t+.051,0,s*.009)],.0025,color,4)
def add(mesh,delta=(0,0,0)):
    for mat,verts in mesh.items():
        a=A(verts)
        a[:,:3]+=delta
        m.faces[mat].extend(a.tolist())

def build():
    materials()
    body()
    pedestal = export("ember-crucible-10")
    parts = []
    for key, height, radius in (("heart", .44, .088), ("inner", .102, .021), ("outer", .085, .017)):
        jewel((0, 0, 0), height, radius, small=key != "heart")
        parts.append(export("orbit-" + key))
    for key, radius, tilt, color, segments in (("ice", .157, 15, "glint", 24), ("sky", .208, -40, "azure", 32)):
        hoop(radius, tilt, color, segments)
        parts.append(export("orbit-" + key))
    add(pedestal)
    for part, x, y in [(0, 0, 1.338), (1, .255, 1.207), (2, .313, 1.417),
                        (1, -.255, 1.207), (2, -.313, 1.417), (3, 0, 1.338), (4, 0, 1.338)]:
        add(parts[part], (x, y, 0))
    export("celestium-still")
    dump("blocks/tiers.materials.json", dict(format=1, materials=mats))
