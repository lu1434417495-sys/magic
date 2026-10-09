"""Deterministic, original cold-wind and ice-crack cues for frost_cone.

The generator uses only the Python standard library.  It deliberately keeps
the upper partials restrained so the cues read as cold air and crystalline ice
without becoming piercing.
"""
from pathlib import Path
import math
import random
import struct
import wave

RATE = 44100
OUTPUT = Path(__file__).resolve().parents[2] / "assets/main/battle/effects/frost_cone"


def _envelope(index: int, count: int, attack: float, release: float) -> float:
    return min(1.0, index / (RATE * attack), (count - 1 - index) / (RATE * release))


def render(cue: str, duration: float, seed: int) -> None:
    rng = random.Random(seed)
    count = round(duration * RATE)
    samples = []
    wind = 0.0
    shimmer = 0.0
    phase = 0.0
    crack_times = [0.11, 0.18, 0.24] if cue == "impact" else [0.16, 0.23] if cue == "blocked" else []
    crack_width = 0.0025

    for index in range(count):
        t = index / RATE
        p = index / max(1, count - 1)
        noise = rng.uniform(-1.0, 1.0)
        wind += 0.035 * (noise - wind)
        shimmer += 0.09 * (noise - shimmer)

        if cue == "charge":
            # A low, swelling cold draft with a narrow, glassy overtone.
            phase += math.tau * (170 + 55 * p) / RATE
            value = wind * 0.58 + math.sin(phase) * 0.16 + math.sin(phase * 2.01) * 0.055
            value *= math.sin(math.pi * p) ** 0.72
            attack, release = 0.025, 0.10
        elif cue == "flight":
            # Air rushing forward, with a modest upward crystal sweep.
            frequency = 260 + 360 * p + 13 * math.sin(t * 19)
            phase += math.tau * frequency / RATE
            value = wind * 0.52 + shimmer * 0.18 + math.sin(phase) * 0.22
            value += math.sin(phase * 1.51) * 0.045
            value *= (0.72 + 0.28 * math.sin(math.pi * p))
            attack, release = 0.018, 0.075
        elif cue in ("impact", "blocked"):
            # Short, rounded ice fractures: several soft impulses plus a
            # descending glass resonance, avoiding an aggressive click.
            resonance = math.sin(math.tau * (720 if cue == "impact" else 540) * t)
            value = resonance * math.exp(-t * (10 if cue == "impact" else 14)) * 0.23
            value += wind * math.exp(-t * 18) * 0.30
            for crack_time in crack_times:
                distance = t - crack_time
                if 0 <= distance < crack_width:
                    value += (1 - distance / crack_width) * (0.30 if cue == "impact" else 0.20)
            attack, release = 0.004, 0.08
        else:
            # A gentle dispersal hiss and two fading, low crystalline tones.
            phase += math.tau * (410 - 120 * p) / RATE
            value = wind * 0.34 + math.sin(phase) * 0.13 + math.sin(phase * 1.48) * 0.035
            value *= (1 - p) ** 0.72
            attack, release = 0.012, 0.11

        samples.append(math.tanh(value) * _envelope(index, count, attack, release))

    peak = max(abs(sample) for sample in samples) or 1.0
    scale = 19000 if cue == "impact" else 15500
    pcm = [round(sample / peak * scale) for sample in samples]
    OUTPUT.mkdir(parents=True, exist_ok=True)
    with wave.open(str(OUTPUT / f"{cue}.wav"), "wb") as output:
        output.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        output.writeframes(struct.pack(f"<{len(pcm)}h", *pcm))
    print(f"{cue}: {duration:.2f}s, PCM16 44100Hz mono, frames={len(pcm)}, peak={max(abs(value) for value in pcm)}")


if __name__ == "__main__":
    for index, (cue, duration) in enumerate(
        (("charge", 0.42), ("flight", 0.50), ("impact", 0.35), ("blocked", 0.30), ("fizzle", 0.25))
    ):
        render(cue, duration, 48120 + index)
