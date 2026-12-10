"""Import canonical numeric fixtures from verified decoded Food Hunt0.66 levels.

The native input JSON is an investigation artifact, not a runtime dependency.
The fixtures preserve numerical budgets, aircraft and mechanic metadata only;
production artwork is generated separately in the game's space theme.
"""
import argparse
import base64
from collections import Counter
import hashlib
import json
from pathlib import Path

LEVELS = (80, 115, 140, 160, 180)


def import_level(data, palette, source_name):
    level = int(source_name)
    width, height = int(data['levelSize']['x']), int(data['levelSize']['y'])
    if width != height:
        raise ValueError('Selected full-frame fixture must be square')
    bricks = {b['id']: b for b in data['listBrickToolItemInfo']}
    assert len(bricks) == width * height and all(b.get('isActive') for b in bricks.values())
    colors = sorted({b['color'] for b in bricks.values()})
    mapping = {c: i for i, c in enumerate(colors)}
    pixels = bytes(mapping[bricks[(height-1-y)*width+x]['color']]
                   for y in range(height) for x in range(width))
    raw_lanes = sorted(data['boxBoardData']['boxQueueInfos'], key=lambda q: q['queueId'])
    queue_map = {}
    pipes = {}
    pipe_id = 0
    for lane in raw_lanes:
        for b in lane['boxes']:
            queue_map[(lane['queueId'], b['queueIndex'])] = b
        for pipe in lane.get('pipes', []):
            pipe_id += 1
            for order, b in enumerate(pipe['boxes']):
                key = (lane['queueId'], b['queueIndex'])
                assert key not in queue_map
                queue_map[key] = b
                pipes[key] = (pipe_id, order)
    links = {}
    for key, b in queue_map.items():
        if b.get('specialStatus', 0) & 8:
            target = (int(b['combineTarget']['x']), int(b['combineTarget']['y']))
            assert target in queue_map
            pair = tuple(sorted((key, target)))
            if pair not in links: links[pair] = len(links) + 1
    queues = []
    for lane in raw_lanes:
        aircraft = []
        for key, b in sorted(queue_map.items()):
            if key[0] != lane['queueId']: continue
            assert b.get('boxType', 0) == 0
            status = b.get('specialStatus', 0)
            target = (int(b['combineTarget']['x']), int(b['combineTarget']['y'])) if status & 8 else None
            aircraft.append({'sourceColor': b['color'], 'capacity': b['ballContain'],
                             'hidden': bool(status & 1), 'frozen': b.get('frozenCount', 0) if status & 2 else 0,
                             'link': links[tuple(sorted((key, target)))] if target is not None else 0,
                             'pipe': pipes.get(key, (0, 0))[0], 'order': pipes.get(key, (0, 0))[1],
                             'sourceRow': key[1]})
        queues.append(aircraft)
    hammers = [{'lane': lane['queueId'], 'row': h['queueIndex']}
               for lane in raw_lanes for h in lane.get('hammers', [])]
    counts = Counter(b['color'] for b in bricks.values())
    supply = Counter()
    for lane in queues:
        for b in lane: supply[b['sourceColor']] += b['capacity']
    assert supply == counts
    return {'level': level, 'size': width, 'sourceColors': colors,
            'palette': [palette[c] for c in colors], 'pixelsBase64': base64.b64encode(pixels).decode(),
            'queues': queues, 'hammers': hammers,
            'hiddenPixelCounts': dict(Counter(b['color'] for b in bricks.values() if b.get('isHidden'))),
            'provenance': {'xapk': 'Food+Hunt_+Pixel+Puzzle_0.66_APKPure.xapk',
                           'xapkSha256': '09a06398a7aca973abf88234588ed02d5a09dcc2d0c8ba44f8de43992a524b25',
                           'dataSha256': '66e89275cf21c1f5d27f6558c0cd23f1daa53be54611b6f8cce48f12fdd07178',
                           'textAsset': source_name, 'sourcePixelOrientation': 'APK id=x+z*width; flipped z into top-down screen rows',
                           'nativeSourcePixelColorSha256': hashlib.sha256(bytes(bricks[i]['color'] for i in range(width*height))).hexdigest()}}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--decoded', required=True, type=Path)
    args = parser.parse_args()
    palette = {r['id']: r['hex'] for r in json.loads((args.decoded/'palette.json').read_text())}
    out = Path(__file__).with_name('fixtures')
    for level in LEVELS:
        data = json.loads((args.decoded/f'level{level}.json').read_text())
        result = import_level(data, palette, str(level))
        (out/f'foodhunt066-level{level}.json').write_text(json.dumps(result, indent=2)+'\n')
        print(level, result['size'], [len(l) for l in result['queues']], 'hammers', len(result['hammers']))


if __name__ == '__main__': main()
