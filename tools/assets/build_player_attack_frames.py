"""Author atlas regions and sole anchors from generated player RGBA sheets.

The PNGs are never edited. This tool only measures their alpha and writes Godot
AtlasTexture metadata / catalog entries. Source artwork and prompts are documented
beside the resulting assets. Requires Pillow; no runtime dependency.
"""
from collections import deque
from pathlib import Path
import argparse
import json
import re

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
PLAYER_DIRECTORY = ROOT / 'assets/main/battle/units/player'
KINDS = ('warrior', 'mage', 'archer', 'spear_warrior', 'shield_warrior',
         'warlock', 'assassin', 'berserker', 'knight', 'greatsword_warrior')
DIRECTIONS = ('front_right', 'front_left', 'back_left', 'back_right')
# Spell focus colours. A cast point is the focus centroid in every pose, so a
# projectile can gather at the staff crystal and leave from the thrust pose.
CAST_TIPS = {
    'mage': lambda r, g, b: b >= 170 and b - r >= 60 and b >= g,
}

# Blade segments measured in atlas pixels. Pose 3/5 follows the curated frame
# substitutions below; pose 8 reuses the exact guard region.
WARRIOR_BLADES = {
    'front_right': [(200, 258, 292, 348), (558, 106, 609, 31), (957, 66, 1048, 13),
                    (260, 622, 379, 719), (674, 613, 796, 688), (1120, 665, 1224, 730),
                    (208, 1031, 323, 1103), (559, 909, 611, 828)],
    'front_left': [(185, 270, 107, 379), (556, 121, 615, 34), (952, 75, 1062, 24),
                   (520, 600, 394, 630), (520, 600, 394, 630), (165, 1048, 264, 1130),
                   (165, 1048, 264, 1130), (570, 909, 635, 832)],
    'back_right': [(340, 274, 395, 345), (692, 108, 637, 35), (1094, 85, 978, 26),
                   (755, 510, 843, 466), (755, 510, 843, 466), (1127, 595, 1227, 549),
                   (351, 1032, 429, 1090), (695, 907, 652, 828)],
    'back_left': [(152, 191, 88, 147), (670, 97, 590, 40), (1114, 79, 1031, 20),
                  (169, 503, 97, 442), (591, 502, 517, 443), (971, 646, 898, 711),
                  (138, 1065, 118, 1079), (679, 901, 612, 846)],
}


def add_blade_points(kind, direction, frames):
    if kind != 'warrior':
        return
    points = WARRIOR_BLADES[direction]
    for index, frame in enumerate(frames):
        bx, by, tx, ty = points[index if index < 8 else 0]
        x0, y0, _, _ = frame['region']
        frame['blade_base_point'] = [bx - x0, by - y0]
        frame['blade_tip_point'] = [tx - x0, ty - y0]


def components(mask, width, height):
    remaining = bytearray(mask)
    result = []
    for start, active in enumerate(remaining):
        if not active:
            continue
        queue = deque([start])
        remaining[start] = 0
        pixels = []
        while queue:
            at = queue.pop()
            pixels.append(at)
            x, y = at % width, at // width
            for candidate in ((at - 1 if x else -1),
                              (at + 1 if x + 1 < width else -1),
                              (at - width if y else -1),
                              (at + width if y + 1 < height else -1)):
                if candidate >= 0 and remaining[candidate]:
                    remaining[candidate] = 0
                    queue.append(candidate)
        if len(pixels) > 100:
            result.append(pixels)
    return sorted(result, key=len, reverse=True)


def bounds(pixels, width):
    xs, ys = [p % width for p in pixels], [p // width for p in pixels]
    return min(xs), min(ys), max(xs) + 1, max(ys) + 1


def measure(path):
    with Image.open(path) as image:
        assert image.mode == 'RGBA', path
        width, height = image.size
        alpha = image.getchannel('A')
        assert alpha.getextrema() == (0, 255), path
        mask = bytes(1 if value >= 128 else 0 for value in alpha.tobytes())
    figures = components(mask, width, height)[:9]
    assert len(figures) == 9 and min(map(len, figures)) > 10000, path
    frames = {}
    for figure in figures:
        x0, y0, x1, y1 = bounds(figure, width)
        # The body centroid assigns a figure even when its blade passes a grid line.
        cx = sum(p % width for p in figure) / len(figure)
        cy = sum(p // width for p in figure) / len(figure)
        index = min(2, int(cy * 3 / height)) * 3 + min(2, int(cx * 3 / width))
        assert index not in frames, (path, index)
        # A robe hem may join the two legs, while a staff tip can form a third
        # component. Lower the sampling band until two boot-width soles separate.
        figure_height = y1 - y0
        feet = []
        for percent in range(22, 5, -2):
            cut = y1 - round(figure_height * percent / 100)
            lower = bytearray(width * (y1 - cut))
            for point in figure:
                if point // width >= cut:
                    lower[point - cut * width] = 1
            candidates = components(lower, width, y1 - cut)
            boots = []
            for candidate in candidates:
                bx0, by0, bx1, by1 = bounds(candidate, width)
                boot_width = bx1 - bx0
                # A separated tabard hem is opaque and boot-sized, but ends well
                # above the soles. Do not let it displace a wider planted boot.
                near_ground = y1 - (by1 + cut) <= figure_height * 0.14
                if near_ground and max(8, figure_height * 0.025) <= boot_width <= figure_height * 0.25 and by1 - by0 >= 5:
                    boots.append(candidate)
            if len(boots) >= 2:
                feet = boots[:2]
                break
        assert len(feet) == 2, (path, index, 'two distinct soles required')
        anchors = []
        for foot in feet:
            _, _, _, foot_y1 = bounds(foot, width)
            row = foot_y1 - 4
            xs = sorted(p % width for p in foot if p // width == row)
            assert xs, (path, index)
            anchors.append((xs[len(xs) // 2], row + cut))
        anchors.sort()
        # Keep a two-pixel alpha fringe; tight per-figure regions preserve long blades.
        x0, y0, x1, y1 = max(0, x0 - 2), max(0, y0 - 2), min(width, x1 + 2), min(height, y1 + 2)
        frames[index] = {'region': [x0, y0, x1 - x0, y1 - y0],
                         'left_foot': [anchors[0][0] - x0, anchors[0][1] - y0],
                         'right_foot': [anchors[1][0] - x0, anchors[1][1] - y0]}
    assert sorted(frames) == list(range(9)), path
    # Return-to-guard is the exact same drawing, avoiding a generated idle seam.
    frames[8] = dict(frames[0])
    return [frames[i] for i in range(9)]


def measure_cast_points(kind, path, frames):
    tip = CAST_TIPS.get(kind)
    if tip is None:
        return
    with Image.open(path) as image:
        pixels = image.convert('RGBA').load()
    for frame in frames:
        x0, y0, width, height = frame['region']
        points = [(x, y) for y in range(height) for x in range(width)
                  if pixels[x0 + x, y0 + y][3] >= 128 and tip(*pixels[x0 + x, y0 + y][:3])]
        assert len(points) >= 20, (path, frame['region'], 'spell focus not found')
        frame['cast_point'] = [round(sum(p[0] for p in points) / len(points)),
                               round(sum(p[1] for p in points) / len(points))]


def texture_text(kind, direction, frame):
    region = ', '.join(map(str, frame['region']))
    left = ', '.join(map(str, frame['left_foot']))
    right = ', '.join(map(str, frame['right_foot']))
    cast = f"CastPoint = Vector2({', '.join(map(str, frame['cast_point']))})\n" if 'cast_point' in frame else ''
    projectile = f"ProjectilePoint = Vector2({', '.join(map(str, frame['projectile_point']))})\n" if 'projectile_point' in frame else ''
    blade = ''.join(f"{field} = Vector2({', '.join(map(str, frame[key]))})\n"
                    for key, field in (('blade_base_point', 'BladeBasePoint'), ('blade_tip_point', 'BladeTipPoint')) if key in frame)
    return f'''[gd_resource type="AtlasTexture" script_class="BattleUnitSpriteTexture" load_steps=3 format=3]

[ext_resource type="Texture2D" path="res://assets/main/battle/units/player/{kind}_attack/{direction}.png" id="1_atlas"]
[ext_resource type="Script" path="res://scripts/ui/BattleUnitSpriteTexture.cs" id="2_sprite"]

[resource]
script = ExtResource("2_sprite")
atlas = ExtResource("1_atlas")
region = Rect2({region})
filter_clip = true
LeftFootContact = Vector2({left})
RightFootContact = Vector2({right})
{cast}{projectile}{blade}'''


def author(kind):
    directory = PLAYER_DIRECTORY / f'{kind}_attack'
    measured = {direction: measure(directory / f'{direction}.png') for direction in DIRECTIONS}
    # Curate the generated timing poses: these two painted swing drawings point
    # below/away from their target. Hold the outward contact drawing across that
    # short interval instead of inserting a false downstroke before the hit.
    if kind == 'warrior':
        for direction in ('front_left', 'back_right'):
            measured[direction][3] = dict(measured[direction][4])
        measured['front_left'][5] = dict(measured['front_left'][6])
    for direction, frames in measured.items():
        measure_cast_points(kind, directory / f'{direction}.png', frames)
        add_blade_points(kind, direction, frames)
        if kind == 'archer':
            # Hand-measured bow grips in the release drawing, in atlas pixels.
            point = {'front_right': (760, 576), 'front_left': (540, 570),
                     'back_left': (523, 520), 'back_right': (763, 510)}[direction]
            region = frames[4]['region']
            frames[4]['projectile_point'] = [point[0] - region[0], point[1] - region[1]]
    catalog_path = ROOT / 'data/configs/engine_assets/engine_asset_catalog.tres'
    catalog = catalog_path.read_text(encoding='utf-8')
    external, entries, ids = [], [], []
    for direction, frames in measured.items():
        for index, frame in enumerate(frames):
            stem = f'{direction}_{index:02}'
            path = directory / f'{stem}.tres'
            path.write_text(texture_text(kind, direction, frame), encoding='utf-8')
            key = f'attack_{kind}_{stem}'
            entry = f'TextureEntry_{key}'
            if f'id="{key}"' not in catalog:
                external.append(f'[ext_resource type="Texture2D" path="res://assets/main/battle/units/player/{kind}_attack/{stem}.tres" id="{key}"]')
                entries.append(f'''[sub_resource type="Resource" id="{entry}"]
script = ExtResource("2_texture")
asset_id = &"battle.unit.player.{kind}.attack.{direction}.{index:02}"
texture = ExtResource("{key}")
''')
                ids.append(f'SubResource("{entry}")')
        # Existing facing IDs retain their identity, now using the matching guard.
        (PLAYER_DIRECTORY / f'basic_{kind}_{direction}.tres').write_text(
            texture_text(kind, direction, frames[0]), encoding='utf-8')
    # Newly added appearances need public standing entries as well as attack poses.
    for suffix in ('',) + tuple('.' + d for d in DIRECTIONS):
        asset_id = f'battle.unit.player.{kind}{suffix}'
        if f'asset_id = &"{asset_id}"' in catalog:
            continue
        direction = suffix[1:] if suffix else 'front_right'
        key = f'standing_{kind}_{direction}' + ('_base' if not suffix else '')
        entry = f'TextureEntry_{key}'
        external.append(f'[ext_resource type="Texture2D" path="res://assets/main/battle/units/player/basic_{kind}_{direction}.tres" id="{key}"]')
        entries.append(f'''[sub_resource type="Resource" id="{entry}"]
script = ExtResource("2_texture")
asset_id = &"{asset_id}"
texture = ExtResource("{key}")
''')
        ids.append(f'SubResource("{entry}")')
    if external:
        at = catalog.index('[sub_resource ')
        catalog = catalog[:at] + '\n'.join(external) + '\n\n' + catalog[at:]
        at = catalog.index('[resource]')
        catalog = catalog[:at] + '\n'.join(entries) + '\n' + catalog[at:]
        lines = catalog.splitlines()
        for i, line in enumerate(lines):
            if line.startswith('texture_assets = '):
                assert line.endswith('])')
                lines[i] = line[:-2] + ', ' + ', '.join(ids) + '])'
        catalog = '\n'.join(lines) + '\n'
        steps = catalog.count('[ext_resource ') + catalog.count('[sub_resource ') + 1
        catalog = re.sub(r'load_steps=\d+', f'load_steps={steps}', catalog, count=1)
        catalog_path.write_text(catalog, encoding='utf-8')
    (directory / 'atlas_metadata.json').write_text(json.dumps(measured, indent=2) + '\n', encoding='utf-8')
    print(f'{kind}: authored 36 attack resources, 4 matching guards, atlas metadata and catalog entries.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--kind', choices=KINDS, action='append')
    args = parser.parse_args()
    for kind in args.kind or KINDS:
        author(kind)


if __name__ == '__main__':
    main()
