"""Rebuild the four 0.7 specialty masks and their Kiln particle blocks (Pillow, NumPy)."""
from pathlib import Path
from math import cos, sin, pi
import json

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[1]
VFX = ROOT / "vfx"


def grid(n):
    t = (np.arange(n) + .5) * 2 / n - 1
    return np.meshgrid(t, -t)


def save(name, alpha):
    a = Image.fromarray(np.round(np.clip(alpha, 0, 1) * 255).astype("uint8"))
    sprite = Image.new("RGBA", a.size, "white")
    sprite.putalpha(a)
    sprite.save(VFX / (name + ".png"), optimize=True)


def ward():
    # The physical crest is an 8 mm chevron and 14 mm stem, on a pitched plane.
    # Map 35 mm across the texture, with the tip pointing toward the -Z edge.
    crest = Image.new("L", (512, 512))
    pen = ImageDraw.Draw(crest)
    pen.line([(198,240), (256,370), (314,240)], 255, 29, joint="curve")
    pen.line([(256,143), (256,344)], 255, 26)
    def glow(r):
        return np.asarray(crest.filter(ImageFilter.GaussianBlur(r)), dtype=float)/255
    save("guardian-engraving", .92*glow(4) + .72*glow(19) + .44*glow(54))

    # Four heraldic shields face outwards, with the canopy's twin strokes and
    # keystone repeated in the gaps. The ground mark deliberately has no star.
    n = 1536
    mask = Image.new("L", (n, n))
    d = ImageDraw.Draw(mask)
    for sector in range(4):
        a = sector * pi / 2
        def line(points, width, value=255):
            xy = [((1 + x*cos(a) - y*sin(a))*n/2, (1 + y*cos(a) + x*sin(a))*n/2) for x,y in points]
            d.line(xy, value, round(n * width / 2), joint="curve")
        for r, cut, w, color in [(.907, 11, .009, 166), (.868, 10, .017, 255), (.627, 13, .009, 210)]:
            line([(r*sin(t), r*cos(t)) for t in np.linspace(cut*pi/180, (90-cut)*pi/180, 64)], w, color)
        line([(-.134,.621), (0,.594), (.134,.621), (.10,.788), (0,.928), (-.10,.788), (-.134,.621)], .019)
        line([(-.067,.733), (0,.654), (.067,.733)], .019)
        line([(0,.66),(0,.826)], .018)
        line([(.445,.445), (.496,.553), (.61,.61), (.553,.496), (.445,.445)], .018)
        for direction in [-1,1]:
            line([(direction*x,y) for x,y in [(.137,.814),(.209,.75),(.172,.661)]], .014, 224)
            for i in range(3):
                t = .381 + i*.085
                line([(direction*r*sin(t),r*cos(t)) for r in [.716,.793]], .013, 180)
    def blur(radius):
        return np.asarray(mask.filter(ImageFilter.GaussianBlur(radius)).resize((512,512),
                          Image.Resampling.LANCZOS), dtype=float)/255
    save("guardian-ward", .86*blur(1) + .49*blur(9) + .34*blur(31))


def optical_masks():
    x,y = grid(256)
    r = np.hypot(x,y)
    exp = np.exp
    save("wayfarer-optic", (.65*exp(-8*r*r) + .28*exp(-((r-.405)/.024)**2)
         + .65*exp(-3*x*x-550*y*y) + .22*exp(-16*x*x-60*y*y)) * (1-r**4))
    # Kiln's XZ quad samples V=1 at the near end (-Z). End before the texture edge.
    t = .5 + y*.5
    cone = x / (.08 + .225*t)
    save("wayfarer-shaft", exp(-1.6*cone**2)*(1-t)**1.65*np.minimum(1, t*40)
         *(.83+.12*np.cos(8*cone)+.05*np.cos(19*cone)))
    save("guardian-crest", .56*exp(-5*r*r) + .92*exp(-55*r*r))
    save("camp-flame", (.74*exp(-13*(x-.078*np.sin(y*7))**2/(1.08-y)-5*(y+.13)**2)
         + .4*exp(-4*r*r)) * (1-r**4))
    save("shroud-veil", np.maximum(0,1-r*r)**3 * (.5+.5*np.sin(r*5)**2))
    x,y = grid(64)
    save("camp-cinder", .78*exp(-22*x*x-8*y*y) + .38*exp(-5*(x*x+y*y)))
    save("guardian-spark", exp(-18*np.abs(x)-3*np.abs(y))*1.9 + .31*exp(-6*(x*x+y*y)))
    save("wayfarer-dust", exp(-17*(x*x+y*y)) + .16*exp(-5*(x*x+y*y)))


def filaments():
    x,y = grid(128)
    frames = []
    veil = np.maximum(0, 1-x*x-y*y)**2
    for a in np.linspace(0, 2*pi, 32, endpoint=False):
        # Two unequal, intertwined strands, rolling through one curl as they drift.
        strands = 0
        for shift, amplitude in [(0, 1), (2.1, .57)]:
            bend = x - .23*np.sin(4.3*y+a+shift) - .062*np.sin(8*y-a)
            width = .056 + .027*np.cos(a+3*y+shift)
            strands += amplitude*(.79*np.exp(-(bend/width)**2) + .17*np.exp(-14*bend*bend))
        frames.append(strands*veil)
    save("shroud-wisp", np.block([frames[i:i+8] for i in range(0,32,8)]))
    x,y = grid(256)
    r2 = x*x+y*y
    folds = np.sin(5*x+3*y+.9*np.sin(6*y)) + .5*np.cos(12*x-5*y+2*np.sin(3*x))
    save("shroud-mist", np.maximum(0, 1-r2)**2 * (.46+.23*folds))
    save("camp-haze", np.maximum(0, 1-r2)**2 * np.exp(-4*(x+.2*np.sin(7*y))**2) * (.6+.23*folds))


blocks = {}


def effect(name, texture, color, size, alpha, intensity=1, **options):
    particle = dict(texture="vfx/"+texture+".png", color=color, size=size, alpha=alpha,
                    intensity=intensity, blend="additive", emissive=1, speed=0)
    if "rate" not in options:
        particle.update(burst=1, maxCount=1, lifetime=3600, roll=0, spin=0)
    particle.update(options)
    blocks[name] = dict(cullDistance=40, particles=[particle])


def build():
    plane = dict(mesh="quad-xz", faceCamera=False)
    worn = dict(rate=24, lifetime=.105, maxCount=4)
    effect("camp-flame", "camp-flame", "#ff922a", .091, .61, 1.75)
    effect("camp-coals", "camp-flame", "#ffae47", .205, [0,.37,0], **worn)
    effect("camp-embers", "warmth-falloff", ["#ff7421","#ffdc6a","#ff6121","#b32d12"],
           [.015,.070,.057,.036,0], [0,1,.93,.62,0], 2.8, rate=7, lifetime=[1.05,2.25], maxCount=16,
           speed=[.115,.235], spread={"cone":24}, drag=.43, gravity=.022, shape={"ring":.026},
           spin=[-85,85], roll=[-30,30])
    effect("camp-haze", "camp-haze", "#ffbf72", [.11,.215,.25], [0,.11,.067,0],
           rate=2.5, lifetime=1.38, maxCount=4, speed=.13, spread={"cone":14}, spin=[-26,26])
    effect("shroud-heart", "shroud-veil", "#31e9ff", .219, .31, 1.35)
    effect("shroud-veil", "shroud-veil", "#31e9ff", .246, [0,.34,0], **worn)
    effect("shroud-wisp", "shroud-wisp", ["#1387dd","#59fff6","#83caff","#19a0cc"],
           [.082,.166,.213,.18], [0,.72,.64,.34,0], 1.4, rate=2.8, maxCount=8,
           lifetime=[1.75,2.7], shape={"ring":.061}, speed=[.06,.12], spread={"cone":26},
           roll=[-17,17], spin=[-14,14], flipbook={"columns":8,"rows":4,"fps":0})
    effect("shroud-mist", "shroud-mist", ["#248eab","#43cef5","#5b94db"], [.16,.292,.34],
           [0,.165,.113,0], rate=2.2, maxCount=8, lifetime=[2.1,3.5], speed=[.041,.08], shape={"ring":.077},
           spread={"cone":74}, roll=[0,360], spin=[-26,26], depthFade=.028)
    effect("guardian-crest", "guardian-engraving", "#ff982a", .0525, .94, 3, **plane)
    effect("guardian-crown", "guardian-crest", "#ff7624", .238, [0,.34,0], 1.5, **worn)
    effect("guardian-ward", "guardian-ward", "#ff9939", .485, .82, 2.35, **plane)
    effect("guardian-sparks", "warmth-falloff", ["#ffe18b","#ff982e","#ee3612"],
           [.018,.078,.055,0], [0,1,.81,0], 3.35, rate=1.6, maxCount=3, lifetime=[.41,.81],
           faceCamera=True, speed=[.31,.54], spread={"cone":63}, gravity=-1.18, shape={"ring":.034})
    effect("wayfarer-optic", "wayfarer-optic", "#fff3c8", .144, .68, 1.84)
    effect("wayfarer-glint", "wayfarer-optic", "#fff3c8", .141, [0,.53,0], 1.48, **worn)
    effect("wayfarer-dust", "warmth-falloff", ["#fff6c3","#ffdaa1"], [.012,.056,.048,.03,0],
           [0,.97,.76,.6,0], 2.2, rate=9, maxCount=19, lifetime=[1.1,2.1], speed=[.155,.327],
           spread={"cone":10}, gravity=-.016, spawnRadius=.024)
    effect("wayfarer-shaft", "wayfarer-shaft", "#ffeaaf", .92, .22, 1.28, depthFade=.022, **plane)
    (ROOT / "blocks/specialty.json").write_text(
        json.dumps(dict(format=1, vfx=blocks), indent=2)+"\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    ward()
    optical_masks()
    filaments()
    build()
