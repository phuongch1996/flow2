"""Publish the six authored space scenes and exact APK aircraft fixtures.

Updates only their atlas tiles/manifest records; other campaign and practice
artwork remains byte-identical at the RGBA pixel level.
"""
from pathlib import Path
import importlib.util
import json
import runpy
import struct
import zlib
from space_compositions import FULL_FRAME, reference_record, reference_rows

ROOT = Path(__file__).resolve().parents[1]
RES = ROOT/'Assets/Resources'


def read_png(path):
    png = path.read_bytes(); offset = 8; compressed = bytearray()
    while offset < len(png):
        size, kind = struct.unpack_from('>I4s', png, offset)
        data = png[offset+8:offset+8+size]
        if kind == b'IHDR': assert struct.unpack('>IIBBBBB', data) == (1024,1024,8,6,0,0,0)
        if kind == b'IDAT': compressed.extend(data)
        offset += size+12
    raw = zlib.decompress(compressed)
    assert not any(raw[::4097]), 'Expected generator PNG without scanline filters'
    return [[raw[y*4097+1+x*4:y*4097+1+x*4+3].hex()
             if raw[y*4097+1+x*4+3] else None for x in range(1024)] for y in range(1024)]


def main():
    spec = importlib.util.spec_from_file_location('space_art', ROOT/'Tools/make-space-art.py')
    art = importlib.util.module_from_spec(spec); spec.loader.exec_module(art)
    frames = RES/'PantryFullFrameLevels.txt'
    frames.write_text('\n'.join(reference_record(n) for n in sorted(FULL_FRAME))+'\n')
    masks = RES/'PantrySpaceMasks.txt'; records = masks.read_text().splitlines()
    pages = {}
    for number in sorted(FULL_FRAME):
        page, slot = divmod(number-1, 256)
        if page not in pages:
            path = RES/'PantryUI'/('spaceAtlas'+(str(page) if page else '')+'.png')
            pages[page] = (path, read_png(path))
        path, rows = pages[page]
        tile = reference_rows(number); x, y = slot%16*64, slot//16*64
        for dy in range(64): rows[y+dy][x:x+64] = tile[dy]
        scene = json.loads((ROOT/'Tools/fixtures'/f'space-level{number}.json').read_text())
        cells = {i for i, value in enumerate(c for row in tile for c in row) if value}
        outside = art.distances(cells, 64)
        inside = art.distances(set(range(4096)) - cells, 64)
        field = bytes(128+a-b for a,b in zip(outside, inside))
        import base64
        packed = base64.b64encode(zlib.compress(field, 9)[2:-4]).decode()
        records[number-1] = f"{scene['name']}|{len(cells)}|{packed}"
        print(number, scene['name'], scene['size'])
    for path, rows in pages.values(): art.png(path, rows)
    masks.write_text('\n'.join(records)+'\n')
    runpy.run_path(str(ROOT/'Tools/pack-space-pigments.py'), run_name='__main__')


if __name__ == '__main__': main()
