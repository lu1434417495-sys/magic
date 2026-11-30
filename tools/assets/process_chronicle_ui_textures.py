"""Process generated world-map Chronicle UI source images into runtime textures.

Inputs are generated source images (any format Pillow reads). Outputs are PNG files in
assets/ui/world_map/ (media stays on disk only; see AGENTS.md artifact rules).

    python tools/assets/process_chronicle_ui_textures.py \
        --parchment <src> --compass <src> --corner <src> --grain <src> [--out assets/ui/world_map]

- parchment: resized to 1024x1024 RGB (map base under fog).
- grain:     resized to 1024x1024 RGB (panel surface, drawn at low alpha).
- compass:   black background keyed to alpha by luminance, trimmed, 512x512 RGBA.
- corner:    black background keyed to alpha by luminance, trimmed so the corner point sits at
             (0, 0), padded square, 256x256 RGBA (top-left orientation; runtime mirrors it).
"""

import argparse
from pathlib import Path

import numpy as np
from PIL import Image

KEY_LOW = 14.0
KEY_HIGH = 72.0


def key_black_to_alpha(image: Image.Image) -> Image.Image:
    rgb = np.asarray(image.convert("RGB"), dtype=np.float32)
    peak = rgb.max(axis=2)
    t = np.clip((peak - KEY_LOW) / (KEY_HIGH - KEY_LOW), 0.0, 1.0)
    alpha = t * t * (3.0 - 2.0 * t)
    # Source pixels are colour composited over black; recover straight colour where visible.
    straight = np.clip(rgb / np.maximum(alpha, 1e-3)[..., None], 0.0, 255.0)
    straight = np.where(alpha[..., None] > 0.02, straight, 0.0)
    out = np.dstack([straight, alpha * 255.0]).astype(np.uint8)
    return Image.fromarray(out, "RGBA")


def alpha_bbox(image: Image.Image, threshold: int = 8):
    alpha = np.asarray(image.getchannel("A"))
    ys, xs = np.nonzero(alpha > threshold)
    if len(xs) == 0:
        return (0, 0, image.width, image.height)
    return (int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1)


def process_square_rgb(src: Path, dst: Path, size: int) -> None:
    Image.open(src).convert("RGB").resize((size, size), Image.LANCZOS).save(dst, optimize=True)


def process_compass(src: Path, dst: Path, size: int) -> None:
    keyed = key_black_to_alpha(Image.open(src))
    left, top, right, bottom = alpha_bbox(keyed)
    side = max(right - left, bottom - top)
    cx = (left + right) // 2
    cy = (top + bottom) // 2
    pad = int(side * 0.02)
    half = side // 2 + pad
    canvas = Image.new("RGBA", (half * 2, half * 2), (0, 0, 0, 0))
    canvas.paste(keyed.crop((cx - half, cy - half, cx + half, cy + half)), (0, 0))
    canvas.resize((size, size), Image.LANCZOS).save(dst, optimize=True)


def process_corner(src: Path, dst: Path, size: int) -> None:
    keyed = key_black_to_alpha(Image.open(src))
    left, top, right, bottom = alpha_bbox(keyed)
    side = max(right - left, bottom - top)
    canvas = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    canvas.paste(keyed.crop((left, top, right, bottom)), (0, 0))
    canvas.resize((size, size), Image.LANCZOS).save(dst, optimize=True)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--parchment", type=Path, required=True)
    parser.add_argument("--compass", type=Path, required=True)
    parser.add_argument("--corner", type=Path, required=True)
    parser.add_argument("--grain", type=Path, required=True)
    parser.add_argument("--out", type=Path, default=Path("assets/ui/world_map"))
    args = parser.parse_args()

    args.out.mkdir(parents=True, exist_ok=True)
    process_square_rgb(args.parchment, args.out / "chronicle_parchment.png", 1024)
    process_square_rgb(args.grain, args.out / "chronicle_panel_grain.png", 1024)
    process_compass(args.compass, args.out / "chronicle_compass_rose.png", 512)
    process_corner(args.corner, args.out / "chronicle_corner_filigree.png", 256)
    for name in (
        "chronicle_parchment.png",
        "chronicle_panel_grain.png",
        "chronicle_compass_rose.png",
        "chronicle_corner_filigree.png",
    ):
        path = args.out / name
        with Image.open(path) as img:
            print(f"{path.as_posix()} {img.size[0]}x{img.size[1]} {img.mode}")


if __name__ == "__main__":
    main()
