"""Build Pixel Pantry's original space pixel art with the Python standard library."""
import base64
import hashlib
import runpy
import re
import uuid
import space_encounters
import space_compositions
from collections import Counter, deque
from pathlib import Path
import math
import random
import struct
import zlib

RES = Path(__file__).resolve().parents[1] / "Assets/Resources"
SIZE = 64
INK, BLUE, SEA, ICE = "26335D", "386BC7", "49BCEB", "B9EFFB"
LEAF, LIME, GOLD, LIGHT = "32AF92", "A0DC78", "FFBC58", "FFF0AC"
RED, RUST, PINK, WHITE = "F27766", "AA5364", "F4AFC1", "F7F5E8"
VIOLET, STEEL = "8F85D8", "869CC2"
NAMES = ["Earth", "Astronaut", "Saturn", "Nova", "Rocket", "Moon", "Comet", "Satellite", "Mars", "Jupiter"]


def png(path, rows):
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))
    pixels = b"".join(b"\0" + b"".join(bytes.fromhex(c) + b"\xff" if c else bytes(4) for c in row) for row in rows)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", len(rows[0]), len(rows), 8, 6, 0, 0, 0)) +
                     chunk(b"IDAT", zlib.compress(pixels, 9)) + chunk(b"IEND", b""))


class Canvas:
    def __init__(self):
        self.rows = [[None] * SIZE for _ in range(SIZE)]

    def ellipse(self, x, y, w, h, color, tilt=0):
        for j, row in enumerate(self.rows):
            for i in range(SIZE):
                if ((i-x)/w)**2 + ((j-y-(i-x)*tilt)/h)**2 <= 1:
                    row[i] = color

    def poly(self, points, color):
        for y, row in enumerate(self.rows):
            hits = sorted(x + (y-b)*(u-x)/(v-b) for (x,b),(u,v) in zip(points, points[1:]+points[:1])
                          if min(b,v) <= y < max(b,v))
            for left,right in zip(hits[::2], hits[1::2]):
                for x in range(max(0,math.ceil(left)),min(SIZE,math.ceil(right))):
                    row[x] = color

    def box(self, x,y,w,h,c):
        self.poly([(x,y),(x+w,y),(x+w,y+h),(x,y+h)], c)


def art(name):
    c = Canvas()
    e,p,b = c.ellipse,c.poly,c.box
    if name in ("Earth","Moon","Mars","Jupiter"):
        dark,mid,lit = {"Earth":(BLUE,SEA,ICE),"Moon":(STEEL,"B8C9DC",WHITE),
                        "Mars":(RUST,RED,"FFA776"),"Jupiter":("A86B70","EEB082","FFE3AC")}[name]
        e(32,32,25,25,INK); e(32,32,23,23,dark); e(30,29,21,20,mid)
        if name=="Earth":
            p([(12,25),(17,17),(23,14),(28,15),(26,19),(32,20),(29,25),(23,26),(24,30),(18,33),(13,29)],LEAF)
            p([(18,32),(23,30),(29,33),(33,36),(29,41),(26,42),(24,48),(21,44),(21,38)],LIME)
            p([(33,18),(40,15),(47,20),(52,28),(47,31),(43,26),(40,29),(36,27),(38,23),(32,23)],LIME)
            p([(35,30),(41,29),(44,33),(41,38),(37,41),(34,36)],LEAF)
            e(44,43,5,3,LIME); e(23,16,6,1,lit,-.2); e(42,34,6,1,lit,-.2); e(20,40,5,1,lit)
        elif name=="Jupiter":
            for y,w,h,k in [(18,12,2,lit),(25,18,2,RUST),(31,21,3,lit),(37,20,2,RED),(43,16,2,lit)]:
                e(32,y,w,h,k,.09)
            e(40,37,6,3,RUST,.08);e(40,37,3,1,RED)
        else:
            for x,y,w,h in [(23,23,7,5),(41,29,4,3),(31,42,6,4),(18,36,3,2),(40,17,2,2)]:
                e(x,y,w,h,lit);e(x,y-1,w,h,dark)
                if name=="Mars":e(x+1,y,w-1,max(1,h-1),mid)
    elif name=="Saturn":
        e(32,32,29,10,INK,-.31);e(32,32,27,8,GOLD,-.31);e(32,32,21,4,None,-.31)
        back=[r[:] for r in c.rows]
        e(32,30,18,18,INK);e(32,30,16,16,"D38991");e(30,28,14,14,PINK)
        e(30,23,11,2,LIGHT,-.22);e(32,30,14,2,"F7D0A2",-.22)
        for y,row in enumerate(back):
            for x,v in enumerate(row):
                if v and y>32-(x-32)*.31+3:c.rows[y][x]=v
    elif name=="Nova":
        def star(r,s,k):
            pts=[]
            for i in range(10):
                a=i*math.pi/5-math.pi/2; d=s if i%2 else r
                pts.append((32+math.cos(a)*d,33+math.sin(a)*d))
            p(pts,k)
        star(29,14,INK);star(25,12,GOLD)
        p([(32,10),(34,28),(32,33),(14,27),(26,27)],LIGHT)
        p([(32,33),(49,27),(39,35),(44,50)],"EF8D58")
        e(29,32,1,2,INK);e(35,32,1,2,INK)
    elif name=="Astronaut":
        b(14,29,35,18,INK); b(15,30,33,14,STEEL)
        p([(19,31),(13,33),(8,42),(12,45),(20,40),(21,49),(18,55),(26,57),(31,49),(34,49),(38,56),(46,54),(42,46),(43,39),(50,43),(54,38),(43,31)],INK)
        p([(21,32),(15,35),(11,41),(14,42),(22,36),(24,46),(21,53),(25,54),(30,46),(35,46),(40,53),(43,52),(39,44),(40,36),(49,40),(51,38),(42,33)],WHITE)
        e(31,23,17,17,INK);e(31,23,15,15,WHITE);e(32,24,12,10,STEEL)
        e(32,23,12,9,INK);e(32,22,10,6,BLUE);e(28,20,5,2,ICE,-.3)
        b(25,37,12,7,STEEL);b(27,39,5,2,INK);b(34,39,2,2,RED);b(26,46,10,2,RUST)
    elif name=="Rocket":
        p([(31,58),(24,46),(23,40),(16,45),(12,44),(15,32),(23,26),(25,17),(32,4),(39,15),(42,26),(49,32),(52,44),(48,45),(41,41),(39,48)],INK)
        p([(25,39),(39,39),(37,49),(31,55),(28,47)],RED);p([(29,40),(36,40),(32,50)],GOLD)
        p([(23,28),(17,34),(15,41),(23,37)],RED);p([(41,28),(47,34),(49,41),(41,37)],RED)
        p([(32,9),(38,19),(40,29),(38,39),(26,39),(24,29),(26,19)],WHITE)
        p([(32,9),(38,20),(26,20)],RED);e(32,28,6,6,INK);e(32,28,4,4,SEA);e(31,26,2,1,ICE)
    elif name=="Comet":
        p([(8,39),(19,27),(55,7),(45,23),(58,17),(36,41),(22,53)],INK)
        p([(12,38),(28,24),(51,12),(35,30),(51,22),(32,40),(20,49)],SEA)
        p([(17,36),(44,19),(29,35),(42,28),(25,44)],ICE)
        e(20,43,13,12,INK);e(20,43,11,10,VIOLET);e(18,41,8,7,PINK);e(16,38,3,2,LIGHT);e(23,45,3,2,VIOLET)
    else:
        for x,y in [(6,34),(37,12)]:
            p([(x,y+6),(x+17,y-4),(x+22,y+6),(x+5,y+16)],INK)
            p([(x+2,y+7),(x+16,y-2),(x+19,y+5),(x+6,y+13)],BLUE)
            for k in [5,10,15]:p([(x+k,y+5-k*.5),(x+k+1,y+4-k*.5),(x+k+5,y+10-k*.5),(x+k+4,y+11-k*.5)],SEA)
        p([(19,29),(31,21),(44,36),(32,45)],INK);p([(22,29),(31,24),(41,36),(32,42)],GOLD)
        e(28,22,11,4,STEEL,.6);e(28,21,10,3,ICE,.6);p([(28,21),(25,10),(27,10),(30,22)],INK)
        e(26,10,2,2,RED);b(35,41,2,10,STEEL);e(36,51,2,2,LIGHT)
    return c.rows


def distances(points, size):
    result = [10000]*(size*size)
    queue = deque(points)
    for i in queue: result[i]=0
    while queue:
        i=queue.popleft()
        for j in neighbors(i,size):
            if result[j]>result[i]+1:
                result[j]=result[i]+1; queue.append(j)
    return result


def neighbors(i,s):
    if i%s: yield i-1
    if i%s<s-1: yield i+1
    if i>=s: yield i-s
    if i<s*(s-1): yield i+s


def rgb(c): return tuple(bytes.fromhex(c))


def opening(rows, queue, palette):
    # Carve the exact number of cells from the silhouette. Assign each shot at
    # the reachable boundary in queue order, preferring its illustration region.
    budgets=Counter()
    for k,n in queue: budgets[k]+=n
    count=sum(budgets.values())
    area=sum(bool(c) for row in rows for c in row)
    scale=math.sqrt(count/area)
    size=math.ceil(SIZE*scale)+4
    # Integrate the source pixels under each grid cell. Ranking by this coverage
    # trims the least supported cells when the level's exact quota cuts through a rim.
    spans=[]
    for coord in range(size):
        start=(coord-size/2)/scale+SIZE/2
        end=start+1/scale
        spans.append([(v,min(end,v+1)-max(start,v))
                      for v in range(max(0,math.floor(start)),min(SIZE,math.ceil(end)))])
    samples=[]
    coverage=[]
    ink_coverage=[]
    for ys in spans:
        for xs in spans:
            pigments=Counter()
            for sy,h in ys:
                for sx,w in xs:
                    pigment=rows[sy][sx]
                    if pigment: pigments[pigment]+=h*w*scale**2
            samples.append(max(pigments,key=pigments.get,default=None))
            coverage.append(sum(pigments.values()))
            ink_coverage.append(pigments[INK])
    def silhouette_weight(i):
        nearby=sum(coverage[j] for j in neighbors(i,size))
        return coverage[i]+.08*nearby
    cells=set(sorted(range(size*size),key=silhouette_weight,reverse=True)[:count])
    edge=distances(set(range(size*size))-cells,size)
    freq=Counter(samples[i] for i in cells if samples[i])
    outline={i for i in cells if ink_coverage[i] > .025 and
             any(j not in cells for j in neighbors(i,size))}
    cost={}
    for k,color in enumerate(palette):
        nearest=min(freq,key=lambda c:sum((a-b)**2 for a,b in zip(rgb(c),rgb(color))))
        cost[k]=distances([i for i in cells if samples[i]==nearest],size)
    # Flood from the outside only; never start peeling inside a sealed ring.
    outside=set(); frontier=set()
    def flood(start):
        todo=[start]
        while todo:
            i=todo.pop()
            if i in cells: frontier.add(i); continue
            if i in outside: continue
            outside.add(i); todo.extend(neighbors(i,size))
    flood(0)
    chars=['.']*(size*size)
    adjacent_ink=Counter()
    adjacent_gaps=Counter()
    def nearby(i):
        x,y=i%size,i//size
        for ny in range(max(0,y-1),min(size,y+2)):
            for nx in range(max(0,x-1),min(size,x+2)):
                if (nx,ny)!=(x,y): yield ny*size+nx
    # When the level has fewer navy shots than boundary cells, concentrate the
    # unavoidable opening along a short weak stretch of ink instead of many holes.
    gaps=set()
    ink_channel=palette.index(INK)
    ink_budget=budgets[ink_channel]
    while len(outline)>ink_budget:
        adjoining={j for i in gaps for j in nearby(i) if j in outline}
        cut=min(adjoining or outline,key=lambda i:(cost[queue[0][0]][i],ink_coverage[i],i))
        gaps.add(cut)
        outline.remove(cut)
    # Reserve the remaining dark shots for source-supported interior details
    # and the inside of the stroke before other colors peel through those cells.
    inner=sorted(cells-outline,key=lambda i:(cost[ink_channel][i],-ink_coverage[i],edge[i],i))
    ink_targets=outline|set(inner[:ink_budget-len(outline)])
    for k,n in queue:
        is_ink=palette[k]==INK
        def paint_score(i):
            if is_ink:
                # Continue an existing stroke where the source and queue allow it.
                join=min(adjacent_ink[i],3)
                return (i not in outline,i not in ink_targets,cost[k][i]*4-join*3-ink_coverage[i],edge[i],i)
            # When a gun must enter through the outline, open one short passage.
            # Favour a weaker stretch of the original line for the first cut.
            gap=i in outline
            return (gap,i in ink_targets,-min(adjacent_gaps[i],2) if gap else 0,
                    cost[k][i]+(ink_coverage[i] if gap else 0),edge[i],i)
        for _ in range(n):
            i=min(frontier,key=paint_score)
            chars[i]="0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ"[k]
            if is_ink: adjacent_ink.update(nearby(i))
            elif i in outline: adjacent_gaps.update(nearby(i))
            frontier.remove(i);cells.remove(i);flood(i)
    assert not cells
    return size,''.join(chars)


def inset_scene(canvas, companion, layout):
    """Fit two separate subjects into a diagonal or side-by-side encounter."""
    slots = [
        ((0, 2, 46), (29, 28, 34)), ((16, 17, 47), (0, 0, 32)),
        ((0, 17, 47), (34, 1, 29)), ((18, 1, 45), (0, 29, 34))
    ][layout]
    scene = Canvas()
    for image, (x, y, side) in zip((canvas.rows, companion.rows), slots):
        for dy in range(side):
            for dx in range(side):
                color = image[dy*SIZE//side][dx*SIZE//side]
                if color:
                    scene.rows[y+dy][x+dx] = color
    return scene


def build_catalog(openings):
    # Every slot is a distinct physical tile. Practice follows the campaign in
    # the manifest. Deduplicate both pixels and generated outlines before export.
    atlas_side = 16
    sheet = []
    records = []
    full_records = []
    source_stats = (RES / 'FoodHuntLevelStats064.txt').read_text().splitlines()
    seen_masks, seen_pixels = set(), set()
    base = RES / 'PantryUI'
    meta = (base / 'spaceAtlas.png.meta').read_text()
    for index in range(2000 + 33):
        attempt = 0
        while True:
            if index < len(openings):
                name, rows = NAMES[index], openings[index]
            else:
                serial = index - len(openings)
                canvas = Canvas()
                name = space_encounters.draw(canvas, serial, attempt)
                if serial >= 20 and (serial // 20 + serial) % 3 != 0 and index + 1 not in space_compositions.LARGE_FOREGROUND:
                    other = Canvas()
                    partner = (serial * 97 + 149 + attempt) % 5000
                    second = space_encounters.draw(other, partner, 7)
                    if second != name:
                        canvas = inset_scene(canvas, other, (serial // 3) % 4)
                rows = canvas.rows
            original_rows = rows
            rows = space_compositions.compose(rows, index + 1, attempt) if index < 2000 else rows
            if index + 1 in space_compositions.FULL_FRAME:
                import json
                name = json.loads((Path(__file__).with_name('fixtures') / f'space-level{index + 1}.json').read_text())['name']
            elif index + 1 in space_compositions.LARGE_FOREGROUND:
                from expanded_space_art import build_art_rows
                name = build_art_rows(index + 1, attempt)['name']
            raw = [c for row in rows for c in row]
            mask = bytes(bool(c) for c in raw)
            signature = hashlib.sha256(''.join(c or '------' for c in raw).encode()).digest()
            if signature not in seen_pixels and (index < len(openings) or index + 1 in space_compositions.LARGE_FOREGROUND or mask not in seen_masks):
                break
            if index < len(openings): raise ValueError('Duplicate opening image')
            attempt += 1
        if index + 1 in space_compositions.FULL_FRAME:
            ids = [int(entry.split(':')[0]) for entry in source_stats[index].split('|')[1].split(';') if entry]
            full_records.append(space_compositions.full_record(rows, index + 1, ids))
        seen_masks.add(mask)
        seen_pixels.add(signature)
        cells = {i for i, value in enumerate(mask) if value}
        outside = distances(cells, SIZE)
        inside = ([(1 + min(i % SIZE, i // SIZE, SIZE - 1 - i % SIZE, SIZE - 1 - i // SIZE))
                   for i in range(SIZE * SIZE)] if len(cells) == SIZE * SIZE else
                  distances(set(range(SIZE * SIZE)) - cells, SIZE))
        field = bytes(128+a-b for a,b in zip(outside,inside))
        # Raw DEFLATE is decoded by .NET DeflateStream on the active board only.
        packed = base64.b64encode(zlib.compress(field, 9)[2:-4]).decode()
        if index + 1 in space_compositions.DETAILS and index + 1 not in space_compositions.LARGE_FOREGROUND:
            original_cells = {i for i, color in enumerate(c for row in original_rows for c in row) if color}
            original_outside = distances(original_cells, SIZE)
            original_inside = distances(set(range(SIZE * SIZE)) - original_cells, SIZE)
            original_field = bytes(128+a-b for a,b in zip(original_outside, original_inside))
            original_packed = base64.b64encode(zlib.compress(original_field, 9)[2:-4]).decode()
            records.append(f'{name}|{len(original_cells)}|{packed}|{original_packed}')
        else:
            records.append(f'{name}|{len(cells)}|{packed}')
        sheet.append(rows)
        if len(sheet) == atlas_side**2 or index == 2032:
            blank = [[None]*SIZE for _ in range(SIZE)]
            sheet.extend([blank] * (atlas_side**2-len(sheet)))
            atlas = [[v for tile in sheet[r:r+atlas_side] for v in tile[y]]
                     for r in range(0,len(sheet),atlas_side) for y in range(SIZE)]
            page = index // (atlas_side**2)
            path = base / ('spaceAtlas' + (str(page) if page else '') + '.png')
            png(path, atlas)
            if page:
                guid = uuid.uuid5(uuid.NAMESPACE_URL, 'pixel-pantry/' + path.name).hex
                Path(str(path)+'.meta').write_text(re.sub(r'(?m)^guid: .+$', 'guid: '+guid, meta))
            sheet.clear()
    assert len(seen_pixels) == len(records) == 2033
    (RES/'PantrySpaceMasks.txt').write_text('\n'.join(records)+'\n')
    (RES/'PantryFullFrameLevels.txt').write_text('\n'.join(full_records)+'\n')
    (RES/'PantryLargeSpaceLevels.txt').write_text('\n'.join(map(str, sorted(space_compositions.LARGE_FOREGROUND)))+'\n')
    (RES/'PantrySpaceLayoutPlan.txt').write_text(space_compositions.layout_plan_text())


def main():
    icons=[art(n) for n in NAMES]
    build_catalog(icons)
    runpy.run_path(str(Path(__file__).with_name("pack-space-pigments.py")), run_name="__main__")
    rng=random.Random(34711)
    stars=[]
    for y in range(512):
        row=[]
        for x in range(256):
            band=math.exp(-((x-76-54*math.sin(y/120))/69)**2)
            glow=band*(.67+.33*math.cos(y/95))
            row.append('%02x%02x%02x'%(int(16+17*glow),int(23+14*glow),int(49+32*glow)))
        stars.append(row)
    for i in range(380):
        x,y=rng.randrange(2,254),rng.randrange(2,510)
        stars[y][x]=rng.choice([STEEL,VIOLET,ICE,WHITE])
        if i%24==0:
            for dx,dy in [(-1,0),(1,0),(0,1),(0,-1)]:stars[y+dy][x+dx]=STEEL
    png(RES/'PantryUI/starfield.png',stars)
    pictures=[]
    # These palettes and the aircraft inventories are level data. Keep each color
    # bound to its original shot channel when regenerating the artwork.
    palettes=dict(line.split('|') for line in (RES/'PantrySkyColors.txt').read_text().splitlines())
    queues=(RES/'PantrySkyQueues.txt').read_text().splitlines()
    profile=(RES/'FoodHuntLevelStats064.txt').read_text().splitlines()[0].split('|')[1]
    entries=[]
    for color,stats in enumerate(profile.split(';')):
        for shots in stats.split(':')[3].split(','):
            entries.append(f'{color}:{shots}')
    # Start with the largest Earth color, preserving every extracted aircraft capacity.
    entries.sort(key=lambda entry: (int(entry.split(':')[0])-1)%4)
    queues[0]='1|'+';'.join(entries)
    (RES/'PantrySkyQueues.txt').write_text('\n'.join(queues)+'\n')
    for line in queues:
        num,q=line.split('|')
        queue=[tuple(map(int,s.split(':'))) for s in q.split(';') if s]
        size,pixels=opening(icons[int(num)-1],queue,palettes[num].split(','))
        pictures.append(f'{num}|{size}|{pixels}')
    (RES/'PantrySkyArt.txt').write_text('\n'.join(pictures)+'\n')


if __name__=='__main__': main()
