"""Rebuild the original mesmer (control) PCM effects with deterministic synthesis.

Low beating drones and breath for hold/sleep/root casts: no crack, no bright transient.
Only the WAV files are consumed by the game; the presentation player owns playback gain,
pitch and lifetime.
"""

import argparse
import math
from pathlib import Path
import random
import struct
import wave


RATE = 44100
REPOSITORY_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_OUTPUT_DIR = REPOSITORY_ROOT / "assets" / "main" / "battle" / "effects" / "mesmer"


def synthesize(name, duration, seed, output_dir):
    rng = random.Random(seed)
    samples = []
    low = 0.0
    band = 0.0
    for index in range(round(duration * RATE)):
        t = index / RATE
        p = t / duration
        white = rng.uniform(-1.0, 1.0)
        low += 0.03 * (white - low)
        band += 0.25 * (white - band)
        breath = band - low
        attack = min(1.0, t / 0.02)
        release = min(1.0, (1.0 - p) * 6)
        if name == "charge":
            # Two detuned low voices beat slowly under a swelling breath.
            vibrato = 1.0 + 0.012 * math.sin(2 * math.pi * 5 * t)
            value = (math.sin(2 * math.pi * 110 * vibrato * t) * 0.30
                     + math.sin(2 * math.pi * 111.6 * t) * 0.26
                     + math.sin(2 * math.pi * 220.4 * t) * 0.08) * min(1.0, p * 2.2)
            value += breath * 0.20 * p
        elif name == "flight":
            # A slow swirl: breath swept by a turning amplitude and a sinking tone.
            swirl = 0.55 + 0.45 * math.sin(2 * math.pi * (3 + 4 * p) * t)
            phase = 2 * math.pi * (330 * t - 120 * t * t / duration)
            value = breath * 0.34 * swirl * math.sin(math.pi * p) + math.sin(phase) * 0.10 * (1 - p)
        elif name == "impact":
            # A soft, sinking "bwom" with a beating octave and a long hush.
            phase = 2 * math.pi * (96 * t - 14 * t * t)
            value = math.sin(phase) * 0.46 * math.exp(-t * 3.2)
            value += (math.sin(2 * math.pi * 164 * t) + math.sin(2 * math.pi * 166.5 * t)) \
                * 0.12 * math.exp(-t * 2.4)
            value += breath * 0.16 * math.exp(-t * 2.0) * min(1.0, t * 12)
        elif name == "blocked":
            # Muffled thump: the hold meets a barrier and dissipates.
            value = math.sin(2 * math.pi * 70 * t) * 0.5 * math.exp(-t * 18) + breath * 0.18 * math.exp(-t * 14)
        else:
            # Fizzle: a breath that drops away.
            value = (breath * 0.30 + math.sin(2 * math.pi * (180 * t - 90 * t * t)) * 0.10) * (1 - p) ** 2
        samples.append(value * attack * release)
    peak = max(abs(value) for value in samples) or 1.0
    pcm = [round(value / peak * 0.5 * 32767) for value in samples]
    with wave.open(str(output_dir / f"{name}.wav"), "wb") as audio:
        audio.setnchannels(1)
        audio.setsampwidth(2)
        audio.setframerate(RATE)
        audio.writeframes(struct.pack(f"<{len(pcm)}h", *pcm))


def main():
    parser = argparse.ArgumentParser(description="Rebuild deterministic mesmer WAV assets.")
    parser.add_argument("--output-dir", type=Path, default=DEFAULT_OUTPUT_DIR,
                        help="Output directory (default: production mesmer effect directory).")
    options = parser.parse_args()
    options.output_dir.mkdir(parents=True, exist_ok=True)
    for sound in [("charge", 0.60, 8401), ("flight", 0.55, 8402), ("impact", 1.05, 8403),
                  ("blocked", 0.30, 8404), ("fizzle", 0.40, 8405)]:
        synthesize(*sound, output_dir=options.output_dir)


if __name__ == "__main__":
    main()
