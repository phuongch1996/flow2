"""Procedural pixel-art encounters for the campaign and practice atlas."""
import math
import random

# Highlights, lit surface, shadow and accent. Each encounter also has a dark outline.
PALETTES = [
    ("E5FFF7", "79DCC6", "328C97", "FFB366"),
    ("FFF1D0", "F5B05C", "BC665F", "76E1EC"),
    ("EBECFF", "AE9FEB", "695BA4", "FFDA72"),
    ("DBF3FF", "7DBEEE", "526DB7", "FC968B"),
    ("F9F2CF", "B5CC75", "637D65", "E9A5DD"),
    ("FFE8F2", "ED99B7", "975678", "81DEE3"),
]
INK, WINDOW = "25314D", "203F65"
FAMILIES = ("Rover", "Relay Dish", "Saucer", "Crystal Reef", "Orbital Dock",
            "Solar Sail", "Moon Base", "Void Ray", "Warp Gate", "Binary Stars",
            "Cargo Tug", "Asteroid Mine", "Star Jelly", "Observatory", "Nebula",
            "Lander", "Pulsar", "Deep Probe", "Spiral Galaxy", "Ice Geyser")


def draw(canvas, index, attempt=0):
    # Each group visits every subject in a different order. The first expedition
    # opens with a rover after the ten illustrated introductory missions.
    group, slot = divmod(index, len(FAMILIES))
    order = list(FAMILIES)
    if group:
        random.Random(6931 + group).shuffle(order)
        # Reserve the first and last slots for different pools across group boundaries.
        first_pool = FAMILIES[:10] if group % 2 == 0 else FAMILIES[10:]
        last_pool = first_pool
        first = next(i for i,n in enumerate(order) if n in first_pool)
        order[0],order[first] = order[first],order[0]
        last = next(i for i in range(1,len(order)) if order[i] in last_pool)
        order[-1],order[last] = order[last],order[-1]
    family = order[slot]
    rng = random.Random(52793 * index + 6991 * attempt + 815)
    ri = rng.randint
    hi, mid, shade, accent = rng.choice(PALETTES)
    e,p,b = canvas.ellipse,canvas.poly,canvas.box

    def hull(points):
        p(points,INK)
        cx=sum(x for x,y in points)/len(points); cy=sum(y for x,y in points)/len(points)
        p([(cx+(x-cx)*.84,cy+(y-cy)*.84) for x,y in points],mid)

    def disk(x,y,w,h):
        e(x,y,w,h,INK);e(x,y,max(1,w-2),max(1,h-2),shade)
        e(x-1,y-1,max(1,w-4),max(1,h-4),mid)

    def rod(x,y,u,v,w,color):
        length=max(1,math.hypot(u-x,v-y)); nx=(v-y)*w/length;ny=(x-u)*w/length
        p([(x+nx,y+ny),(u+nx,v+ny),(u-nx,v-ny),(x-nx,y-ny)],color)

    def mast(x,y,h):
        rod(x,y,x-2,y-h,1.5,INK);e(x-2,y-h,3,3,accent);e(x-3,y-h-1,1,1,hi)

    def panel(x,y,w,h):
        b(x,y,w,h,INK);b(x+2,y+2,w-4,h-4,shade)
        for j in range(x+5,x+w-3,5): b(j,y+2,1,h-4,hi)
        b(x+2,y+h//2,w-4,1,mid)

    def gem(x,y,w,h):
        p([(x-w,y),(x-w+2,y-h*.65),(x+1,y-h),(x+w,y-h*.52),(x+w-1,y),(x,y+2)],INK)
        p([(x-w+2,y-1),(x-w+3,y-h*.6),(x+1,y-h+3),(x+1,y)],mid)
        p([(x+1,y),(x+1,y-h+3),(x+w-2,y-h*.5),(x+w-3,y-1)],shade)
        rod(x-w+3,y-h*.52,x,y-h+4,1,hi)

    def star(x,y,r,points,phase):
        pts=[]
        for j in range(2*points):
            a=phase+j*math.pi/points;rad=r if j%2==0 else r*.46
            pts.append((x+rad*math.cos(a),y+rad*math.sin(a)))
        hull(pts);e(x,y,r*.27,r*.27,hi)

    def rock(x,y,r):
        polar=[(j*math.tau/10,r*rng.uniform(.70,1)) for j in range(10)]
        hull([(x+math.cos(a)*v,y+math.sin(a)*v) for a,v in polar])
        for _ in range(3):
            dx,dy=ri(-r//3,r//3),ri(-r//3,r//3)
            e(x+dx,y+dy,ri(2,4),ri(1,3),shade)

    x=ri(27,37);y=ri(28,36)
    if family=="Rover":
        n=ri(3,5);base=ri(34,41); left=ri(6,11);right=ri(51,57)
        hull([(left+2,base-5),(right-6,base-7),(right+1,base),(right-3,base+6),(left,base+6)])
        for i in range(n): disk(left+4+(right-left-8)*i/(n-1),base+7,ri(4,6),6)
        hull([(x-11,base-6),(x-8,base-17),(x+7,base-18),(x+12,base-6)])
        b(x-6,base-14,13,5,WINDOW);mast(x+13,base-4,ri(10,20))
        rod(left+2,base-2,left-1,base-12,2,shade);b(left-5,base-15,10,5,accent)
    elif family=="Relay Dish":
        w=ri(18,25);h=ri(10,16);tilt=rng.uniform(-.55,-.18)
        hull([(x-13,56),(x-4,y+1),(x+5,y+1),(x+13,56)])
        e(x,y,w,h,INK,tilt);e(x,y-2,w-2,h-2,mid,tilt);e(x,y-5,w-5,h*.40,shade,tilt)
        rod(x,y,x-7,y-ri(13,21),1.5,hi);e(x-7,y-17,3,3,accent)
    elif family=="Saucer":
        w=ri(20,27);h=ri(7,11)
        p([(x-7,y+6),(x+8,y+6),(x+ri(10,18),57),(x-ri(10,17),54)],shade)
        disk(x,y-5,ri(10,15),ri(11,17));e(x-2,y-9,7,4,hi)
        e(x,y+3,w,h,INK);e(x,y+1,w-2,h-3,mid)
        for i in range(-2,3):e(x+i*(w-6)/2,y+4,2,2,accent)
    elif family in ("Crystal Reef","Ice Geyser"):
        rock(32,47,ri(16,22))
        n=ri(3,6)
        for i in range(n):
            px=9+(44*i)//(n-1)+ri(-2,2);py=ri(38,48)
            if family=="Crystal Reef":gem(px,py,ri(4,9),ri(15,34))
            else:
                tip=px+ri(-8,8);h=ri(17,34)
                p([(px-5,py),(tip,py-h),(px,py-12),(px+5,py)],mid)
                rod(px,py-4,tip,py-h,1,hi);e(tip,py-h-3,2,2,accent)
    elif family in ("Orbital Dock","Deep Probe"):
        if family=="Orbital Dock":
            for dx in (-1,1):
                arm=ri(15,23);rod(x,y,x+dx*arm,y+ri(-4,4),3,shade)
                disk(x+dx*arm,y,ri(4,8),ri(12,21))
            disk(x,y,ri(10,15),ri(10,16));panel(x-6,y-5,12,10);mast(x,y-10,ri(6,13))
        else:
            for dx in (-1,1):
                w=ri(11,17);h=ri(14,23);u=x+dx*(9+w//2)
                rod(x,y,u,y,2,shade);panel(u-w//2,y-h//2,w,h)
            disk(x,y,8,ri(10,15));mast(x+2,y-10,ri(8,16));e(x,y+13,5,4,accent)
    elif family=="Solar Sail":
        corners=[(ri(6,15),ri(8,17)),(ri(46,58),ri(7,18)),(ri(45,57),ri(44,56)),(ri(7,18),ri(43,56))]
        for i in range(4):
            a=corners[i];z=corners[(i+1)%4]
            p([(x,y),a,z],mid if i%2 else shade)
            rod(x,y,*a,1,hi)
            for f in (.4,.7):
                rod(x+(a[0]-x)*f,y+(a[1]-y)*f,x+(z[0]-x)*f,y+(z[1]-y)*f,.55,accent)
        disk(x,y,5,5)
    elif family in ("Moon Base","Observatory"):
        base=ri(40,46);b(6,base,51,5,shade)
        if family=="Moon Base":
            for cx in (ri(13,19),ri(39,46)):
                r=ri(9,14);disk(cx,base-5,r,r);b(cx-r,base-4,2*r,6,INK);b(cx-3,base-10,6,8,WINDOW)
            mast(x,base,ri(18,30))
        else:
            w=ri(13,19);b(x-w,base-13,2*w,15,mid);disk(x,base-14,w,ri(12,19))
            rod(x-4,base-22,x+ri(11,20),base-32,3,INK);b(x-w,base-12,2*w,3,accent)
            for dx in (-6,2):b(x+dx,base-6,4,4,WINDOW)
    elif family=="Void Ray":
        span=ri(21,28);tip=ri(10,20);tail=ri(47,57)
        hull([(x,tip-5),(x+5,tip+5),(x+span,tip+ri(-3,3)),(x+span-6,y+4),(x+6,y+8),(x,tail),(x-4,y+8),(x-span+5,y+5),(x-span,tip),(x-5,tip+5)])
        e(x,y-5,5,8,shade);e(x-1,y-7,2,3,hi)
        for dx in (-1,1):rod(x+dx*9,y,x+dx*(span-4),tip+4,1,accent)
    elif family=="Warp Gate":
        w=ri(16,24);h=ri(17,25)
        e(x,y,w,h,INK);e(x,y,w-2,h-2,mid);e(x,y,w-6,h-6,shade);e(x,y,w-9,h-9,None)
        n=ri(4,8)
        for i in range(n):
            a=i*math.tau/n;disk(x+(w-2)*math.cos(a),y+(h-2)*math.sin(a),ri(3,5),ri(3,5))
        star(x,y,ri(5,10),4,0)
    elif family in ("Binary Stars","Pulsar"):
        if family=="Pulsar":
            tilt=rng.uniform(-.7,.7)
            rod(x-24,y-24*tilt,x+24,y+24*tilt,1.5,accent)
            star(x,y,ri(15,22),ri(5,9),rng.random());disk(x,y,7,7)
        else:
            star(ri(18,25),ri(28,39),ri(14,22),ri(4,7),rng.random())
            star(ri(40,47),ri(16,28),ri(8,14),ri(4,6),rng.random())
    elif family in ("Cargo Tug","Lander"):
        if family=="Cargo Tug":
            nose=ri(48,58);h=ri(7,11)
            hull([(9,y-h),(nose-13,y-h),(nose,y-1),(nose-7,y+h),(9,y+h)])
            b(nose-15,y-h+3,8,4,WINDOW)
            for u in range(10,nose-20,9):
                b(u,y-h-4,7,2*h+7,shade);b(u+1,y-h-2,4,5,accent)
            p([(8,y-4),(ri(1,5),y),(8,y+4)],hi)
        else:
            hull([(x-13,y),(x-7,y-14),(x+7,y-15),(x+13,y),(x+9,y+7),(x-10,y+7)])
            b(x-6,y-9,12,6,WINDOW);mast(x+6,y-11,ri(4,11))
            for dx in (-1,1):
                u=x+dx*ri(16,23);v=y+ri(11,19)
                rod(x+dx*7,y+4,u,v,2,shade);b(u-4,v,9,3,accent)
    elif family=="Asteroid Mine":
        for u,v,r in [(x,y,ri(16,22)),(ri(7,14),ri(11,21),ri(4,8)),(ri(49,55),ri(40,51),ri(5,9))]:rock(u,v,r)
        gem(x+4,y,ri(4,7),ri(12,18));panel(x-9,y+1,12,8);mast(x-10,y-3,ri(7,14))
    elif family=="Star Jelly":
        w=ri(14,23);h=ri(10,16)
        for j in range(ri(4,7)):
            a=x-w+5+j*6;v=y+ri(13,24);u=a+ri(-4,4)
            rod(a,y,u,v-5,1.5,mid);rod(u,v-5,u+3,v,1,accent)
        e(x,y-4,w,h,INK);e(x,y-5,w-2,h-2,mid);e(x-4,y-9,w*.4,3,hi)
        e(x,y+1,w-1,4,shade);e(x-5,y-4,2,2,WINDOW);e(x+5,y-4,2,2,WINDOW)
    elif family=="Nebula":
        for j in range(ri(7,11)):
            a=rng.random()*math.tau;r=ri(4,17)
            e(x+r*math.cos(a),y+r*math.sin(a),ri(6,12),ri(4,9),rng.choice([shade,mid]))
        star(x,y,ri(8,13),4,0);star(x-13,y-8,4,4,.3)
    else:  # Spiral galaxy
        arms=ri(2,4);turn=rng.uniform(3.2,5.4);phase=rng.random()*math.tau
        for j in range(arms):
            for step in range(26,1,-1):
                t=step/26;a=turn*t+j*math.tau/arms+phase
                u=x+24*t*math.cos(a);v=y+17*t*math.sin(a)
                e(u,v,2+4*(1-t),2+2*(1-t),shade if step%8<3 else mid)
        e(x,y,8,5,accent,-.18);e(x,y,4,2,hi)
    if rng.randrange(2):canvas.rows=[row[::-1] for row in canvas.rows]
    return family
