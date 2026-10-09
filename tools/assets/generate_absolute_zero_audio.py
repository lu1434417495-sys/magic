"""Original deterministic ice choir, inward rush and crystalline collapse; no samples."""
from pathlib import Path
import math
import random
import struct
import wave

RATE = 44100
OUTPUT = Path(__file__).resolve().parents[2] / 'assets/main/battle/effects/absolute_zero'

def render(cue, duration, seed):
    rng = random.Random(seed)
    samples = []
    low = 0.0
    phase = 0.0
    count = round(duration * RATE)
    for i in range(count):
        t, p = i / RATE, i / (count - 1)
        noise = rng.uniform(-1, 1)
        low += .07 * (noise - low)
        phase += math.tau * (160 + 320 * p * p) / RATE
        choir = sum(math.sin(math.tau * f * t + .018 * math.sin(t * 11)) / (j + 1)
                    for j, f in enumerate((523.25, 783.99, 1046.5, 1567.98)))
        if cue == 'charge':
            value = (.25 * choir + .13 * math.sin(phase) + .22 * low) * math.sin(math.pi * p / 2) ** 2
        elif cue == 'flight':
            value = (.6 * low + .16 * choir + .12 * noise) * math.sin(math.pi * p) ** .6
            value += math.sin(phase * 2) * .13 * p
        elif cue == 'impact':
            # Low pressure impulse, multiple brittle fractures, then long glass partials.
            value = .72 * math.sin(math.tau * (48 * t + .8 * (1 - math.exp(-t * 40)))) * math.exp(-t * 12)
            value += noise * .7 * math.exp(-t * 60) + low * .9 * math.exp(-t * 9)
            for j, frequency in enumerate((811, 1277, 2141, 3011, 4273)):
                delay = j * .027
                if t >= delay:
                    value += .17 * math.sin(math.tau * frequency * (t - delay)) * math.exp(-(t - delay) * (4 + j))
        elif cue == 'blocked':
            value = (.25 * choir + .6 * noise) * math.exp(-t * 18)
        else:
            value = (.22 * choir + .35 * low) * math.sin(math.pi * p) ** 2 * (1 - p)
        envelope = min(1, i / (RATE * .004), (count - i - 1) / (RATE * .06))
        samples.append(math.tanh(value) * envelope)
    peak = max(abs(s) for s in samples)
    pcm = [round(s / peak * 25500) for s in samples]
    assert pcm[0] == pcm[-1] == 0
    with wave.open(str(OUTPUT / f'{cue}.wav'), 'wb') as output:
        output.setparams((1, 2, RATE, 0, 'NONE', 'not compressed'))
        output.writeframes(struct.pack(f'<{len(pcm)}h', *pcm))
    print(f'{cue}: {duration:.2f}s, PCM16 44100Hz, peak={max(abs(s) for s in pcm)}')

if __name__ == '__main__':
    OUTPUT.mkdir(parents=True, exist_ok=True)
    for i, (cue, duration) in enumerate((('charge', .6), ('flight', .62), ('impact', .95), ('blocked', .4), ('fizzle', .3))):
        render(cue, duration, 219 + i)
