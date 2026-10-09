"""Deterministic original PCM cues for the spatial blink animation (stdlib only)."""
import math
from pathlib import Path
import random
import struct
import wave

RATE = 44100
OUTPUT = Path(__file__).resolve().parents[2] / "assets/main/battle/effects/teleport"


def render(name, duration, seed):
    rng = random.Random(seed)
    samples = []
    low = 0.0
    phase = 0.0
    for index in range(round(duration * RATE)):
        t = index / RATE
        p = t / duration
        noise = rng.uniform(-1, 1)
        low += 0.16 * (noise - low)
        if name == "gather":
            phase += math.tau * (430 + 1000 * p * p) / RATE
            sample = (0.13 * math.sin(phase) + 0.5 * low) * math.sin(math.pi * p) ** 1.5
        elif name == "depart":
            phase += math.tau * (950 * (1 - p) ** 2 + 110) / RATE
            sample = (0.18 * math.sin(phase) + 0.42 * noise + 0.5 * low) * math.exp(-p * 6)
        elif name == "arrive":
            shimmer = sum(math.sin(math.tau * f * t) / (i + 2)
                          for i, f in enumerate((704, 1057, 1583, 2371)))
            phase += math.tau * (180 * math.exp(-p * 10) + 65) / RATE
            sample = 0.24 * shimmer * math.exp(-p * 7) + (0.23 * math.sin(phase)
                     + 0.8 * low) * math.exp(-p * 12)
        else:
            sample = low * math.sin(math.pi * p) * math.exp(-p * 4)
        fade = min(1, t / 0.003, (duration - t - 1 / RATE) / 0.018)
        samples.append(sample * max(0, fade))
    gain = 0.68 / max(abs(sample) for sample in samples)
    pcm = [round(sample * gain * 32767) for sample in samples]
    pcm[0] = pcm[-1] = 0
    assert max(abs(sample) for sample in pcm) < 32767
    with wave.open(str(OUTPUT / (name + ".wav")), "wb") as file:
        file.setnchannels(1)
        file.setsampwidth(2)
        file.setframerate(RATE)
        file.writeframes(struct.pack("<" + "h" * len(pcm), *pcm))
    print(f"{name}: {duration:.2f}s, PCM16 / 44100Hz / mono, peak below clipping")


if __name__ == "__main__":
    OUTPUT.mkdir(parents=True, exist_ok=True)
    for index, (name, duration) in enumerate((("gather", .13), ("depart", .14), ("arrive", .28), ("fizzle", .14))):
        render(name, duration, 9100 + index)
