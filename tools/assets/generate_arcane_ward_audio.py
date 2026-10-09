"""Rebuild the original protective-ward PCM effects with deterministic synthesis.

Crystalline bell partials for friendly ward casts. Only the WAV files are consumed by
the game; the presentation player owns playback gain, pitch and lifetime.
"""

import argparse
import math
from pathlib import Path
import random
import struct
import wave


RATE = 44100
REPOSITORY_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_OUTPUT_DIR = REPOSITORY_ROOT / "assets" / "main" / "battle" / "effects" / "arcane_ward"
# Slightly inharmonic glass partials: (ratio, gain, decay per second).
BELL = [(1.0, 0.42, 3.2), (2.01, 0.24, 4.6), (2.76, 0.16, 6.1), (4.07, 0.10, 8.4), (5.43, 0.06, 11.0)]


def bell(t, root, decay_scale=1.0):
    return sum(gain * math.sin(2 * math.pi * root * ratio * t) * math.exp(-t * decay * decay_scale)
               for ratio, gain, decay in BELL)


def synthesize(name, duration, seed, output_dir):
    rng = random.Random(seed)
    samples = []
    low = 0.0
    for index in range(round(duration * RATE)):
        t = index / RATE
        p = t / duration
        white = rng.uniform(-1.0, 1.0)
        low += 0.06 * (white - low)
        air = white - low
        attack = min(1.0, t / 0.004)
        release = min(1.0, (1.0 - p) * 8)
        if name == "charge":
            # Rising shimmer of three bright partials with a slow tremolo.
            glide = 1.0 + 0.06 * p
            tremolo = 0.75 + 0.25 * math.sin(2 * math.pi * 7.5 * t)
            value = (math.sin(2 * math.pi * 880 * glide * t) * 0.20
                     + math.sin(2 * math.pi * 1318.5 * glide * t) * 0.14
                     + math.sin(2 * math.pi * 1760 * glide * t) * 0.09) * tremolo * p ** 1.4
            value += air * 0.05 * p
        elif name == "flight":
            # Airy descent: soft breath with a gliding chime.
            phase = 2 * math.pi * (1500 * t - 420 * t * t / duration)
            value = air * 0.22 * math.sin(math.pi * p) + math.sin(phase) * 0.16 * (1 - p) ** 1.5
        elif name == "impact":
            # A ward bell over a short warm pad.
            value = bell(t, 523.25) + bell(max(0.0, t - 0.045), 784.0, 1.3) * 0.55
            value += math.sin(2 * math.pi * 261.6 * t) * 0.18 * math.exp(-t * 5)
            value += air * 0.10 * math.exp(-t * 40)
        elif name == "blocked":
            # Dull glass tick: the ward meets a barrier.
            value = (math.sin(2 * math.pi * 1300 * t) * 0.30 + math.sin(2 * math.pi * 2081 * t) * 0.14) \
                * math.exp(-t * 26) + low * 0.6 * math.exp(-t * 30)
        else:
            # Fizzle: a falling, thinning shimmer.
            phase = 2 * math.pi * (1200 * t - 500 * t * t / duration)
            value = (math.sin(phase) * 0.18 + air * 0.08) * (1 - p) ** 2
        samples.append(value * attack * release)
    peak = max(abs(value) for value in samples) or 1.0
    pcm = [round(value / peak * 0.5 * 32767) for value in samples]
    with wave.open(str(output_dir / f"{name}.wav"), "wb") as audio:
        audio.setnchannels(1)
        audio.setsampwidth(2)
        audio.setframerate(RATE)
        audio.writeframes(struct.pack(f"<{len(pcm)}h", *pcm))


def main():
    parser = argparse.ArgumentParser(description="Rebuild deterministic arcane-ward WAV assets.")
    parser.add_argument("--output-dir", type=Path, default=DEFAULT_OUTPUT_DIR,
                        help="Output directory (default: production arcane_ward effect directory).")
    options = parser.parse_args()
    options.output_dir.mkdir(parents=True, exist_ok=True)
    for sound in [("charge", 0.50, 7301), ("flight", 0.45, 7302), ("impact", 0.95, 7303),
                  ("blocked", 0.30, 7304), ("fizzle", 0.40, 7305)]:
        synthesize(*sound, output_dir=options.output_dir)


if __name__ == "__main__":
    main()
