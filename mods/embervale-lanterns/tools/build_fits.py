"""Generate clearance numbers from local assets. Requires Kiln cooktools' tools folder.
python -B build_fits.py GAME CATALOG TOOLS REPORT_DIR OUTPUT_CS
Never exports a game mesh. Use a private copy of cooktools (type cache).
"""
from pathlib import Path
import gzip, re, sys, math, json, hashlib, csv, collections, base64
game, catalog, tools, out, generated = map(Path, sys.argv[1:])
sys.path[:0]=[str(tools/'kfc'), str(tools/'modelcook')]
from kfc import mesh
from kfc.archive import Kfc,ResourceKey
from kfc.blob import Decoder
from kfc.refl import TypeDb
from cook import steps,gltf
out.mkdir(parents=True,exist_ok=True)
mod=Path(__file__).resolve().parents[1]
data=json.loads(catalog.read_text(encoding='utf-8-sig'))
assert data['game']['exeSha256']==hashlib.sha256((game/'enshrouded.exe').read_bytes()).hexdigest()
db=TypeDb.from_exe(game/'enshrouded.exe')
k=Kfc(game)
dec=Decoder(db)
typ=db.get('keen::ItemInfo')['hash']
joint=steps.slot_joints(k,db,steps.PLAYER_SKELETON)['Pelvis']
rig=mesh.skeleton_rh(mesh.load_hierarchy(k,db,steps.PLAYER_SKELETON))
_,py,pz=[v[3] for v in rig[joint]['global'][:3]]
assert .96<py<1.04
lamps=['b1','b2','b3','camp','shroud','guardian','wayfarer','arcanist-belt-cage']
# 1 cm cells in the YZ plane, origin at the pelvis. Match the model cook's X mirror.
def lamp_samples(n,angle,pitch):
    samples={}
    for g in gltf.read(mod/f'assets/src/{n}.glb')['primitives']:
        for x,y,z in g['positions']:
            if -y<=.21:
                c,s=math.cos(math.radians(angle)),math.sin(math.radians(angle))
                t=math.radians(pitch)
                xx,yy=-x*c-y*s,-x*s+y*c
                key=round((yy*math.cos(t)-z*math.sin(t))*100),round((yy*math.sin(t)+z*math.cos(t))*100)
                samples[key]=min(samples.get(key,999),math.floor(xx*1000))
    return samples
# Numeric chamber/handle clearance probes only. No mesh, normals or materials.
samples=[]
for lamp in lamps:
    for angle in range(5,51,5):
        rest=lamp_samples(lamp,angle,0)
        swing={}
        for pitch in (-3,3):
            for yz,x in lamp_samples(lamp,angle+5,pitch).items():
                swing[yz]=min(x,swing.get(yz,999))
        samples.extend((rest,swing))
# At each station retain the outermost X on the right hip. Sample indexed LOD0
# faces at vertices and along a barycentric lattice with a <=6 mm target.
def surface(guid):
    model=mesh.load_render_model(k,db,guid)
    if model.desc['hierarchy']!=steps.PLAYER_SKELETON: raise ValueError("different skeleton")
    maps=[{},{}]
    for g in mesh.triangles(model).submeshes:
        for body,plane in enumerate(maps):
            positions=g['positions']
            morph=g.get('morphs',{}).get('Female')
            if body and morph:
                positions=[(x+u,y+v,z+w) for (x,y,z),(u,v,w) in zip(positions,morph)]
            # Exclude sleeves and hands hanging in the rest pose. Their reach
            # cannot be used to size the belt. Joints outside the thigh/torso
            # column are identified from the actual bind matrix.
            limb=[abs(rig[j[w.index(max(w))]]['global'][0][3])>.24
                  for j,w in zip(g.get('joints',[]),g.get('weights',[]))]
            idx=g['indices']
            for off in range(0,len(idx),3):
                if limb and all(limb[i] for i in idx[off:off+3]):continue
                a,c,e=[positions[i] for i in idx[off:off+3]]
                if max(a[0],c[0],e[0])<.07 or min(a[0],c[0],e[0])>.37:continue
                if max(a[1],c[1],e[1])<py-.25 or min(a[1],c[1],e[1])>py+.27:continue
                if max(a[2],c[2],e[2])<pz-.24 or min(a[2],c[2],e[2])>pz+.21:continue
                stepsize=max(1,min(56,math.ceil(max(math.dist(a,c),math.dist(c,e),math.dist(a,e))*180)))
                for i in range(stepsize+1):
                    for j in range(stepsize+1-i):
                        u,v=i/stepsize,j/stepsize
                        x=a[0]*(1-u-v)+c[0]*u+e[0]*v
                        if not .07<x<.37: continue
                        y=a[1]*(1-u-v)+c[1]*u+e[1]*v-py
                        z=a[2]*(1-u-v)+c[2]*u+e[2]*v-pz
                        cell=round(y*100),round(z*100)
                        plane[cell]=max(plane.get(cell,0),math.ceil(x*1000))
    return maps

# Store only the right-side distance required at each centimetre station.
# A 2 mm unit covers the supported range without retaining any vertices.
def distances(plane):
    return bytes((plane.get((y,z),0)+1)//2 for y in range(-24,27) for z in range(-23,21))

rows=[];cache={};profiles={};looks={};errors=[];bare=[{},{}];masks=collections.Counter()
for item in data['sections']['items']:
    eq=dec.decode(typ,k.read(ResourceKey(item['guid'],typ,0)))['equipment']
    slot=eq['slot']
    body=slot in ('BodyPart_Chest','BodyPart_Waist','BodyPart_UpperLegs','BodyPart_Crotch')
    if not body and slot not in ('Armour_UpperBody','Armour_LowerBody'):continue
    base=eq['visualModel']
    variants=[base]+[v['model'] for v in eq['visualModels']]
    planes=[{},{}];registered=0
    female=next((v["model"] for v in eq["visualModels"] if v["mask"]==["Female"]),base)
    for model in dict.fromkeys(variants):
        if model==str(__import__('uuid').UUID(int=0)):continue
        if model not in cache:
            try:cache[model]=surface(model)
            except Exception as ex:
                errors.append((item['name'],str(ex)[:150]));cache[model]=None
        if cache[model] is None:continue
        registered+=1
        for j,(p,q) in enumerate(zip(planes,cache[model])):
            if model!=(female if j else base):continue
            for cell,x in q.items():p[cell]=max(p.get(cell,0),x)
    if body:
        for j,plane in enumerate(planes):
            if 'elder' in item['name'] or 'Dummy' in item['name']:continue
            for cell,x in plane.items():bare[j][cell]=max(bare[j].get(cell,0),x)
        continue
    key=int(item['id'],16)
    values=[distances(p) for p in planes]
    registered=registered if all(max(x)>0 for x in values) else 0
    if registered:
        profiles[key]=b"".join(values)
        looks[key]=int.from_bytes(hashlib.sha256((base+'|'+','.join(sorted(set(variants)))).encode()).digest()[:4],'little')
    rows.append([item['id'],item['name'],item.get('displayName'),slot,item['name'].startswith('Vanity'),registered,len(set(variants)),2*max(values[0]),2*max(values[1]),'geometry' if registered else 'fallback'])
profiles[0]=b"".join(distances(p) for p in bare)
assert max(profiles[0])>60
with (out/'coverage.csv').open('w',newline='',encoding='utf-8-sig') as f:
    w=csv.writer(f);w.writerow(['id','catalog','label','slot','vanityName','models','declared','baseMaxMm','morphMaxMm','method']);w.writerows(rows)
(out/'generator.json').write_text(json.dumps(dict(client=data['game']['exeSha256'],pelvis=[joint,py,pz],lamps=lamps,models=len(cache),measured=len(profiles)-1,items=len(rows),errors=errors,barePeakMm=[max(distances(p))*2 for p in bare]),indent=2))
# Store a distance per lamp/candidate, deduplicating matching looks across item IDs.
encoded={};lines=[]
for key,req in sorted(profiles.items()):
    token=req
    if token not in encoded:encoded[token]=len(encoded)
    lines.append(f'        [0x{key:08X}u]={encoded[token]},')
src="""// Auto-generated by tools/build_fits.py. Distances in 2 mm units.
namespace EmbervaleLanterns;
internal static class HipCatalog
{
    internal const int Plane=51*44,Stride=2*Plane;
    internal static readonly Dictionary<uint,int> Lookup=new()
    {
"""+'\n'.join(lines)+"""
    };
    internal static readonly Dictionary<uint,uint> Looks=new()
    {
"""+'\n'.join(f'        [0x{key:08X}u]=0x{look:08X}u,' for key,look in sorted(looks.items()))+"""
    };
    internal static readonly byte[] Data=Inflate(
"""+' +\n'.join('        "'+part+'"' for part in re.findall('.{1,160}',base64.b64encode(gzip.compress(b"".join(encoded),mtime=0)).decode()))+""");
    private static byte[] Inflate(string payload)
    {
        using var input=new MemoryStream(Convert.FromBase64String(payload));
        using var stream=new System.IO.Compression.GZipStream(input,System.IO.Compression.CompressionMode.Decompress);
        using var raw=new MemoryStream();
        stream.CopyTo(raw);
        return raw.ToArray();
    }
    internal static readonly byte[][] Probes =
    [
"""+'\n'.join('        Convert.FromBase64String("'+base64.b64encode(bytes(v for (y,z),x in sorted(mask.items()) for v in [y+64,z+64,min(255,x+64)])).decode()+'"),' for mask in samples)+"""
    ];
}
"""
generated.write_text(src,encoding='utf-8')
print(len(rows),len(profiles)-1,len(cache),len(encoded),errors[:2],len(src))
