"""Author the rigid lanterns in millimetres and export indexed, Y-up GLBs in metres."""

import math
from collections import defaultdict
from pathlib import Path
from math import cos, sin, pi, tau

from lantern_surfaces import LANES, build_surfaces
from lantern_glb import write_glb


ASSETS = Path(__file__).resolve().parents[1] / "assets"
IRON, TRIM, GLASS, RUNES = range(4)
SOLE = -185
GROUND_SCALE = 1.5  # Match GroundModelScale in LanternPlacement.cs.
TRIANGLES = defaultdict(list)


def unit(x, y, z):
    length = math.hypot(x, y, z)
    return x / length, y / length, z / length


def rotate(point, angle):
    x, y, z = point
    return x * cos(angle) + z * sin(angle), y, z * cos(angle) - x * sin(angle)


def face(material, points, finish="plate", uv=None, normals=None):
    """Map each strip to its finish. Shared index keys keep hard edges and UV seams split."""
    if uv is None:
        uv = ((0, 1), (1, 1), (1, 0), (0, 0))
    if material != GLASS:
        low, high = LANES[finish]
        uv = [(u, low + (high - low) * v) for u, v in uv]
    for i in range(1, len(points) - 1):
        indices = (0, i, i + 1)
        a, b, c = (points[j] for j in indices)
        x, y, z = (b[k] - a[k] for k in range(3))
        dx, dy, dz = (c[k] - a[k] for k in range(3))
        cross = (y * dz - z * dy, z * dx - x * dz, x * dy - y * dx)
        if math.hypot(*cross) < 1e-8:
            continue
        n = unit(*cross)
        TRIANGLES[material].append(tuple(
            (points[j], normals[j] if normals else n, uv[j]) for j in indices
        ))


def ring(material, profile, sides, *, phase=0, center=(0, 0), sphere=None):
    """Spin a (height, radius, finish of incoming band) profile, smoothing turned surfaces."""
    for lower, upper in zip(profile, profile[1:]):
        y0, r0 = lower[:2]
        y1, r1 = upper[:2]
        finish = upper[2] if len(upper) == 3 else "plate"
        for i in range(sides):
            points, normals, uv = [], [], []
            for step, y, r, t in ((i, y0, r0, 1), (i+1, y0, r0, 1), (i+1, y1, r1, 0), (i, y1, r1, 0)):
                angle = phase + tau * step / sides
                x, z = sin(angle), cos(angle)
                points.append((center[0] + r * x, y, center[1] + r * z))
                if sphere is not None:
                    normals.append(unit(r * x, y - sphere, r * z))
                    uv.append((step / sides, (-y - 77) / 94))
                else:
                    normals.append(unit((y1-y0) * x, r0-r1, (y1-y0) * z))
                    # Preserve scale across bands and unwrap the long axis around the body.
                    u = step / sides
                    if material == GLASS:
                        u = .02 if step == i else .98
                    elif finish == "plate":
                        u *= 3
                    uv.append((u, t))
            face(material, points, finish, uv, normals if sides >= 16 else None)


def plate(material, outline, z, depth, turn=0, bevel=.6, finish="plate", slope=0):
    """A formed plate with a raised bevel, optionally folded onto a pitched roof."""
    left, right = min(x for x, y in outline), max(x for x, y in outline)
    low, high = min(y for x, y in outline), max(y for x, y in outline)
    mx, my = (left+right)/2, (low+high)/2
    bevel = min(bevel, depth * .8, (right-left) * .28, (high-low) * .28)

    def layer(offset, inset):
        points = []
        for x, y in outline:
            x -= (x - mx) * 2 * inset / (right-left)
            y -= (y - my) * 2 * inset / (high-low)
            points.append(rotate((x, y, z + offset + (y-my) * slope), turn))
        return points

    back, wall, top = layer(-depth, 0), layer(-bevel, 0), layer(0, bevel)
    if material == GLASS:
        uv = [(.018 + .964 * (x-left)/(right-left), .018 + .964 * (high-y)/(high-low)) for x, y in outline]
    else:
        # Keep brush marks proportional across a wide repair and a narrow window jamb.
        uv = [(.5 + (x-mx)/79, .5 + (my-y)/max(33, high-low)) for x, y in outline]
    face(material, top, finish, uv)
    face(material, back[::-1], "recess", uv[::-1])
    for i in range(len(top)):
        j = (i + 1) % len(top)
        face(material, (back[i], back[j], wall[j], wall[i]), "seam")
        face(material, (wall[i], wall[j], top[j], top[i]), "edge")


def rectangle(material, x, y, width, height, z, depth, turn=0, **options):
    a, b = width / 2, height / 2
    plate(material, [(x-a, y-b), (x+a, y-b), (x+a, y+b), (x-a, y+b)], z, depth, turn, **options)


def stud(material, x, y, z, turn=0, radius=2, washer=False):
    """Rounded forged heads with a recessed shoulder, swept from the seat to the polished crown."""
    profile = [(1.25, -.25, 0), (1.10, .06, .22)] if washer else []
    profile += [(1, 0, .24), (.85, .43, .62), (.53, .62, .86), (0, .69, 1)]
    sides = 8 if radius >= 2.7 else 6
    for first, last in zip(profile, profile[1:]):
        for i in range(sides):
            points, uv = [], []
            for step, (r, height, v) in ((i, first), (i+1, first), (i+1, last), (i, last)):
                a = tau * step / sides
                points.append(rotate((x + radius*r*cos(a), y + radius*r*sin(a), z + radius*height), turn))
                uv.append((step / sides, v))
            face(material, points, "stud", uv)


def strap(material, path, width, depth, turn=0, bevel=.65):
    """Sweep a bevelled forged strip along its centerline in the local XY plane."""
    half, side = width / 2, depth / 2
    b = min(bevel, half * .7, side * .7)
    profile = [(half-b, side), (-half+b, side), (-half, side-b), (-half, -side+b),
               (-half+b, -side), (half-b, -side), (half, -side+b), (half, side-b)]
    sections = []
    length = 0.
    for i, (x, y, z) in enumerate(path):
        start = path[max(0, i-1)]
        end = path[min(len(path)-1, i+1)]
        nx, ny, _ = unit(end[1]-start[1], start[0]-end[0], 0)
        section = [rotate((x + nx*a, y + ny*a, z + dz), turn) for a, dz in profile]
        if sections:
            travel = length + math.dist(path[i-1], path[i]) / 84
            for j in range(8):
                k = (j + 1) % 8
                face(material, (sections[-1][j], section[j], section[k], sections[-1][k]),
                     "edge" if j % 2 else "plate", ((length, 0), (travel, 0), (travel, 1), (length, 1)))
            length = travel
        sections.append(section)
    cap_uv = [(.5 + a / width, .5 - dz / depth) for a, dz in profile]
    face(material, sections[0], "plate", cap_uv)
    face(material, sections[-1][::-1], "plate", cap_uv[::-1])


def bail(material, half_path, width, depth, pivot_radius):
    # The center of the upper bridge is half a strip-width below the contact with the belt hook.
    left = [(-x, y, 0) for x, y in reversed(half_path)]
    right = [(x, y, 0) for x, y in half_path]
    strap(material, left + [(0, -width/2, 0)] + right, width, depth, bevel=.85)
    reach, y = half_path[-1]
    for sign in (-1, 1):
        turn = sign * pi / 2
        stud(IRON, 0, y, reach + width/2 - .4, turn, pivot_radius, washer=True)
        stud(TRIM, 0, y, reach + width/2 + pivot_radius*.53, turn, pivot_radius*.53)


def belt_clip():
    # +X here is inward after the game-space mirror. The hook eye is at
    # the wearable origin. Rotate the whole link around that eye to place
    # its 7 mm contact button on the garment, without affecting the cage.
    strap(IRON, [(48,0,0),(43,0,0),(30,-2,0),(18,-2,0),(10,0,0),(6,0,0)], 4, 7, bevel=.75)
    for x,r,depth in ((48,5.6,9),(0,6.6,6)):
        loop=[(x+r*cos(i*tau/24),r*sin(i*tau/24),0) for i in range(25)]
        strap(IRON,loop,3,depth,bevel=.55)
    for sign in (-1,1):
        stud(IRON,sign*48,0,2.6,turn=0 if sign==1 else pi,radius=5.4,washer=True)

def scrap():
    """Squat, eight-sided iron lamp with a hanging bail and two fitted repairs."""
    phase = pi/8
    bail(IRON, [(17,-3.5), (29,-7), (38,-15), (43,-27), (47,-48), (50,-76), (50,-103)], 7, 8, 5.4)
    for x in (-13, 13):
        rectangle(TRIM, x, -4.5, 5.2, 9, 5, 10, bevel=.65)
    ring(IRON, [(SOLE,0), (SOLE,54), (-182,59,"edge"), (-178,60), (-174,59),
                (-164,54), (-160,54,"seam"), (-158,55,"edge"), (-155,55), (-154,48,"seam")], 8, phase=phase)
    ring(GLASS, [(-159,49), (-122,49)], 8, phase=phase)
    ring(IRON, [(-126,48), (-125,55,"seam"), (-121,57,"edge"), (-116,57),
                (-113,55,"edge"), (-87,29), (-84,27,"seam"), (-84,0)], 8, phase=phase)
    ring(TRIM, [(-87,27), (-85,30,"edge"), (-82,30), (-81,27,"edge"), (-81,0)], 8, phase=phase)
    vent_crown(-81,-69,18,10)
    ring(IRON, [(-70,17),(-68,21,"edge"),(-65,20),(-62,12),(-62,0)], 12)
    ring(TRIM, [(-62,9),(-60,8,"edge"),(-60,0)], 8)
    for i in range(8):
        angle = tau*i/8
        rectangle(IRON, 0, -140, 4.3, 34, 48, 4.6, angle, bevel=.65)
        rectangle(IRON, 0, -140, 6.4, 34, 52.2, 5, angle + phase, bevel=.85)
        stud(TRIM, 0, -119, 52.55, angle, 1.8, True)
        stud(TRIM, 0, -178, 55.1, angle, 2, True)
        strap(IRON, [(29,-87,0), (55,-113,0)], 2.1, 3.2, angle+phase, bevel=.5)
    for sign in (-1, 1):
        rectangle(IRON, 0, -107, 13, 21, 49, 13, sign*pi/2, bevel=1.35)
    # The upper patch follows the roof pitch. Rivets sit on the actual sloping face.
    top = [(-18,-111), (-13,-114), (9,-103), (10,-94), (4,-91), (-16,-103)]
    plate(TRIM, top, 43.5, 4.5, slope=-.924, bevel=1)
    for x, y in ((-13,-108), (5,-96), (4,-102)):
        stud(IRON, x, y, 43.5 - .924*(y+102.5), radius=2.05, washer=True)
    lower = [(3,-180), (20,-180), (20,-154), (16,-151), (-4,-163), (-4,-173)]
    plate(TRIM, lower, 54.05, 5.6, slope=-.247, bevel=1.1)
    for x, y in ((1,-170), (15,-175), (15,-157)):
        stud(IRON, x, y, 54.05 - .247*(y+165.5), radius=2.15, washer=True)


def vent_crown(bottom, top, radius, sides):
    ring(IRON, [(bottom, radius), (top, radius)], sides, phase=pi/sides)
    # Recessed dark cuts with a punched, rounded head.
    for i in range(sides):
        width = radius * sin(pi/sides) * .53
        socket = [(-width, bottom+2), (-width*.63, bottom+1), (width*.63, bottom+1),
                  (width, bottom+2), (width, top-3), (width*.65, top-1.4), (0, top-1),
                  (-width*.65, top-1.4), (-width, top-3)]
        plate(IRON, socket, radius*cos(pi/sides)+.33, .6, tau*i/sides, bevel=.15, finish="recess")


def lancet(x, base, peak, half):
    return [(x-half,base), (x+half,base), (x+half,peak-12), (x+half*.74,peak-6),
            (x,peak), (x-half*.74,peak-6), (x-half,peak-12)]


def copper():
    """Folded standing seams, a bell-shaped rain hood and individual inset lancet windows."""
    phase = pi/4
    bail(TRIM, [(11,-2.2), (18,-4), (24,-8.5), (27,-14), (27.8,-24), (27.8,-44)], 4.4, 5.4, 4.2)
    ring(IRON, [(-180,0), (-180,49), (-178.7,52,"edge"), (-177,52),
                (-174,47), (-171,46,"seam"), (-168,44,"edge"), (-81,44)], 4, phase=phase)
    ring(TRIM, [(-174,47), (-172,49,"edge"), (-170,49), (-168,45,"edge")], 4, phase=phase)
    ring(IRON, [(-86,44), (-83,48,"seam"), (-82,59,"recess"), (-80,62,"edge"),
                (-77,62), (-74,55), (-69,45), (-62,35), (-55,30), (-53,28,"edge"), (-53,0)], 4, phase=phase)
    ring(TRIM, [(-80,62.2), (-78,62.3,"edge"), (-77,62.1)], 4, phase=phase)
    vent_crown(-55, -39, 23.5, 14)
    ring(TRIM, [(-56,23), (-54,25,"edge"), (-52,24)], 16)
    ring(IRON, [(-41,23), (-39,26,"edge"), (-36,25), (-32,17), (-31,12,"seam"), (-31,0)], 20)
    ring(TRIM, [(-32,10), (-29,8,"edge"), (-29,0)], 16)
    for i in range(4):
        angle = i * pi/2
        # The four corner shoes keep the folded lower seam clear of the ground.
        rectangle(IRON, 29.5, -180, 14, 10, 36.5, 14, angle, bevel=1.3)
        stud(TRIM, 29.5, -180, 36.4, angle, 1.65, True)
        # Folded raised seams follow the changes in pitch along all four hip edges.
        strap(TRIM, [(r, y, 0) for y, r in ((-78,62),(-74,55),(-69,45),(-62,35),(-55,30))],
              2.5, 2.8, angle + phase, bevel=.42)
        for side in (-1, 1):
            strap(IRON, [(r*.707, y, side*r*.24) for y, r in ((-77,62),(-74,55),(-69,45),(-62,35),(-55,30))],
                  1.55, 2.3, angle, bevel=.36)
        stud(TRIM, 0, -70, 33.55, angle, 1.85, True)
        for x in (-29,29):
            rectangle(IRON, x, -126, 6.5, 88, 34, 5.3, angle, bevel=1.05)
            rectangle(IRON, x*.88, -126, 1, 76, 32.5, 1.9, angle, bevel=.2, finish="seam")
        for y in (-164, -88):
            rectangle(IRON, 0, y, 54, 5.6, 33.6, 4, angle, bevel=.85)
            for x in (-22,22):
                stud(TRIM, x, y, 33.45, angle, 1.35)
        for x in (-16,0,16):
            peak = -94 if x == 0 else -100
            plate(IRON, lancet(x,-160,peak,7.8), 32, 2.3, angle, bevel=.45, finish="seam")
            plate(TRIM, lancet(x,-159,peak-1.2,6.95), 33.4, 2.6, angle, bevel=.70)
            plate(GLASS, lancet(x,-157,peak-4,5.32), 33.65, .8, angle, bevel=.23)
    for sign in (-1,1):
        rectangle(IRON, 0,-44, 7, 7, 28, 7, sign*pi/2)
    for y in (-151, -107):
        rectangle(TRIM, 26, y, 11, 10, 36, 4, bevel=.8)
        for offset in (-4, 0, 4):
            ring(TRIM, [(y+offset-1.8,2.3), (y+offset-1.4,3.1,"edge"),
                        (y+offset+1.4,3.1), (y+offset+1.8,2.3,"edge")], 8, center=(31,35))
        ring(IRON, [(y-6.6,0), (y-6.6,1.45), (y+6.6,1.45), (y+6.6,0)], 8, center=(31,35))
        stud(IRON, 24, y, 36, radius=1.35)
    # Swing catch with a pivot boss and keeper.
    rectangle(IRON, -29,-130, 12, 16, 36, 5, bevel=1.1)
    rectangle(TRIM, -15,-130, 5, 12, 38, 5, bevel=.7)
    stud(TRIM,-29,-130,36,radius=4.2,washer=True)
    strap(TRIM, [(-29,-130,39),(-23,-127.5,40),(-18,-128,40),(-15,-132,40),(-10,-132,40)], 3.2, 3.3)
    stud(IRON,-29,-130,40.5,radius=1.8)


def globe():
    """Turned blue steel and brass fittings around a continuous opal diffuser."""
    arc = [(19*sin(i*pi/20), -22 + 19.5*cos(i*pi/20)) for i in range(1,11)]
    bail(TRIM, arc + [(19,-37),(20.5,-55)], 5, 5, 3.55)
    ring(IRON, [(SOLE,0), (SOLE,38), (-183,42,"edge"), (-177,42), (-175,39,"edge"),
                (-171,30), (-168,24), (-163,23,"seam"), (-163,0)], 8, phase=pi/8)
    ring(TRIM, [(-183,42.25), (-181.5,42.35,"edge"), (-180.6,42.15)], 8, phase=pi/8)
    ring(TRIM, [(-169,25),(-166,29,"edge"),(-161,29),(-160,27,"edge")], 24)
    # Smooth latitude normals, with the UV seam hidden by a meridian.
    globe_profile = [(-124 + 47*sin(a), 47*cos(a)) for a in (i*pi/24 for i in range(-10,11))]
    ring(GLASS, globe_profile, 32, sphere=-124, phase=pi/8)
    ring(TRIM, [(-128.8,46.5),(-128,49,"edge"),(-127.2,49.7),
                (-120.8,49.7),(-120,49,"edge"),(-119.2,46.5)], 32)
    ring(IRON, [(-87,29),(-84,30,"edge"),(-79,28),(-75,21),(-73,21,"seam"),(-73,0)], 24)
    ring(TRIM, [(-83,29.1),(-81.4,29.2,"edge"),(-80.8,28.7)], 24)
    vent_crown(-75, -60, 19, 12)
    ring(IRON, [(-61,19),(-59,23,"edge"),(-56,22.5),(-52,15),(-48,10),(-48,0)], 24)
    ring(TRIM, [(-58,22.8),(-57,23,"edge"),(-56,22.8)], 24)
    ring(TRIM, [(-49,11),(-47,12,"edge"),(-45,10),(-45,0)], 16)
    ring(IRON, [(-45,7),(-43,7,"edge"),(-42,5),(-42,0)], 16)
    for i in range(8):
        angle = tau * i / 8 + pi/8
        meridian = [(49.5*cos(a), -124 + 49.5*sin(a), 0) for a in (j*pi/20 for j in range(-6,7))]
        meridian[0] = (27.5, -163, 0)
        meridian[-1] = (27.5, -83, 0)
        strap(IRON, meridian, 3.1, 6.6, angle, bevel=.67)
        # Face outward along the radial direction of the rib.
        outward = angle + pi/2
        plate(TRIM, [(0,-132), (5.6,-124), (0,-116), (-5.6,-124)], 52.5, 4, outward, bevel=.89)
        stud(IRON, 0,-124,52.5,outward,2.28)
        stud(TRIM, 0,-124,49.65,outward + pi/8,1.28)
        stud(TRIM, 0,-83,29.9,outward,1.55)
        stud(TRIM, 0,-162.4,29.2,outward,1.65)
        stud(TRIM, 0,-178,38.75,outward + pi/8,1.2)


def camp():
    """Low bronze pan on splayed feet. Leaf ribs hold the seeded amber windows."""
    bail(TRIM, [(17,-3), (31,-8), (42,-20), (48,-36), (51,-62), (52,-106)], 6, 7, 4.3)
    ring(IRON, [(-173,0), (-173,49), (-170,55,"edge"), (-161,55),
                (-159,54,"seam"), (-156,53,"edge"), (-156,0)], 12)
    ring(GLASS, [(-160,52), (-112,51)], 12)
    ring(TRIM, [(-166,55), (-164,56,"edge"), (-162,55)], 12)
    ring(IRON, [(-114,0), (-114,54,"seam"), (-111,56), (-107,56,"edge"),
                (-103,52), (-85,25), (-81,23,"seam"), (-81,0)], 12)
    ring(TRIM, [(-111,56.2),(-109,56.5,"edge"),(-108,56)],12)
    vent_crown(-83,-69,21,12)
    ring(IRON, [(-71,21),(-68,24,"edge"),(-65,22),(-62,13),(-62,0)],16)
    ring(TRIM, [(-62,11),(-59,8,"edge"),(-59,0)],12)
    for i in range(6):
        angle = i*tau/6
        strap(TRIM, [(26,-85,0),(52,-103,0)], 2.4, 3.3, angle+pi/2)
        stud(TRIM, 0,-105,54,angle,1.8)
        rectangle(IRON, 0,-135,5.8,47,53.4,4,angle)
        for side in (-1,1):
            for j in range(3):
                y = -153 + j*10
                leaf = [(0,y), (8,y+3), (13,y+14), (5,y+12), (0,y+6)]
                if side < 0:
                    leaf = [(-x,h) for x,h in reversed(leaf)]
                plate(TRIM, leaf, 54.4, 3.6, angle, bevel=.85)
        strap(TRIM, [(0,-157,54),(0,-127,54),(0,-114,53)], 3.2, 2.3, angle)
        stud(TRIM, 0,-163,55.5,angle,2.6,True)
    for i in range(4):
        angle = pi/4 + i*pi/2
        plate(IRON, [(-8,SOLE),(8,SOLE),(5,-162),(-5,-162)], 57, 10, angle, slope=-.25)
        rectangle(TRIM, 0,-182.5,15,4.5,60,11,angle)
        stud(TRIM, 0,-170,57,angle,2.25)


def shroud():
    """Tapered ebonwood shutters, iron ferrules, pointed crown and a folded bail."""
    bail(TRIM, [(11,-2.5),(19,-8),(23,-19),(18,-34),(15,-46),(21,-55)],5,5,3.2)
    ring(TRIM, [(SOLE,0),(SOLE,39),(-181,43,"edge"),(-172,43),
                (-169,41,"seam"),(-163,40),(-163,0)],10)
    ring(IRON, [(-170,41),(-146,39),(-141,36)],10)
    ring(GLASS, [(-147,35),(-71,21)], 10)
    ring(TRIM, [(-149,41),(-146,43,"edge"),(-142,43),(-140,40,"seam")],10,phase=pi/10)
    ring(TRIM, [(-110,34),(-108,36,"edge"),(-103,35),(-101,33,"seam")],10,phase=pi/10)
    ring(TRIM, [(-75,0),(-75,24),(-70,26,"edge"),(-66,24),(-61,19),
                (-56,17,"seam"),(-53,23,"edge"),(-50,22),(-50,0)],10)
    ring(IRON, [(-50,15),(-44,13),(-42,10,"edge"),(-27,0)],8)
    for i in range(10):
        turn = i*tau/10
        plate(IRON, [(-8,-164),(8,-164),(4,-81),(0,-65),(-4,-81)], 33, 7, turn, slope=-.18)
        strap(TRIM, [(0,-142,38),(0,-107,32),(0,-74,26)], 2, 2, turn, bevel=.45)
        for y,z in [(-176,41),(-144,41),(-105,34.6),(-69,25)]:
            stud(TRIM,0,y,z,turn,1.9)
        if i % 2 == 0:
            plate(TRIM, [(-5,SOLE),(5,SOLE),(6,-169),(0,-158),(-6,-169)],44,5,turn)
            stud(TRIM,0,-176,44,turn,2,True)


def guardian():
    """Raised shield bosses, a scalloped steel canopy and opposed ember rune panels."""
    bail(IRON, [(12,-3),(25,-7),(32,-21),(32,-35),(38,-49),(38,-61)],6,8,4)
    ring(IRON, [(SOLE,0),(SOLE,44),(-181,51,"edge"),(-169,51),
                (-160,46,"seam"),(-150,47),(-147,46,"edge"),(-147,0)],8,phase=pi/8)
    ring(TRIM, [(-168,51.1),(-166,50.4,"edge"),(-164,49)],8,phase=pi/8)
    ring(GLASS, [(-152,43),(-91,43)], 8,phase=pi/8)
    ring(IRON, [(-100,0),(-100,48),(-95,56,"edge"),(-83,50),
                (-60,37),(-50,27,"seam"),(-48,0)],8,phase=pi/8)
    ring(TRIM, [(-57,35),(-54,36,"edge"),(-51,31)],8,phase=pi/8)
    vent_crown(-50,-40,20,10)
    ring(IRON, [(-41,20),(-38,22,"edge"),(-35,17),(-35,0)],10)
    for i in range(8):
        angle = i*pi/4 + pi/8
        rectangle(IRON,0,-124,9,56,46.5,7,angle,bevel=1.4)
        rectangle(TRIM,0,-123,2.6,51,47.1,2.5,angle)
        plate(IRON,[(-8,SOLE),(8,SOLE),(8,-160),(0,-152),(-8,-160)],51.5,10,angle,bevel=1.4)
        stud(TRIM,0,-167,51.5,angle,2.9,True)
    for i in range(4):
        angle = i*pi/2
        # Each crest is a pair of sloping shield wings and a central keystone.
        for sign in (-1,1):
            wing = [(0,-107),(22,-94),(33,-88),(17,-62),(0,-58)]
            if sign < 0:
                wing = [(-x,y) for x,y in reversed(wing)]
            plate(IRON,wing,47,14,angle,bevel=1.4,slope=-.49)
            strap(TRIM, [(0,-106,59),(sign*20,-94,53),(sign*32,-88,50.5)],3,3,angle)
        plate(TRIM, [(0,-111),(7,-99),(6,-66),(0,-54),(-6,-66),(-7,-99)],49,8,angle,slope=-.49)
        stud(IRON,0,-92,54,angle,3.4,True)
        strap(RUNES,[(-4,-78,47),(0,-70,43.3),(4,-78,47)],1.8,1.8,angle)
        strap(RUNES,[(0,-84,50.4),(0,-72,44.4)],1.6,1.8,angle)
        rectangle(IRON,0,-123,4,56,42,4.5,angle)
        stud(TRIM,0,-154,43.5,angle,2.4)


def wayfarer():
    """Stitched leather field case with brass lens rings and a projecting half visor."""
    bail(TRIM,[(10,-2.4),(22,-7),(29,-20),(30,-33),(30,-48)],4.8,5,4)
    ring(TRIM,[(SOLE,0),(SOLE,31),(-182,35,"edge"),(-177,35),
               (-174,31,"seam"),(-168,27),(-158,27),(-156,34,"edge"),(-156,0)],20)
    ring(IRON,[(-158,0),(-158,39),(-154,43,"edge"),(-64,43),(-59,39),(-59,0)],4,phase=pi/4)
    ring(TRIM,[(-67,44),(-62,46,"edge"),(-58,39),(-56,26),(-56,0)],4,phase=pi/4)
    vent_crown(-56,-38,25,14)
    ring(TRIM,[(-40,25),(-38,29,"edge"),(-35,28),(-32,20),(-32,0)],20)
    for y in (-145,-80):
        ring(IRON,[(y-5,43),(y-4,47,"edge"),(y+4,47),(y+5,43)],4,phase=pi/4)
        for turn in (pi/2,-pi/2):
            rectangle(TRIM,0,y,16,12,35,4,turn)
            rectangle(IRON,0,y,11,7,35.5,2,turn)
            rectangle(TRIM,1,y,11,1.6,36,1.8,turn)
    for turn in (pi/2,-pi/2):
        rectangle(TRIM,0,-48,8,8,30,7,turn)
        for x in (-25,25):
            for j in range(14):
                y = -152 + 6*j
                strap(TRIM,[(x-1.3,y,31),(x+1.3,y+2,31)],1.2,1.6,turn,bevel=.28)
    # A turned bezel around the front optical axis (+Z), with planar radial UVs.
    def lens_band(mat, profile, segments=28):
        for (r0,z0),(r1,z1) in zip(profile,profile[1:]):
            for i in range(segments):
                points, uv = [], []
                for j,r,z in [(i,r0,z0),(i+1,r0,z0),(i+1,r1,z1),(i,r1,z1)]:
                    a = j*tau/segments
                    x,y = r*cos(a),r*sin(a)
                    points.append((x,y-113,z))
                    uv.append((.5+x/53,.5-y/53))
                face(mat,points,"edge" if mat == TRIM and z0>42 else "plate",uv)
    lens_band(TRIM,[(30,29),(31,32),(30,40),(28,44),(25,44),(24,39)])
    lens_band(GLASS,[(25,39),(20,43),(13,45),(6,46),(0,46.3)])
    for i in range(20):
        a,b = i*pi/20,(i+1)*pi/20
        def hood(angle, r, front):
            return (r*cos(angle), -113+r*sin(angle), 44+11*sin(angle) if front else 30)
        for r in (33,35):
            quad = [hood(a,r,False),hood(b,r,False),hood(b,r,True),hood(a,r,True)]
            face(TRIM,quad if r==35 else quad[::-1])
        face(TRIM,[hood(a,35,True),hood(b,35,True),hood(b,33,True),hood(a,33,True)],"edge")
    for turn in (0,pi):
        for x in (-24,24):
            for y in (-148,-72):
                stud(TRIM,x,y,34,turn,2.1,True)


def arcanist():
    """Open electrum arches shelter a separate eight-facet amethyst and rune inlays."""
    arc = [(21*sin(i*pi/18), -24+21.5*cos(i*pi/18)) for i in range(1,10)]
    bail(TRIM,arc+[(21,-43)],5,6,3.5)
    ring(IRON,[(SOLE,0),(SOLE,43),(-181,47,"edge"),(-175,47),
               (-165,39),(-162,39,"seam"),(-158,41),(-155,36,"edge"),(-155,0)],8,phase=pi/8)
    ring(TRIM,[(-182,46),(-179,48,"edge"),(-177,48)],8,phase=pi/8)
    ring(TRIM,[(-158,17),(-154,19,"edge"),(-151,11),(-147,7),(-147,0)],16)
    ring(IRON,[(-74,0),(-74,24),(-72,30,"edge"),(-65,29),(-58,21),(-55,22),(-55,0)],16)
    ring(TRIM,[(-68,29),(-66,30,"edge"),(-64,29)],16)
    vent_crown(-57,-44,18,10)
    ring(TRIM,[(-45,19),(-43,22,"edge"),(-40,19),(-39,0)],16)
    # One glass primitive, with a rotation pivot at (0, -111, 0) mm. Keep clear of the arches.
    for i in range(8):
        a,b = i*pi/4,(i+1)*pi/4
        def point(angle,r,y):
            return (sin(angle)*r,y,cos(angle)*r)
        p,q = point(a,23,-119),point(b,23,-119)
        r,s = point(a+.16,15,-93),point(b+.16,15,-93)
        # Alternate clear and deep facets around the crystal's long axis.
        u = (.05, .64, .33, .77)[i % 4]
        face(GLASS,[(0,-143,0),q,p],uv=[(.5,1),(u+.2,.63),(u,.63)])
        face(GLASS,[p,q,s,r],uv=[(u,.63),(u+.2,.63),(u+.18,.27),(u+.03,.27)])
        face(GLASS,[r,s,(0,-79,0)],uv=[(u+.03,.27),(u+.18,.27),(.5,0)])
    for i in range(6):
        turn = i*tau/6 + pi/6
        strap(IRON,[(40,-165,0),(38,-151,0),(38,-106,0),(35,-87,0),(28,-70,0)],
              5,6.8,turn+pi/2,bevel=1.1)
        for side in (-1,1):
            strap(TRIM,[(side*19,-159,32),(side*19,-104,33),(side*16,-94,34),
                        (side*10,-85,33),(0,-77,30)],3.5,3.7,turn,bevel=.75)
        ring(TRIM,[(-160,3.7),(-155,3.9,"edge"),(-149,2.7)],8,
             center=(37*sin(turn+pi/6),37*cos(turn+pi/6)))
        plate(TRIM,[(0,-80),(5,-72),(0,-61),(-5,-72)],31.4,4,turn)
        stud(IRON,0,-71,31.6,turn,2)
        stud(RUNES,0,-71,32.7,turn,1.25)
        plate(TRIM,[(-7,SOLE),(7,SOLE),(5,-159),(0,-148),(-5,-159)],44,9,turn,slope=-.18)
        stud(IRON,0,-174,45.6,turn,2.45,True)
        strap(RUNES,[(-3,-163,44),(0,-157,43),(3,-163,44)],1.5,1.6,turn)
    for i in range(8):
        turn=i*pi/4
        strap(RUNES,[(-4,-174,43),(0,-167,39.4),(4,-174,43)],1.6,2,turn)
        strap(RUNES,[(0,-175,43.5),(0,-169,40.5)],1.3,1.9,turn)


def export_arcane_parts():
    # Keep the original hook origin on both meshes so a client without the
    # pose program sees a complete, aligned lamp at the stock attachment.
    for location, scale in (("belt", 1.), ("ground", GROUND_SCALE)):
        for part, materials in (("core", (GLASS,)), ("cage", (IRON, TRIM, RUNES))):
            name = f"arcanist-{location}-{part}"
            write_glb(ASSETS / f"src/{name}.glb", name,
                      {key: TRIANGLES[key] for key in materials}, "arcanist", scale=scale)


def build():
    build_surfaces(ASSETS.parent)
    belt_clip()
    write_glb(ASSETS / "src/clip.glb", "Belt clip", TRIANGLES, "b1")
    for tier, design in (("b1", scrap), ("b2", copper), ("b3", globe), ("camp", camp),
                         ("shroud", shroud), ("guardian", guardian), ("wayfarer", wayfarer),
                         ("arcanist", arcanist)):
        TRIANGLES.clear()
        design()
        vertices = [p for faces in TRIANGLES.values() for triangle in faces for p, n, uv in triangle]
        if min(p[1] for p in vertices) != SOLE or abs(max(p[1] for p in vertices)) > .001:
            raise ValueError(f"{tier}: sole or bail contact moved")
        if max(math.hypot(x, z) for x,y,z in vertices) > 66:
            raise ValueError(f"{tier}: exceeds belt envelope")
        expected = {IRON, TRIM, GLASS}
        if tier in ("arcanist", "guardian"):
            expected.add(RUNES)
        if set(TRIANGLES) != expected:
            raise ValueError(f"{tier}: missing a material binding")
        write_glb(ASSETS / f"src/{tier}.glb", f"Embervale Lanterns {tier.upper()}", TRIANGLES, tier)
        write_glb(ASSETS / f"src/{tier}-ground.glb", f"Placed lantern {tier.upper()}",
                  TRIANGLES, tier, scale=GROUND_SCALE)
        if tier == "arcanist":
            export_arcane_parts()


if __name__ == "__main__":
    import sys
    if sys.argv[1:]==["--clip-only"]:
        belt_clip()
        write_glb(ASSETS / "src/clip.glb", "Belt clip", TRIANGLES, "b1")
    else:
        build()
