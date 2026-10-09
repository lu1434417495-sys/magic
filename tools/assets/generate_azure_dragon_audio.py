"""Original deterministic ultimate energy sounds; no recordings or external samples."""
from pathlib import Path
import math
import random
import struct
import wave

RATE = 44100
OUTPUT = Path(__file__).resolve().parents[2] / 'assets/main/battle/effects/azure_dragon'


def lowpass(values, cutoff):
    coefficient = 1 - math.exp(-2 * math.pi * cutoff / RATE)
    state = 0
    result = []
    for value in values:
        state += coefficient * (value - state)
        result.append(state)
    return result


def render(cue, duration, seed):
    rng = random.Random(seed)
    count = round(duration * RATE)
    noise = [rng.uniform(-1, 1) for _ in range(count)]
    bass = lowpass(noise, 160)
    body = lowpass(noise, 1600)
    rough = lowpass(noise, 35)
    samples = []
    phase = 0
    for i in range(count):
        t, p = i / RATE, i / (count - 1)
        if cue == 'charge':
            phase += math.tau * (70 + 135 * p * p) / RATE
            energy = .28 * math.sin(phase) + .13 * math.sin(phase * 2.013)
            sample = (energy + 2.8 * bass[i] + .8 * body[i]) * p ** 1.25
        elif cue == 'flight':
            # Rough, descending harmonic throat over a broad rush and low launch.
            phase += math.tau * (52 + 60 * math.exp(-t / .15)) / RATE
            throat = sum(math.sin(phase * h + rough[i] * h * 4) / h for h in range(1, 8))
            roar = (throat * .34 + body[i] * 1.2) * (1 - math.exp(-t / .018)) * math.exp(-t / .30)
            sample = roar + (3.8 * bass[i] + .5 * noise[i]) * math.exp(-t / .055)
        elif cue == 'impact':
            phase += math.tau * (43 + 55 * math.exp(-t / .024)) / RATE
            sample = (.7 * math.sin(phase) + 3 * bass[i]) * math.exp(-t / .08)
            sample += noise[i] * .5 * math.exp(-t / .014) + body[i] * .7 * math.exp(-t / .13)
        elif cue == 'blocked':
            metallic = sum(math.sin(math.tau * f * t) / (j + 1) for j, f in enumerate((211, 487, 883, 1397, 2113)))
            sample = metallic * .3 * math.exp(-t / .12) + (3 * bass[i] + noise[i] * .7) * math.exp(-t / .04)
        else:
            sample = (.7 * body[i] + 1.4 * bass[i]) * math.sin(math.pi * p) ** 2 * (1 - p)
        samples.append(math.tanh(sample * 1.5))
    drift = lowpass(samples, 18)
    samples = [(a - b) * min(1, i / (RATE * .003), (count - i - 1) / (RATE * .035))
               for i, (a, b) in enumerate(zip(samples, drift))]
    peak = max(abs(s) for s in samples)
    pcm = [round(s / peak * 26000) for s in samples]
    assert pcm[0] == pcm[-1] == 0 and max(abs(s) for s in pcm) < 32767
    with wave.open(str(OUTPUT / f'{cue}.wav'), 'wb') as out:
        out.setparams((1, 2, RATE, 0, 'NONE', 'not compressed'))
        out.writeframes(struct.pack(f'<{len(pcm)}h', *pcm))
    print(f'{cue}: {duration:.2f}s PCM16 mono 44100Hz peak {max(abs(s) for s in pcm)} PASS')


if __name__ == '__main__':
    OUTPUT.mkdir(parents=True, exist_ok=True)
    for index, (cue, duration) in enumerate((('charge', .66), ('flight', .94), ('impact', .47), ('blocked', .52), ('fizzle', .23))):
        render(cue, duration, 9410 + index)
