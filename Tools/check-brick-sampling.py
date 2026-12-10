#!/usr/bin/env python3
"""Measure real exported brick texels under Unity-style CPU texture sampling.

The measurements use exact pixel-center nearest/bilinear sampling. Preview PNGs
are diagnostic affine resamples, not screenshots of the complete game UI.
"""
import argparse
import json
import math
import pathlib
import statistics
import struct
import sys


def luma(r,g,b):return .2126*r+.7152*g+.0722*b


def sample(data,w,h,x,y,point=False):
    if point:
        ix=max(0,min(w-1,math.floor(x+.5)));iy=max(0,min(h-1,math.floor(y+.5)));i=(iy*w+ix)*4
        return luma(*data[i:i+3]),data[i+3]
    x=max(0,min(w-1,x));y=max(0,min(h-1,y));ix=int(x);iy=int(y);fx=x-ix;fy=y-iy
    total=alpha=0.
    for xx,yy,weight in ((ix,iy,(1-fx)*(1-fy)),(min(ix+1,w-1),iy,fx*(1-fy)),(ix,min(iy+1,h-1),(1-fx)*fy),(min(ix+1,w-1),min(iy+1,h-1),fx*fy)):
        i=(yy*w+xx)*4;total+=luma(*data[i:i+3])*weight;alpha+=data[i+3]*weight
    return total,alpha


def snap(center):return math.floor(center)+.5


def analyze(project):
    report=json.loads((project/'brick-rendering.json').read_text());rows=[];failures=[]
    for entry in report['textures']:
        if not entry['name'].startswith('ordinary-'):continue
        data=(project/'brick-textures'/(entry['file']+'.rgba')).read_bytes();w,h=entry['width'],entry['height'];n=entry['size'];pitch=entry['pitch'];view=entry['view'];scale=entry['screenWidth']/400
        face=entry['face'];ideal=luma(face['r'],face['g'],face['b']);point=report['legacy']
        for phase in (0,.25,.5,.75):
            for axis in ('x','y'):
                origin=(48 if axis=='x' else 73)*scale+phase;start=view[axis]
                def at(position):
                    grid=start+(position-origin)/pitch
                    tx=grid*16-.5 if axis=='x' else (n//2+.5)*16-.5
                    ty=(n-grid)*16+5-.5 if axis=='y' else (n-(n//2+.5))*16+5-.5
                    return sample(data,w,h,tx,ty,point)
                interiors=[at(snap(origin+(k+.5-start)*pitch))[0] for k in range(n)]
                boundaries=[];gaps=[];alphas=[]
                for k in range(1,n):
                    value,alpha=at(snap(origin+(k-start)*pitch));boundaries.append(1-value/ideal);gaps.append(((interiors[k-1]+interiors[k])/2-value)/ideal);alphas.append(alpha)
                row={'name':entry['name'],'phase':phase,'axis':axis,'minSeamContrast':min(boundaries),'meanSeamContrast':statistics.mean(boundaries),'maxSeamContrast':max(boundaries),'minSeamVsInterior':min(gaps),'minInteriorBrightness':min(interiors)/ideal,'missingSeams':sum(v<.01 for v in boundaries),'boundaries':len(boundaries),'minAlpha':min(alphas)}
                rows.append(row)
                if not point:
                    if row['minSeamContrast']<.025 or row['minSeamVsInterior']<.02:failures.append(row)
                    if row['maxSeamContrast']>.13 or row['minInteriorBrightness']<.95 or row['minAlpha']<254.99:failures.append(row)
    result={'legacy':report['legacy'],'cases':len(rows),'boundaries':sum(r['boundaries'] for r in rows),'minSeamContrast':min(r['minSeamContrast'] for r in rows),'minSeamVsInterior':min(r['minSeamVsInterior'] for r in rows),'minInteriorBrightness':min(r['minInteriorBrightness'] for r in rows),'missingSeams':sum(r['missingSeams'] for r in rows),'rows':rows,'failures':failures}
    (project/'brick-sampling.json').write_text(json.dumps(result,indent=2)+'\n')
    print('BRICK_SAMPLING_'+('BASELINE' if report['legacy'] else 'PASS' if not failures else 'FAIL'),json.dumps({k:v for k,v in result.items() if k not in ('rows','failures')}))
    return result


def previews(project,report):
    try:from PIL import Image,ImageDraw
    except ImportError:
        sys.path.insert(0,'/private/tmp/foodhunt066-unlocks/python')
        try:from PIL import Image,ImageDraw
        except ImportError:
            print('Pillow unavailable; actual source PNGs and sampling report still exported.');return
    output=project/'brick-previews';output.mkdir(exist_ok=True)
    selected=[e for e in report['textures'] if e['name'] in ('ordinary-64-360','ordinary-120-360','ordinary-120-1080','owner-Big','owner-FortressCore','actual55-360','actual55-1080')]
    cards=[]
    for entry in selected:
        for phase in ((0,.5) if entry['name'].startswith('ordinary-') else (0,)):
            native=Image.open(project/'brick-textures'/(entry['file']+'.png')).convert('RGBA');pitch=entry['pitch'];view=entry['view'];size=math.ceil(304*entry['screenWidth']/400)
            # Pillow samples at output pixel centers; the affine is in source-edge coordinates.
            a=16/pitch
            mapped=native.transform((size,size),Image.Transform.AFFINE,(a,0,view['x']*16-a*phase,0,a,view['y']*16-a*phase),resample=Image.Resampling.NEAREST if report['legacy'] else Image.Resampling.BILINEAR)
            if entry['overlay']:
                overlay=Image.open(project/'brick-textures'/(entry['overlay']+'.png')).convert('RGBA');x=(entry['owner']%entry['size']-view['x'])*pitch;y=(entry['owner']//entry['size']-view['y'])*pitch
                ow=entry['ownerWidth']*pitch;oh=entry['ownerHeight']*pitch
                mapped.alpha_composite(overlay.resize((round(ow),round(oh)),Image.Resampling.BILINEAR),(round(x),round(y)))
            card=Image.new('RGBA',(size+16,size+38),(239,233,221,255));card.alpha_composite(mapped,(8,28));draw=ImageDraw.Draw(card);draw.text((8,7),entry['name']+' phase'+str(phase),fill=(35,40,50,255));card.convert('RGB').save(output/(entry['name']+'-phase'+str(phase)+'.png'))
            if size<400:cards.append(card)
    if cards:
        cell=max(c.width for c in cards);height=max(c.height for c in cards);sheet=Image.new('RGB',(cell*3,height*math.ceil(len(cards)/3)),(224,224,224))
        for i,card in enumerate(cards):sheet.paste(card,(i%3*cell,i//3*height))
        sheet.save(output/'contact-sheet.png')
    print('Diagnostic phone-scale preview PNGs:',output)


def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('project',type=pathlib.Path);args=parser.parse_args()
    result=analyze(args.project);previews(args.project,json.loads((args.project/'brick-rendering.json').read_text()))
    if result['failures']:raise SystemExit(1)


if __name__=='__main__':main()
