"""Original full-frame space art with exact per-channel target budgets.

The module is independent of Unity and does not change aircraft capacities.
`build` consumes the already-decoded playable mask and target counts. Reserved
mechanic cells remain255. Approved mission55 is retained byte-for-byte.
"""
import argparse
import base64
from collections import Counter, deque
import heapq
import json
import math
from pathlib import Path
import random
import struct
import zlib

FAMILIES = ('Ringed Planet', 'Ocean Planet', 'Alien Visitor', 'Rocket Launch',
            'Orbital Station', 'Lunar Explorer', 'Crystal Moon', 'Moon Base',
            'Twin Planets', 'Spiral Galaxy', 'Star Jelly', 'Deep Space Probe')
THEMES = (
    ('182C52','334E86','F4AFC1','9D72C4','FFCF6A','70D7E7'),
    ('172B49','31537A','84D6CD','3E919E','FFC36A','A5DA78'),
    ('202746','4E4E8E','E5B587','A76884','8BE2E7','B8A7EC'),
    ('1A3053','435A96','C7C7F2','8188C2','F49D89','8EDBCB'),
    ('202A48','3E537D','E7CC8B','A88C77','B6A3ED','73D4E1'),
)
INK = '25314D'
LIGHT = 'F7F5E8'


def mix(a, b, t):
    aa, bb = bytes.fromhex(a), bytes.fromhex(b)
    return ''.join(f'{round(x+(y-x)*t):02X}' for x,y in zip(aa,bb))


class Canvas:
    def __init__(self, width, height, background):
        self.width, self.height = width, height
        self.pixels = [background] * (width*height)
        self.critical = set()

    def ellipse(self, cx, cy, rx, ry, color, tilt=0):
        for y in range(max(0, math.floor(cy-ry-abs(rx*tilt)-1)), min(self.height, math.ceil(cy+ry+abs(rx*tilt)+1))):
            for x in range(max(0, math.floor(cx-rx-1)), min(self.width, math.ceil(cx+rx+1))):
                if ((x-cx)/max(.1,rx))**2 + ((y-cy-(x-cx)*tilt)/max(.1,ry))**2 <= 1:
                    self.pixels[y*self.width+x] = color

    def poly(self, points, color):
        for y in range(max(0,math.floor(min(p[1] for p in points))), min(self.height, math.ceil(max(p[1] for p in points))+1)):
            cuts = sorted(x+(y-b)*(u-x)/(v-b) for (x,b),(u,v) in zip(points,points[1:]+points[:1]) if min(b,v)<=y<max(b,v))
            for left,right in zip(cuts[::2],cuts[1::2]):
                for x in range(max(0,math.ceil(left)),min(self.width,math.ceil(right))): self.pixels[y*self.width+x]=color

    def box(self,x,y,width,height,color):
        self.poly([(x,y),(x+width,y),(x+width,y+height),(x,y+height)],color)

    def line(self,x,y,u,v,width,color):
        distance=max(.01,math.hypot(u-x,v-y)); nx=(v-y)*width/distance;ny=(x-u)*width/distance
        self.poly([(x+nx,y+ny),(u+nx,v+ny),(u-nx,v-ny),(x-nx,y-ny)],color)

    def dot(self,x,y,color,critical=False):
        x,y=round(x),round(y)
        if 0<=x<self.width and 0<=y<self.height:
            i=y*self.width+x;self.pixels[i]=color
            if critical:self.critical.add(i)


def _roles(ids, quotas, level):
    active=sorted((i for i,n in enumerate(quotas) if n>0), key=lambda i:(-quotas[i],ids[i]))
    total=sum(quotas); remaining=active[:]; sky=[]
    # Several related navy swatches keep the sky coherent when the APK splits
    # its background across multiple ammunition channels.
    while remaining and len(remaining)>4 and sum(quotas[i] for i in sky)<total*.32:
        sky.append(remaining.pop(0))
    if not sky:sky.append(remaining.pop(0))
    def take(target):
        i=min(remaining,key=lambda i:abs(quotas[i]/total-target));remaining.remove(i);return i
    outline=take(.10) if remaining else sky[0]
    highlight=take(.045) if remaining else outline
    accent=take(.065) if remaining else highlight
    body=remaining[:] or [accent]
    body.sort(key=lambda i:-quotas[i])
    bg,bg2,main,shade,gold,cyan=THEMES[(level//7)%len(THEMES)]
    palette=[INK]*len(ids)
    for k,i in enumerate(sky):palette[i]=mix(bg,bg2,0 if len(sky)==1 else k/(len(sky)-1))
    palette[outline]=INK;palette[highlight]=LIGHT;palette[accent]=gold
    for k,i in enumerate(body):
        # A small number of related surface tones is more legible than assigning
        # an unrelated bright color to every source ammo channel.
        if k==0:palette[i]=main
        elif k==1:palette[i]=shade
        elif k==2:palette[i]=cyan
        else:palette[i]=mix(main,cyan,min(.85,.22+.12*(k-3)))
    # Distinct aircraft swatches even when a tiny channel uses a related tone.
    used=set()
    for i in active:
        color=palette[i];step=0
        while color in used:
            step+=1;color=mix(color,LIGHT,.07+step*.03)
        palette[i]=color;used.add(color)
    return dict(sky=sky,outline=outline,highlight=highlight,accent=accent,body=body),palette


def _draw(level,width,height,ids,quotas,attempt=0,family=None):
    roles,palette=_roles(ids,quotas,level)
    rng=random.Random(level*2053+attempt*739+91)
    family=(level+level//13)%len(FAMILIES) if family is None else family
    bg=roles['sky'][0]; ink=roles['outline'];light=roles['highlight'];accent=roles['accent'];body=roles['body']
    main=body[0];shade=body[min(1,len(body)-1)];detail=body[min(2,len(body)-1)]
    c=Canvas(width,height,bg);n=width*height; sx=width/64;sy=height/64;s=min(sx,sy)
    def e(x,y,rx,ry,color,tilt=0):c.ellipse(x*sx,y*sy,rx*sx,ry*sy,color,tilt*sy/sx)
    def p(points,color):c.poly([(x*sx,y*sy) for x,y in points],color)
    def b(x,y,w,h,color):c.box(x*sx,y*sy,w*sx,h*sy,color)
    def rod(x,y,u,v,w,color):c.line(x*sx,y*sy,u*sx,v*sy,w*s,color)
    def star(x,y,color,r=2):
        c.dot(x*sx,y*sy,color)
        for dx,dy in ((-1,0),(1,0),(0,-1),(0,1)):c.dot(x*sx+dx,y*sy+dy,color)
    sky=roles['sky']
    if len(sky)>1:
        skyweights=[quotas[i] for i in sky];total=sum(skyweights)
        ordered=sorted(range(n),key=lambda i:(i//width+math.sin(i%width/(width*.16))*height*.10+math.cos(i//width/(height*.23))*height*.06,i))
        cursor=0
        for k,color in enumerate(sky):
            end=n if k+1==len(sky) else cursor+round(n*skyweights[k]/total)
            for i in ordered[cursor:end]:c.pixels[i]=color
            cursor=end
    x=32+rng.randint(-3,3);y=34+rng.randint(-2,3)
    # Scale the focal illustration to the available foreground share.
    foreground=1-sum(quotas[i] for i in sky)/sum(quotas)
    scale=max(.85,min(1.11,math.sqrt(foreground/.62)))
    def disk(cx,cy,rx,ry):
        e(cx,cy,rx,ry,ink);e(cx,cy,max(1,rx-2.3),max(1,ry-2.3),shade)
        e(cx-1.5,cy-1.5,max(1,rx-4.0),max(1,ry-4.0),main)
    def bands(cx,cy,rx,ry):
        # Surface channels become broad gas bands following the planet, rather
        # than detached single-color quotas invading the sky.
        surface=body[:]
        weights=[quotas[i] for i in surface];total=sum(weights);cumulative=[];run=0
        for weight in weights:run+=weight;cumulative.append(run/total)
        for yy in range(height):
            for xx in range(width):
                nx=(xx/sx-cx)/max(.1,rx);ny=(yy/sy-cy)/max(.1,ry)
                if nx*nx+ny*ny<=1:
                    t=(ny+1)*.5 + math.sin(nx*3+level*.13)*.055
                    k=next((k for k,v in enumerate(cumulative) if t<=v),len(surface)-1)
                    c.pixels[yy*width+xx]=surface[k]
    def moon(cx,cy,r):
        disk(cx,cy,r,r)
        for dx,dy,q in [(-.3,-.2,.22),(.35,.2,.17),(-.1,.45,.11)]:
            e(cx+dx*r,cy+dy*r,r*q,r*q*.7,shade)
    if family in (0,1,8):
        r=22*scale
        if family==0:
            e(x,y,30,8,accent,-.32);e(x,y,26,4,bg,-.32)
            back=c.pixels[:]
        e(x,y,r+2,r+1,ink);bands(x,y,r,r-1)
        if family==1:
            p([(x-r*.8,y-r*.3),(x-r*.4,y-r*.6),(x,y-r*.5),(x-r*.1,y),(x-r*.5,y+r*.35),(x-r*.7,y)],accent)
            p([(x+r*.25,y-r*.35),(x+r*.7,y-r*.1),(x+r*.6,y+r*.4),(x+r*.15,y+r*.65),(x+r*.05,y+r*.15)],detail)
        e(x-r*.3,y-r*.5,r*.25,r*.07,light,-.2)
        if family==0:
            for i,old in enumerate(back):
                xx=i%width/sx;yy=i//width/sy
                if old==accent and yy>y-(xx-x)*.32+1:c.pixels[i]=old
        moon(9,10,6)
        if family==8:moon(48,12,11)
    elif family==2:
        # Wide saucer and an alien head with eyes that remain recognizable even
        # when individual channel quotas are small.
        e(x,y-7,16*scale,19*scale,ink);e(x,y-8,13*scale,16*scale,detail)
        e(x,y-8,9*scale,10*scale,main)
        for dx in (-5,5):
            e(x+dx,y-10,3.2,4.5,light);e(x+dx,y-10,1.5,2.2,ink)
        e(x,y+9,29*scale,10*scale,ink);e(x,y+7,27*scale,7*scale,shade)
        p([(x-18,y+8),(x+18,y+8),(x+8,58),(x-9,58)],detail)
        for dx in (-18,-9,0,9,18):e(x+dx,y+9,2,2,accent)
    elif family==3:
        p([(x-12,48),(x-23,53),(x-21,37),(x-12,27),(x-8,13),(x,3),(x+8,13),(x+12,27),(x+21,37),(x+23,53),(x+12,48),(x+8,57),(x-8,57)],ink)
        p([(x-10,44),(x-18,48),(x-16,38),(x-9,30)],accent)
        p([(x+10,44),(x+18,48),(x+16,38),(x+9,30)],accent)
        p([(x-7,45),(x+7,45),(x+6,18),(x,8),(x-6,18)],main)
        p([(x,8),(x+6,18),(x-6,18)],shade)
        e(x,29,7,8,ink);e(x,28,4.5,5.5,detail);e(x-1,26,2,2,light)
        p([(x-7,47),(x+7,47),(x+3,60),(x,55),(x-4,62)],accent)
    elif family in (4,11):
        for dx in (-1,1):
            left=x+dx*21-8; b(left,15,16,31,ink);b(left+2,17,12,27,detail)
            for xx in range(round(left+5),round(left+14),4):b(xx,17,1,27,light)
            for yy in (24,31,38):b(left+2,yy,12,1,shade)
            rod(x,y,x+dx*21,y,2,accent)
        disk(x,y,13,17)
        b(x-6,y-8,12,15,light);b(x-4,y-6,8,11,detail)
        rod(x,y-17,x-2,5,1.2,ink);e(x-2,5,3,3,accent)
        if family==4:e(x,y+21,17,4,shade)
    elif family==5:
        p([(x-13,y+1),(x-22,y+15),(x-17,y+19),(x-7,y+8),(x-8,y+21),(x-17,y+27),(x-8,y+30),(x,y+18),(x+8,y+18),(x+16,y+29),(x+24,y+26),(x+15,y+16),(x+13,y+4),(x+24,y+13),(x+28,y+7),(x+13,y-4)],ink)
        p([(x-11,y+2),(x-18,y+14),(x-16,y+15),(x-5,y+4),(x-5,y+21),(x-12,y+26),(x-8,y+27),(x+1,y+14),(x+8,y+14),(x+17,y+26),(x+20,y+25),(x+12,y+17),(x+11,y),(x+23,y+10),(x+24,y+7),(x+11,y-2)],main)
        disk(x,y-15,18,18);e(x,y-15,13,10,ink);e(x,y-16,11,8,detail);e(x-4,y-19,5,2,light,-.3)
        b(x-5,y+3,12,8,shade);b(x-3,y+5,4,3,accent)
    elif family==6:
        # A central faceted moon, crystal antennae and a grounded silhouette.
        e(32,50,26,9,ink);e(32,48,24,6,shade)
        for k in range(5):
            xx=9+k*11;top=rng.randint(5,23);base=45+rng.randint(-3,3);w=rng.randint(5,8)
            p([(xx-w,base),(xx-w+1,top+5),(xx,top),(xx+w,top+5),(xx+w-1,base)],ink)
            p([(xx-w+2,base-1),(xx-w+3,top+6),(xx,top+3),(xx,base)],main if k%2 else detail)
            p([(xx,base),(xx,top+3),(xx+w-2,top+6),(xx+w-3,base-1)],shade)
            rod(xx-w+3,top+7,xx-1,top+3,1,light)
    elif family==7:
        moon(42,13,10)
        p([(3,53),(10,45),(23,48),(35,42),(48,47),(61,44),(64,64),(0,64)],shade)
        e(31,40,24,18,ink);e(31,39,21,15,detail);b(8,39,46,14,ink);b(11,40,40,9,main)
        for xx in (18,30,42):b(xx,41,6,6,accent)
        rod(31,23,29,7,1.2,ink);e(29,7,3,3,light)
        b(27,49,9,10,ink);b(29,51,5,8,shade)
    elif family==9:
        # Broad spiral arms, a luminous core, and tiny companion galaxies.
        for k in range(4):
            points=[]
            for j in range(34):
                a=j*.13+k*math.tau/4+level*.03;r=4+j*.66
                points.append((x+math.cos(a)*r,y+math.sin(a)*r*.66))
            for a,z in zip(points,points[1:]):rod(*a,*z,3.3,shade if k%2 else main)
        e(x,y,9,7,ink);e(x,y,7,5,accent);e(x-1,y-1,4,3,light)
        moon(9,10,5)
    else:
        # Space jelly/alien: a large rounded head with flowing tentacles.
        for k in range(6):
            xx=12+k*8;points=[(xx,35),(xx-3,45),(xx+3,53),(xx-1,61)]
            for a,z in zip(points,points[1:]):rod(*a,*z,2.3,ink);rod(*a,*z,1.2,detail if k%2 else shade)
        e(32,28,26,22,ink);e(32,27,23,19,main)
        e(25,18,11,5,detail)
        for xx in (23,41):e(xx,30,4,5,light);e(xx,31,2,3,ink)
        e(32,39,3,1.5,accent)
    # Extra channels are placed deliberately as gas bands, moon patches or
    # short nebula curls. Every ammo channel has a spatial source before fit.
    counts=Counter(c.pixels)
    missing=[i for i,q in enumerate(quotas) if q>0 and not counts[i]]
    for k,color in enumerate(missing):
        cx=5+(k*13+level*3)%54;cy=4+(k*17+level*5)%54
        e(cx,cy,2.5+(k%3),1.5,color)
    # Sparse, crisp stars in open sky. Avoid placing them across the subject.
    for k in range(12):
        xx=3+(level*7+k*17)%58;yy=3+(level*11+k*23)%58
        i=min(height-1,round(yy*sy))*width+min(width-1,round(xx*sx))
        if c.pixels[i] in sky:star(xx,yy,light if k%3 else accent)
    # Keep recognisable eye/window highlights as long as their channel permits.
    for i,v in enumerate(c.pixels):
        if v==light:
            x0=i%width;y0=i//width
            if 0<x0<width-1 and 0<y0<height-1 and sum(c.pixels[j]==ink for j in (i-1,i+1,i-width,i+width))>=2:c.critical.add(i)
    return c,roles,palette,FAMILIES[family]


def _neighbors(i,width,height):
    if i%width:yield i-1
    if i%width+1<width:yield i+1
    if i>=width:yield i-width
    if i+width<width*height:yield i+width


def _fit(pixels, quotas, width, height, mask, protected=()):
    image=[p if mask[i] else 255 for i,p in enumerate(pixels)]
    counts=Counter(p for p in image if p!=255)
    over={c for c,q in enumerate(quotas) if counts[c]>q}
    under={c for c,q in enumerate(quotas) if counts[c]<q}
    moves=sum(counts[c]-quotas[c] for c in over)
    if not moves:return image,0
    distances={}
    for color in under:
        d=[width+height+1]*len(image);queue=deque(i for i,p in enumerate(image) if p==color)
        # Channels with one-pixel counts can disappear under a mechanic cover.
        if not queue:
            seed=min((i for i,v in enumerate(mask) if v),key=lambda i:((i%width-color*7)%width)**2+((i//width-color*11)%height)**2)
            queue.append(seed);d[seed]=0
        for i in queue:d[i]=0
        while queue:
            i=queue.popleft()
            for j in _neighbors(i,width,height):
                if d[j]>d[i]+1:d[j]=d[i]+1;queue.append(j)
        distances[color]=d
    # Distance from a color boundary protects the center of the main subject.
    depth=[width+height+1]*len(image);queue=deque()
    for i,p in enumerate(image):
        if p==255:continue
        if i%width in (0,width-1) or i//width in (0,height-1) or any(image[j]!=p for j in _neighbors(i,width,height)):
            depth[i]=0;queue.append(i)
    while queue:
        i=queue.popleft()
        for j in _neighbors(i,width,height):
            if image[j]==image[i] and depth[j]>depth[i]+1:depth[j]=depth[i]+1;queue.append(j)
    # There are at most width*height*channel_count candidates. Static distance
    # bands grow the target swatch outward coherently without repeated scans.
    kept=set();bycolor=Counter()
    for i in sorted(protected):
        p=image[i]
        if p!=255 and bycolor[p]<quotas[p]:kept.add(i);bycolor[p]+=1
    candidates=[]
    for i,p in enumerate(image):
        if p not in over or i in kept:continue
        cloud=round((math.sin(i%width*.31)+math.cos(i//width*.23))*4)
        for color in under:
            score=distances[color][i]*256+depth[i]*84+cloud
            candidates.append((score,i,color,p))
    heapq.heapify(candidates)
    changed=0
    while moves:
        if not candidates:raise ValueError('No pixels available to satisfy exact color budgets')
        _,i,color,old=heapq.heappop(candidates)
        if image[i]!=old or counts[old]<=quotas[old] or counts[color]>=quotas[color]:continue
        image[i]=color;counts[old]-=1;counts[color]+=1;moves-=1;changed+=1
    assert all(counts[c]==q for c,q in enumerate(quotas)),(counts,quotas)
    return image,changed


def build(level, width, height, source_ids, budgets, mask=None, fixed_palette=None, attempts=3, family=None, variant=0):
    """Return exact-budget native-grid artwork;255 marks reserved mechanic cells.

    `budgets` is a list parallel to `source_ids`, or a source-id keyed dict.
    `mask` is a flat bool list with one entry per native grid cell. It must
    contain exactly sum(budgets) playable cells. HP remains a runtime concern.
    """
    if isinstance(budgets,dict):quotas=[budgets.get(i,budgets.get(str(i),0)) for i in source_ids]
    else:quotas=list(budgets)
    if len(quotas)!=len(source_ids) or any(q<0 for q in quotas):raise ValueError('Invalid target budgets')
    if mask is None:mask=[True]*(width*height)
    if len(mask)!=width*height or sum(mask)!=sum(quotas):raise ValueError(f'Mask/budget mismatch at level{level}: {sum(mask)} vs {sum(quotas)}')
    if level==55:
        approved=Path(__file__).with_name('fixtures')/'space-level55.json'
        if approved.exists():
            s=json.loads(approved.read_text())
            if width==height==s['size'] and source_ids==s['sourceColors'] and all(mask):
                raw=base64.b64decode(s['pixelsBase64'])
                if Counter(raw)==Counter({i:q for i,q in enumerate(quotas) if q}):
                    return dict(level=level,name=s['name'],width=width,height=height,sourceColors=source_ids,
                                palette=s['palette'],pixelsBase64=s['pixelsBase64'],counts=quotas,
                                transferFraction=0.0,source='approved-level55')
    best=None
    for attempt in range(attempts):
        c,roles,palette,name=_draw(level,width,height,source_ids,quotas,attempt+variant*29,family)
        desired=[p if mask[i] else 255 for i,p in enumerate(c.pixels)]
        counts=Counter(p for p in desired if p!=255)
        error=sum(abs(counts[i]-quotas[i]) for i in range(len(quotas)))
        if best is None or error<best[0]:best=(error,c,roles,palette,name)
    _,c,roles,palette,name=best
    pixels,moved=_fit(c.pixels,quotas,width,height,mask,c.critical)
    if fixed_palette:
        palette=[fixed_palette.get(source_ids[i],fixed_palette.get(str(source_ids[i]),color)) for i,color in enumerate(palette)]
    return dict(level=level,name=name,width=width,height=height,sourceColors=source_ids,palette=palette,
                pixelsBase64=base64.b64encode(bytes(pixels)).decode(),counts=quotas,
                transferFraction=moved/sum(quotas),source='original-space-campaign',roles=roles)



CURATED_FAMILIES = {80: 4, 115: 2, 140: 1, 160: 7, 180: 9}


def build_art(source, variant=0):
    """Author a space picture while retaining the source fixture's exact counts.

    Source fixture is the same shape as Tools/fixtures/foodhunt066-level55.json:
    level, size (or width/height), sourceColors and pixelsBase64. The queues are
    retained by the caller and are deliberately not regenerated by this module.
    """
    level=source['level'];width=source.get('width',source.get('size'));height=source.get('height',source.get('size'))
    ids=source['sourceColors'];raw=base64.b64decode(source['pixelsBase64']);counts=Counter(raw)
    mask=[p!=255 for p in raw];budgets=[counts[i] for i in range(len(ids))]
    scene=build(level,width,height,ids,budgets,mask,family=CURATED_FAMILIES.get(level),variant=variant)
    scene['size']=max(width,height)
    return scene


def png(path, rows):
    def chunk(tag,data):return struct.pack('>I',len(data))+tag+data+struct.pack('>I',zlib.crc32(tag+data))
    raw=b''.join(b'\0'+b''.join(bytes.fromhex(c)+b'\xff' if c else bytes(4) for c in row) for row in rows)
    Path(path).write_bytes(b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',len(rows[0]),len(rows),8,6,0,0,0))+chunk(b'IDAT',zlib.compress(raw,9))+chunk(b'IEND',b''))


def rows(scene, width=None, height=None):
    w,h=scene['width'],scene['height'];pixels=base64.b64decode(scene['pixelsBase64']);palette=scene['palette']
    width=width or w;height=height or h
    return [[None if pixels[(y*h//height)*w+x*w//width]==255 else palette[pixels[(y*h//height)*w+x*w//width]]
             for x in range(width)] for y in range(height)]


def contact_sheet(scenes,path,columns=4,side=200):
    out=[]
    for first in range(0,len(scenes),columns):
        group=scenes[first:first+columns]
        tiles=[rows(scene,side,side) for scene in group]
        for y in range(side):
            row=[]
            for tile in tiles:row.extend(tile[y])
            row.extend(['162442']*side*(columns-len(group)));out.append(row)
    png(path,out)


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--input',type=Path,required=True,help='JSONlist: level,width,height,sourceColors,budgets,optional mask')
    parser.add_argument('--output',type=Path,required=True)
    parser.add_argument('--preview',type=Path)
    args=parser.parse_args()
    records=json.loads(args.input.read_text())
    scenes=[build(r['level'],r['width'],r['height'],r['sourceColors'],r['budgets'],r.get('mask')) for r in records]
    args.output.write_text(json.dumps(scenes,indent=2)+'\n')
    if args.preview:contact_sheet(scenes,args.preview)


if __name__=='__main__':main()
