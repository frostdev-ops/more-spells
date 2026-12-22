# SPDX-License-Identifier: MIT
"""Synthesize Orbital Strike's sound (Python and NumPy, no external samples).

Two groups. Six mono stems have a place in the world, and everyone near hears them. Two stereo ones play inside a player's own
head: "ride", the wind and the heartbeat of the caster's flight, and "front", the wall of air that reaches each player when the
dust does. The sequence is built around its silence: everything stops at HUSH, and again for the last tenth of a second.

Run from the repository root. Pass a path for a stereo reference mix at the cast timings, 75 m from the blast.
"""
from pathlib import Path
import sys
import wave
import numpy as np

RATE = 48000
# OrbitalStrike's beats and OrbitalShow.FrontMs(75), in seconds
GATE, BEAM, HUSH, PULSE, IMPACT, FRONT = .25, 2.5, 3.85, 4.25, 5.8, .667
rng = np.random.default_rng(23237)
audio = Path("audio")
audio.mkdir(exist_ok=True)
mix = np.zeros((RATE * 18, 2))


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


def ramp(t, start, end):
    v = np.clip((t - start) / (end - start), 0, 1)
    return v * v * (3 - 2 * v)


def wind(t, hz, width=.55):
    """Noise whose colour follows hz (an array): a crossfade over fixed bands an octave apart."""
    out = np.zeros_like(t)
    centres = 55 * 2. ** np.arange(8.)
    for c in centres:
        out += band(t, c * .72, c * 1.4) * np.exp(-(np.log2(hz / c) / (2 * width)) ** 2)
    return out


def horn(t, hz, bright):
    """A bank of detuned saws; bright (an array, hertz) is how far up they open."""
    out = np.zeros_like(t)
    for detune in (.994, 1, 1.007, 1.4983, 2.004):
        phase = np.cumsum(hz * detune) / RATE + rng.random()
        for n in range(1, 26):
            out += np.sin(2 * np.pi * n * phase) / n * np.exp(-(n * hz * detune / bright) ** 2) * (.6 if detune > 1.4 else 1)
    return out / out.std()


def space(x, seconds, wet, dark=2400):
    """The valley answers: noise that decays and loses its top, as long as the stem itself."""
    t = time(seconds)
    tail = band(t, 60, dark) * np.exp(-t * 6.9 / seconds) + .5 * band(t, 60, dark / 4) * np.exp(-t * 4 / seconds)
    tail[:round(.012 * RATE)] = 0
    n = 1 << (len(x) + len(tail)).bit_length()
    y = np.fft.irfft(np.fft.rfft(x, n) * np.fft.rfft(tail, n), n)[:len(x)]
    return x / (np.abs(x).max() + 1e-9) + wet * y / (np.abs(y).max() + 1e-9)


def write(path, samples):
    samples = np.atleast_2d(samples.T).T
    with wave.open(str(path), "wb") as wav:
        wav.setparams((samples.shape[1], 2, RATE, 0, "NONE", ""))
        wav.writeframes(np.rint(samples * 32767).astype("<i2").tobytes())


def stem(name, x, seconds, db, attack=.008, tail=.08, drive=1.):
    """Limits, fades and levels a stem, puts it in the reference mix at its time and writes it."""
    x = x.T if x.ndim == 2 and x.shape[0] == 2 else x
    t = time(len(x) / RATE)
    env = ramp(t, 0, attack) * ramp(t, t[-1], t[-1] - tail)
    x = np.tanh(drive * x / (3 * x.std())) * (env[:, None] if x.ndim == 2 else env)
    x *= 10 ** (db / 20) / np.sqrt(np.mean(x * x))
    x *= min(1., .81 / np.abs(x).max())
    at = round(seconds * RATE)
    mix[at:at + len(x)] += .88 * (x if x.ndim == 2 else x[:, None])
    write(audio / f"orbital-{name}.wav", x)


# The eclipse opens: a low horn that brightens, glass that converges on it, and the air drawn in after both. It is gone just
# before the lance strikes, as if the breath had caught.
t = time(2.25)
u = t / 2.25
brass = horn(t, 41 * 2 ** (.12 * u), 130 + 1500 * u ** 3)
glass = sum(osc(f * 2 ** (1.1 * (u - 1) * s), rng.random() * 6) for f, s in ((523, 1), (659, -.6), (784, .8), (1175, -.4), (1568, .5)))
gasp = band(t, 420, 5200) * u ** 5 * 1.5 + band(t, 38, 110) * (.2 + .5 * u)
stem("focus", space((.55 * brass * (.2 + u ** 1.5) + .1 * glass * u ** 2 + .55 * gasp) * ramp(t, 2.2, 2.1), 1.1, .35), GATE, -21, .2)

# The lance: a whip crack out of nowhere, and the ground under it.
t = time(.8)
f = 74 + 2300 * np.exp(-t * 17) + 390 * np.exp(-t * 52)
arc = osc(f, 1.4 * osc(f * 1.503)) + .42 * osc(2.007 * f)
crack = 1.5 * band(t, 1500, 12000) * np.exp(-t * 75) + .7 * band(t, 300, 2600) * np.exp(-t * 14)
floor = 1.3 * osc(34 + 120 * np.exp(-t * 19)) * np.exp(-t * 3.6)
stem("fire", space(.6 * arc * np.exp(-t * 6) + crack + floor, .5, .3), BEAM, -17, .0008)

# While it burns: a chord that beats, wound tighter and tighter. It stops with everything else.
t = time(1.42)
u = t / 1.42
f = 55 * 2 ** (.5 * u * u)
hum = horn(t, f, 500 + 900 * u) + .5 * osc(3.01 * f, 2.2 * osc(f * (6 + 9 * u) / 10))
hiss = band(t, 900, 6200) * (.5 + .5 * np.abs(osc(9 + 22 * u))) * (.35 + .4 * u)
stem("lance", (.8 * hum + .5 * hiss + .7 * osc(f / 2)) * (.6 + .4 * u) * ramp(t, 1.42, 1.36), BEAM, -21, .06, .05)

# The star falls: a scream coming down, the air tearing round it, louder all the way. Then nothing for a tenth of a second.
t = time(1.45)
u = t / 1.45
f = 1500 * 2 ** (-3.4 * u ** 1.4)
scream = osc(f, 1.3 * osc(f * .503)) + .5 * osc(f * 1.019, .7 * osc(f * .25)) + .35 * osc(f * 2.01)
tear = wind(t, 240 + 2600 * u ** 2) * (.7 + .3 * osc(17 + 26 * u))
stem("fall", (.42 * scream + .9 * tear + .5 * osc(38 + 20 * u)) * (.05 + u ** 2.2), PULSE, -19, .05, .018)

# Contact. The crack is short and bright; the weight comes from a sine that falls through the floor.
t = time(.99)
snap = 1.7 * band(t, 1800, 13000) * np.exp(-t * 60) + 1.2 * band(t, 260, 2400) * np.exp(-t * 11)
drop = 2.1 * osc(27 + 140 * np.exp(-t * 15)) * np.exp(-t * 1.9) + .9 * band(t, 30, 140) * np.exp(-t * 2.2)
stem("break", space(snap + drop, .9, .45), IMPACT, -13.5, .0008, .2, 1.7)

# What it leaves: the fireball's roar, the sky ring, the column boiling up, the valley's echoes, and seventeen falls of rock on the
# same clock as the dust they raise (OrbitalStrike.ReturnAt).
t = time(10.75)
roar = .8 * band(t, 28, 110) + .5 * band(t, 90, 340) + .18 * band(t, 300, 1300)
env = 1.15 * np.exp(-t * 1.1) + .42 * np.exp(-t * .38)
for start, fall, level in ((.12, .30, .7), (.42, .75, .8), (1.35, .8, .5), (2.3, 1.0, .38), (3.6, 1.4, .26)):
    env += level * ramp(t, start, start + .09) * np.exp(-np.maximum(t - start, 0) / fall)
boil = roar * env * (.8 + .2 * band(t, 1.5, 7).clip(-2, 2) / 2)
rocks = np.zeros_like(t)
for i in range(17):
    pos = round((4.65 + .20 * i) * RATE)
    sec = time(.72)
    rock = osc(48 + 85 * np.exp(-sec * 24) + rng.uniform(-9, 15))
    hit = (.8 * rock + .6 * band(sec, 65, 470)) * np.exp(-sec * 10)
    chips = band(sec, 700, 4600) * (.8 + np.sin(sec * rng.uniform(27, 83))) ** 2
    rocks[pos:pos + len(sec)] += (hit + .13 * chips * np.exp(-sec * 8)) * ramp(sec, 0, .003) * rng.uniform(.10, .42)
embers = band(t, 2500, 9000) * (rng.random(len(t)) < 5e-4) * 9 * ramp(t, 1, 2.5) * np.exp(-np.maximum(t - 2.5, 0) * .35)
stem("rolling", space(boil + rocks + .25 * np.convolve(embers, np.exp(-time(.004) * 1500), "same"), 2.6, .5, 1500), IMPACT, -20, .012, 1.8, 1.3)

# The caster's flight. The climb is a rush of air that thins out as the view gets there; at the hush only a heart is left; then the
# wind of the fall, faster than anything should be, until the cut.
t = time(5.7)
climb = ramp(t, .7, 1.65) * ramp(t, 2.7, 1.7)
high = ramp(t, 1.7, 2.6) * ramp(t, 3.9, 3.8)
v = np.clip((t - PULSE) / (IMPACT - PULSE), 0, 1)
beat = np.zeros_like(t)
for at, level in ((.35, .25), (.62, .16), (3.50, .4), (3.72, .28), (3.98, 1.), (4.2, .72)):
    s = np.maximum(t - at, 0)
    beat += level * (t >= at) * osc(38 + 34 * np.exp(-s * 30)) * np.exp(-s * 11) * ramp(s, 0, .006)
low = .8 * osc(30 + 34 * v) * v ** 1.5
buffet = 1 + .55 * v * osc(13 + 24 * v)
sides = []
for side in (0, 1):
    up = wind(t, 180 + 1500 * climb ** 1.5) * climb * (1 + .25 * osc(5 + 0 * t, side * 1.9))
    thin = wind(t, 520 + 170 * np.sin(1.7 * t + side)) * high * .16
    down = wind(t, 260 + 3400 * v ** 1.6) * (v ** 1.7 * 1.9) * (buffet if side else np.roll(buffet, 700))
    sides.append(.75 * up + thin + down + low + 1.5 * beat)
stem("ride", np.stack(sides), 0, -19, .02, .006, 1.2)

# The front arrives: a door of air, then grit and small stones past both ears.
t = time(2.8)
s = np.maximum(t - .05, 0)
door = 1.8 * osc(29 + 60 * np.exp(-s * 16)) * np.exp(-s * 3.2) * ramp(t, .035, .055)
sides = []
for side in (0, 1):
    lead = band(t, 90, 420) * ramp(t, 0, .05) * np.exp(-np.maximum(t - .05, 0) * 9)
    rush = wind(t, 180 + 2300 * np.exp(-s * 3.4)) * ramp(t, .03, .06) * np.exp(-s * 2.1)
    tick = (rng.random(len(t)) < .0011 * np.exp(-np.abs(t - .45) * 1.9)) * rng.standard_normal(len(t))
    grit = np.convolve(tick, np.exp(-time(.012) * 420) * rng.standard_normal(round(.012 * RATE)), "same")
    sides.append(door + .5 * lead + 1.15 * rush + 1.1 * grit)
stem("front", np.stack(sides), IMPACT + FRONT, -17.5, .012, .9, 1.4)

print(f"mix peak {np.abs(mix).max():.2f}")
if len(sys.argv) > 1:
    write(sys.argv[1], mix * min(1., .92 / np.abs(mix).max()))
