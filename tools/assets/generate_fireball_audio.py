"""Author original fireball PCM sounds, without recorded or third-party samples.

The image atlas is an unchanged ImageGen output. This script only writes WAV files.
"""
import argparse
import math
from pathlib import Path
import random
import struct
import wave

RATE = 44100
REPOSITORY_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_OUTPUT_DIR = REPOSITORY_ROOT / "assets" / "main" / "battle" / "effects" / "fireball"


def synthesize(name, duration, seed, output_dir):
    rng = random.Random(seed)
    samples = []
    low = 0.0
    mid = 0.0
    for index in range(round(duration * RATE)):
        t = index / RATE
        p = t / duration
        white = rng.uniform(-1.0, 1.0)
        low += 0.018 * (white - low)
        mid += 0.21 * (white - mid)
        grain = white - mid
        if name == "charge":
            envelope = math.sin(math.pi * p) ** 0.8 * (0.2 + 0.8 * p)
            value = (mid * 0.72 + grain * 0.08
                     + math.sin(2 * math.pi * (120 * t + 560 * t * t)) * 0.13) * envelope
        elif name == "flight":
            envelope = math.sin(math.pi * p) ** 0.65 * (1 - p * 0.38)
            value = (mid * 0.88 + low * 1.9 + grain * 0.035
                     + math.sin(2 * math.pi * (340 * t - 95 * t * t / duration)) * 0.07) * envelope
        elif name == "burst":
            thump = math.sin(2 * math.pi * (84 * t - 29 * t * t / duration)) * math.exp(-t * 14)
            flame = (mid * 0.64 + low * 2.2) * math.exp(-t * 7)
            snap = grain * 0.34 * math.exp(-t * 100)
            value = (thump * 0.45 + flame + snap) * (1 - p) ** 0.65
        else:
            value = (mid * 0.75 + grain * 0.12 + low * 0.8) * (1 - p) ** 1.8
        samples.append(value * min(1.0, t / 0.003))
    peak = max(abs(value) for value in samples) or 1.0
    pcm = [round(value / peak * 0.54 * 32767) for value in samples]
    with wave.open(str(output_dir / f"{name}.wav"), "wb") as audio:
        audio.setnchannels(1)
        audio.setsampwidth(2)
        audio.setframerate(RATE)
        audio.writeframes(struct.pack(f"<{len(pcm)}h", *pcm))


def main():
    parser = argparse.ArgumentParser(description="Rebuild deterministic fireball WAV assets.")
    parser.add_argument("--output-dir", type=Path, default=DEFAULT_OUTPUT_DIR,
                        help="Output directory (default: production fireball effect directory).")
    options = parser.parse_args()
    options.output_dir.mkdir(parents=True, exist_ok=True)
    for sound in [("charge", 0.17, 19091), ("flight", 0.29, 19092),
                  ("burst", 0.40, 19093), ("fizzle", 0.17, 19094)]:
        synthesize(*sound, output_dir=options.output_dir)


if __name__ == "__main__":
    main()
