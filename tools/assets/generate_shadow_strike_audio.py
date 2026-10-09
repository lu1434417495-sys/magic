"""Rebuild the authored Shadow Strike PCM assets using Python's standard library.

These compact, deterministic effects are original synthesis, not sampled audio.
The game only imports the generated WAV files. Playback owns gain and lifetime.
"""

import argparse
import math
from pathlib import Path
import random
import struct
import wave


RATE = 44100
REPOSITORY_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_OUTPUT_DIR = REPOSITORY_ROOT / "assets" / "main" / "battle" / "effects" / "shadow_strike"


def noise_stream(duration, seed, lowpass=0.08):
    random_source = random.Random(seed)
    previous = 0.0
    result = []
    for _ in range(round(duration * RATE)):
        white = random_source.uniform(-1.0, 1.0)
        previous += lowpass * (white - previous)
        result.append((white, previous))
    return result


def write(name, values, output_dir):
    # Conservative source peak; the playback owner applies another -12 dB.
    peak = max(abs(value) for value in values) or 1.0
    samples = [round(value / peak * 0.56 * 32767) for value in values]
    with wave.open(str(output_dir / f"{name}.wav"), "wb") as audio:
        audio.setnchannels(1)
        audio.setsampwidth(2)
        audio.setframerate(RATE)
        audio.writeframes(struct.pack(f"<{len(samples)}h", *samples))


def air(name, duration, seed, descending, softness, output_dir):
    values = []
    for index, (white, low) in enumerate(noise_stream(duration, seed)):
        t = index / RATE
        p = t / duration
        envelope = math.sin(math.pi * p) ** 1.9
        if descending:
            envelope *= 1.0 - p * 0.7
        else:
            envelope *= 0.35 + p * 0.65
        body = math.sin(2.0 * math.pi * (115.0 * t + 110.0 * t * t / duration))
        filtered = low * softness + (white - low) * (1.0 - softness) * 0.26
        values.append(envelope * (filtered * 0.90 + body * 0.035))
    write(name, values, output_dir)


def impact(name, output_dir, rear=False, shield=False):
    duration = 0.155 if shield else (0.145 if rear else 0.11)
    values = []
    for index, (white, low) in enumerate(noise_stream(duration, 4821, 0.17)):
        t = index / RATE
        p = t / duration
        attack = min(1.0, t / 0.0016)
        tail = (1.0 - p) ** 2
        if shield:
            # A short, clear surface chime without an explosive thump.
            body = math.sin(2.0 * math.pi * 1380.0 * t) * 0.28
            body += math.sin(2.0 * math.pi * 2168.0 * t) * 0.11
            body += (white - low) * 0.10 * math.exp(-t * 140.0)
            value = body * math.exp(-t * 23.0)
        else:
            scrape = (white - low) * math.exp(-t * 87.0) * 0.60
            body = low * math.exp(-t * 45.0) * 1.45
            metal = math.sin(2.0 * math.pi * 1730.0 * t) * math.exp(-t * 100.0) * 0.09
            value = scrape + body + metal
            if rear:
                # Reinforces the same contact, never a delayed second hit.
                phase = 2.0 * math.pi * (145.0 * t - 35.0 * t * t / duration)
                value += math.sin(phase) * math.exp(-t * 42.0) * 0.20
        values.append(value * attack * tail)
    write(name, values, output_dir)


def main():
    parser = argparse.ArgumentParser(description="Rebuild deterministic Shadow Strike WAV assets.")
    parser.add_argument("--output-dir", type=Path, default=DEFAULT_OUTPUT_DIR,
                        help="Output directory (default: production shadow_strike effect directory).")
    options = parser.parse_args()
    options.output_dir.mkdir(parents=True, exist_ok=True)
    air("shadow_departure", 0.15, 301, False, 0.92, options.output_dir)
    air("shadow_arrival", 0.10, 517, True, 0.81, options.output_dir)
    air("shadow_strike", 0.12, 719, True, 0.42, options.output_dir)
    impact("shadow_impact", options.output_dir)
    impact("shadow_rear", options.output_dir, rear=True)
    impact("shadow_shield", options.output_dir, shield=True)


if __name__ == "__main__":
    main()
