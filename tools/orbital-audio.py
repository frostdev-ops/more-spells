# SPDX-License-Identifier: MIT
"""Builds Orbital Strike's sounds from recordings of real things (Python, NumPy and ffmpeg; no synthesis, no instruments).

    python3 -I tools/orbital-audio.py SOURCES            writes audio/orbital-*.wav and .flac, prints each cue's volume for assets/cook.json
    python3 -I tools/orbital-audio.py SOURCES --fetch    downloads the recordings that are missing first (about 330 MB)
    python3 -I tools/orbital-audio.py SOURCES --mix F    also writes the whole soundtrack as the caster hears it, a stereo WAV

SOURCES is a folder with one folder for each name in RECORDINGS. The recordings are not in this repository. Each one is checked against its
SHA-256 first. All are in the public domain: works of NASA and the National Park Service, and recordings their authors gave away.

How it works: a() builds the whole soundtrack, layer by layer, at the spell's beats. Every layer belongs to one cue (part=...). cues() then gives
each layer the soundtrack's own fader, glue and level over time and cuts it, so the cues played together are the soundtrack again. What has a place
in the world is mono, the middle of the soundtrack. What it has at the sides goes into the cues that play in a player's own head.
A cue of up to one second is ready at once; a longer one is streamed and can start a little late. So each blow is two cues, its first second and
the rest, and the rest fades in under the first.

The beats are OrbitalStrike's (GateMs, BeamMs, HushMs, PulseMs, ImpactMs), and RINGS follows PulseHeight. Change them there, and here."""

import argparse
import functools
import hashlib
import os
import struct
import subprocess
import urllib.request
from typing import NamedTuple

import numpy as np

RATE = 48000


class Source(NamedTuple):
    file: str
    url: str
    sha256: str
    title: str
    author: str
    licence: str
    page: str
    bytes: str | None = None  # a part of a very large WAV, written with a header of its own: which bytes of it
    form: tuple | None = None  # and what they are: rate, channels, bytes in a sample


RECORDINGS = {
    "sls-pad2": Source(
        "1-AU-LMM01-0001-Artemis_II_Live_Launch_Coverage_Pad_CS2_orig_455-545s.wav",
        "https://images-assets.nasa.gov/audio/KSC-20260401-AU-LMM01-0001-Artemis_II_Live_Launch_Coverage_Pad_CS2/KSC-20260401-AU-LMM01-0001-Artemis_II_Live_Launch_Coverage_Pad_CS2~orig.wav",
        "80b4eaa6d91e9d437358a16788675102c2709dbd94288f418c507c7abd1fcced",
        "Artemis II launch, pad camera site 2",
        "NASA Kennedy Space Center",
        "public domain",
        "https://images.nasa.gov/details/KSC-20260401-AU-LMM01-0001-Artemis_II_Live_Launch_Coverage_Pad_CS2",
        "349445548-418565547",
        (192000, 1, 4),
    ),
    "sls-beach": Source(
        "-LMM01-0001-Artemis_II_Live_Launch_Coverage_South_Beach_orig_484-570s.wav",
        "https://images-assets.nasa.gov/audio/KSC-20260401-AU-LMM01-0001-Artemis_II_Live_Launch_Coverage_South_Beach/KSC-20260401-AU-LMM01-0001-Artemis_II_Live_Launch_Coverage_South_Beach~orig.wav",
        "10587f86d90845be8cfd076e0f6a1dcc5bfe87fc0760831d0ab46bf0f26ebf9d",
        "Artemis II launch, South Beach",
        "NASA Kennedy Space Center",
        "public domain",
        "https://images.nasa.gov/details/KSC-20260401-AU-LMM01-0001-Artemis_II_Live_Launch_Coverage_South_Beach",
        "371717548-437765547",
        (192000, 1, 4),
    ),
    "f9-pad": Source(
        "eX_Crew_13_Live_Launch_Coverage_Pad_UCS3_Landing-M26153_orig_243-275s.wav",
        "https://images-assets.nasa.gov/audio/KSC-20261001-AU-LMM01-0001-SpaceX_Crew_13_Live_Launch_Coverage_Pad_UCS3_Landing-M26153/KSC-20261001-AU-LMM01-0001-SpaceX_Crew_13_Live_Launch_Coverage_Pad_UCS3_Landing-M26153~orig.wav",
        "53b52664ae66fe397eff7a25f513d3c7b2281e77c6dbb4e5be98a110c57393e6",
        "SpaceX Crew-13 launch, pad UCS-3 microphone",
        "NASA Kennedy Space Center",
        "public domain",
        "https://images.nasa.gov/details/KSC-20261001-AU-LMM01-0001-SpaceX_Crew_13_Live_Launch_Coverage_Pad_UCS3_Landing-M26153",
        "69984044-79200043",
        (48000, 2, 3),
    ),
    "fh-landing": Source(
        "60830-AU-RTD01-0001-Roman_Space_Telescope_Live_Launch_Coverage_CH1_Causeway_CH2_Landing_Zone_2-M26246_orig.mp3",
        "https://images-assets.nasa.gov/audio/KSC-20260830-AU-RTD01-0001-Roman_Space_Telescope_Live_Launch_Coverage_CH1_Causeway_CH2_Landing_Zone_2-M26246/KSC-20260830-AU-RTD01-0001-Roman_Space_Telescope_Live_Launch_Coverage_CH1_Causeway_CH2_Landing_Zone_2-M26246~orig.mp3",
        "c0767694e83b3e499c4239fe83cff3f5eb8ec7eaaaf389e521ce164ed8fef32c",
        "Falcon Heavy launch of the Roman Space Telescope: causeway and Landing Zone 2",
        "NASA Kennedy Space Center",
        "public domain",
        "https://images.nasa.gov/details/KSC-20260830-AU-RTD01-0001-Roman_Space_Telescope_Live_Launch_Coverage_CH1_Causeway_CH2_Landing_Zone_2-M26246",
    ),
    "implosion": Source(
        "MSFC_Demolition_T_Stand_Dynamic_Test_Stand_Broll_wsound_orig.mp4",
        "https://images-assets.nasa.gov/video/MSFC_Demolition_T_Stand_Dynamic_Test_Stand_Broll_wsound/MSFC_Demolition_T_Stand_Dynamic_Test_Stand_Broll_wsound~orig.mp4",
        "1a0a1dbf2f68eddd500e1617165fc62f4d4065279f1a6b08d619a557a85bba53",
        "NASA Marshall implodes historic test stands (video with sound)",
        "NASA Marshall Space Flight Center",
        "public domain",
        "https://images.nasa.gov/details/MSFC_Demolition_T_Stand_Dynamic_Test_Stand_Broll_wsound",
    ),
    "dragons-mouth": Source(
        "yell-DragonsMouth.mp3",
        "https://www.nps.gov/nps-audiovideo/legacy/mp3/imr/avElement/yell-DragonsMouth.mp3",
        "29589f6c45d563cb1aeb9e754a074b11b5852bbe12ef50ec07e6aa439cdb8744",
        "Dragon's Mouth Spring",
        "NPS/David Restivo",
        "public domain",
        "https://www.nps.gov/yell/learn/photosmultimedia/sounds-dragonsmouth.htm",
    ),
    "hurricane-vent": Source(
        "yell-050101NorrisGeyserBasinPorcelainBasinOverlookingHurricaneVentBinaural0101.mp3",
        "https://www.nps.gov/nps-audiovideo/legacy/mp3/imr/avElement/yell-050101NorrisGeyserBasinPorcelainBasinOverlookingHurricaneVentBinaural0101.mp3",
        "ed29c2bd600d4eb5a54daec910eabf46b97056647071a490b7425db556363dcf",
        "Hurricane Vent, binaural",
        "NPS/Peter Comley",
        "public domain",
        "https://www.nps.gov/yell/learn/photosmultimedia/sounds-hurricanevent.htm",
    ),
    "maple-fire-1": Source(
        "yell-YELLMapleFire20160814T04ms3.mp3",
        "https://www.nps.gov/nps-audiovideo/legacy/mp3/imr/avElement/yell-YELLMapleFire20160814T04ms3.mp3",
        "15d698e6620f17e027b07b96f3dde2632f0e2dbf6d224dc939a6e86010d149d1",
        "Maple Fire, 1",
        "NPS/Jennifer Jerrett",
        "public domain",
        "https://www.nps.gov/yell/learn/photosmultimedia/sounds-fire.htm",
    ),
    "maple-fire-2": Source(
        "yell-YELLMapleFire20160814T08ms.mp3",
        "https://www.nps.gov/nps-audiovideo/legacy/mp3/imr/avElement/yell-YELLMapleFire20160814T08ms.mp3",
        "74247853563c3f244debfc7f578380817ef13be1102c2012108402cd633f830d",
        "Maple Fire, 2",
        "NPS/Jennifer Jerrett",
        "public domain",
        "https://www.nps.gov/yell/learn/photosmultimedia/sounds-fire.htm",
    ),
    "storm": Source(
        "Storm_thunderbolts.ogg",
        "https://commons.wikimedia.org/wiki/Special:FilePath/Storm_thunderbolts.ogg",
        "5c3b89ab57f640bca4483982b456e317c139aac8be47a5e11402afab55fabf94",
        "Storm, Thunderbolts",
        "stephan (PDSounds.org)",
        "public domain",
        "https://commons.wikimedia.org/wiki/File:Storm_thunderbolts.ogg",
    ),
    "hot-storm-2": Source(
        "Thunderstorm_after_hot_summer_day_17_minutes_02_of_04.ogg",
        "https://commons.wikimedia.org/wiki/Special:FilePath/Thunderstorm_after_hot_summer_day_17_minutes_02_of_04.ogg",
        "95048d5c2069324dc649b9bda89b2117706f561363bce62d8ce5d4f1efa05927",
        "Thunderstorm after hot Summer Day, 02 of 04",
        "stephan (PDSounds.org)",
        "public domain",
        "https://commons.wikimedia.org/wiki/File:Thunderstorm_after_hot_summer_day_17_minutes_02_of_04.ogg",
    ),
    "hot-storm-3": Source(
        "Thunderstorm_after_hot_summer_day_17_minutes_03_of_04.ogg",
        "https://commons.wikimedia.org/wiki/Special:FilePath/Thunderstorm_after_hot_summer_day_17_minutes_03_of_04.ogg",
        "436c4000052b50af84c6ee5ac2c7a614ceaf6280f37da920ddc40df43c853a62",
        "Thunderstorm after hot Summer Day, 03 of 04",
        "stephan (PDSounds.org)",
        "public domain",
        "https://commons.wikimedia.org/wiki/File:Thunderstorm_after_hot_summer_day_17_minutes_03_of_04.ogg",
    ),
    "rocks": Source(
        "Grinding_and_tapping_ro.ogg",
        "https://commons.wikimedia.org/wiki/Special:FilePath/Grinding_and_tapping_ro.ogg",
        "b12d320a30327099a661e4baecc2e23ffa5b8a03c9b60199783b24d74789a5ee",
        "Grinding and tapping Rocks",
        "stilgar (PDSounds.org)",
        "public domain",
        "https://commons.wikimedia.org/wiki/File:Grinding_and_tapping_ro.ogg",
    ),
}


def load(path, start=None, dur=None, ch=2, rate=RATE):
    cmd = (
        ["ffmpeg", "-v", "error"]
        + (["-ss", str(start)] if start is not None else [])
        + (["-t", str(dur)] if dur is not None else [])
    )
    cmd += ["-i", str(path), "-vn", "-ac", str(ch), "-ar", str(rate), "-f", "f32le", "-"]
    return np.frombuffer(subprocess.run(cmd, stdout=subprocess.PIPE, check=True).stdout, "<f4").reshape(-1, ch).astype(np.float64)


db = lambda v: 20 * np.log10(np.maximum(v, 1e-9))


HI = {"sls-pad2": 192000, "sls-beach": 192000}  # recorded at 192 kHz: slowed down, they still reach the top of hearing
FOLDER = "."

n_ = lambda s: int(round(s * RATE))
amp = lambda d: 10 ** (d / 20)


@functools.lru_cache(None)
def both(i, s, d, rate=48000):
    "An excerpt in stereo."
    return load(os.path.join(FOLDER, i, RECORDINGS[i].file), s, d, rate=rate)


@functools.lru_cache(None)
def raw(i, s, d, rate):
    x = both(i, s, d, rate)
    return x[:, int(np.argmax((x**2).sum(0)))]


def fftlen(n):
    k = 1 << int(np.ceil(np.log2(n)))
    return min([k] + [m * (k >> 4) for m in (9, 10, 12, 15) if m * (k >> 4) >= n])


def resamp(x, m):
    """x to m samples, band-limited: exact for factors of 4, otherwise eight times oversampled and interpolated."""
    L = len(x)
    p = min(L - 1, 1024)
    y = np.concatenate([2 * x[0] - x[p:0:-1], x, 2 * x[-1] - x[-2 : -p - 2 : -1]]) if p > 4 else x
    p = p if p > 4 else 0
    if m == 4 * L or L == 4 * m:
        q = fftlen(len(y) + 64)
        q += -q % 16
        X = np.fft.rfft(y, q)
        if m == 4 * L:
            Z = np.zeros(2 * q + 1, complex)
            Z[: len(X)] = X
            return np.fft.irfft(Z, 4 * q)[4 * p : 4 * p + m] * 4
        o = p % 4
        return np.fft.irfft(np.fft.rfft(y[o:], q)[: q // 8 + 1], q // 4)[(p - o) // 4 : (p - o) // 4 + m] / 4
    q = fftlen(len(y) + 64)
    X = np.fft.rfft(y, q)
    c = int(len(X) * min(1.0, m / L) * 0.97)
    X[c:] = 0
    Z = np.zeros(4 * q + 1, complex)
    Z[: len(X)] = X
    z = np.fft.irfft(Z, 8 * q) * 8
    return np.interp((p + np.arange(m) * L / m) * 8, np.arange(8 * (len(y) + 8)), z[: 8 * (len(y) + 8)])


def take(i, start, dur, speed=1.0, rev=False):
    """dur seconds of the result, played at speed (0.5 = an octave down, twice as slow), mono: the channel that has the sound."""
    fs = HI.get(i, 48000)
    x = raw(i, round(start, 4), round(dur * speed, 4), fs)
    m = n_(dur)
    x = x - x.mean()
    x = resamp(x, max(2, int(round(len(x) * 48000 / (fs * speed)))))
    x = np.pad(x[:m], (0, max(0, m - len(x))))
    return x[::-1].copy() if rev else x


def glide(i, start, dur, speeds):
    """Varispeed that changes over time: speeds = [(share of the time, speed)...]."""
    u = np.linspace(0, 1, n_(dur))
    v = np.exp(np.interp(u, [a for a, _ in speeds], np.log([b for _, b in speeds])))
    pos = np.cumsum(v) / RATE
    fs = 192000
    x = (
        raw(i, round(start, 4), round(pos[-1] + 0.05, 4), fs)
        if i in HI
        else resamp(raw(i, round(start, 4), round(pos[-1] + 0.05, 4), 48000), n_(round(pos[-1] + 0.05, 4)) * 4)
    )
    return np.interp(pos * fs, np.arange(len(x)), x)


def ramp(x, a=0.003, b=0.02):
    x = x.copy()
    k, l = max(1, n_(a)), max(1, n_(b))
    w = np.sin(np.linspace(0, np.pi / 2, k)) ** 2
    v = np.cos(np.linspace(0, np.pi / 2, l)) ** 2
    x[:k] *= w if x.ndim == 1 else w[:, None]
    x[-l:] *= v if x.ndim == 1 else v[:, None]
    return x


def env(x, pts, t0=0.0):
    """Gain in dB by time (seconds from the start of x), straight lines in dB."""
    t = t0 + np.arange(len(x)) / RATE
    g = amp(np.interp(t, [p[0] for p in pts], [p[1] for p in pts]))
    return x * (g if x.ndim == 1 else g[:, None])


def conv(x, h):
    n = fftlen(len(x) + len(h))
    f = lambda a, b: np.fft.irfft(np.fft.rfft(a, n) * np.fft.rfft(b, n), n)[: len(x) + len(h) - 1]
    if x.ndim == 1 and h.ndim == 1:
        return f(x, h)
    X = x if x.ndim == 2 else np.stack([x, x], 1)
    H = h if h.ndim == 2 else np.stack([h, h], 1)
    return np.stack([f(X[:, c], H[:, c]) for c in (0, 1)], 1)


G = np.fft.rfftfreq(32768, 1 / RATE)


@functools.lru_cache(None)
def fir(hp, lp, peaks, tilt):
    f = np.maximum(G, 1.0)
    m = np.zeros_like(f)
    if hp:
        m -= 10 * np.log10(1 + (hp[0] / f) ** (2 * hp[1]))
    if lp:
        m -= 10 * np.log10(1 + (f / lp[0]) ** (2 * lp[1]))
    for c, g, w in peaks:
        m += g * np.exp(-0.5 * (np.log2(f / c) / w) ** 2)
    m += tilt * np.log2(np.clip(f, 30, 16000) / 500)
    m = np.maximum(m, -110)
    c = np.fft.irfft(m * np.log(10) / 20)
    w = np.zeros_like(c)
    w[0] = w[len(c) // 2] = 1
    w[1 : len(c) // 2] = 2
    h = np.fft.irfft(np.exp(np.fft.rfft(c * w)))[:12000]
    h[-2000:] *= np.linspace(1, 0, 2000)
    return h


def eq(x, hp=None, lp=None, peaks=(), tilt=0.0):
    """Minimum phase, so nothing rings before a hit. hp/lp = (Hz, order), peaks = (Hz, dB, width in octaves)."""
    o = lambda v: (v, 2) if isinstance(v, (int, float)) else v
    return conv(x, fir(o(hp), o(lp), tuple(peaks), tilt))[: len(x)]


def sat(x, drive=0.0, bias=0.0, mix=1.0):
    """Warm overload, four times oversampled. drive in dB over a peak of 1."""
    if x.ndim == 2:
        return np.stack([sat(x[:, c], drive, bias, mix) for c in (0, 1)], 1)
    p = np.abs(x).max() + 1e-12
    y = resamp(x / p, len(x) * 4) * amp(drive)
    y = np.tanh(y + bias) - np.tanh(bias)
    y = resamp(y, len(x))
    y -= y.mean() * (bias != 0)
    return p * ((1 - mix) * x / p + mix * y / (np.abs(y).max() + 1e-12))


def follow(x, win, att, rel):
    m = np.abs(x).max(1) if x.ndim == 2 else np.abs(x)
    k = n_(win)
    q = int(np.ceil(len(m) / k))
    e = np.sqrt((np.pad(m, (0, q * k - len(m))).reshape(q, k) ** 2).mean(1))
    a, r = np.exp(-win / att), np.exp(-win / rel)
    o = np.empty(q)
    s = 0.0
    for j, v in enumerate(e):
        c = a if v > s else r
        s = c * s + (1 - c) * v
        o[j] = s
    return np.interp(np.arange(len(m)), (np.arange(q) + 0.5) * k, o)


def rmsmax(x, w):
    m = (x**2).mean(1) if x.ndim == 2 else x**2
    k = min(len(m), n_(w))
    c = np.concatenate([[0], np.cumsum(m)])
    return np.sqrt((c[k:] - c[:-k]).max() / k)


hit = lambda x, d: x * amp(d) / (rmsmax(x, 0.05) + 1e-12)

bed = lambda x, d: x * amp(d) / (rmsmax(x, 0.4) + 1e-12)


def pan(x, p):
    a = (p + 1) * np.pi / 4
    return np.stack([x * np.cos(a), x * np.sin(a)], 1) * np.sqrt(2)


def wide(a, b, mono=140.0, amount=1.0):
    """Two different stretches of the same sound left and right; the bass stays in the middle."""
    k = min(len(a), len(b))
    a, b = a[:k], b[:k]
    m = eq((a + b) * 0.7071, lp=(mono, 3))
    ha, hb = eq(a, hp=(mono, 3)), eq(b, hp=(mono, 3))
    c = (ha + hb) / 2
    return np.stack([m + amount * ha + (1 - amount) * c, m + amount * hb + (1 - amount) * c], 1)


@functools.lru_cache(None)
def space(rt=5.0, bright=0.35, low=1.15):
    """The valley at Marshall: the decay of the implosion, 88.7 to 96 s, flattened in colour and level and given a clean decay
    of rt seconds, longer for lows, shorter for highs. Two different stretches for left and right."""
    out = []
    for s in (88.75, 92.4):
        x = take("implosion", s, 3.55)
        q = n_(3.55)
        f = np.fft.rfftfreq(len(x), 1 / RATE)
        X = np.fft.rfft(x)
        lf = np.log2(np.maximum(f, 10))
        e = np.linspace(np.log2(10), np.log2(24000), 70)
        P = np.array(
            [np.abs(X[(lf >= a) & (lf < b)]).mean() if ((lf >= a) & (lf < b)).any() else np.nan for a, b in zip(e[:-1], e[1:])]
        )
        ok = ~np.isnan(P)
        X /= np.exp(np.interp(lf, ((e[:-1] + e[1:]) / 2)[ok], np.log(P[ok])))
        X[(f < 28) | (f > 15000)] = 0
        x = np.fft.irfft(X, len(x))
        x /= np.sqrt(np.maximum(conv(x * x, np.ones(4800) / 4800)[2400 : 2400 + len(x)], 0)) + 1e-9
        N = n_(rt * 1.05)
        o = n_(0.4)
        y = np.zeros(N + q)
        p = 0
        j = 0
        while p < N:
            z = (x if j % 2 == 0 else x[::-1]).copy()
            z[:o] *= np.sin(np.linspace(0, np.pi / 2, o))
            z[-o:] *= np.cos(np.linspace(0, np.pi / 2, o))
            y[p : p + q] += z
            p += q - o
            j += 1
        y = y[:N]
        t = np.arange(N) / RATE
        r = np.zeros(N)
        edges = (0, 160, 700, 2800, 24000)
        times = (rt * low, rt, rt * 0.7, rt * bright)
        F = np.fft.rfftfreq(N, 1 / RATE)
        Y = np.fft.rfft(y)
        prev = np.zeros_like(F)
        for hi, T in zip(edges[1:], times):
            c = 1 / (1 + (F / hi) ** 6) if hi < 24000 else np.ones_like(F)
            r += np.fft.irfft(Y * (c - prev), N) * np.exp(-6.91 * t / T)
            prev = c
        r *= 1 - np.exp(-t / 0.02)
        r = ramp(r, 0.002, 0.3)
        out.append(r / np.sqrt((r * r).sum()))
    return np.stack(out, 1)


def reverb(x, rt=5.0, wet=-10.0, pre=0.02, bright=0.35, hp=45.0, low=1.15):
    """Only the wet part, wet dB under the dry sound's energy."""
    y = conv(eq(x, hp=(hp, 2)), space(rt, bright, low))
    return np.concatenate([np.zeros((n_(pre), 2)), y]) * amp(wet)


class Track:
    def __init__(self, seconds):
        self.x = np.zeros((n_(seconds), 2))
        self.parts = {}

    def ride(self, pts):
        "The fader over the whole part: dB by time."
        self.x = env(self.x, pts)
        self.parts = {k: env(v, pts) for k, v in self.parts.items()}
        return self

    def add(self, t, x, g=0.0, part=None):
        "part: the in-game cue this layer belongs to (split.py); the sum is the same with or without it."
        x = np.stack([x, x], 1) if x.ndim == 1 else x
        a = n_(t)
        b = min(len(self.x), a + len(x))
        s = max(0, -a)
        if b > max(a, 0):
            self.x[max(a, 0) : b] += amp(g) * x[s : b - a]
            if part:
                self.parts.setdefault(part, np.zeros_like(self.x))[max(a, 0) : b] += amp(g) * x[s : b - a]
        return self


def clip(x, ceil=-1.5, knee=5.0):
    "Rounds off single peaks, four times oversampled: straight up to knee dB under the ceiling, then a curve that never passes it."
    c, k = amp(ceil), amp(ceil - knee)
    out = []
    for q in range(2):
        y = resamp(x[:, q], len(x) * 4)
        a = np.abs(y)
        y = np.where(a > k, np.sign(y) * (k + (c - k) * np.tanh((a - k) / (c - k))), y)
        out.append(resamp(y, len(x)))
    return np.stack(out, 1)


def limiter(x, ceil=-1.0, look=0.004, rel=0.12):
    """True-peak: measured four times oversampled; the gain moves slowly before the peak and recovers slowly after it."""
    c = amp(ceil)
    pk = np.zeros(len(x))
    for k in (0, 1):
        pk = np.maximum(pk, np.abs(resamp(x[:, k], len(x) * 4)).reshape(-1, 4).max(1))
    g = np.minimum(1, c * 0.985 / np.maximum(pk, 1e-9))
    L = n_(look)
    q = np.lib.stride_tricks.sliding_window_view(np.pad(g, (L, L), constant_values=1), 2 * L + 1).min(1)
    r = np.exp(-1 / (rel * RATE))
    B = 48
    o = np.empty(len(q) // B + 2)
    s = 1.0
    mn = np.pad(q, (0, len(o) * B - len(q)), constant_values=1).reshape(-1, B).min(1)
    rb = r**B
    for j, v in enumerate(mn):
        s = v if v < s else 1 - (1 - s) * rb if 1 - (1 - s) * rb < v else v
        o[j] = s
    h = np.minimum(np.repeat(o, B)[: len(q)], q)
    w = np.hanning(L + 2)[1:-1]
    w /= w.sum()
    h = conv(np.pad(h, (L // 2, L - L // 2 - 1), "edge"), w)[L - 1 : L - 1 + len(x)]
    return x * h[:, None]


# the star's height over the target as it falls: PulseHeight. It breaks a ring at each of these heights
RINGS = []
for h in (95, 80, 65, 49, 33, 17):
    u = np.linspace(0, 1, 20001)
    RINGS.append(4.25 + 1.55 * float(u[np.argmin(np.abs(110 * (1 - u * u * (0.55 + 0.45 * u)) - h))]))
STONES = [(10.45 + 0.2 * i, np.sin(i * 2.399963 + 0.22)) for i in range(17)]  # ReturnAt


GATE, BEAM, HUSH, FALL, CUT, HIT, FRONT, END = 0.25, 2.5, 3.85, 4.25, 5.70, 5.8, 6.47, 15.04
GAIN = 2.1000000000000014  # dB: brings the whole to -16 LUFS
MORE = 2.2  # seconds after the film's end, for the thunder to roll out
PEAK = 0.82  # of each file
# a little under the soundtrack (the game's codec adds to the peaks), then a quarter down: the owner found it a little loud
TRIM = amp(-0.8) * 0.75
rnd = np.random.default_rng(23237)


def roar(speed, dur, at=3141.0, wid=1.0):
    "The Falcon Heavy lifting off, heard from the landing zone: more than half its energy lies at 60 to 150 Hz."
    return wide(take("fh-landing", at, dur, speed), take("fh-landing", at + 17, dur, speed), 160, wid)


def boom(speed, dur, lp=None, drive=6):
    "Three sonic booms of a returning booster."
    x = ramp(take("fh-landing", 3535.606, dur, speed), 0.0005, dur * 0.6)
    x = eq(x, hp=(24, 2), lp=lp) if lp else eq(x, hp=(24, 2))
    return sat(x, drive)


EDGE = ((5200, 6, 1.0),)


def charges(dur=0.8, at=36.813, speed=1.0):
    return eq(ramp(take("implosion", at, dur, speed), 0.0003, dur * 0.7), peaks=EDGE)


def blast(speed, dur):
    return ramp(take("implosion", 58.135, dur, speed), 0.004, dur * 0.4)


def strike(at, dur, speed=1.0):
    return eq(ramp(take("storm", at, dur, speed), 0.0006, dur * 0.6), peaks=((5200, 4, 1.0),))


def thunder(i, at, dur, speed):
    x = both(i, at, round(dur * speed, 4))
    return np.stack([resamp(x[:, c] - x[:, c].mean(), n_(dur)) for c in (0, 1)], 1)


def knocks(n):
    "The n clearest knocks in the stone recording, at least 0.6 s apart."
    x = raw("rocks", 0.0, 49.0, 48000)
    k = 480
    e = db(np.abs(x[: len(x) // k * k]).reshape(-1, k).max(1) + 1e-4)
    j = e[3:] - np.maximum(np.maximum(e[2:-1], e[1:-2]), e[:-3])
    out = []
    for i in np.argsort(-j):
        if 30 < i < 4800 and all(abs(i - o) > 60 for o in out):
            out.append(int(i))
        if len(out) == n:
            return [(o + 3) * 0.01 - 0.004 for o in sorted(out)]


def stones(tr, g):
    K = knocks(len(STONES))
    for i, (t, p) in enumerate(STONES):
        s = rnd.uniform(0.62, 1.15)
        v = rnd.uniform(-9, 0) * (1 if i % 4 else 0.15)
        d = 0.9
        thud = hit(eq(ramp(take("implosion", 58.16 + 0.02 * (i % 5), 0.42, s), 0.002, 0.3), hp=(48, 2), lp=(420, 2)), -9)
        th2 = hit(eq(ramp(take("fh-landing", 3535.607, 0.5, 1.5 * s), 0.001, 0.4), hp=(45, 2), lp=(260, 2)), -9)
        grit = hit(eq(ramp(take("implosion", 116.9 + 0.21 * i, 0.8, 0.55 * s), 0.004, 0.6), hp=(160, 1), lp=(3200, 1)), -21)
        knock = hit(eq(ramp(take("rocks", round(K[i], 3), 0.5, 0.32 * s), 0.002, 0.4), hp=(70, 2)), -19)
        x = np.zeros((n_(d), 2))
        for y, q in ((thud, p * 0.5), (th2, p * 0.25), (grit, p * 0.9), (knock, p * 0.8)):
            x[: len(y)] += pan(y, q)
        tr.add(t, x, g + v, part="stone")


def a(more):
    "The soundtrack, before and after the black: two tracks, so that nothing rings into the silence. more: seconds after the film's end."
    pre, post = Track(END + more), Track(END + more)
    end = lambda x: ramp(x, 1 / RATE, 1.2) if more else x
    low = [(8.8 + more, -46)] if more else []
    # the sky gathers: wind, a cave that growls, thunder that comes closer; a deep thump as the star opens
    w = wide(take("sls-beach", 40, 4.0, 0.5), take("sls-beach", 62, 4.0, 0.5))
    w = np.stack([eq(w[:, c], hp=(70, 2), lp=(1500, 1)) for c in (0, 1)], 1)
    pre.add(
        0,
        env(bed(w, -20), [(0, -26), (0.3, -20), (0.75, -13), (1.8, 0), (2.45, 0), (2.6, -14), (3.85, -22), (4.25, -24)]),
        part="ride",
    )
    v = wide(take("hurricane-vent", 20, 3.6, 0.6), take("hurricane-vent", 50, 3.6, 0.6))
    pre.add(0.2, env(bed(v, -20), [(0, -30), (1.3, -3), (2.2, 0), (2.4, -20), (3.6, -30)]), part="ride")
    pre.add(GATE, hit(boom(0.42, 1.8, (190, 2), 9), -13), part="focus")
    pre.add(
        GATE,
        hit(eq(take("dragons-mouth", 52.6, 2.25, 0.62), hp=(35, 2)), -17) * np.linspace(0.25, 1, n_(2.25)) ** 1.2,
        part="focus",
    )
    th = thunder("hot-storm-2", 96.55, 2.4, 0.8)
    pre.add(
        0.3,
        env(
            bed(np.stack([eq(th[:, c], hp=(40, 2), lp=(900, 1)) for c in (0, 1)], 1), -16),
            [(0, -18), (1.0, -9), (2.15, 0), (2.4, -12)],
        ),
        part="focus",
    )
    r = take("storm", 88.455, 1.5, 0.75, rev=True)
    pre.add(2.47 - 1.5, env(hit(eq(r, hp=(60, 2), lp=(3500, 1)), -13), [(0, -34), (0.9, -14), (1.5, 0)]), part="focus")
    # the lance: a strike right overhead, then an engine at full thrust
    L = Track(3.2)
    L.add(0, pan(hit(strike(88.465, 1.1), -8.5), -0.1)).add(0.004, hit(boom(0.8, 0.9, (700, 1), 8), -9)).add(
        0.01, pan(hit(charges(0.5), -15), 0.2)
    )
    k = 1.36
    e = wide(glide("f9-pad", 5.2, k, [(0, 0.7), (1, 0.95)]), glide("f9-pad", 12.4, k, [(0, 0.7), (1, 0.95)]), 150)
    L.add(
        0,
        env(
            bed(np.stack([eq(e[:, c], hp=(45, 2), lp=(5200, 1), peaks=((95, 5, 0.6), (320, -3, 0.6))) for c in (0, 1)], 1), -14),
            [(0, -14), (0.12, -3), (0.6, -2.5), (1.3, 0), (1.35, -20), (1.36, -60)],
        ),
    )
    L.add(0, env(bed(roar(0.7, k), -15), [(0, -8), (0.3, 0), (1.3, 0), (1.36, -40)]))
    pre.add(BEAM, L.x, part="lance")
    pre.add(BEAM, reverb(L.x[: n_(1.6)], 1.6, -13, 0.03, 0.3), part="lance")
    # the fall: the same engines from far to very near, six cracks on the rings
    k = CUT - FALL
    c = [(0, -26), (0.35, -17), (0.75, -10.5), (1.1, -5), (1.45, 0)]
    f = wide(
        glide("sls-pad2", 27, k, [(0, 0.45), (0.6, 0.7), (1, 1.15)]),
        glide("sls-pad2", 48, k, [(0, 0.45), (0.6, 0.7), (1, 1.15)]),
        150,
    )
    pre.add(FALL, env(bed(np.stack([eq(f[:, q], hp=(40, 2), peaks=((110, 4, 0.6),)) for q in (0, 1)], 1), -14), c), part="fall")
    b = roar(0.85, k, 3150)
    pre.add(FALL, env(bed(sat(b, 4), -14), [(0, -30), (0.7, -12), (1.45, 0)]), part="fall")
    s = wide(glide("sls-beach", 50, k, [(0, 0.6), (1, 1.5)]), glide("sls-beach", 30, k, [(0, 0.6), (1, 1.5)]))
    pre.add(FALL, env(bed(np.stack([eq(s[:, q], hp=(300, 2), lp=(6500, 1)) for q in (0, 1)], 1), -19), c), part="ride")
    for j, t in enumerate(RINGS):
        x = (
            Track(0.5)
            .add(
                0,
                hit(
                    eq(strike((67.985, 88.465, 72.2, 88.465, 75.02, 91.9)[j], 0.4, 0.9 + 0.05 * j), hp=(110, 1), lp=(7000, 1)),
                    -13,
                ),
            )
            .add(0, hit(boom(1.35 - 0.07 * j, 0.35, (420, 2)), -12))
        )
        pre.add(t, pan(x.x[:, 0], (-0.5, 0.45, -0.35, 0.3, -0.2, 0)[j]), (-13, -10, -7.5, -5.5, -3.5, -2)[j], part="fall")
    # contact: charges and lightning for the edge, sonic booms for the blow, the deep ones a moment later
    H = Track(4.0)
    H.add(0, hit(charges(0.7), -6)).add(0, pan(hit(strike(88.466, 1.2), -7), 0.15)).add(
        0.012, pan(hit(strike(67.985, 1.2, 0.8), -11), -0.3)
    ).add(0, hit(boom(1.0, 1.2, (2500, 1), 8), -4))
    H.add(0.045, hit(boom(0.5, 2.2, (230, 2), 9), -4)).add(0.09, hit(boom(0.3, 2.8, (130, 2), 10), -6)).add(
        0.03, hit(sat(eq(blast(0.6, 1.6), hp=(35, 2), lp=(1800, 1)), 5), -6)
    )
    post.add(HIT, H.x, part="rolling")
    post.add(HIT, reverb(H.x[: n_(2.6)], 6.5, -7, 0.035, 0.32), part="rolling")
    th = thunder("hot-storm-3", 48.75, 8.8 + more, 0.62)
    post.add(
        5.9,
        end(
            env(
                bed(np.stack([eq(th[:, q], hp=(36, 2), lp=(1600, 1), peaks=((85, 4, 0.7),)) for q in (0, 1)], 1), -12),
                [(0, -14), (0.25, -1), (2.0, -3), (5, -10), (8.8, -20)] + low,
            )
        ),
        part="rolling",
    )
    th = thunder("hot-storm-2", 96.6, 8.5 + more, 0.8)
    post.add(
        6.6,
        end(
            env(
                bed(np.stack([eq(th[:, q], hp=(40, 2), lp=(1200, 1)) for q in (0, 1)], 1), -15),
                [(0, -12), (0.4, 0), (4, -8), (8.4, -20)] + low,
            )
        ),
        part="rolling",
    )
    fr = roar(0.6, 8.8 + more, 3143)
    post.add(
        5.85,
        end(
            env(
                bed(np.stack([eq(fr[:, q], hp=(34, 2), lp=(1100, 1)) for q in (0, 1)], 1), -13),
                [(0, -10), (0.3, -1), (1.4, -3), (3, -9), (6, -18), (8.8, -30)] + low,
            )
        ),
        part="rolling",
    )
    # the wall of dust reaches the player
    x = Track(3.2)
    x.add(0, hit(boom(0.7, 1.6, (320, 2), 8), -7))
    d = wide(
        glide("sls-beach", 44, 2.8, [(0, 1.3), (0.15, 1.0), (1, 0.45)]),
        glide("sls-beach", 58, 2.8, [(0, 1.2), (0.15, 0.95), (1, 0.45)]),
        130,
    )
    x.add(
        -0.0,
        env(
            bed(np.stack([eq(d[:, q], hp=(60, 2), lp=(4500, 1)) for q in (0, 1)], 1), -11),
            [(0, -9), (0.09, 0), (0.5, -5), (2.8, -26)],
        ),
    )
    g = wide(take("implosion", 117.0, 2.6, 0.8), take("implosion", 119.1, 2.6, 0.8))
    x.add(0.05, env(bed(np.stack([eq(g[:, q], hp=(400, 2)) for q in (0, 1)], 1), -22), [(0, -6), (0.2, 0), (2.6, -22)]))
    post.add(FRONT - 0.07, x.x, part="front")
    fi = wide(take("maple-fire-2", 46, 8.6 + more, 0.7), take("maple-fire-1", 20, 8.6 + more, 0.7))
    post.add(6.4, end(env(bed(fi, -21), [(0, -20), (1.2, 0), (5, -6), (8.6, -14)] + low)), part="rolling")
    stones(post, -6)
    for t, a, d, p, g in ((10.9, 52.86, 2.4, -0.6, -19), (12.35, 111.05, 2.6, 0.55, -21), (13.75, 107.55, 1.25, -0.2, -20)):
        post.add(
            t, reverb(pan(hit(eq(take("storm", a, d, 0.8), hp=(60, 2), lp=(1500, 1)), g), p), 3.0, 0, 0.05, 0.3), part="rolling"
        )
    pre.ride(
        [
            (0, -6),
            (0.25, -4),
            (0.55, -7),
            (0.9, -10),
            (1.6, -6),
            (2.45, -2.5),
            (2.5, -1.5),
            (3.0, -5),
            (3.83, -4.5),
            (3.88, -10),
            (4.02, -24),
            (4.24, -22),
            (4.32, -10),
            (4.9, -7.5),
            (5.66, -4.5),
        ]
    )
    post.ride(
        [
            (5.8, 3.5),
            (6.05, 3),
            (6.3, -4.5),
            (6.385, -6.5),
            (6.405, -0.5),
            (6.75, -1.5),
            (7.4, -5.5),
            (8.4, -8.5),
            (10.4, -12.5),
            (12.0, -15),
            (15, -19),
        ]
    )
    return pre, post


def layers():
    "Every part of A on its own at its final level: they add up to the finished mix."
    pre, post = a(MORE)
    n = len(pre.x)
    t = np.arange(n) / RATE
    b = CUT
    k = np.clip((b - t) / 0.035, 0, 1)
    k = (k * k * (3 - 2 * k))[:, None]
    P = {i: v * k for i, v in pre.parts.items()}
    for i, v in post.parts.items():
        v = v.copy()
        v[: n_(HIT) - 24] = 0
        P[i] = v
    lin = lambda x: np.stack([eq(x[:, c], hp=(26, 2)) for c in (0, 1)], 1) * (~((t >= b) & (t < HIT - 0.0005)))[:, None]
    P = {i: lin(v) for i, v in P.items()}
    X = sum(P.values())
    gc = amp(np.minimum(0, (-20 - db(follow(X, 0.001, 0.03, 0.25))) * 0.5))
    gc[: n_(0.08)] *= np.sin(np.linspace(0, np.pi / 2, n_(0.08))) ** 2
    w = n_(1.2)
    gc[-w:] *= np.cos(np.linspace(0, np.pi / 2, w)) ** 1.5
    P = {i: v * (gc * amp(GAIN))[:, None] for i, v in P.items()}
    X = sum(P.values())
    y = limiter(clip(X))
    r = y - X
    for i, m in (("lance", t < b), ("rolling", t >= b)):
        P[i] = P[i] + r * m[:, None]  # what the clip stage rounds off belongs to the two hits
    return P, y


def fade(t0, a, b, n):
    return np.clip((t0 + b - np.arange(n) / RATE) / (b - a), 0, 1)


def cues():
    P, y = layers()
    n = len(y)
    mid = lambda x: x.mean(1)
    side = lambda x: np.stack([(x[:, 0] - x[:, 1]) / 2, (x[:, 1] - x[:, 0]) / 2], 1)
    cut = lambda x, a, b, i=0.0, o=0.004: ramp(x[n_(a) : n_(b)], max(i, 1 / RATE), o)
    f1, f2 = fade(BEAM, 0.6, 0.95, n), fade(HIT, 0.62, 0.95, n)
    L, H = P["lance"], P["rolling"]
    C = {
        "focus": (GATE, cut(mid(P["focus"]), GATE, 2.75, 0.002, 0.05)),
        "fire": (BEAM, cut(mid(L) * f1, BEAM, BEAM + 0.96)),
        "lance": (BEAM, cut(mid(L) * (1 - f1), BEAM, 5.0, 0, 0.2)),
        "fall": (FALL, cut(mid(P["fall"]), FALL, 5.71, 0.004)),
        "break": (HIT, cut(mid(H) * f2, HIT, HIT + 0.96)),
        "rolling": (HIT, cut(mid(H) * (1 - f2), HIT, END + MORE - 0.05, 0, 0.3)),
        "ride": (0.0, cut(P["ride"] + side(P["focus"] + L + P["fall"]), 0, 5.71, 0.01)),
        "blow": (HIT, cut(side(H) * f2[:, None], HIT, HIT + 0.96)),
        "front": (6.40, cut(P["front"] + side(H) * (1 - f2)[:, None], 6.40, END + MORE - 0.05, 0.001, 0.3)),
    }
    return P, y, C


def stone_takes():
    K = knocks(len(STONES))
    o = []
    for j, s in enumerate((0.62, 0.72, 0.8, 0.9, 1.02, 1.15)):
        thud = hit(eq(ramp(take("implosion", 58.16 + 0.02 * (j % 5), 0.42, s), 0.002, 0.3), hp=(48, 2), lp=(420, 2)), -9)
        th2 = hit(eq(ramp(take("fh-landing", 3535.607, 0.5, 1.5 * s), 0.001, 0.4), hp=(45, 2), lp=(260, 2)), -9)
        grit = hit(
            eq(ramp(take("implosion", 116.9 + 0.21 * (2 * j + 1), 0.8, 0.55 * s), 0.004, 0.6), hp=(160, 1), lp=(3200, 1)), -21
        )
        knock = hit(eq(ramp(take("rocks", round(K[2 * j + 2], 3), 0.5, 0.32 * s), 0.002, 0.4), hp=(70, 2)), -19)
        x = np.zeros(n_(0.86))
        for v in (thud, th2, grit, knock):
            x[: len(v)] += v
        o.append(ramp(eq(x, hp=(30, 2)), 0.0005, 0.12))
    m = np.mean([db(rmsmax(v, 0.05)) for v in o])
    return [v * amp(m - db(rmsmax(v, 0.05))) / 1.0 for v in o]


def write(path, x, rng):
    y = np.clip(np.rint(x * 32767 + rng.random(x.shape) - rng.random(x.shape)), -32768, 32767).astype("<i2")
    ch = 1 if x.ndim == 1 else 2
    subprocess.run(
        [
            "ffmpeg",
            "-v",
            "error",
            "-y",
            "-f",
            "s16le",
            "-ar",
            "48000",
            "-ac",
            str(ch),
            "-i",
            "-",
            "-map_metadata",
            "-1",
            "-fflags",
            "+bitexact",
            "-flags:a",
            "+bitexact",
        ]
        + (["-c:a", "flac", "-compression_level", "12"] if path.endswith("flac") else ["-c:a", "pcm_s16le"])
        + [path],
        input=y.tobytes(),
        check=True,
    )


PLACE = {
    "focus": (130, 330, 74),
    "fire": (130, 330, 74),
    "lance": (130, 330, 74),
    "fall": (130, 330, 74),
    "break": (130, 330, 0.8),
    "rolling": (130, 330, 6),
}
STONE = (35, 170)


def returns():
    return [
        (
            4.65 + 0.2 * i,
            (32 + 35 * ((i * 0.381966 + 0.27) % 1)) * np.cos(i * 2.399963 + 0.22),
            (32 + 35 * ((i * 0.381966 + 0.27) % 1)) * np.sin(i * 2.399963 + 0.22),
        )
        for i in range(17)
    ]


def recordings(folder, fetch):
    """Checks every recording, and downloads what is missing when asked to."""
    for i, s in RECORDINGS.items():
        path = os.path.join(folder, i, s.file)
        if not os.path.exists(path):
            if not fetch:
                raise SystemExit(f"{path} is missing. --fetch downloads it from {s.page}")
            head = {"User-Agent": "orbital-audio/1.0"} | ({"Range": "bytes=" + s.bytes} if s.bytes else {})
            with urllib.request.urlopen(urllib.request.Request(s.url, headers=head), timeout=120) as r:
                data = r.read()
            if s.form:
                rate, ch, size = s.form
                form = struct.pack("<IHHIIHH", 16, 3 if size == 4 else 1, ch, rate, rate * ch * size, ch * size, 8 * size)
                data = (
                    b"RIFF"
                    + struct.pack("<I", 36 + len(data))
                    + b"WAVEfmt "
                    + form
                    + b"data"
                    + struct.pack("<I", len(data))
                    + data
                )
            os.makedirs(os.path.dirname(path), exist_ok=True)
            with open(path, "wb") as f:
                f.write(data)
        with open(path, "rb") as f:
            if hashlib.file_digest(f, "sha256").hexdigest() != s.sha256:
                raise SystemExit(f"{path} is not the recording this was made from (SHA-256)")


def check(C):
    """The mix in the game: every cue at its beat and volume, for a player near enough to hear all of it at full level."""
    m = np.zeros((n_(HIT + 14), 2))
    for t, x in C.values():
        m[n_(t) : n_(t) + len(x)] += (x if x.ndim == 2 else x[:, None]) * TRIM
    loud = lambda a, b: np.sqrt(np.mean(m[n_(a) : n_(b)] ** 2))
    for ok, promise in (
        (loud(CUT + 0.011, HIT - 0.001) == 0, "the last tenth of a second before contact is silent"),
        (loud(HIT, HIT + 0.4) >= 1.5 * loud(BEAM, BEAM + 0.4), "nothing is heavier than the hit"),
        (loud(4.05, 4.2) <= 0.1 * loud(3.4, 3.8), "the hush is quiet"),
        (np.abs(m).max() < 0.95, "there is headroom for the game's codec"),
    ):
        if not ok:
            raise SystemExit("The mix broke a promise: " + promise)


def main():
    global FOLDER
    p = argparse.ArgumentParser(description="Builds Orbital Strike's sounds from the recordings.")
    p.add_argument("sources")
    p.add_argument("--fetch", action="store_true", help="download the recordings that are missing")
    p.add_argument("--out", default="audio")
    p.add_argument("--mix", help="also write the whole soundtrack here")
    o = p.parse_args()
    FOLDER = o.sources
    recordings(o.sources, o.fetch)
    os.makedirs(o.out, exist_ok=True)
    rng = np.random.default_rng(11)
    P, y, C = cues()
    check(C)
    print("volume of each cue in assets/cook.json")
    for i, (t, x) in C.items():
        peak = np.abs(x).max()
        name = f"orbital-{i}.{'flac' if len(x) > RATE else 'wav'}"
        write(os.path.join(o.out, name), x * (PEAK / peak), rng)
        print(f"  {name:22s} {peak / PEAK * TRIM:.3f}   {len(x) * 1000 // RATE:6d} ms, from {t * 1000:.0f} ms")
    takes = stone_takes()
    peak = max(np.abs(x).max() for x in takes)
    # as loud, on the whole, as in the soundtrack, for a player 75 m from the target, wherever the stones come down
    want = np.mean([db(rmsmax(P["stone"][n_(t) : n_(t + 0.4)], 0.05)) for t, _ in STONES])
    has = db(rmsmax(takes[0], 0.05)) - db(peak) + db(PEAK)
    near = [np.clip((STONE[1] - np.hypot(75 - x, z)) / (STONE[1] - STONE[0]), 0.05, 1) for _, x, z in returns()]
    for j, x in enumerate(takes):
        write(os.path.join(o.out, f"orbital-stone-{j + 1}.wav"), x * PEAK / peak, rng)
    print(f"  orbital-stone (6 takes) {amp(want - has) / np.exp(np.mean(np.log(near))) * .72 * TRIM:.3f}")
    if o.mix:
        write(o.mix, y[: n_(END)], rng)


if __name__ == "__main__":
    main()
