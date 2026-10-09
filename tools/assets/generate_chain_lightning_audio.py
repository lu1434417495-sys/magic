"""Rebuild original chain-lightning PCM effects with deterministic synthesis.

Only the WAV files are consumed by the game. This authoring utility uses no samples
or third-party packages; the presentation player owns playback gain and lifetime.
"""

import argparse
import math
from pathlib import Path
import random
import struct
import wave


RATE = 44100
REPOSITORY_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_OUTPUT_DIR = REPOSITORY_ROOT / "assets" / "main" / "battle" / "effects" / "chain_lightning"


def synthesize(name, duration, seed, output_dir):
    rng = random.Random(seed)
    samples = []
    low = 0.0
    for index in range(round(duration * RATE)):
        t = index / RATE
        p = t / duration
        white = rng.uniform(-1.0, 1.0)
        low += 0.14 * (white - low)
        fizz = white - low
        attack = min(1.0, t / 0.002)
        release = (1.0 - p) ** 2
        if name == "charge":
            phase = 2 * math.pi * (220 * t + 1800 * t * t)
            envelope = min(1.0, p * 6) * (0.12 + 0.88 * p * p) * min(1.0, (1 - p) * 18)
            crackle = max(0.0, math.sin(2 * math.pi * (28 * t + 170 * t * t))) ** 12
            value = envelope * (math.sin(phase) * 0.26 + math.sin(phase * 2.01) * 0.08
                                + fizz * (0.10 + crackle * 0.30))
        elif name == "arc":
            # Fast electrical crack, followed by a very short, falling buzz.
            phase = 2 * math.pi * (2100 * t - 750 * t * t / duration)
            pulse = 0.40 + 0.60 * math.sin(2 * math.pi * 157 * t) ** 8
            value = (fizz * 0.85 * math.exp(-t * 70)
                     + math.sin(phase) * 0.18 * pulse) * release
        elif name == "impact":
            value = (low * 1.2 * math.exp(-t * 30)
                     + fizz * 0.40 * math.exp(-t * 100)
                     + math.sin(2 * math.pi * (115 * t - 25 * t * t / duration))
                     * 0.34 * math.exp(-t * 26)) * release
        elif name == "blocked":
            value = (math.sin(2 * math.pi * 1320 * t) * 0.23
                     + math.sin(2 * math.pi * 2081 * t) * 0.12
                     + fizz * 0.45 * math.exp(-t * 70)) * release
        elif name == "fizzle":
            phase = 2 * math.pi * (780 * t - 340 * t * t / duration)
            value = (math.sin(phase) * 0.14 + fizz * 0.28) * release
        else:
            phase = 2 * math.pi * (430 * t - 155 * t * t / duration)
            value = (low * 0.45 + fizz * 0.06 * math.sin(2 * math.pi * 47 * t) ** 8
                     + math.sin(phase) * 0.07) * release
        samples.append(value * attack)
    peak = max(abs(value) for value in samples) or 1.0
    pcm = [round(value / peak * 0.5 * 32767) for value in samples]
    with wave.open(str(output_dir / f"{name}.wav"), "wb") as audio:
        audio.setnchannels(1)
        audio.setsampwidth(2)
        audio.setframerate(RATE)
        audio.writeframes(struct.pack(f"<{len(pcm)}h", *pcm))


def main():
    parser = argparse.ArgumentParser(description="Rebuild deterministic chain-lightning WAV assets.")
    parser.add_argument("--output-dir", type=Path, default=DEFAULT_OUTPUT_DIR,
                        help="Output directory (default: production chain_lightning effect directory).")
    options = parser.parse_args()
    options.output_dir.mkdir(parents=True, exist_ok=True)
    for sound in [("charge", 0.23, 9021), ("arc", 0.07, 9022),
                  ("impact", 0.15, 9023), ("blocked", 0.15, 9024),
                  ("fizzle", 0.15, 9025), ("tail", 0.30, 9026)]:
        synthesize(*sound, output_dir=options.output_dir)


if __name__ == "__main__":
    main()
