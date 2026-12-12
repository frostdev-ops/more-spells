# SPDX-License-Identifier: MIT
"""Synthesize the Orbital Strike stems (Python and NumPy, no external samples).
Run from the repository root. Pass a path for a mono reference mix at the cast timings.
"""
from pathlib import Path
import sys
import wave
import numpy as np

RATE = 48000
rng = np.random.default_rng(23237)
audio = Path("audio")
audio.mkdir(exist_ok=True)
mix = np.zeros(RATE * 12)


def time(seconds):
    return np.arange(round(seconds * RATE)) / RATE


def osc(hz, phase=0):
    return np.sin(np.cumsum(hz) * (2 * np.pi / RATE) + phase)


def band(t, lo, hi):
    # Soft skirts avoid ringing at the ends of each noise bed.
    freq = np.fft.rfftfreq(t.size, 1 / RATE)
    weight = (1 + (freq / hi) ** 6) ** -.5 * (1 + (lo / (freq + .01)) ** 6) ** -.5
    out = np.fft.irfft(np.fft.rfft(rng.standard_normal(len(t))) * weight, n=len(t))
    return out / out.std()


def air(t):
    return .53 * band(t, 65, 260) + .34 * band(t, 310, 1270) + .13 * band(t, 1700, 6500)


def ramp(t, start, end):
    v = np.clip((t - start) / (end - start), 0, 1)
    return v * v * (3 - 2 * v)


def write(path, samples):
    with wave.open(str(path), "wb") as wav:
        wav.setparams((1, 2, RATE, 0, "NONE", ""))
        wav.writeframes(np.rint(samples * 32767).astype("<i2").tobytes())


def stem(name, x, seconds, db, attack=.008, tail=.08):
    t = time(len(x) / RATE)
    x = np.tanh(x) * ramp(t, 0, attack) * ramp(t, t[-1], t[-1] - tail)
    x *= 10 ** (db / 20) / np.sqrt(np.mean(x * x))
    x *= min(1., .81 / max(abs(x)))
    at = round(seconds * RATE)
    mix[at:at + len(x)] += x
    write(audio / f"orbital-{name}.wav", x)


# At the aperture: two resonances converge, the air inhales, then a short vacuum.
t = time(1.4)
u = t / 1.4
f = 66 * 2 ** (2.7 * u * u)
ring = osc(f) + .57 * osc(f * (2.13 - .13 * u)) + .3 * osc(4.01 * f)
suck = band(t, 380, 3100) * u ** 3 + band(t, 38, 92) * (.32 + u * .18)
stem("focus", (.26 * ring + .72 * suck) * (.24 + u) * ramp(t, 1.35, 1.24), 0, -25, .135)

# The first 800 ms of contact are an inline cue, independent of streamed sustain.
t = time(.8)
f = 79 + 1500 * np.exp(-t * 13) + 390 * np.exp(-t * 52)
arc = osc(f, 1.1 * osc(f * 1.503)) + .42 * osc(2.007 * f)
tear = .59 * arc + .46 * osc(47 + 185 * np.exp(-t * 23)) + .64 * air(t)
stem("fire", tear * np.exp(-t * 4) + .65 * band(t, 920, 5600) * np.exp(-t * 53), 1.4, -20, .001)

# A beating low fifth and rippling ion hiss under the shaft. Pull away just before impact.
t = time(2.4)
f = 52 + 3 * np.sin(11 * t) + 10 * np.exp(-t * 6)
hum = .4 * osc(f) + .21 * osc(1.505 * f) + .16 * osc(2.01 * f, 1.4 * osc(f * 3))
hiss = (.31 + .14 * osc(f / 4)) * air(t) + .08 * band(t, 1200, 3800)
stem("lance", (hum + hiss) * (1 - .32 * ramp(t, 1.09, 1.5)), 1.4, -23, .075, .31)

# Falling collar. Starts high, widens, then cuts to silence for the last 60 ms.
t = time(1.29)
u = t / 1.35
f = 810 - 710 * u ** 1.6
whip = .23 * osc(f, .83 * osc(f * .51)) + .13 * osc(f * 1.012) + .51 * air(t)
stem("fall", whip * (.31 + 1.3 * u * u), 2.45, -22, .07, .12)

# Initial crack and low-end displacement are inline too. A second front follows.
t = time(.99)
front = .88 * air(t) * np.exp(-t * 6) + .7 * band(t, 1150, 8600) * np.exp(-t * 38)
body = osc(39 + 115 * np.exp(-t * 22)) + .58 * band(t, 46, 172)
stem("break", 1.4 * front + .84 * body * np.exp(-t * 3), 3.8, -17, .0015, .18)

# Separate returns from the valley and a wind-blown, low-passed decay.
t = time(7.65)
roar = .62 * band(t, 37, 130) + .31 * band(t, 135, 400) + .1 * air(t)
env = .73 * np.exp(-t * .55)
for start, fall, level in ((.27, .42, .88), (.92, .54, .62), (1.74, .74, .41), (3.4, 1.1, .21)):
    env += level * ramp(t, start, start + .07) * np.exp(-np.maximum(t - start, 0) / fall)
tail = roar * env * (.87 + .11 * np.sin(16.2 * t) + .09 * np.sin(9.7 * t))
stem("rolling", tail + .24 * band(t, 520, 1900) * np.exp(-t * 1.8), 3.8, -25, .064, 1.45)

if len(sys.argv) > 1:
    write(sys.argv[1], mix * min(1., .86 / max(abs(mix))))
