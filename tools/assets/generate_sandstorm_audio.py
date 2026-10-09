"""Original, deterministic dry-wind and loose-gravel cues; standard library only."""
from pathlib import Path
import math
import random
import struct
import wave

RATE = 44100
OUTPUT = Path(__file__).resolve().parents[2] / 'assets/main/battle/effects/sandstorm'


def render(cue, duration, seed):
    rng = random.Random(seed)
    count = round(RATE * duration)
    low = mid = grit = 0.0
    grains = []
    if cue in ('impact', 'blocked'):
        for _ in range(21 if cue == 'impact' else 9):
            grains.append((rng.uniform(.015, duration * .64), rng.uniform(100, 380), rng.uniform(.02, .065)))
    samples = []
    for i in range(count):
        t = i / RATE
        p = i / max(1, count - 1)
        noise = rng.uniform(-1, 1)
        low += .010 * (noise - low)
        mid += .052 * (noise - mid)
        grit += .19 * (noise - grit)
        flutter = .74 + .16 * math.sin(t * 23) + .10 * math.sin(t * 41 + 1.1)
        if cue == 'charge':
            body = (low * 1.5 + mid * .28) * math.sin(math.pi * p / 2) ** 1.3
        elif cue == 'flight':
            body = (low * 1.1 + mid * .7 + (grit - mid) * .15) * (.5 + .5 * math.sin(math.pi * p))
        elif cue in ('impact', 'blocked'):
            body = (low * 2.1 + mid * .65) * math.exp(-p * 2.1)
            for onset, pitch, strength in grains:
                age = t - onset
                if 0 <= age < .09:
                    body += (math.sin(math.tau * pitch * age) * .55 + noise * .45) * strength * math.exp(-age * 48)
        else:
            body = (low + mid * .55) * (1 - p) ** 1.2
        attack = min(1, t / (.012 if cue in ('impact', 'blocked') else .04))
        tail = min(1, (duration - t) / .11)
        samples.append(math.tanh(body * flutter) * attack * tail)
    peak = max(map(abs, samples)) or 1
    amplitude = 16000 if cue == 'impact' else 12500
    pcm = [round(value / peak * amplitude) for value in samples]
    OUTPUT.mkdir(parents=True, exist_ok=True)
    with wave.open(str(OUTPUT / (cue + '.wav')), 'wb') as output:
        output.setparams((1, 2, RATE, 0, 'NONE', 'not compressed'))
        output.writeframes(struct.pack(f'<{len(pcm)}h', *pcm))
    print(f'{cue}: {duration:.2f}s, PCM16 44100Hz mono, {len(pcm)} frames')


if __name__ == '__main__':
    for i, (cue, duration) in enumerate([('charge', .55), ('flight', .58), ('impact', 1.1), ('blocked', .34), ('fizzle', .40)]):
        render(cue, duration, 250925 + i)
