#!/usr/bin/env python3
"""Check actual brick textures, cache updates and mobile-scale sampling in an isolated Unity project."""
import argparse
import hashlib
import json
import pathlib
import runpy
import shutil
import subprocess
import tempfile


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--project',type=pathlib.Path)
    parser.add_argument('--unity',default='/Applications/Unity/Hub/Editor/6000.3.10f1/Unity.app/Contents/MacOS/Unity')
    parser.add_argument('--legacy-map-art',type=pathlib.Path,help='Export a saved pre-fix renderer as a comparison control')
    parser.add_argument('--prepare-only',action='store_true')
    args=parser.parse_args();source=pathlib.Path(__file__).resolve().parents[1]
    project=args.project or pathlib.Path(tempfile.mkdtemp(prefix='pantry-bricks-',dir='/private/tmp'))
    if project.resolve()==source:parser.error('Use an isolated project')
    for folder in ('Assets/Editor','Assets/Resources/PantryMechanicArt','Packages','ProjectSettings'):(project/folder).mkdir(parents=True,exist_ok=True)
    copied={}
    for script in (source/'Assets').glob('Pantry*.cs'):
        if script.name=='PantryAds.cs':continue
        chosen=args.legacy_map_art if script.name=='PantryMapArt.cs' and args.legacy_map_art else script
        shutil.copy2(chosen,project/'Assets'/script.name);copied[script.name]=hashlib.sha256(chosen.read_bytes()).hexdigest()
    stub=runpy.run_path(str(source/'Tools/test-expanded-art.py'))['ADS_STUB']
    (project/'Assets/PantryAds.cs').write_text(stub)
    shutil.copy2(source/'Assets/Editor/PantryBrickRenderingChecks.cs',project/'Assets/Editor/PantryBrickRenderingChecks.cs')
    for name in ('7.png','7.png.meta','33.1.png','33.1.png.meta'):
        shutil.copy2(source/'Assets/Resources/PantryMechanicArt'/name,project/'Assets/Resources/PantryMechanicArt'/name)
    for resource in (source/'Assets/Resources').glob('*.txt'):
        if not resource.name.startswith('._'):shutil.copy2(resource,project/'Assets/Resources'/resource.name)
    shutil.copy2(source/'ProjectSettings/ProjectVersion.txt',project/'ProjectSettings/ProjectVersion.txt')
    (project/'Packages/manifest.json').write_text(json.dumps({'dependencies':{'com.unity.modules.imgui':'1.0.0','com.unity.modules.audio':'1.0.0','com.unity.modules.jsonserialize':'1.0.0','com.unity.services.leaderboards':'2.4.0','com.unity.purchasing':'5.6.2','com.unity.nuget.newtonsoft-json':'3.2.2'}},indent=2)+'\n')
    marker=project/'legacy-export'
    if args.legacy_map_art:marker.touch()
    elif marker.exists():marker.unlink()
    (project/'brick-source-hashes.json').write_text(json.dumps(copied,indent=2)+'\n')
    print('Isolated brick rendering project:',project,flush=True)
    if args.prepare_only:return
    log=project/'brick-rendering.log'
    result=subprocess.run([args.unity,'-batchmode','-nographics','-projectPath',str(project),'-executeMethod','PantryBrickRenderingChecks.Run','-logFile',str(log)],check=False)
    for line in log.read_text(errors='replace').splitlines():
        if 'BRICK_RENDER_CHECK' in line or 'error CS' in line:print(line)
    if result.returncode:raise SystemExit(result.returncode)
    subprocess.run(['python3',str(source/'Tools/check-brick-sampling.py'),str(project)],check=True)


if __name__=='__main__':main()
