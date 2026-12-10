"""Campaign compositions with a source-verified APK full-frame selection."""

import json
from pathlib import Path

FULL_FRAME = frozenset((55, 80, 115, 140, 160, 180))
LARGE_FOREGROUND = frozenset(json.loads(
    (Path(__file__).with_name('fixtures') / 'foodhunt066-fullframe-scope.json').read_text()
)['selection']['ids'])
assert FULL_FRAME <= LARGE_FOREGROUND
# Later full-frame artwork requests supersede the older detached accents at35/165.
DETAILS = frozenset((18, 35, 70, 100, 125, 165)) - LARGE_FOREGROUND


def compose(rows, level, attempt=0):
    if level in FULL_FRAME:
        return reference_rows(level)
    if level in LARGE_FOREGROUND:
        from expanded_space_art import build_art_rows
        return build_art_rows(level, attempt)['rows']
    if level in DETAILS:
        return add_details(rows, level)
    return rows


def add_details(rows, level):
    """Use existing air inside the original bounding box; never shrink the subject."""
    result = [row[:] for row in rows]
    occupied = [(x, y) for y in range(64) for x in range(64) if rows[y][x]]
    left, right = min(x for x, y in occupied), max(x for x, y in occupied)
    top, bottom = min(y for x, y in occupied), max(y for x, y in occupied)
    # A five-cell plus remains distinct after the artwork is sampled by gameplay.
    marks = ((0, -1), (-1, 0), (0, 0), (1, 0), (0, 1))
    taken = list(occupied)
    colors = ("FFBC58", "B9EFFB", "F4AFC1")
    for index, anchor in enumerate(((left, top), (right, bottom), (right, top))):
        candidates = []
        for y in range(top + 2, bottom - 1):
            for x in range(left + 2, right - 1):
                clearance = min(abs(x - a) + abs(y - b) for a, b in taken)
                if clearance >= 5:
                    candidates.append((abs(x - anchor[0]) + abs(y - anchor[1]), -clearance, y, x))
        if not candidates:
            break
        _, _, y, x = min(candidates)
        color = colors[(level + index) % len(colors)]
        for dx, dy in marks:
            result[y + dy][x + dx] = color
            taken.append((x + dx, y + dy))
    return result


FULL_SIZES = {level: 32 for level in FULL_FRAME}


def reference_rows(level):
    import base64
    import json
    from pathlib import Path
    source = json.loads((Path(__file__).with_name('fixtures') / f'space-level{level}.json').read_text())
    pixels = base64.b64decode(source['pixelsBase64'])
    size = source['size']
    return [[(None if pixels[(y * size // 64) * size + x * size // 64] == 255 else source['palette'][pixels[(y * size // 64) * size + x * size // 64]])
             for x in range(64)] for y in range(64)]


def reference_record(level):
    """Use original space art with the verified APK target budgets and aircraft."""
    import base64
    import json
    from pathlib import Path
    fixtures = Path(__file__).with_name('fixtures')
    source = json.loads((fixtures / f'foodhunt066-level{level}.json').read_text())
    scene = json.loads((fixtures / f'space-level{level}.json').read_text())
    ids = source['sourceColors']
    assert ids == scene['sourceColors']
    lanes = ';'.join(','.join(f"{ids.index(b['sourceColor'])}:{b['capacity']}" for b in lane)
                     for lane in source['queues'])
    meta = {'lanes': [{'planes': [{key: b.get(key, False if key == 'hidden' else 0)
                                  for key in ('hidden', 'frozen', 'link', 'pipe', 'order')}
                                 for b in lane]} for lane in source['queues']],
            'hammers': source.get('hammers', []),
            'hiddenPixels': [{'color': ids.index(int(c)), 'count': count}
                             for c, count in source.get('hiddenPixelCounts', {}).items()]}
    metadata = base64.b64encode(json.dumps(meta, separators=(',', ':')).encode()).decode()
    import struct
    points = base64.b64encode(struct.pack('<' + 'H' * len(scene['pixelPoints']), *scene['pixelPoints'])).decode()
    return (f"{level}|{scene['size']}|" + ','.join(map(str, ids)) + '|' +
            ','.join(scene['palette']) + '|' + scene['pixelsBase64'] + '|' + lanes + '|' + metadata + '|' + points)


def full_record(rows, level, source_ids):
    return reference_record(level)


def layout_plan_text():
    """Export preserved aircraft and wood dependencies from the baseline fixture."""
    path = Path(__file__).with_name('fixtures') / 'flow-pre-expanded-layout-plan.json'
    plans = json.loads(path.read_text())['levels']
    assert len(plans) == len(LARGE_FOREGROUND)
    assert {plan['level'] for plan in plans} == LARGE_FOREGROUND
    records = []
    for plan in sorted(plans, key=lambda value: value['level']):
        keys = ','.join(map(str, plan.get('woodKeyCodes', [])))
        limits = ','.join(f"{item['sourceColor']}:{item['points']}"
                          for item in plan.get('woodHpLimits', []))
        records.append(f"{plan['level']}|{plan['outline']}|{plan['mergeSourceColor']}|"
                       f"{plan['mergeCapacity']}|{keys}|{limits}")
    return '\n'.join(records) + '\n'
