"""Local +Z is the front ridge. All ornament is part of the placed mesh."""
from math import cos, sin, tau, sqrt, pi, hypot

ROMAN = ("", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X")


def escutcheon(m, tier):
    # Octagonal die cut from the two sloping faces. The back intersects both
    # faces, the front sits just beyond their common ridge. No floating label.
    def outline(w, h, z):
        return [(w*u, .435+h*v, z) for u,v in
                [(-.72,-1),(.72,-1),(1,-.59),(1,.59),(.72,1),(-.72,1),(-1,.59),(-1,-.59)]]
    w = .117 if tier != 8 else .137
    a = outline(w,.103,.395)
    for d,z,mat in [(0,.485,"arm"),(.009,.493,"brass" if tier>1 else "stone"),
                    (.014,.493,"edge" if tier>2 else "stone"),(.019,.489,"recess")]:
        b = outline(w-d,.103-d,z)
        for i in range(8):
            m.face(mat,[a[i-1],a[i],b[i],b[i-1]])
        a = b
    m.face("recess",a)

    # Small bracketed serifs and flared strokes, scaled by inscription width.
    word = ROMAN[tier]
    advance = {"I":.042, "V":.081, "X":.077}
    x = -sum(advance[c] for c in word)/2
    def stroke(p,q,r,s,z=.491):
        a,b=p
        u,v=q
        length=hypot(u-a,v-b)
        i,j=(v-b)/length,(a-u)/length
        m.face("mark",[(a+i*r,b+j*r,z),(u+i*s,v+j*s,z),(u-i*s,v-j*s,z),(a-i*r,b-j*r,z)],
               outward=(0,0,1))
    for c in word:
        cx=x+advance[c]/2
        if c=="I":
            stroke((cx,.381),(cx,.489),.008,.008)
            for h in (.383,.487):
                stroke((cx-.016,h),(cx+.016,h),.004,.004,.492)
        elif c=="V":
            for side in (-1,1):
                stroke((cx,.38),(cx+side*.032,.49),.005,.009,.491+side*.0003)
        else:
            for side in (-1,1):
                stroke((cx-side*.031,.38),(cx+side*.031,.49),.008,.008,.491+side*.0003)
        x += advance[c]
    if tier>=6:
        for y in (.369,.501):
            m.face("brass",[(-.054,y,.491),(0,y-.004,.491),(.054,y,.491),(0,y+.004,.491)])


def runes(m,tier):
    # Taper-conforming ribbons. Keep a dark engraved bed under every glyph.
    def draw(path,width,material,layer):
        for side in (-1,1):
            def point(x,y):
                return side*x,y,.49-(y-.12)*(.03/.62)-x/sqrt(3)+layer
            edges=[]
            for i,(x,y) in enumerate(path):
                a,b=path[max(0,i-1)]
                u,v=path[min(len(path)-1,i+1)]
                s=width/hypot(u-a,v-b)
                edges.append([point(x+s*(v-b)*k,y-s*(u-a)*k) for k in (-1,1)])
            for a,b in zip(edges,edges[1:]):
                m.face(material,[*a,*reversed(b)],outward=(.5*side,0,.866))
    def line(path,w=.005,mat="rune"):
        draw(path,w+.005,"recess",.001)
        draw(path,w,mat,.0025)
    if tier<3:
        return
    if tier==3:
        line([(.174,.327),(.207,.39),(.178,.46)])
        return
    line([(.164,.265),(.221,.379),(.181,.510)],.008)
    if tier==4 or tier>=6:
        line([(.225,.528),(.264,.392),(.222,.30)],.004,"brass")
        line([(.171,.553),(.197,.597),(.223,.553),(.197,.527),(.171,.553)],.004)
    if tier>=7:
        line([(.28,.332),(.315,.395),(.276,.481)])
        line([(.047,.577),(.08,.616),(.136,.616)],.004)
    if tier>=8:
        line([(.085,.297),(.062,.267),(.096,.238),(.254,.238),(.312,.284)],.003,"brass")
        line([(.25,.565),(.304,.615),(.352,.593)],.004)
    if tier>=9:
        line([(.29,.518),(.35,.464),(.372,.395),(.334,.307)],.004,"brass")
        line([(.15,.451),(.154,.399),(.14,.361)],.004)
    if tier==10:
        line([(.015,.567),(.041,.619),(.017,.66)],.004)
        line([(.091,.65),(.25,.65),(.345,.628)],.004)
        line([(.18,.309),(.159,.345),(.18,.394)],.004)


def jewel(m,tier):
    # Separate gem materials keep the coals warm at every tier.
    n=(0,4,5,6,6,6,8,8,10,10,12)[tier]
    r=.032+.0053*tier
    h=.07+.008*tier
    y=1.18
    waist=m.ring(n,r,y,phase=.13)
    upper=m.ring(n,r*.66,y+h*.48,phase=.13+pi/n)
    lower=m.ring(n,r*.63,y-h*.47,phase=.13-pi/n)
    for i,a in enumerate(waist):
        b=waist[(i+1)%n]
        for sign,row in ((1,upper),(-1,lower)):
            tip=(.009*sign if tier==1 else 0,y+sign*h,0)
            shade="gemBright" if sign==1 else "gemDark"
            if tier<4 or tier==5:
                m.face(shade if i%2 else "gem",[a,b,tip],outward=(a[0],0,a[2]))
                continue
            j=(i+(sign<0))%n
            c=row[j]
            outward=(a[0],0,a[2])
            m.face(shade if i%2 else "gem",[a,b,c],outward=outward)
            m.face("gem" if i%2 else shade,[a,c,row[j-1]],outward=outward)
            m.face(shade if i%3 else "gem",[row[j-1],c,tip],outward=outward)
    if tier>=8:
        for k in (-1,1):
            for i in range(1 if tier==8 else 2):
                x=k*(.122+.046*i)
                y0=1.18+.05*i
                belt=m.ring(4,.019,y0,(x,0),0)
                for j,p in enumerate(belt):
                    for d in (-1,1):
                        m.face("gemBright" if d>0 else "gemDark",[belt[j-1],p,(x,y0+d*.043,0)],
                               outward=(0,d,0))
    if tier==10:
        # Thin, tilted annulus below the gem's equator with twelve inset sigils.
        def polar(t,r,d):
            return cos(t)*r,1.12+sin(t)*r*.19+d,sin(t)*r
        for i in range(48):
            t,u=i*tau/48,(i+1)*tau/48
            for rad,mat in ((.204,"brass"),(.178,"gemDark")):
                m.face(mat,[polar(t,rad,-.007),polar(u,rad,-.007),polar(u,rad,.007),polar(t,rad,.007)],
                       outward=(cos(t)*(rad-.19),0,sin(t)*(rad-.19)))
            for d in (-.007,.007):
                m.face("arm",[polar(t,.178,d),polar(u,.178,d),polar(u,.204,d),polar(t,.204,d)],outward=(0,d,0))
            if i%4==0:
                m.face("gemBright",[polar(t-.065,.19,.008),polar(t,.179,.008),polar(t+.065,.19,.008),
                                   polar(t,.203,.008)],outward=(0,1,0))
                m.face("rune",[polar(t-.051,.205,-.005),polar(t+.051,.205,-.005),
                               polar(t+.051,.205,.005),polar(t-.051,.205,.005)],outward=(cos(t),0,sin(t)))


def decorate(tier,m):
    box=m.bevel_box
    escutcheon(m,tier)
    runes(m,tier)
    jewel(m,tier)
    def band(y,w,mat):
        r=.49-(y-.12)*(.03/.62)
        m.profile(6,[(r-.001,y,None),(r+.009,y+.006,"edge"),(r+.009,y+w-.006,mat),(r-.003,y+w,"edge")])
    if tier==1:
        m.profile(6,[(.474,0,None),(.481,.057,"stone")],"stone")
    if tier<3:
        for y in (.28,.55):
            band(y,.019,"recess" if tier==1 else "arm")
    if tier>=2:
        band(.166,.043,"brass")
        band(.68,.044,"brass")
    if tier>=3:
        for y in ([.912,.937] if tier==4 else [.91]):
            r=.349 if tier>=6 else .328
            m.profile(48,[(.32,y-.005,None),(r,y,"brass"),(r,y+(.026 if tier>=6 else .01),"rim" if tier>=6 else "brass"),
                          (.32,y+(.033 if tier>=6 else .015),"brass")])
    if tier>=6:
        # Segmented clamps around a deep rolled lip.
        for i in range(12):
            t=i*tau/12
            for r1,y1,r2,y2,mat in [(.314,.957,.351,.942,"brass"),(.351,.942,.351,.907,"arm"),(.351,.907,.328,.897,"edge")]:
                def pt(r,y,a):
                    return r*cos(a),y,r*sin(a)
                m.face(mat,[pt(r1,y1,t-.066),pt(r1,y1,t+.066),pt(r2,y2,t+.066),pt(r2,y2,t-.066)],
                       outward=(cos(t),0,sin(t)))
        band(.126,.018,"rim")
    for side in (-1,1):
        x=.396*side
        if tier>=2:
            box((x,.918,-.155),(.142,.07,.162),"brass",.008)
            if tier==2:
                m.stud(x,1.084,-.09,1)
        if tier==4 or tier>=6:
            box((side*.393,.976,-.052),(.051,.205,.098),"brass",.005,side*.31)
            m.stud(side*.393,.976,-.003,1)
        if tier>=6:
            box((x,1.276,-.155),(.142,.113,.16),"arm",.009,trim="brass")
            for d in (-1,1):
                m.stud(x,1.276,-.155+d*.08,d)
            box((side*.159,1.427,-.155),(.044,.11,.13),"edge",.005)
            for z in (-.16,.16):
                box((side*.397,.442,z),(.052,.535,.061),"arm",.007,trim="brass")
            for y in (.294,.443,.592):
                m.stud(side*.397,y,.19,1)
        if tier>=7:
            box((side*.311,1.35,-.155),(.136,.082,.14),"obsidian",.008,side*.7854,"brass")
            box((x,1.084,-.078),(.062,.062,.029),"obsidian",.006,.7854,"brass")
        if tier>=8:
            box((side*.31,1.35,-.082),(.092,.014,.01),"rune",.003,-side*.7854)
            box((x,1.084,-.061),(.03,.03,.009),"rune",.003,.7854)
            box((side*.134,1.392,-.155),(.033,.137,.062),"brass",.005,-side*.32)
        if tier>=9:
            for y in (1.012,1.156):
                box((x,y,-.155),(.12,.012,.139),"brass",.002)
            box((side*.245,1.415,-.155),(.086,.086,.15),"arm",.006,.7854,"brass")
            box((side*.245,1.415,-.075),(.044,.044,.014),"gem",.004,.7854)
        if tier==10:
            for i in range(3):
                box((side*(.195+.042*i),1.464-.013*i,-.155),(.03,.154-.021*i,.073),
                    "brass",.005,side*.23,"edge")
            box((side*.397,1.084,-.226),(.047,.117,.016),"rune",.004)
            box((side*.443,1.175,-.155),(.046,.228,.085),"arm",.006,side*.16,"brass")
