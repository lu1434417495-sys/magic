"""Deterministic, original breath/voiced wail/pressure sounds; no sampled voices."""
from pathlib import Path
import math
import random
import struct
import wave

RATE = 44100
OUTPUT = Path(__file__).resolve().parents[2] / 'assets/main/battle/effects/banshee_wail'


def render(cue, duration, seed):
    rng = random.Random(seed)
    samples, phase, low = [], 0.0, 0.0
    count = round(duration * RATE)
    for i in range(count):
        t, p = i / RATE, i / (count - 1)
        noise = rng.uniform(-1, 1)
        low += .045 * (noise - low)
        frequency = 300 + 110 * math.sin(math.pi * min(1, p * 1.3)) + 7 * math.sin(t * 33)
        phase += math.tau * frequency / RATE
        # A restrained open-vowel formant cluster, below harsh upper partials.
        voice = sum(math.sin(phase * h + .025 * math.sin(t * (9 + h))) * gain
                    for h, gain in [(1, .27), (2, .24), (3, .13), (4, .07), (5, .035)])
        if cue == 'charge':
            value = (low * .8 + math.sin(phase * .5) * .16) * math.sin(math.pi * p) ** .8
        elif cue == 'flight':
            value = (voice + low * .4) * math.sin(math.pi * p) ** .65
        elif cue == 'impact':
            value = (.42 * math.sin(math.tau * 62 * t) + .5 * low) * math.exp(-t * 12)
        elif cue == 'blocked':
            value = (.2 * math.sin(math.tau * 180 * t) + .5 * low) * math.exp(-t * 14)
        else:
            value = (low * .7 + voice * .2) * math.sin(math.pi * p) ** 2 * (1 - p)
        envelope = min(1, i / (RATE * .012), (count - 1 - i) / (RATE * .08))
        samples.append(math.tanh(value) * envelope)
    peak = max(abs(s) for s in samples)
    pcm = [round(s / peak * (22000 if cue == 'flight' else 15000)) for s in samples]
    with wave.open(str(OUTPUT / f'{cue}.wav'), 'wb') as output:
        output.setparams((1, 2, RATE, 0, 'NONE', 'not compressed'))
        output.writeframes(struct.pack(f'<{len(pcm)}h', *pcm))
    print(f'{cue}: {duration:.2f}s, PCM16 44100Hz, peak={max(abs(s) for s in pcm)}')


if __name__ == '__main__':
    OUTPUT.mkdir(parents=True, exist_ok=True)
    for i, (cue, duration) in enumerate((('charge', .4), ('flight', .84), ('impact', .36), ('blocked', .3), ('fizzle', .25))):
        render(cue, duration, 9201 + i)
