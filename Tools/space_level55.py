"""Regenerate the large, clear mission55 planet with its exact APK shot budgets."""
import json
from pathlib import Path
from large_space_campaign import build_large_art


def build(source):
    return build_large_art(source)


if __name__ == '__main__':
    fixtures = Path(__file__).with_name('fixtures')
    source = json.loads((fixtures/'foodhunt066-level55.json').read_text())
    scene = build(source)
    (fixtures/'space-level55.json').write_text(json.dumps(scene, indent=2)+'\n')
    print(json.dumps({'visibleCells': scene['foregroundCells'], 'totalHP': sum(scene['pixelPoints'])}))
