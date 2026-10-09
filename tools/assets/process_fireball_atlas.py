"""Rebuild the production fireball atlas from an ImageGen source atlas.

The source path is explicit because raw generations are temporary production
inputs and do not belong under the runtime asset tree. This deterministic pass
only removes generation artefacts; it never redraws flames or resamples a frame:

1. near-transparent pure-red noise is cleared, so straight-alpha mipmaps do not
   bleed a red haze around small projectiles;
2. the saturated crimson rim is pulled towards deep orange and slightly thinned;
3. every frame is moved by whole pixels so its alpha centroid sits on the centre
   of a uniform 320 x 320 cell, removing frame-to-frame hopping.

Run from the repository root:
python tools/assets/process_fireball_atlas.py --input <raw-atlas.png>
"""
import argparse
from pathlib import Path

import numpy as np
from PIL import Image

REPOSITORY_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_OUTPUT = REPOSITORY_ROOT / "assets" / "main" / "battle" / "effects" / "fireball" / "fire_atlas.png"
COLUMNS, ROWS, CELL = 4, 5, 320
# Colour written under fully transparent pixels; import fix_alpha_border refines it.
TRANSPARENT_RGB = (196, 86, 26)


def clean(frame):
    rgba = frame.astype(np.float32)
    r, g, a = rgba[..., 0], rgba[..., 1], rgba[..., 3]
    ratio = g / np.maximum(r, 1)
    # Generation left pure-red dust at alpha 1-11 across the gutters.
    a[(a < 12) & (ratio < 0.45)] = 0
    a[a < 3] = 0
    redness = np.clip((0.34 - ratio) / 0.34, 0, 1) * (r > 60) * (a > 0)
    rgba[..., 1] = g + (0.34 * r - g) * 0.45 * redness
    rgba[..., 3] = a * (1 - 0.28 * redness)
    rgba[rgba[..., 3] < 3, 3] = 0
    return rgba


def recentre(rgba):
    alpha = rgba[..., 3]
    ys, xs = np.mgrid[0:alpha.shape[0], 0:alpha.shape[1]]
    weight = alpha.sum()
    cx, cy = (xs * alpha).sum() / weight, (ys * alpha).sum() / weight
    out = np.zeros((CELL, CELL, 4), np.float32)
    out[..., :3] = TRANSPARENT_RGB
    dx, dy = round(CELL / 2 - cx), round(CELL / 2 - cy)
    h, w = alpha.shape
    x0, y0 = max(0, dx), max(0, dy)
    x1, y1 = min(CELL, w + dx), min(CELL, h + dy)
    visible = rgba[y0 - dy:y1 - dy, x0 - dx:x1 - dx]
    lost = weight - visible[..., 3].sum()
    assert lost < weight * 0.001, "a recentred frame would lose visible pixels"
    out[y0:y1, x0:x1] = visible
    out[out[..., 3] == 0, :3] = TRANSPARENT_RGB
    return out, (cx - w / 2, cy - h / 2)


def process(source_path, output_path):
    source = np.array(Image.open(source_path).convert("RGBA"))
    height, width = source.shape[:2]
    xs = [round(width * c / COLUMNS) for c in range(COLUMNS + 1)]
    ys = [round(height * r / ROWS) for r in range(ROWS + 1)]
    atlas = np.zeros((ROWS * CELL, COLUMNS * CELL, 4), np.float32)
    for index in range(COLUMNS * ROWS):
        column, row = index % COLUMNS, index // COLUMNS
        frame = source[ys[row]:ys[row + 1], xs[column]:xs[column + 1]]
        cell, drift = recentre(clean(frame))
        atlas[row * CELL:(row + 1) * CELL, column * CELL:(column + 1) * CELL] = cell
        print(f"frame {index:2d}: centroid drift ({drift[0]:+5.1f}, {drift[1]:+5.1f}) px")
    output_path.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(np.clip(np.rint(atlas), 0, 255).astype(np.uint8), "RGBA").save(output_path, optimize=True)
    print(f"wrote {output_path}: {COLUMNS * CELL} x {ROWS * CELL}")


def main():
    parser = argparse.ArgumentParser(description="Clean and recenter a raw fireball atlas.")
    parser.add_argument("--input", type=Path, required=True,
                        help="Raw source atlas supplied explicitly from external production storage.")
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT,
                        help="Output PNG (default: production fireball atlas).")
    options = parser.parse_args()
    process(options.input, options.output)


if __name__ == "__main__":
    main()
