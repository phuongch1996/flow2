"""Enlarge the campaign's existing space subjects without adding backgrounds.

This module only authors picture rows. Native aircraft capacities, logical target
counts, HP and mechanic payloads remain the runtime/data importer's concern.
"""
import argparse
import base64
from collections import Counter, deque
import hashlib
import json
import math
from pathlib import Path

import space_encounters
from full_space_campaign import png

SOURCE_SIDE = 64
LOGICAL_SIDE = 32
MAX_SUBJECT_SIDE = 29
PRESERVED_LEVELS = frozenset((55,80,115,140,160,180))


class Canvas:
    def __init__(self):self.rows=[[None]*SOURCE_SIDE for _ in range(SOURCE_SIDE)]
    def ellipse(self,x,y,rx,ry,color,tilt=0):
        for j in range(SOURCE_SIDE):
            for i in range(SOURCE_SIDE):
                if ((i-x)/max(.1,rx))**2+((j-y-(i-x)*tilt)/max(.1,ry))**2<=1:self.rows[j][i]=color
    def poly(self,points,color):
        for y in range(SOURCE_SIDE):
            cuts=sorted(x+(y-b)*(u-x)/(v-b) for (x,b),(u,v) in zip(points,points[1:]+points[:1]) if min(b,v)<=y<max(b,v))
            for left,right in zip(cuts[::2],cuts[1::2]):
                for x in range(max(0,math.ceil(left)),min(SOURCE_SIDE,math.ceil(right))):self.rows[y][x]=color
    def box(self,x,y,w,h,color):self.poly([(x,y),(x+w,y),(x+w,y+h),(x,y+h)],color)


def _components(rows):
    side=len(rows);seen=set();out=[]
    for y in range(side):
        for x in range(side):
            if rows[y][x] is None or (x,y) in seen:continue
            group={(x,y)};todo=[(x,y)];seen.add((x,y))
            while todo:
                xx,yy=todo.pop()
                for ny in range(max(0,yy-1),min(side,yy+2)):
                    for nx in range(max(0,xx-1),min(side,xx+2)):
                        if (nx,ny) not in seen and rows[ny][nx] is not None:
                            seen.add((nx,ny));group.add((nx,ny));todo.append((nx,ny))
            out.append(group)
    return sorted(out,key=len,reverse=True)


def _clean(rows):
    groups=_components(rows)
    if not groups:raise ValueError('Space subject has no pixels')
    largest=groups[0];keep=set(largest)
    # Retain a genuine second binary star/asteroid, but remove tiny detached
    # flecks. Beacons within a few pixels of a hull remain part of that hull.
    threshold=max(8,round(len(largest)*.13))
    for group in groups[1:]:
        close=any(any((x+dx,y+dy) in keep for dx,dy in ((-2,0),(2,0),(0,-2),(0,2),(-1,-1),(-1,1),(1,-1),(1,1))) for x,y in group)
        if len(group)>=threshold or close:keep.update(group)
    cleaned=[[rows[y][x] if (x,y) in keep else None for x in range(SOURCE_SIDE)] for y in range(SOURCE_SIDE)]
    return cleaned


def _fit_subject(rows):
    occupied=[(x,y) for y,row in enumerate(rows) for x,color in enumerate(row) if color]
    left=min(x for x,y in occupied);right=max(x for x,y in occupied);top=min(y for x,y in occupied);bottom=max(y for x,y in occupied)
    sw,sh=right-left+1,bottom-top+1
    scale=MAX_SUBJECT_SIDE/max(sw,sh)
    width=max(1,round(sw*scale));height=max(1,round(sh*scale))
    ox=(LOGICAL_SIDE-width)//2;oy=(LOGICAL_SIDE-height)//2
    out=[[None]*LOGICAL_SIDE for _ in range(LOGICAL_SIDE)]
    # Area sampling keeps antennae and narrow crystal tips. Every output pixel
    # is still one clean flat material rather than a blurred blended swatch.
    for dy in range(height):
        sy0=top+dy*sh/height;sy1=top+(dy+1)*sh/height
        for dx in range(width):
            sx0=left+dx*sw/width;sx1=left+(dx+1)*sw/width;weights=Counter();solid=0
            for sy in range(math.floor(sy0),math.ceil(sy1)):
                for sx in range(math.floor(sx0),math.ceil(sx1)):
                    if not(0<=sx<SOURCE_SIDE and 0<=sy<SOURCE_SIDE):continue
                    weight=max(0,min(sx+1,sx1)-max(sx,sx0))*max(0,min(sy+1,sy1)-max(sy,sy0))
                    color=rows[sy][sx]
                    if color:weights[color]+=weight;solid+=weight
            if weights and solid>=.20*(sx1-sx0)*(sy1-sy0):
                out[oy+dy][ox+dx]=max(weights,key=lambda c:(weights[c],c))
    return out


def _approved(level):
    path=Path(__file__).with_name('fixtures')/f'space-level{level}.json'
    scene=json.loads(path.read_text());size=scene['size'];pixels=base64.b64decode(scene['pixelsBase64']);pal=scene['palette']
    logical=[[None if pixels[y*size+x]==255 else pal[pixels[y*size+x]] for x in range(size)] for y in range(size)]
    if size!=LOGICAL_SIDE:raise ValueError('Approved scene is not the large32x32 illustration')
    return scene['name'],logical


def build_art_rows(level,attempt=0):
    """Return an enlarged single-subject source picture, with no gameplay edits.

    `rows` and `rows64` are the same64x64 RGBA-hex/None matrix. Each logical
    source tile is repeated2x2. `logicalRows32` is convenient for preview checks.
    Duplicate binary silhouettes are permitted: material details distinguish
    missions, and all ringed planets should not need a different outer contour.
    """
    if level in PRESERVED_LEVELS:
        name,logical=_approved(level);family=name;preserved=True
    else:
        if level<=10:raise ValueError('The authored opening missions are not expanded-space targets')
        canvas=Canvas();name=space_encounters.draw(canvas,level-11,attempt)
        logical=_fit_subject(_clean(canvas.rows));family=name;preserved=False
    rows=[[logical[y//2][x//2] for x in range(SOURCE_SIDE)] for y in range(SOURCE_SIDE)]
    occupied=[(x,y) for y,row in enumerate(logical) for x,c in enumerate(row) if c]
    bounds=[min(x for x,y in occupied),min(y for x,y in occupied),max(x for x,y in occupied),max(y for x,y in occupied)]
    area=len(occupied)*4
    signature=hashlib.sha256(''.join(c or '------' for row in logical for c in row).encode()).hexdigest()
    return dict(level=level,name=name,family=family,rows=rows,rows64=rows,logicalRows32=logical,
                sourceArea=area,coverage=area/(SOURCE_SIDE*SOURCE_SIDE),bounds=bounds,
                occupiedLogicalCells=len(occupied),preserved=preserved,pixelSha256=signature)


def contact_sheet(records,path,columns=4,side=192):
    paper='EFE5DE';output=[]
    for first in range(0,len(records),columns):
        group=records[first:first+columns]
        for y in range(side):
            row=[]
            for record in group:
                logical=record['logicalRows32'];row.extend(logical[y*LOGICAL_SIDE//side][x*LOGICAL_SIDE//side] or paper for x in range(side))
            row.extend([paper]*side*(columns-len(group)));output.append(row)
    png(path,output)


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--levels',type=Path,help='JSONlist of numeric campaign IDs')
    parser.add_argument('--output',type=Path,required=True)
    parser.add_argument('--preview',type=Path)
    args=parser.parse_args()
    if args.levels:levels=json.loads(args.levels.read_text())
    else:levels=list(range(11,31))
    records=[build_art_rows(level) for level in levels]
    args.output.write_text(json.dumps(records,separators=(',',':'))+'\n')
    if args.preview:contact_sheet(records,args.preview)


if __name__=='__main__':main()
