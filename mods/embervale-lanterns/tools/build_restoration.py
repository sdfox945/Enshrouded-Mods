"""Author the collectible sprites, pickup flares and recall flourishes. Requires NumPy and Pillow."""
import argparse
import json
from math import sin, cos, pi
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[1]
VFX = ROOT / "vfx"
colors = {
    "vitality": ("#730c29", "#ff2946", "#ffd478"),
    "endurance": ("#034b47", "#15df91", "#d5ff8b"),
    "arcane": ("#331997", "#538eff", "#edbfff"),
    "shroud-time": ("#07455c", "#36e0dd", "#ccfff3"),
}
blocks = {}


def icon(kind):
    import numpy as np

    n = 768
    v, u = np.mgrid[:n, :n] / n * 2 - 1
    r = np.hypot(u, v)
    ink = Image.new("L", (n,n))
    pen = ImageDraw.Draw(ink)
    def xy(x,y):
        return (round((x+1)*n/2),round((y+1)*n/2))
    def path(points, width=.026):
        pen.line([xy(x,y) for x,y in points],255,round(width*n/2),joint="curve")
    def gem(x,y,w,h):
        pen.polygon([xy(x-w,y),xy(x,y-h),xy(x+w,y),xy(x,y+h)],255)
    def arc(radius,start,end,width):
        pen.arc([xy(-radius,-radius),xy(radius,radius)],start,end,255,round(width*n/2))
    if kind=="vitality":
        heart = [(.024*sin(t)**3*16, .025-.024*(13*cos(t)-5*cos(2*t)-2*cos(3*t)-cos(4*t)))
                 for t in np.linspace(0,2*pi,210)]
        path(heart,.047)
        path([(-.47,.015),(-.16,.015),(-.085,-.115),(.01,.165),(.097,-.022),(.15,.015),(.47,.015)],.037)
        for phase in [0,180]:
            arc(.61,phase+10,phase+170,.022)
            gem(.594*cos(phase*pi/180),0,.095,.05)
    elif kind=="endurance":
        for sign in [1,-1]:
            path([(sign*.07,.35),(sign*.24,.24),(sign*.37,.04),(sign*.43,-.14),(sign*.27,-.07)],.038)
            path([(sign*.23,.04),(sign*.48,-.22)],.036)
        pen.polygon([xy(x,y) for x,y in [(.05,-.46),(-.20,.047),(-.039,.047),
                                          (-.098,.425),(.21,-.09),(.06,-.09)]],255)
        for phase in [0,180]:
            arc(.616,phase-76,phase+76,.027)
            path([(-.11,.548), (0,.663),(.11,.548)] if phase==0 else
                 [(-.11,-.548),(0,-.663),(.11,-.548)],.038)
    else:
        gem(.03,-.02,.133,.354)
        gem(.03,-.02,.29,.076)
        path([(.03,-.439),(.373,-.02),(.03,.399),(-.313,-.02),(.03,-.439)],.029)
        for phase in [24,144,264]:
            t=phase*pi/180
            arc(.625,phase+12,phase+108,.024)
            gem(.61*cos(t),.61*sin(t),.045,.077)
            gem(.48*cos(t+.29),.48*sin(t+.29),.019,.036)
    for deg in (209,218,227,322,330):
        t=deg*pi/180
        gem(.54*cos(t),.54*sin(t),.012,.015)
    arc(.561,236,274,.009)
    arc(.553,36,65,.012)
    def rgb(value):
        return np.array(bytes_to_tuple(value),float)
    dark,bright,metal=map(rgb,colors[kind])
    glass=np.clip(.11+.61*r**4+.42*np.exp(-14*((u+.26)**2+(v+.38)**2))+
        .33*np.exp(-24*((u-.1)**2+(v-.48)**2)),0,1)
    color=dark+(bright-dark)*glass[...,None]
    edge=np.exp(-((r-.52)/.018)**2)
    color+=edge[...,None]*metal*.68
    tint=np.clip((r-.55)*20,0,1)[...,None]
    color=color*(1-tint)+bright*tint
    glow=np.asarray(ink.filter(ImageFilter.GaussianBlur(15)))/255.
    stroke=np.asarray(ink)/255.
    color+=glow[...,None]*bright*.81
    color=color*(1-stroke[...,None])+stroke[...,None]*(metal+np.maximum(0,-v)[...,None]*86)
    spec=np.exp(-180*((u+.235)**2+(v+.387)**2))
    color+=150*spec[...,None]
    alpha=np.maximum(stroke,np.where(r<=.547,.97,.48*np.exp(-((r-.547)/.19)**2)))
    alpha+=glow*.68
    rgba=np.concatenate((color,(255*alpha)[...,None]),axis=2)
    Image.fromarray(np.clip(rgba,0,255).astype("uint8")).resize((256,256),Image.Resampling.LANCZOS).save(
        VFX/f"orb-{kind}.png",optimize=True)


def bytes_to_tuple(value):
    return tuple(bytes.fromhex(value[1:]))


def shroud_icon():
    size = 512
    art = Image.new("RGBA", (size, size))
    glow = Image.new("RGBA", art.size)
    glass = ImageDraw.Draw(art)
    glass.ellipse((93, 93, 419, 419), fill=(7, 51, 68, 182))
    glass.ellipse((98, 98, 414, 414), outline=(73, 216, 220, 205), width=4)

    def hourglass(canvas, color, width):
        pen = ImageDraw.Draw(canvas)
        for y in (158, 354):
            pen.rounded_rectangle((173, y - 6, 339, y + 6), 6, fill=color)
        for side in (-1, 1):
            silhouette = [(side * x + 256, y) for x, y in
                          [(61, 160), (53, 196), (24, 232), (10, 248), (10, 264),
                           (24, 280), (53, 316), (61, 352)]]
            pen.line(silhouette, fill=color, width=width, joint="curve")
        pen.polygon([(206, 340), (256, 298), (306, 340)], fill=color)
        pen.ellipse((251, 273, 261, 283), fill=color)
        for start in (22, 202):
            pen.arc((79, 79, 433, 433), start, start + 136, fill=color, width=5)

    hourglass(glow, (39, 220, 228, 240), 13)
    art = Image.alpha_composite(glow.filter(ImageFilter.GaussianBlur(21)), art)
    art = Image.alpha_composite(art, glow.filter(ImageFilter.GaussianBlur(8)))
    hourglass(art, (193, 255, 248, 252), 8)
    art.resize((256, 256), Image.Resampling.LANCZOS).save(VFX / "orb-shroud-time.png", optimize=True)


def block(key, tex, **kw):
    blocks[key]=dict(cullDistance=40,particles=[dict(texture=f"vfx/{tex}.png",emissive=1,
                        blend="additive",**kw)])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--shroud-time-only", action="store_true", help="Update only the Shroud Time pickup assets.")
    args = parser.parse_args()
    target = ROOT / "blocks/restoration.json"
    if args.shroud_time_only:
        blocks.update(json.loads(target.read_text())["vfx"])
    for kind,(_,core,trim) in colors.items():
        if kind == "shroud-time":
            shroud_icon()
        elif args.shroud_time_only:
            continue
        else:
            icon(kind)
        # Short cross-fades follow local emitter motion without a replicated entity.
        block("orb-"+kind,"orb-"+kind,rate=24,lifetime=.094,maxCount=4,
              color="#ffffff",intensity=1.55,alpha=[0,.94,.94,0],size=.31,
              roll=0,spin=0,speed=0)
        blocks["orb-"+kind]["particles"][0]["blend"]="alpha"
        block("motes-"+kind,"arcane-mote",rate=6,lifetime=[.85,1.6],speed=[.054,.126],
              color=[core,trim,core],shape={"ring":.116},spread={"cone":29},maxCount=10,
              intensity=2.2,alpha=[0,.98,.72,0],size=[.01,.026,.016,0])
        block("take-"+kind,"arcane-mote",burst=12,maxCount=12,lifetime=[.27,.57],
              color=[trim,core],spread="sphere",speed=[.26,.69],drag=2.2,
              alpha=[.87,.73,0],intensity=2.25,size=[.032,.027,0])
    palette=json.loads((ROOT/"blocks/light.json").read_text())["vfx"]
    for name,texture,angle,speed in ([] if args.shroud_time_only else [
        ("scrap","camp-cinder",18,.38),("copper","camp-cinder",32,.45),
        ("globe","arcane-mote",41,.31),("camp","camp-cinder",22,.58),
        ("shroud","shroud-veil",35,.39),("guardian","guardian-spark",51,.46),
        ("wayfarer","wayfarer-dust",21,.51),("arcanist","arcane-mote",66,.37)]):
        color=palette[name+"-glow"]["light"]["color"]
        block("return-"+name+"-glow",texture,burst=10,maxCount=10,
              lifetime=[.31,.67],color=[color,"#fff6d7",color],
              size=[.082 if name=="shroud" else .029,.039,0],
              alpha=[.61,.9,0],intensity=1.8,shape={"ring":.061},spread={"cone":angle},speed=[speed*.6,speed])
    target.write_text(json.dumps({"format":1,"vfx":blocks},indent=2)+"\n",
                                                   encoding="utf8",newline="\n")


if __name__=="__main__":
    main()
