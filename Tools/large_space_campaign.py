"""Large foreground space icons with exact APK per-color HP and aircraft budgets.

Unlike the full-frame illustrations, these scenes have transparent surrounding
space. Each positive ammo channel remains visible, with at most six HP per tile.
"""
import base64
from collections import Counter
import json
import math
import heapq
from pathlib import Path

from full_space_campaign import Canvas, _fit, _neighbors, contact_sheet, mix

SIDE = 32
NAMES = {55:'Ringed Planet',80:'Orbital Station',115:'Alien Visitor',140:'Ocean Planet',160:'Moon Base',180:'Spiral Galaxy'}
THEMES = {
 55:('F4AFC1','8F85D8','49BCEB','FFD06A'),
 80:('8EDBCB','3D899F','B8CBF3','FFD06A'),
 115:('A0DC78','49BCEB','54A9BB','FFCF6A'),
 140:('75CDE9','3C83C4','9BDD8A','F4D780'),
 160:('B8ADE8','7D73B5','7ACCD6','FFE09A'),
 180:('EFAFC8','A681D3','74D4E8','FFE09A')}


def _roles(ids,budgets,level):
    left=sorted((i for i,q in enumerate(budgets) if q>0),key=lambda i:(-budgets[i],ids[i]))
    main=left.pop(0)
    def take(target):
        i=min(left,key=lambda i:abs(budgets[i]-sum(budgets)*target));left.remove(i);return i
    ink=take(.10);light=take(.045);accent=take(.07)
    shade=left.pop(0) if left else main
    detail=left.pop(0) if left else shade
    body,shadow,cyan,gold=THEMES[level]
    palette=['25314D']*len(ids)
    palette[main]=body;palette[shade]=shadow;palette[detail]=cyan;palette[light]='F7F5E8';palette[accent]=gold
    for k,i in enumerate(left):palette[i]=mix(body,cyan,.22+.12*k)
    return dict(main=main,shade=shade,detail=detail,ink=ink,light=light,accent=accent,extras=left),palette


def _draw(level,roles):
    c=Canvas(SIDE,SIDE,255)
    ink,main,shade,detail,light,accent=(roles[k] for k in ('ink','main','shade','detail','light','accent'))
    e,p,b,rod=c.ellipse,c.poly,c.box,c.line
    def surface(cx,cy,rx,ry):
        # Dark bevel stays on the lower/right side; the lit surface itself is
        # exposed to air, so no complete outline traps the first aircraft.
        e(cx+.5,cy+.7,rx,ry,ink);e(cx-.3,cy-.6,rx-.6,ry-.6,shade)
        e(cx-1.5,cy-1.8,rx-1.8,ry-1.8,main)
    if level==55:
        ring={}
        for y in range(SIDE):
            for x in range(SIDE):
                outer=((x-15.5)/14.7)**2+((y-17+(x-15.5)*.3)/3.9)**2
                inner=((x-15.5)/13.3)**2+((y-17+(x-15.5)*.3)/2.0)**2
                if outer<=1 and inner>=1:ring[y*SIDE+x]=accent if y>17-(x-15.5)*.3 else detail
        for i,color in ring.items():c.pixels[i]=color
        surface(16,15.7,11.7,11.7)
        e(13,10.5,4,.7,light,-.2)
        for i,color in ring.items():
            if i//SIDE>17-(i%SIDE-15.5)*.3:c.pixels[i]=color
    elif level==80:
        # One connected station; the broad panels remain distinct from its pod.
        for x in (1,23):
            b(x,7,8,19,shade);b(x+.5,7,6.5,17,detail)
            for yy in (11,16,21):b(x+.5,yy,6.5,1,light)
            b(x+3,7,1,17,accent)
        rod(7,16,25,16,1.5,accent)
        surface(15.8,16,6.5,10)
        b(12.7,11,6,9,detail);b(13.7,12,4,7,light)
        rod(15.8,8,15.8,1.8,.6,shade);e(15.8,1.8,1.6,1.6,accent)
    elif level==115:
        # Alien head and saucer form a single bold icon, without a distant moon.
        e(15.5,11.8,8.2,10,detail);e(15.5,10.8,6.2,7.8,main)
        for xx in (12.5,18.5):
            e(xx,11.8,2,2.8,light);e(xx,12.2,.8,1.5,ink)
        e(15.5,20.4,14.5,4.6,shade);e(15.5,19.5,13.7,3.4,detail)
        for xx in (5,10,15.5,21,26):e(xx,20.2,1,1,accent)
        p([(5,22),(26,22),(23,27),(9,27)],shade)
        b(12,25.3,8,1,main)
    elif level==140:
        surface(15.5,15.5,14.5,14.5)
        p([(4,10),(7,6),(11,5),(13,8),(11,11),(14,13),(11,16),(8,14),(5,15)],detail)
        p([(18,6),(23,7),(27,12),(24,15),(21,14),(18,16),(16,12)],accent)
        p([(15,19),(20,17),(23,20),(22,24),(18,28),(15,25)],detail)
        e(10,7.5,3.5,.7,light,-.25)
        e(24,21,2.7,.8,light,-.2)
    elif level==160:
        # Large dome and base; no colored ground slab outside the actual base.
        e(15.5,17,14.2,11.6,shade);e(15.5,16,12.8,10.5,detail)
        e(13.5,13.5,8.5,6.5,main)
        b(2.5,17.5,26,10,shade);b(3.2,17.5,24.6,8.5,main)
        for xx in (6,13,20):b(xx,18.5,4,4.5,accent)
        b(12.8,24,6,4,ink);b(14,24,3.6,4,detail)
        rod(15.5,7,15.5,2,.6,shade);e(15.5,2,1.5,1.5,light)
        b(2.5,27,26,1.2,shade)
    else:
        # Connected spiral arms with a luminous center, rather than a solid disk.
        for branch in range(4):
            points=[]
            for j in range(38):
                a=j*.12+branch*math.tau/4;r=2.3+j*.32
                points.append((15.5+math.cos(a)*r,15.5+math.sin(a)*r*.83))
            for a,z in zip(points,points[1:]):
                rod(*a,*z,2.2,shade);rod(*a,*z,1.35,main if branch%2 else detail)
        e(15.5,15.5,5.5,4.7,accent);e(15,15,3.5,3,light)
        for x,y in ((13,14),(17,16)):c.dot(x,y,main)
    # Small intrinsic surface patches give each remaining source color a place
    # without adding detached stars or unrelated background confetti.
    for k,color in enumerate(roles['extras']):
        occupied=[i for i,v in enumerate(c.pixels) if v in (main,shade,detail)]
        ax=8+(k*7+level)%16;ay=7+(k*5+level//3)%17
        candidates=sorted(occupied,key=lambda i:((i%SIDE-ax)**2+(i//SIDE-ay)**2,i))
        for i in candidates[:max(4,min(12,3+k*2))]:c.pixels[i]=color
    return c


def _component_mask(image):
    # Antenna/saucer edges can be diagonal. Eight-connected foreground captures
    # one physical illustration and rejects any accidental isolated marks.
    seen=set();components=[]
    for i,v in enumerate(image):
        if v==255 or i in seen:continue
        group=[];todo=[i];seen.add(i)
        while todo:
            a=todo.pop();group.append(a);x,y=a%SIDE,a//SIDE
            for yy in range(max(0,y-1),min(SIDE,y+2)):
                for xx in range(max(0,x-1),min(SIDE,x+2)):
                    b=yy*SIDE+xx
                    if b not in seen and image[b]!=255:seen.add(b);todo.append(b)
        components.append(group)
    largest=set(max(components,key=len));return [i in largest for i in range(len(image))]


def _boundary(image,mask):
    return [i for i,v in enumerate(mask) if v and (i%SIDE in (0,SIDE-1) or i//SIDE in (0,SIDE-1) or any(not mask[j] for j in _neighbors(i,SIDE,SIDE)))]



def _open_earth_materials(pixels,mask,ids):
    """Join small clouds/continents to the planet's edge as natural peninsulas.

    The APK's early gold/teal/white/green aircraft must reach their materials
    before the later shade planes arrive. Paths stay inside the existing globe,
    favor blue ocean, and do not introduce detached targets or background.
    """
    image=list(pixels);edge=set(_boundary(image,mask));critical=[ids.index(c) for c in (4,13,14,15)]
    costs={ids.index(5):1,ids.index(3):3,ids.index(2):3,ids.index(8):24}
    for turn in range(8):
        changed=False
        for color in critical:
            seen=set();groups=[]
            for start,v in enumerate(image):
                if v!=color or start in seen:continue
                group={start};todo=[start];seen.add(start)
                while todo:
                    i=todo.pop()
                    for j in _neighbors(i,SIDE,SIDE):
                        if j not in seen and image[j]==color:seen.add(j);group.add(j);todo.append(j)
                if not group & edge:groups.append(group)
            for group in groups:
                distance={i:0 for i in group};previous={};todo=[(0,i) for i in group];heapq.heapify(todo);goal=None
                while todo:
                    score,i=heapq.heappop(todo)
                    if score!=distance[i]:continue
                    if i in edge:goal=i;break
                    for j in _neighbors(i,SIDE,SIDE):
                        if not mask[j]:continue
                        other=image[j]
                        step=0 if other==color else 200 if other in critical else costs.get(other,6)
                        # A tiny geometric term makes a coherent short peninsula,
                        # rather than replacing a scattered collection of pixels.
                        value=score+step*100+1
                        if value<distance.get(j,10**12):distance[j]=value;previous[j]=i;heapq.heappush(todo,(value,j))
                if goal is None:raise ValueError('No intrinsic edge path for planet material')
                path=[]
                while goal not in group:path.append(goal);goal=previous[goal]
                for i in path:
                    if image[i]!=color:image[i]=color;changed=True
        if not changed:break
    protected={i for i,v in enumerate(image) if v in critical}
    return image,protected


def build_large_art(source, variant=0):
    level=source['level'];ids=source['sourceColors'];native=base64.b64decode(source['pixelsBase64']);nativecounts=Counter(native)
    budgets=[nativecounts[i] for i in range(len(ids))];roles,palette=_roles(ids,budgets,level)
    c=_draw(level,roles);mask=_component_mask(c.pixels)
    for i,v in enumerate(mask):
        if not v:c.pixels[i]=255
    edge=_boundary(c.pixels,mask);protected=set()
    # Every head color gets an intrinsic edge patch if its main material would
    # otherwise be behind a bevel. No detached patch and no change to ammo.
    heads=[]
    for lane in source['queues']:
        if lane:
            color=ids.index(lane[0]['sourceColor'])
            if color not in heads:heads.append(color)
    for k,color in enumerate(heads):
        if any(c.pixels[i]==color for i in edge):continue
        angle=(k*math.tau/max(1,len(heads)))+.35+variant*.3
        ax=15.5+math.cos(angle)*11;ay=15.5+math.sin(angle)*11
        candidates=sorted(edge,key=lambda i:((i%SIDE-ax)**2+(i//SIDE-ay)**2,i))
        n=min(max(2,math.ceil(budgets[color]/24)),7)
        chosen=candidates[:n]
        for i in chosen:c.pixels[i]=color;protected.add(i)
    desired=Counter(p for p in c.pixels if p!=255);foreground=sum(mask)
    minimum=[math.ceil(q/6) for q in budgets]
    if sum(minimum)>foreground:raise ValueError(f'Not enough foreground for six-HP tiles at level{level}')
    quotas=[max(minimum[i],min(budgets[i],desired[i])) for i in range(len(ids))]
    # Keep the desired picture whenever possible; only the count needed for
    # valid HP1..6 and missing channels is redistributed near material borders.
    while sum(quotas)>foreground:
        i=max((i for i,q in enumerate(quotas) if q>minimum[i]),key=lambda i:(quotas[i]-minimum[i],budgets[i]))
        quotas[i]-=1
    while sum(quotas)<foreground:
        i=max((i for i,q in enumerate(quotas) if q<budgets[i]),key=lambda i:(budgets[i]/max(1,quotas[i]),budgets[i]))
        quotas[i]+=1
    pixels,moves=_fit(c.pixels,quotas,SIDE,SIDE,mask,protected)
    if level==140:
        pixels,critical=_open_earth_materials(pixels,mask,ids)
        counts=Counter(v for v in pixels if v!=255)
        quotas=[max(minimum[i],min(budgets[i],counts[i])) for i in range(len(ids))]
        while sum(quotas)>foreground:
            i=max((i for i,q in enumerate(quotas) if q>minimum[i] and i not in {ids.index(c) for c in (4,13,14,15)}),key=lambda i:(quotas[i]-minimum[i],budgets[i]))
            quotas[i]-=1
        while sum(quotas)<foreground:
            i=max((i for i,q in enumerate(quotas) if q<budgets[i]),key=lambda i:(budgets[i]/max(1,quotas[i]),budgets[i]))
            quotas[i]+=1
        pixels,extra=_fit(pixels,quotas,SIDE,SIDE,mask,critical);moves+=extra
    hp=[0]*len(pixels)
    for color,q in enumerate(budgets):
        cells=[i for i,p in enumerate(pixels) if p==color]
        base,extra=divmod(q,len(cells))
        for k,i in enumerate(cells):hp[i]=base+(k<extra)
    assert max(hp)<=6 and sum(hp)==sum(budgets)
    assert all(sum(hp[i] for i,p in enumerate(pixels) if p==c)==budgets[c] for c in range(len(ids)))
    xs=[i%SIDE for i,p in enumerate(pixels) if p!=255];ys=[i//SIDE for i,p in enumerate(pixels) if p!=255]
    return dict(level=level,name=NAMES[level],size=SIDE,width=SIDE,height=SIDE,sourceColors=ids,palette=palette,
                pixelsBase64=base64.b64encode(bytes(pixels)).decode(),pixelPoints=hp,counts=quotas,
                hpBudgets=budgets,foregroundCells=sum(mask),bounds=[min(xs),min(ys),max(xs),max(ys)],
                transferFraction=moves/foreground)


if __name__=='__main__':
    root=Path('/private/tmp/large-space-campaign');root.mkdir(exist_ok=True);scenes=[]
    for level in (55,80,115,140,160,180):
        source=json.loads((Path(__file__).with_name('fixtures')/f'foodhunt066-level{level}.json').read_text());scene=build_large_art(source)
        (root/f'space-level{level}.json').write_text(json.dumps(scene,indent=2)+'\n');scenes.append(scene)
        print(level,scene['foregroundCells'],scene['bounds'],scene['transferFraction'],max(scene['pixelPoints']))
    contact_sheet(scenes,root/'preview.png',3,256)
