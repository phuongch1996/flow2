#!/usr/bin/env python3
"""Publish large foreground art for every confirmed APK full-frame campaign level.

Only selected atlas tiles and their mask/pigment/name records are rewritten.
The six manually authored scenes retain their existing bytes and native budgets.
Aircraft, target statistics, mechanic schedules, other levels and practice stay intact.
"""
import argparse
import base64
import hashlib
import importlib.util
import json
from pathlib import Path
import runpy
import zlib

from space_compositions import FULL_FRAME, LARGE_FOREGROUND, layout_plan_text

ROOT = Path(__file__).resolve().parents[1]
RES = ROOT / 'Assets/Resources'


def module(name, filename):
    spec = importlib.util.spec_from_file_location(name, ROOT / 'Tools' / filename)
    result = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(result)
    return result


def signature(rows):
    return hashlib.sha256(''.join(c or '------' for row in rows for c in row).upper().encode()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--report', type=Path, default=Path('/private/tmp/pantry-expanded-space-publish.json'))
    parser.add_argument('--check', action='store_true', help='Check current generated resources without writing them')
    args = parser.parse_args()
    from expanded_space_art import build_art_rows
    art = module('space_art_publisher', 'make-space-art.py')
    full = module('full_frame_publisher', 'repack-full-frames.py')
    mask_path = RES / 'PantrySpaceMasks.txt'
    records = mask_path.read_text().splitlines()
    assert len(records) == 2033
    pages = {}
    existing = {}
    for page in range(8):
        path = RES / 'PantryUI' / ('spaceAtlas' + (str(page) if page else '') + '.png')
        rows = full.read_png(path)
        pages[page] = (path, rows)
        for slot in range(min(256, 2033 - page * 256)):
            x, y = slot % 16 * 64, slot // 16 * 64
            existing[page * 256 + slot + 1] = signature([r[x:x+64] for r in rows[y:y+64]])
    untouched = {n: h for n, h in existing.items() if n not in LARGE_FOREGROUND or n in FULL_FRAME}
    seen = set(untouched.values())
    manifest = []
    for number in sorted(LARGE_FOREGROUND - FULL_FRAME):
        scene = build_art_rows(number)
        tile = scene['rows']
        assert len(tile) == 64 and all(len(r) == 64 for r in tile), number
        digest = signature(tile)
        if digest in seen:
            raise ValueError(f'Duplicate artwork at level {number}; revise the deterministic generator')
        seen.add(digest)
        cells = {i for i, value in enumerate(c for row in tile for c in row) if value}
        assert 0 < len(cells) < 4096 and all(tile[y][x] is None for x, y in ((0,0),(63,0),(0,63),(63,63))), number
        outside = art.distances(cells, 64)
        inside = art.distances(set(range(4096)) - cells, 64)
        field = bytes(128 + a - b for a, b in zip(outside, inside))
        packed = base64.b64encode(zlib.compress(field, 9)[2:-4]).decode()
        record = f"{scene['name']}|{len(cells)}|{packed}"
        page, slot = divmod(number - 1, 256)
        path, rows = pages[page]
        x, y = slot % 16 * 64, slot // 16 * 64
        if args.check:
            assert digest == existing[number], f'Atlas differs at {number}'
            assert records[number-1] == record, f'Mask differs at {number}'
        else:
            for dy in range(64):
                rows[y+dy][x:x+64] = tile[dy]
            records[number-1] = record
        manifest.append({'level': number, 'name': scene['name'], 'sourceArea': len(cells), 'sha256': digest})
    # Check the boundaries before any file is published.
    for number, digest in untouched.items():
        page, slot = divmod(number - 1, 256)
        rows = pages[page][1]
        x, y = slot % 16 * 64, slot // 16 * 64
        assert signature([r[x:x+64] for r in rows[y:y+64]]) == digest, number
    scope_text = '\n'.join(map(str, sorted(LARGE_FOREGROUND))) + '\n'
    scope_path = RES / 'PantryLargeSpaceLevels.txt'
    plan_text = layout_plan_text()
    plan_path = RES / 'PantrySpaceLayoutPlan.txt'
    if args.check:
        assert scope_path.read_text() == scope_text
        assert plan_path.read_text() == plan_text
    else:
        for path, rows in pages.values():
            art.png(path, rows)
        mask_path.write_text('\n'.join(records) + '\n')
        scope_path.write_text(scope_text)
        plan_path.write_text(plan_text)
        runpy.run_path(str(ROOT / 'Tools/pack-space-pigments.py'), run_name='__main__')
    report = {'selectedCount': len(LARGE_FOREGROUND), 'newArtworkCount': len(manifest),
              'preservedAuthoredLevels': sorted(FULL_FRAME), 'untouchedTileCount': len(untouched),
              'levels': manifest}
    args.report.parent.mkdir(parents=True, exist_ok=True)
    args.report.write_text(json.dumps(report, indent=2) + '\n')
    print(('Checked' if args.check else 'Published'), len(manifest), 'new large foregrounds;',
          len(FULL_FRAME), 'authored scenes preserved;', len(untouched), 'tiles unchanged.')
    print('Report:', args.report)


if __name__ == '__main__':
    main()
