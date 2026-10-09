"""Deterministic, original close-range flame cues for burning hands.

Only the Python standard library is used.  The short cues use filtered noise,
rounded low pressure and restrained harmonics so they read as warm flame
without a sharp explosion or piercing transient.
"""

from __future__ import annotations

import math
from pathlib import Path
import random
import struct
import wave


RATE = 44_100
OUTPUT = Path(__file__).resolve().parents[2] / "assets/main/battle/audio/burning_hands"
SOUNDS = {
    "charge": (0.22, 6101),
    "flight": (0.30, 6102),
    "impact": (0.25, 6103),
    "blocked": (0.20, 6104),
    "fizzle": (0.20, 6105),
}


def lowpass(values: list[float], cutoff: float) -> list[float]:
    coefficient = 1.0 - math.exp(-2.0 * math.pi * cutoff / RATE)
    state = 0.0
    result = []
    for value in values:
        state += coefficient * (value - state)
        result.append(state)
    return result


def envelope(index: int, count: int, attack: float, release: float) -> float:
    return min(1.0, index / (RATE * attack), (count - 1 - index) / (RATE * release))


def render(name: str, duration: float, seed: int) -> list[float]:
    rng = random.Random(seed)
    count = round(duration * RATE)
    noise = [rng.uniform(-1.0, 1.0) for _ in range(count)]
    warm = lowpass(noise, 900.0)
    body = lowpass(noise, 180.0)
    rush = lowpass(noise, 1450.0)
    ember = lowpass([rng.uniform(-1.0, 1.0) for _ in range(count)], 38.0)
    samples = []
    phase = 0.0
    for index in range(count):
        t = index / RATE
        p = index / max(1, count - 1)
        phase += math.tau * (115.0 + 170.0 * p) / RATE
        flame = warm[index] * 1.15 + body[index] * 1.45
        flame += 0.18 * math.sin(phase + ember[index] * 1.5)
        if name == "charge":
            # Heat gathers inward: soft low body and a small rising flame tone.
            value = flame * (p ** 0.72) * 0.72 + 0.12 * math.sin(phase * 1.9) * p
            attack, release = 0.018, 0.045
        elif name == "flight":
            # A short forward breath, with a warm rather than bright sweep.
            value = (flame * 0.55 + rush[index] * 0.48) * (0.75 + 0.25 * math.sin(math.pi * p))
            value += 0.10 * math.sin(phase * 1.35) * (1.0 - p)
            attack, release = 0.008, 0.055
        elif name == "impact":
            # Rounded contact thump plus a brief ember crackle; no large blast.
            value = (body[index] * 2.8 + warm[index] * 0.75) * math.exp(-t / 0.065)
            value += 0.20 * math.sin(math.tau * 73.0 * t) * math.exp(-t / 0.09)
            value += 0.22 * noise[index] * math.exp(-t / 0.018)
            attack, release = 0.002, 0.055
        elif name == "blocked":
            # Dampened flame slap against a ward, with a low, soft rebound.
            value = (body[index] * 1.45 + warm[index] * 0.65) * math.exp(-t / 0.045)
            value += 0.14 * math.sin(math.tau * 184.0 * t) * math.exp(-t / 0.06)
            attack, release = 0.002, 0.045
        elif name == "fizzle":
            # Flame collapses into a low hiss and ember tail.
            value = (warm[index] * 0.65 + body[index] * 0.85 + ember[index] * 0.20)
            value *= (1.0 - p) ** 0.72
            value += 0.08 * math.sin(phase * 0.8) * (1.0 - p)
            attack, release = 0.006, 0.075
        else:
            raise ValueError(name)
        samples.append(math.tanh(value * 0.9) * envelope(index, count, attack, release))
    return samples


def write_and_verify(name: str, duration: float, seed: int) -> None:
    samples = render(name, duration, seed)
    peak = max(abs(value) for value in samples) or 1.0
    target = 0.66 if name in ("charge", "flight") else 0.72
    pcm = [round(value / peak * target * 32767) for value in samples]
    assert pcm[0] == pcm[-1] == 0
    assert max(abs(value) for value in pcm) < 32767
    path = OUTPUT / f"{name}.wav"
    with wave.open(str(path), "wb") as output:
        output.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        output.writeframes(struct.pack(f"<{len(pcm)}h", *pcm))
    with wave.open(str(path), "rb") as check:
        assert (check.getnchannels(), check.getsampwidth(), check.getframerate()) == (1, 2, RATE)
        restored = struct.unpack(f"<{check.getnframes()}h", check.readframes(check.getnframes()))
        assert tuple(pcm) == restored
        actual_duration = check.getnframes() / check.getframerate()
    peak_float = max(abs(value) for value in pcm) / 32768.0
    rms = math.sqrt(sum((value / 32768.0) ** 2 for value in pcm) / len(pcm))
    print(f"{name:7s} {actual_duration:.5f}s peak={peak_float:.5f} ({20 * math.log10(peak_float):.2f} dBFS) rms={rms:.5f} PCM16/44100/mono PASS {path}")


def main() -> None:
    OUTPUT.mkdir(parents=True, exist_ok=True)
    for name, (duration, seed) in SOUNDS.items():
        write_and_verify(name, duration, seed)


if __name__ == "__main__":
    main()
