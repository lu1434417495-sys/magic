"""Deterministic dry bow draw, string release, contact and deflection sounds."""
import math
import random
import struct
import wave
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / 'assets/main/battle/effects/aimed_shot'


def main():
    OUTPUT.mkdir(parents=True, exist_ok=True)
    for index, (name, duration) in enumerate((('charge', .36), ('flight', .23),
                                             ('impact', .18), ('blocked', .24), ('fizzle', .22))):
        rng = random.Random(438 + index)
        samples = []
        previous = 0
        for i in range(round(duration * 44100)):
            t = i / 44100
            p = t / duration
            noise = rng.uniform(-1, 1)
            previous = previous * .76 + noise * .24
            if name == 'charge':
                value = (previous * .6 + math.sin(math.tau * (180 * t + 170 * t * t)) * .16) * math.sin(math.pi * p) ** 2
            elif name == 'flight':
                value = (noise * .22 + math.sin(math.tau * (660 * t - 950 * t * t)) * .5) * math.exp(-p * 9)
            elif name == 'impact':
                value = (previous * .9 + math.sin(math.tau * 135 * t) * .6) * math.exp(-p * 12)
            elif name == 'blocked':
                value = (math.sin(math.tau * 1450 * t) * .35 + math.sin(math.tau * 2187 * t) * .25 + noise * .12) * math.exp(-p * 8)
            else:
                value = noise * .24 * math.sin(math.pi * p) ** 2 * (1 - p)
            value *= min(1, t / .003) * min(1, (duration - t) / .01)
            samples.append(struct.pack('<h', round(max(-1, min(1, value)) * 25000)))
        with wave.open(str(OUTPUT / (name + '.wav')), 'wb') as output:
            output.setparams((1, 2, 44100, 0, 'NONE', 'not compressed'))
            output.writeframes(b''.join(samples))


if __name__ == '__main__':
    main()
