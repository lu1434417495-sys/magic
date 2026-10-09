"""Measure generated eight-phase atlases without changing their pixels; author sole metadata."""
import argparse
import json
import math
import random
import struct
import wave
from pathlib import Path
from PIL import Image
from build_player_attack_frames import components, bounds, ROOT

KINDS = ('warrior', 'berserker', 'knight', 'shield_warrior', 'spear_warrior', 'assassin', 'greatsword_warrior')


def author(kind):
    directory = ROOT / 'assets/main/battle/units/player' / (kind + '_whirl')
    with Image.open(directory / 'spin.png') as im:
        assert im.mode == 'RGBA' and im.getchannel('A').getextrema() == (0, 255)
        width, height = im.size
        mask = bytes(1 if a >= 128 else 0 for a in im.getchannel('A').tobytes())
    figures = components(mask, width, height)[:8]
    assert len(figures) == 8 and min(map(len, figures)) > 5000, (kind, 'eight separate figures required')
    frames = {}
    for figure in figures:
        x0, y0, x1, y1 = bounds(figure, width)
        cx = sum(p % width for p in figure) / len(figure)
        cy = sum(p // width for p in figure) / len(figure)
        index = min(1, int(cy * 2 / height)) * 4 + min(3, int(cx * 4 / width))
        assert index not in frames, (kind, index, 'overlap')
        fh = y1 - y0
        boots = []
        for percent in range(26, 5, -2):
            cut = y1 - round(fh * percent / 100)
            lower = bytearray(width * (y1 - cut))
            for p in figure:
                if p // width >= cut: lower[p - cut * width] = 1
            boots = [c for c in components(lower, width, y1 - cut)
                     if max(7, fh * .025) <= bounds(c, width)[2] - bounds(c, width)[0] <= fh * .36]
            if len(boots) >= 2: break
        assert boots, (kind, index, 'sole missing')
        feet = []
        for boot in boots[:2]:
            row = bounds(boot, width)[3] - 3
            xs = sorted(p % width for p in boot if p // width == row)
            assert xs
            feet.append([xs[len(xs)//2], row+cut])
        if len(feet) == 1: feet.append(list(feet[0]))
        feet.sort()
        x0, y0, x1, y1 = max(0,x0-2),max(0,y0-2),min(width,x1+2),min(height,y1+2)
        frame = {'region':[x0,y0,x1-x0,y1-y0], 'left':[feet[0][0]-x0,feet[0][1]-y0],
                 'right':[feet[1][0]-x0,feet[1][1]-y0]}
        frames[index] = frame
        region = ', '.join(map(str,frame['region']))
        left = ', '.join(map(str,frame['left'])); right = ', '.join(map(str,frame['right']))
        (directory / f'spin_{index:02}.tres').write_text(f'''[gd_resource type="AtlasTexture" script_class="BattleUnitSpriteTexture" load_steps=3 format=3]

[ext_resource type="Texture2D" path="res://assets/main/battle/units/player/{kind}_whirl/spin.png" id="1"]
[ext_resource type="Script" path="res://scripts/ui/BattleUnitSpriteTexture.cs" id="2"]

[resource]
script = ExtResource("2")
atlas = ExtResource("1")
region = Rect2({region})
filter_clip = true
LeftFootContact = Vector2({left})
RightFootContact = Vector2({right})
''', encoding='utf-8')
    assert sorted(frames) == list(range(8))
    (directory/'atlas_metadata.json').write_text(json.dumps({'size':[width,height], 'frames':frames},indent=2)+'\n')
    # Only import settings, no generated cache paths or UID authoring.
    if not (directory/'spin.png.import').exists():
        (directory/'spin.png.import').write_text('''[remap]
importer="texture"
type="CompressedTexture2D"

[deps]

[params]
compress/mode=0
mipmaps/generate=true
process/fix_alpha_border=true
''')
    print(kind, '8 phases', width, height, 'alpha 0..255')


def audio():
    directory = ROOT/'assets/main/battle/effects/whirlwind'
    directory.mkdir(parents=True, exist_ok=True)
    for name, duration in [('prepare',.14),('sweep',1.6),('impact',.15),('shield',.17),('recover',.20),('blocked',.16)]:
        rng=random.Random(719+len(name)); rate=44100; samples=[]; low=0
        for i in range(round(rate*duration)):
            t=i/rate; u=t/duration; n=rng.uniform(-1,1); low=.90*low+.10*n
            env=min(1,t/.012)*min(1,(duration-t)/.04)
            if name=='sweep': sample=(n-low)*.16*(.5+.5*math.sin(2*math.pi*t/.18)**2)*env
            elif name=='impact': sample=(low*.5+math.sin(2*math.pi*(100*t-35*t*t))*.20)*math.exp(-24*t)*env
            elif name=='shield': sample=(math.sin(2*math.pi*850*t)+.4*math.sin(2*math.pi*1237*t))*.10*math.exp(-20*t)*env
            else: sample=(low*.6+math.sin(2*math.pi*130*t)*.08)*env*(1-u)
            samples.append(struct.pack('<h',int(max(-1,min(1,sample))*32767)))
        with wave.open(str(directory/(name+'.wav')),'wb') as output:
            output.setnchannels(1);output.setsampwidth(2);output.setframerate(rate);output.writeframes(b''.join(samples))
    print('6 original synthesized sounds')


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__); parser.add_argument('--kind',choices=KINDS,action='append');parser.add_argument('--audio',action='store_true');args=parser.parse_args()
    for kind in args.kind or KINDS: author(kind)
    if args.audio: audio()
