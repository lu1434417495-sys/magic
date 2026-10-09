#!/usr/bin/env python3
"""Generate the original, deterministic heavy-blow PCM sound set.

Only Python's standard library is used. No recordings or third-party samples
are embedded. Run from any directory; output stays in the repository asset set.
"""

from __future__ import annotations

import math
from pathlib import Path
import random
import struct
import wave


SAMPLE_RATE = 44_100
OUTPUT = Path(__file__).resolve().parents[2] / "assets/main/battle/effects/heavy_blow"
SOUNDS = {
    "prepare": (0.160, 0.170, 7301),
    "swing": (0.145, 0.150, 7302),
    "impact": (0.310, 0.340, 7303),
    "shield": (0.285, 0.320, 7304),
    "interrupt": (0.150, 0.160, 7305),
    "critical": (0.240, 0.280, 7306),
}


def lowpass(samples: list[float], cutoff: float) -> list[float]:
    coefficient = 1.0 - math.exp(-2.0 * math.pi * cutoff / SAMPLE_RATE)
    state = 0.0
    output = []
    for sample in samples:
        state += coefficient * (sample - state)
        output.append(state)
    return output


def bandpass(samples: list[float], low: float, high: float) -> list[float]:
    lower = lowpass(samples, low)
    upper = lowpass(samples, high)
    return [hi - lo for hi, lo in zip(upper, lower)]


def burst(t: float, start: float, decay: float) -> float:
    elapsed = t - start
    if elapsed < 0.0:
        return 0.0
    return (1.0 - math.exp(-elapsed / 0.0013)) * math.exp(-elapsed / decay)


def render(name: str, duration: float, seed: int) -> list[float]:
    count = round(duration * SAMPLE_RATE)
    rng = random.Random(seed)
    noise = [rng.uniform(-1.0, 1.0) for _ in range(count)]
    air = bandpass(noise, 650.0, 6800.0)
    grain = bandpass(noise, 110.0, 2100.0)
    low = lowpass(noise, 190.0)
    # Independent slow variation roughens resonances and avoids clean beeps.
    rough = lowpass([rng.uniform(-1.0, 1.0) for _ in range(count)], 35.0)
    phases = [rng.uniform(-math.pi, math.pi) for _ in range(6)]
    result = []
    for index in range(count):
        t = index / SAMPLE_RATE
        if name == "prepare":
            # A short fabric/leather pull with three small, irregular plate ticks.
            tension = (t / duration) ** 0.6 * math.exp(-t / 0.047)
            ticks = burst(t, 0.010, 0.012) + 0.68 * burst(t, 0.052, 0.009) + 0.30 * burst(t, 0.101, 0.006)
            plates = sum(math.sin(2 * math.pi * f * t + phases[k] + rough[index])
                         for k, f in enumerate((1127.0, 1681.0, 2573.0))) / 3
            sample = 1.3 * grain[index] * tension + (0.50 * air[index] + 0.18 * plates) * ticks
        elif name == "swing":
            # One short weighted air sweep: broad noise, a low leading push,
            # and a sharper trailing edge, with no sustained pitched component.
            progress = t / duration
            swell = math.sin(math.pi * progress) ** 1.45
            edge = math.exp(-((progress - 0.76) / 0.20) ** 2)
            sample = 1.9 * low[index] * swell + 0.75 * grain[index] * swell + 0.42 * air[index] * edge
        elif name == "impact":
            # Broad body thud plus a dry short crack and settling granular debris.
            body_phase = 2 * math.pi * (49.0 * t + 41.0 * 0.025 * (1.0 - math.exp(-t / 0.025)))
            body = math.sin(body_phase + rough[index] * 2.0) * math.exp(-t / 0.050)
            crack = burst(t, 0.002, 0.014)
            debris = burst(t, 0.033, 0.037) + 0.32 * burst(t, 0.094, 0.024)
            sample = 0.56 * body + 2.5 * low[index] * math.exp(-t / 0.071) + 0.9 * air[index] * crack + 0.45 * grain[index] * debris
        elif name == "shield":
            # A dull shield-body knock under damped, inharmonic metal resonance.
            frequencies = (431.0, 733.0, 1171.0, 1889.0, 2791.0, 3719.0)
            resonance = sum(
                math.sin(2 * math.pi * f * t + phases[k] + rough[index] * (k + 1))
                * math.exp(-t / (0.053 - k * 0.006)) / (k + 1)
                for k, f in enumerate(frequencies)
            )
            contact = burst(t, 0.001, 0.024)
            sample = 0.30 * resonance + 2.3 * low[index] * math.exp(-t / 0.040) + 0.72 * air[index] * contact
        elif name == "interrupt":
            # Releasing strain: a small rough cloth scuff that loses energy,
            # with no impact transient or triumphant/reward tone.
            release = (1.0 - math.exp(-t / 0.007)) * math.exp(-t / 0.025)
            scuff = 0.25 * burst(t, 0.038, 0.014)
            sample = 0.85 * grain[index] * release + 0.30 * air[index] * (release + scuff) + 0.65 * low[index] * release
        elif name == "critical":
            # Low-frequency emphasis layered with the normal impact: rough,
            # short and percussive rather than a second bright hit or UI beep.
            phase = 2 * math.pi * (37.0 * t + 33.0 * 0.019 * (1.0 - math.exp(-t / 0.019)))
            sub = math.sin(phase + rough[index] * 2.5) + 0.24 * math.sin(phase * 2.13 + phases[0])
            envelope = (1.0 - math.exp(-t / 0.002)) * math.exp(-t / 0.048)
            sample = (0.49 * sub + 3.1 * low[index] + 0.40 * grain[index]) * envelope
        else:
            raise ValueError(f"Unknown sound: {name}")
        result.append(sample)
    return result


def prepare_pcm(samples: list[float], name: str) -> list[int]:
    # Remove infrasonic drift, add gentle saturation, and explicitly window both
    # ends before peak normalization. No sample is hard-clipped.
    drift = lowpass(samples, 18.0)
    samples = [math.tanh((sample - dc) * 1.2) for sample, dc in zip(samples, drift)]
    average = sum(samples) / len(samples)
    fade_in = round(SAMPLE_RATE * 0.0025)
    fade_out = round(SAMPLE_RATE * 0.014)
    for index in range(len(samples)):
        fade = min(1.0, index / fade_in, (len(samples) - 1 - index) / fade_out)
        samples[index] = (samples[index] - average) * (0.5 - 0.5 * math.cos(math.pi * fade))
    peak = max(abs(value) for value in samples)
    target = 0.72 if name in ("prepare", "interrupt", "critical") else 0.84
    gain = target / peak
    return [round(sample * gain * 32767) for sample in samples]


def write_and_verify(name: str, duration: float, maximum: float, seed: int) -> None:
    samples = prepare_pcm(render(name, duration, seed), name)
    assert samples[0] == samples[-1] == 0, "Waveform endpoints must be silent"
    assert max(abs(value) for value in samples) < 32767, "Peak must retain headroom"
    path = OUTPUT / f"{name}.wav"
    with wave.open(str(path), "wb") as output:
        output.setnchannels(1)
        output.setsampwidth(2)
        output.setframerate(SAMPLE_RATE)
        output.writeframes(struct.pack(f"<{len(samples)}h", *samples))
    with wave.open(str(path), "rb") as check:
        assert (check.getnchannels(), check.getsampwidth(), check.getframerate()) == (1, 2, SAMPLE_RATE)
        actual_duration = check.getnframes() / check.getframerate()
        assert actual_duration <= maximum, f"{name} exceeds its duration limit"
        restored = struct.unpack(f"<{check.getnframes()}h", check.readframes(check.getnframes()))
        assert tuple(samples) == restored
    peak = max(abs(value) for value in samples) / 32768.0
    rms = math.sqrt(sum((value / 32768.0) ** 2 for value in samples) / len(samples))
    print(f"{name:9s} {actual_duration:.5f}s  peak={peak:.5f} ({20 * math.log10(peak):.2f} dBFS)  rms={rms:.5f}  PCM16/44100/mono  PASS")


def main() -> None:
    OUTPUT.mkdir(parents=True, exist_ok=True)
    for name, (duration, maximum, seed) in SOUNDS.items():
        write_and_verify(name, duration, maximum, seed)


if __name__ == "__main__":
    main()
