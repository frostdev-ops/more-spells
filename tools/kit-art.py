# SPDX-License-Identifier: MIT
"""Paints the library's drawn sprites, neutral white and grey: kit-spike (a thorn or an icicle), kit-ribbon (a streaked band) and kit-fork
(sixteen forks of lightning, 4 x 4: played over a tenth of a second they flicker).

And its sheets, for quads that lie still in the world instead of facing the eye: kit-ring (the front of a wave, seen from above), kit-sigil and
kit-star (the outer and the inner half of a sign), kit-swirl (a third of a turn of wind in sixteen pictures, which goes on for ever), kit-beam
(a beam from end to end, running up the picture), kit-bolt (eight bolts of lightning side by side), and those that lie on the ground:
kit-cracks with kit-heat, the glow in them, kit-ash with kit-embers, kit-rime, and kit-pool with kit-gleam, the light that plays on it (sixteen
pictures, for ever). And kit-clod, a lump of earth that tumbles, and kit-kick, the earth a blow throws up: grains in jets that the air stops,
tears and carries off.

  python3 -I tools/kit-art.py [vfx folder [names without "kit-"]]
"""
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter


def noise(x, seed, period):
    """Smooth, periodic value noise."""
    r = np.random.default_rng(seed).random(period)
    i = np.floor(x).astype(int)
    f = x - i
    f = f * f * (3 - 2 * f)
    return r[i % period] * (1 - f) + r[(i + 1) % period] * f


def save(path, light, a):
    """light: linear, 0 to 1."""
    srgb = np.where(light <= 0.0031308, light * 12.92, 1.055 * np.clip(light, 0, 1) ** (1 / 2.4) - 0.055)
    im = (np.stack([srgb, srgb, srgb, np.clip(a, 0, 1)], -1).clip(0, 1) * 255 + 0.5).astype(np.uint8)
    im[..., :3] &= np.where(im[..., 3:] == 0, 254, 255).astype(np.uint8)      # an odd colour would cook to an alpha of 1/255
    Image.fromarray(im, "RGBA").save(path, optimize=True)


def shine(path, a):
    """For what is only ever added to the scene: colour and alpha share the light, so that it has fine steps in the dark as well. In alpha alone one
    step is 1/255; times an intensity of 10 that draws lines round a glow at night. The last of a glow runs out softly."""
    a = np.clip(a, 0, 1)
    a = np.sqrt(a * a / (a + 0.006) * 1.006)
    save(path, a, a)


def grid(n):
    v = (np.arange(n) + 0.5) / n * 2 - 1
    return np.meshgrid(v, v)


def spike(n=256):
    """Root at the bottom, point at the top, bent a little. Three long facets and a bright ridge."""
    x, y = grid(n)
    h = (1 - y) / 2                                                  # 0 at the root
    mid = 0.10 * np.sin(h * 2.4) - 0.05 + 0.02 * (noise(h * 9, 2, 9) - 0.5)
    half = 0.40 * (1 - h) ** 0.82 * (1 + 0.16 * (noise(h * 7, 3, 7) - 0.5)) + 0.008
    u = (x - mid) / half
    a = np.clip((1 - np.abs(u)) * half * n / 2 / 1.5, 0, 1) * np.clip((1 - h) / 0.02, 0, 1) * np.clip(h / 0.05, 0, 1)
    ridge = -0.22 + 0.3 * (noise(h * 5, 4, 5) - 0.5)
    face = np.where(u < ridge, 0.60, np.where(u < 0.45, 0.30, 0.14))
    light = face * (0.70 + 0.45 * h) + 0.75 * np.exp(-((u - ridge) / 0.07) ** 2) + 0.30 * np.exp(-((np.abs(u) - 0.96) / 0.06) ** 2)
    light += 0.16 * (noise(h * 31 + u * 2, 5, 31) - 0.5)
    save(OUT / "kit-spike.png", np.clip(light, 0.02, 1), a)


def ribbon(n=256):
    """Parallel hairs of light along y with soft ends, so stretched pieces run into one another."""
    x, y = grid(n)
    ends = np.clip((1 - np.abs(y)) / 0.45, 0, 1)
    ends = ends * ends * (3 - 2 * ends)
    u = x + 0.035 * np.sin(y * 2.3)
    hair = 0.55 * noise((u + 1) * 9, 7, 19) ** 2.2 + 0.45 * noise((u + 1) * 26, 8, 53) ** 3
    hair *= 0.62 + 0.55 * noise((y + 1) * 3 + 4 * noise((u + 1) * 12, 9, 25), 10, 11)
    body = np.clip(1 - np.abs(x), 0, 1) ** 1.3
    core = 0.75 * np.exp(-((u - 0.05) / 0.055) ** 2)
    save(OUT / "kit-ribbon.png", np.ones((n, n)), np.clip((hair * body * 1.25 + core) * ends, 0, 1))


def crooked(rng, a, b, depth, sway):
    """From a to b by halves, each half pushed aside by sway (one number, or one for every halving): the points of a crooked line."""
    line = [np.array(a, float), np.array(b, float)]
    for k in range(depth):
        much = sway[k] if isinstance(sway, tuple) else sway
        new = [line[0]]
        for p, q in zip(line, line[1:]):
            d = q - p
            new += [(p + q) / 2 + np.array([-d[1], d[0]]) * rng.normal(0, much), q]
        line = new
    return line


def near(x, y, line):
    """Distance to a crooked line, and how far along it that is (0 to 1)."""
    best, where = np.full_like(x, 9.0), np.zeros_like(x)
    n = len(line) - 1
    for i, (p, q) in enumerate(zip(line, line[1:])):
        d = q - p
        u = np.clip(((x - p[0]) * d[0] + (y - p[1]) * d[1]) / max(d @ d, 1e-9), 0, 1)
        r = np.hypot(x - p[0] - u * d[0], y - p[1] - u * d[1])
        where, best = np.where(r < best, (i + u) / n, where), np.minimum(best, r)
    return best, where


def fork(n=1024, cells=4):
    """Lightning from the bottom to the top of its picture, with branches that leave it upwards."""
    c = n // cells
    x, y = grid(c)
    y = -y
    book = np.zeros((n, n))
    for k in range(cells * cells):
        rng = np.random.default_rng(100 + k)
        trunk = crooked(rng, (0, -0.96), (rng.uniform(-0.25, 0.25), rng.uniform(0.70, 0.95)), 5, 0.17)
        lines = [(trunk, 1.0, 1.0)]
        for _ in range(rng.integers(3, 6)):
            at = trunk[rng.integers(5, len(trunk) - 6)]
            turn, far = rng.choice((-1, 1)) * rng.uniform(0.35, 1.0), rng.uniform(0.25, 0.62)
            to = np.clip(at + far * np.array([np.sin(turn), np.cos(turn)]), -0.92, 0.92)
            lines.append((crooked(rng, at, to, 4, 0.16), rng.uniform(0.45, 0.75), 0.0))
        a = np.zeros((c, c))
        for line, strong, whole in lines:
            r, u = near(x, y, line)
            thick = 0.013 * strong * (1.15 - 0.55 * u if whole else 1.0 - 0.8 * u)
            fade = 1 - 0.35 * u if whole else 1 - 0.75 * u
            a = np.maximum(a, (np.exp(-(r / thick) ** 2) + 0.26 * np.exp(-r / 0.045)) * strong * fade)
        edge = np.clip((1 - np.maximum(abs(x), abs(y))) / 0.10, 0, 1)
        book[k // cells * c:k // cells * c + c, k % cells * c:k % cells * c + c] = np.clip(a, 0, 1) * edge
    shine(OUT / "kit-fork.png", book)


def ring(n=1024):
    """The front of a wave from above: a thin bright edge, and behind it, towards the middle, what it drags along."""
    x, y = grid(n)
    r, a = np.hypot(x, y), np.arctan2(y, x) / (2 * np.pi) % 1
    front = 0.90 + 0.006 * (noise(a * 9, 21, 9) - 0.5) + 0.004 * (noise(a * 31, 22, 31) - 0.5)
    back = np.clip(front - r, 0, 1)
    line = np.exp(-((r - front) / 0.0065) ** 2) * (0.65 + 0.35 * noise(a * 23, 23, 23))
    halo = 0.30 * np.exp(-np.abs(r - front) / np.where(r > front, 0.014, 0.05))
    hair = noise(a * 420 + 3 * back, 24, 420) ** 3 * noise(a * 60, 25, 60) + 0.5 * noise(a * 170, 26, 170) ** 4
    drag = (r < front) * hair * np.exp(-back / (0.05 + 0.16 * noise(a * 47, 27, 47))) * 0.9
    save(OUT / "kit-ring.png", np.ones((n, n)), np.clip(line + halo + drag, 0, 1) * np.clip((0.99 - r) / 0.05, 0, 1))


class Pen:
    """Draws thin lines four times too large, then makes them small and lets them glow."""

    def __init__(self, n, scale=4):
        self.n, self.k = n, n * scale
        self.im = Image.new("L", (self.k, self.k))
        self.d = ImageDraw.Draw(self.im)

    def at(self, r, a):
        return self.k / 2 * (1 + r * np.sin(a)), self.k / 2 * (1 - r * np.cos(a))

    def line(self, points, thick, light=1.0):
        w = max(round(thick * self.k / 2), 1)
        self.d.line([tuple(p) for p in points], fill=round(255 * light), width=w, joint="curve")

    def circle(self, r, thick, light=1.0, centre=(0, 0), filled=False):
        c, w = self.k / 2, max(round(thick * self.k / 2), 1)
        x, y, q = c * (1 + centre[0]), c * (1 - centre[1]), c * r
        box = (x - q, y - q, x + q, y + q)
        self.d.ellipse(box, fill=round(255 * light) if filled else None, outline=round(255 * light), width=w)

    def done(self, name, glow=(0.35, 0.35), ground=0, shines=True):
        thin = self.im.resize((self.n, self.n), Image.LANCZOS)
        a = np.asarray(thin, float) / 255
        near_, far = (np.asarray(thin.filter(ImageFilter.GaussianBlur(b * self.n / 1024)), float) / 255 for b in (4, 16))
        x, y = grid(self.n)
        a = np.clip(a + glow[0] * near_ + glow[1] * far + ground, 0, 1) * np.clip((0.995 - np.hypot(x, y)) / 0.04, 0, 1)
        shine(OUT / name, a) if shines else save(OUT / name, np.ones((self.n, self.n)), a)


def sigil(n=1024):
    """The outer half of a sign: rings, a scale, and twenty-one letters that nobody can read."""
    rng, pen = np.random.default_rng(7), Pen(n)
    for r, thick, light in ((0.93, 0.010, 1), (0.895, 0.004, 0.7), (0.72, 0.007, 1), (0.695, 0.003, 0.6)):
        pen.circle(r, thick, light)
    for i in range(126):
        a = 2 * np.pi * i / 126
        pen.line([pen.at(0.895, a), pen.at(0.873 if i % 6 else 0.850, a)], 0.004, 0.8)
    for i in range(21):
        a = 2 * np.pi * (i + 0.5) / 21
        put = lambda u, v: pen.at(0.785 + 0.044 * v, a + 0.052 * u)             # u across, v up; both from -1 to 1
        stem = rng.choice((-0.6, 0.0, 0.6))
        pen.line([put(stem, -1), put(stem, 1)], 0.0085)
        for _ in range(rng.integers(2, 4)):
            v = rng.choice((-1, -0.35, 0.35, 1))
            side = -np.sign(stem) if stem else rng.choice((-1, 1))
            to = (np.clip(stem + side * rng.uniform(0.7, 1.3), -1, 1), np.clip(v + rng.choice((-0.65, 0.65)), -1, 1))
            pen.line([put(stem, v), put(*to)], 0.0085)
            if rng.random() < 0.35:
                pen.line([put(*to), put(to[0], np.clip(to[1] - 0.7, -1, 1))], 0.0085)
        if rng.random() < 0.4:
            q = put(-stem if stem else 0.8, 0.0)
            pen.circle(0.008, 0.008, 1, (q[0] / (pen.k / 2) - 1, 1 - q[1] / (pen.k / 2)), True)
    for i in range(7):                                                            # seven thorns that point out of it
        a = 2 * np.pi * i / 7
        pen.line([pen.at(0.93, a - 0.05), pen.at(0.985, a), pen.at(0.93, a + 0.05)], 0.007)
    pen.done("kit-sigil.png")


def star(n=1024):
    """The inner half: a star with seven points, a circle on each, and an eye."""
    pen = Pen(n)
    out = [2 * np.pi * i / 7 for i in range(7)]
    for skip, thick, light in ((3, 0.010, 1), (2, 0.005, 0.65)):
        for i in range(7):
            pen.line([pen.at(0.84, out[i]), pen.at(0.84, out[(i + skip) % 7])], thick, light)
    for a in out:
        c = (0.84 * np.sin(a), 0.84 * np.cos(a))
        pen.circle(0.085, 0.009, 1, c)
        pen.circle(0.052, 0.004, 0.7, c)
        pen.circle(0.020, 0.02, 1, c, True)
        b = a + np.pi / 7
        pen.line([pen.at(0.50, b - 0.10), pen.at(0.58, b), pen.at(0.50, b + 0.10), pen.at(0.42, b), pen.at(0.50, b - 0.10)], 0.006, 0.9)
    for r, thick, light in ((0.33, 0.009, 1), (0.30, 0.004, 0.7), (0.13, 0.006, 1)):
        pen.circle(r, thick, light)
    for i in range(28):
        a = 2 * np.pi * i / 28
        pen.line([pen.at(0.30, a), pen.at(0.27 if i % 4 else 0.17, a)], 0.004, 0.8)
    pen.done("kit-star.png")


def swirl(n=1024, cells=4):
    """Three gusts that chase each other in a ring, sixteen pictures for a third of a turn: the last one leads into the first."""
    c = n // cells
    x, y = grid(c)
    r, a0 = np.hypot(x, y), np.arctan2(y, x)
    rng = np.random.default_rng(31)
    threads = [(rng.uniform(0.56, 0.90), rng.uniform(0, 0.55), rng.uniform(1.1, 1.9), rng.uniform(0.25, 1.0), rng.uniform(0.008, 0.020), rng.uniform(-0.05, 0.05)) for _ in range(9)]
    threads[0] = (0.80, 0.0, 1.9, 1.0, 0.026, 0.03)
    book = np.zeros((n, n))
    for k in range(cells * cells):
        a = np.zeros((c, c))
        for at, late, long_, light, thick, drift in threads:
            back = (k / 16 * 2 * np.pi / 3 - late - a0) % (2 * np.pi / 3)             # how far behind its head, in radians
            u = back / min(long_, 2.05)
            way = at + drift * u + 0.012 * np.sin(5 * back + 9 * at)
            shape = np.clip(1 - u, 0, 1) ** 1.3 * np.clip(back / 0.10, 0, 1)
            a += light * shape * (np.exp(-((r - way) / (thick * (1 - 0.5 * np.clip(u, 0, 1)))) ** 2) + 0.16 * np.exp(-np.abs(r - way) / 0.05))
        book[k // cells * c:k // cells * c + c, k % cells * c:k % cells * c + c] = np.clip(a, 0, 1) * np.clip((0.98 - r) / 0.06, 0, 1)
    shine(OUT / "kit-swirl.png", book)


def beam(w=256, h=1024):
    """A beam from the bottom to the top of its picture: a hard core, threads that wind about it, a soft edge."""
    x, y = np.meshgrid((np.arange(w) + 0.5) / w * 2 - 1, (np.arange(h) + 0.5) / h)
    core = np.exp(-(x / (0.055 + 0.02 * noise(y * 23, 41, 23))) ** 2)
    a = core + 0.30 * np.exp(-np.abs(x) / 0.12)
    rng = np.random.default_rng(42)
    for i in range(9):
        turns, phase, far = rng.integers(2, 6), rng.uniform(0, 7), rng.uniform(0.16, 0.62)
        way = far * np.sin(2 * np.pi * turns * y + phase) * (0.55 + 0.45 * noise(y * 7, 50 + i, 7))
        depth = 0.5 + 0.5 * np.cos(2 * np.pi * turns * y + phase)
        thin = 0.010 + 0.014 * noise(y * 11, 60 + i, 11)
        a += (0.20 + 0.75 * depth) * noise(y * 9, 70 + i, 9) * np.exp(-((x - way) / thin) ** 2) * (1 - 0.5 * far)
    streak = noise((x + 1) * 24, 80, 48) ** 3 * noise(y * 6 + 5 * x, 81, 32)
    a += 0.45 * streak * np.exp(-(x / 0.42) ** 2)
    ends = np.clip(y / 0.05, 0, 1) * np.clip((1 - y) / 0.03, 0, 1)
    shine(OUT / "kit-beam.png", np.clip(a, 0, 1) * ends * np.clip((1 - np.abs(x)) / 0.2, 0, 1))


def bolt(cells=8, w=256, h=1024):
    """Eight bolts from the bottom to the top, each with forks that leave it upwards. A picture is four times as high as wide."""
    x, y = np.meshgrid((np.arange(w) + 0.5) / w * 2 - 1, 4 - (np.arange(h) + 0.5) / h * 8)
    book = np.zeros((h, w * cells))
    for k in range(cells):
        rng = np.random.default_rng(300 + k)
        while True:         # one that stays inside the picture
            trunk = crooked(rng, (0, -3.96), (0, 3.96), 7, (0.045, 0.07, 0.10, 0.13, 0.15, 0.15, 0.15))
            if max(abs(q[0]) for q in trunk) < 0.62:
                break
        lines = [(trunk, 1.0, 1.0)]
        for _ in range(rng.integers(6, 9)):
            at = trunk[rng.integers(8, len(trunk) - 16)]
            turn, far = rng.choice((-1, 1)) * rng.uniform(0.25, 0.8), rng.uniform(0.5, 1.5)
            to = np.clip(at + far * np.array([np.sin(turn), np.cos(turn)]), (-0.9, -3.9), (0.9, 3.9))
            branch = crooked(rng, at, to, 4, 0.15)
            lines.append((branch, rng.uniform(0.40, 0.70), 0.0))
            if rng.random() < 0.6:
                p = branch[rng.integers(4, 12)]
                lines.append((crooked(rng, p, np.clip(p + far * 0.45 * np.array([-np.sin(turn), np.cos(turn)]), (-0.9, -3.9), (0.9, 3.9)), 3, 0.16), 0.32, 0.0))
        a = np.zeros((h, w))
        for line, strong, whole in lines:
            r, u = near(x, y, line)
            thick = 0.030 * strong * (1.0 if whole else 1.0 - 0.75 * u)
            fade = 1.0 if whole else 1 - 0.8 * u
            a = np.maximum(a, (np.exp(-(r / thick) ** 2) + 0.17 * np.exp(-r / 0.10)) * strong * fade)
        book[:, k * w:k * w + w] = np.clip(a, 0, 1) * np.clip((1 - np.abs(x)) / 0.12, 0, 1) * np.clip((4 - np.abs(y)) / 0.10, 0, 1)
    shine(OUT / "kit-bolt.png", book)


def cracks(n=1024):
    """The ground torn open from the middle: wide there, hair-thin at the rim, with forks and a few cracks that run across."""
    rng, pen = np.random.default_rng(19), Pen(n)
    at = lambda q: (pen.k / 2 * (1 + q[0]), pen.k / 2 * (1 - q[1]))

    def tear(a, b, thick, end, depth, sway=(0.10, 0.11, 0.12, 0.13, 0.14)):
        line = crooked(rng, a, b, depth, sway)
        for i, (p, q) in enumerate(zip(line, line[1:])):
            w = (thick + (end - thick) * i / (len(line) - 1)) * rng.uniform(0.65, 1.35)
            pen.line([at(p), at(q)], w)
            x, y = at(q)
            pen.d.ellipse([x - w * pen.k / 4, y - w * pen.k / 4, x + w * pen.k / 4, y + w * pen.k / 4], fill=255)
        return line

    mains = []
    for i in range(9):
        a, far = 2 * np.pi * (i + rng.uniform(-0.28, 0.28)) / 9, rng.uniform(0.70, 0.95)
        way = lambda t, r: np.array([np.sin(t), np.cos(t)]) * r
        main = tear(way(a, 0.015), way(a + rng.uniform(-0.12, 0.12), far), 0.040, 0.004, 5)
        mains.append(main)
        for _ in range(rng.integers(3, 6)):
            j = rng.integers(6, len(main) - 5)
            p, r = main[j], np.hypot(*main[j])
            t = np.arctan2(*p) + rng.choice((-1, 1)) * rng.uniform(0.35, 0.9)
            to = p + way(t, rng.uniform(0.35, 0.75) * (1.05 - r))
            fork_ = tear(p, to * min(1, 0.93 / max(np.hypot(*to), 0.01)), 0.020 * (1.1 - r), 0.003, 4)
            if rng.random() < 0.7:
                q = fork_[rng.integers(4, 12)]
                tear(q, q + way(t + rng.choice((-1, 1)) * rng.uniform(0.6, 1.1), rng.uniform(0.06, 0.16)), 0.008, 0.002, 3)
    for i in range(9):                                                             # from one to the next, a third to two thirds out
        if rng.random() < 0.75:
            j = rng.integers(8, 20)
            tear(mains[i][j], mains[(i + 1) % 9][np.clip(j + rng.integers(-3, 4), 4, 28)], 0.012, 0.006, 4)
    pen.done("kit-cracks.png", (0.12, 0.10), shines=False)


def lumps(n, size, rng, octaves=5):
    """Uneven clouds that don't repeat, about -1 to 1; size: of the largest lump, in pixels."""
    fy, fx = np.fft.fftfreq(n)[:, None], np.fft.rfftfreq(n)[None]
    out = np.zeros((n, n))
    for i in range(octaves):
        s = 0.35 * size / 2 ** i
        a = np.fft.irfft2(np.fft.rfft2(rng.normal(size=(n, n))) * np.exp(-2 * (np.pi * s) ** 2 * (fx * fx + fy * fy)), (n, n))
        out += a / (2 * a.std()) * 0.58 ** i
    return out


def step(x, a, b):
    x = np.clip((x - a) / (b - a), 0, 1)
    return x * x * (3 - 2 * x)


def heat(n=1024):
    """What still glows in the cracks of kit-cracks.png (which has to be there): only where they are wide, here more, there less, with a little
    light on their sides."""
    x, y = grid(n)
    deep = Image.open(OUT / "kit-cracks.png").getchannel("A").resize((n, n))
    soft = lambda a, r: np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r)), float) / 255
    core = step(soft(np.asarray(deep, float) / 255, 3), 0.38, 0.90)
    core *= step(lumps(n, 110, np.random.default_rng(31)), -0.85, 0.35) * (1 - 0.9 * step(np.hypot(x, y), 0.30, 0.98))
    a = np.clip(core + 0.55 * soft(core, 7) + 0.35 * soft(core, 24), 0, 1)
    save(OUT / "kit-heat.png", a, a)


def embers(n=1024):
    """A bed of coals: the gaps between them glow, but only in patches, most of them near the middle."""
    rng, (x, y) = np.random.default_rng(12), grid(n)
    wx, wy, a = x + 0.035 * lumps(n, 150, rng), y + 0.035 * lumps(n, 150, rng), np.zeros((n, n))
    warm = step(0.60 * lumps(n, 125, rng) + 0.90 - 0.95 * np.hypot(x, y) ** 1.6, 0.30, 1.10)
    for count, wide, much in ((560, 0.011, 1.0), (1500, 0.006, 0.45)):
        first, second, mine = np.full((n, n), 9.0), np.full((n, n), 9.0), np.zeros((n, n))
        for px, py, light in zip(rng.uniform(-1.1, 1.1, count), rng.uniform(-1.1, 1.1, count), rng.random(count)):
            d = np.hypot(wx - px, wy - py)
            nearer = d < first
            second = np.where(nearer, first, np.minimum(second, d))
            first, mine = np.where(nearer, d, first), np.where(nearer, light, mine)
        a += much * (1.5 * np.exp(-((second - first) / wide) ** 1.2) * warm ** 1.3 + 0.20 * mine * np.exp(-(second - first) / 0.05) * warm ** 3)
    a = 1 - np.exp(-1.4 * (a + 0.10 * warm ** 4) * step(1 - np.hypot(x, y), 0, 0.12))
    save(OUT / "kit-embers.png", a, a)


def rime(n=1024):
    """Frost on the ground: a crust of small ice flowers that grow into one another, lone at the rim, on an uneven white bloom."""
    rng, pen = np.random.default_rng(23), Pen(n)
    way = lambda t: np.array([np.sin(t), np.cos(t)])
    at = lambda q: (pen.k / 2 * (1 + q[0]), pen.k / 2 * (1 - q[1]))
    there = []
    for _ in range(4000):
        r = 0.90 * rng.random() ** 0.62
        q, size = way(rng.uniform(0, 2 * np.pi)) * r, rng.uniform(0.03, 0.115) * (1.15 - 0.55 * r)
        if len(there) < 420 and all(np.hypot(*(q - p)) > 0.34 * (size + o) for p, o in there):
            there.append((q, size))
    for q, size in there:
        lean, light = rng.uniform(0, np.pi / 3), rng.uniform(0.35, 0.95)
        for i in range(6):
            t, far = lean + i * np.pi / 3, size * rng.uniform(0.65, 1.25)
            pen.line([at(q), at(q + way(t) * far)], 0.0036, light)
            for k in range(2, int(far / 0.013)):
                m, long_ = q + way(t) * 0.013 * k, (far - 0.013 * k) * rng.uniform(0.25, 0.60)
                for side in (-1, 1):
                    pen.line([at(m), at(m + way(t + side * np.pi / 3) * long_)], 0.0022, light * rng.uniform(0.3, 0.8))
    x, y = grid(n)
    m = clouds(x, y, 70, 6)
    pen.done("kit-rime.png", (0.35, 1.0), 0.42 * np.clip((0.95 - np.hypot(x, y) - 0.9 * (m - 0.5)) * 1.5, 0, 1) * (0.5 + m), shines=False)


def clouds(x, y, seed, octaves):
    s, much = 0, 0.5
    for i in range(octaves):
        r = np.random.default_rng(seed + i).random((64, 64))
        f = 2.0 ** (i + 1)
        u, v = (x + 1) * f, (y + 1) * f
        a, b = np.floor(u).astype(int), np.floor(v).astype(int)
        g, h = u - a, v - b
        g, h = g * g * (3 - 2 * g), h * h * (3 - 2 * h)
        q = lambda c, d: r[(a + c) % 64, (b + d) % 64]
        s, much = s + much * ((q(0, 0) * (1 - g) + q(1, 0) * g) * (1 - h) + (q(0, 1) * (1 - g) + q(1, 1) * g) * h), much / 2
    return s


def ash(n=512):
    """Burnt ground: black with a ragged rim, grey where the ash is thick, a little of the soil showing through."""
    x, y = grid(n)
    r, m = np.hypot(x, y), clouds(x, y, 30, 6)
    edge = r + (m - 0.5) * 0.55
    a = np.clip((0.74 - edge) / 0.22, 0, 1) * (0.80 + 0.20 * np.clip((clouds(x, y, 50, 6) - 0.38) * 6, 0, 1))
    grey = np.clip((clouds(x * 1.7, y * 1.7, 40, 6) - 0.52) * 5, 0, 1) * np.clip(1.2 - 1.3 * r, 0, 1)
    save(OUT / "kit-ash.png", 0.020 + 0.035 * m + 0.11 * grey, a * np.clip((0.98 - r) / 0.1, 0, 1))


def shore(x, y):
    """How far inside the pool a point is, 0 at its edge. Drops that ran together, so every bay and tongue is round, and a few that didn't."""
    rng = np.random.default_rng(31)
    u, v = x + 0.30 * (clouds(x, y, 86, 3) - 0.44), y + 0.30 * (clouds(x, y, 83, 3) - 0.44)
    much = 0
    for i in range(26):
        a, lone = i * 2.4 + rng.uniform(-0.3, 0.3), i > 18
        far, size = (rng.uniform(0.74, 0.88), rng.uniform(0.02, 0.055)) if lone else (0.62 * (i / 18) ** 0.8, rng.uniform(0.20, 0.36) * (1.15 - 0.6 * i / 18))
        much = much + np.exp((size - np.hypot(u - far * np.sin(a), v - far * np.cos(a))) / 0.035)
    return 0.035 * np.log(much)


def pool(n=512):
    """Liquid that lies still: darker where it is deep, a bright rim where it curls down to the ground, a dark line under that."""
    x, y = grid(n)
    d = shore(x, y)
    depth = 1 - np.exp(-np.clip(d, 0, 1) * 5.5)
    rim = np.exp(-((d - 0.026) / 0.012) ** 2)
    slope = np.gradient(d)[0] * n / 2                                # the far side of the rim catches the sky, the near side less
    sky = np.clip((clouds(x * 0.55, y * 1.3, 95, 5) - 0.50) * 5, 0, 1)
    light = 0.36 - 0.27 * depth + 0.16 * sky * depth + rim * (0.16 + 0.34 * np.clip(slope, 0, 1.2)) - 0.14 * np.exp(-(d / 0.010) ** 2)
    save(OUT / "kit-pool.png", np.clip(light, 0.02, 1), np.clip(d / 0.012, 0, 1) * (0.62 + 0.30 * depth))


def gleam(n=1024, cells=4):
    """Threads of light that wander over the pool, and rings that run out where something rose."""
    c, count = n // cells, cells * cells
    x, y = grid(c)
    d, rng = shore(x, y), np.random.default_rng(12)
    rings = []
    while len(rings) < 7:
        q = rng.uniform(-0.6, 0.6, 2)
        if shore(*q) > 0.16:
            rings.append((q, rng.random(), rng.uniform(0.10, 0.22)))
    sheet = np.zeros((n, n))
    for i in range(count):
        t = 2 * np.pi * i / count
        u, v = 0.055 * np.cos(t), 0.055 * np.sin(t)
        a = 0
        for k in (0, 9):
            f = clouds(x * 2.6 + u, y * 2.6 + v, 60 + k, 1) - clouds(x * 2.6 - v, y * 2.6 + u, 64 + k, 1)
            a = a + 0.50 * np.exp(-np.abs(f) / 0.030) * np.clip(5 * (clouds(x * 1.2 - u, y * 1.2 + v, 68 + k, 2) - 0.34), 0, 1)
        for q, start, reach in rings:
            age = (i / count + start) % 1
            r = np.hypot(x - q[0], y - q[1])
            a += 0.8 * (1 - age) ** 1.5 * min(age * 8, 1) * np.exp(-((r - reach * age ** 0.6) / (0.012 + 0.012 * age)) ** 2)
        sheet[i // cells * c:(i // cells + 1) * c, i % cells * c:(i % cells + 1) * c] = np.clip(a, 0, 1) * np.clip((d - 0.03) / 0.06, 0, 1)
    save(OUT / "kit-gleam.png", np.ones((n, n)), sheet)


def clod(n=512, cells=8):
    """A lump of earth that tumbles: a stone cut by random planes, crumbly, lit from above. Sixty-four pictures for one turn."""
    rng = np.random.default_rng(12)
    c, k = n // cells, 4
    x, y = grid(c * k)
    x, y = 1.5 * x, -1.5 * y
    way = rng.normal(size=(34, 3))
    way /= np.linalg.norm(way, axis=1)[:, None]
    far = rng.uniform(0.58, 0.86, 34) * (0.80 + 0.35 * np.abs(way[:, 0]))
    axis = np.array([0.45, 0.35, 0.82])
    axis /= np.linalg.norm(axis)
    cross = np.array([[0, -axis[2], axis[1]], [axis[2], 0, -axis[0]], [-axis[1], axis[0], 0]])
    light, cover = np.zeros((n, n)), np.zeros((n, n))
    for i in range(cells * cells):
        t = 2 * np.pi * i / (cells * cells)
        turn = np.eye(3) + np.sin(t) * cross + (1 - np.cos(t)) * cross @ cross
        w = way @ turn.T
        front, back, face = np.full(x.shape, 9.0), np.full(x.shape, -9.0), np.zeros(x.shape + (3,))
        for m, h in zip(w, far):
            z = (h - m[0] * x - m[1] * y) / np.copysign(max(abs(m[2]), 1e-3), m[2])
            if m[2] > 0:
                nearer = z < front
                front, face = np.where(nearer, z, front), np.where(nearer[..., None], m, face)
            else:
                back = np.maximum(back, z)
        inside = front > back
        at = np.stack([x, y, np.where(inside, front, 0)], -1) @ turn               # crumbs turn with the stone
        crumb = clouds(at[..., 0] * 2.2 + at[..., 2], at[..., 1] * 2.2 - at[..., 2], 90, 4)
        lit = (0.16 + 0.84 * np.clip(0.75 * face[..., 1] + 0.45 * face[..., 2], 0, 1)) * (0.15 + 1.5 * crumb)
        a = inside.reshape(c, k, c, k).mean((1, 3))
        lump = (lit * inside).reshape(c, k, c, k).mean((1, 3)) / np.maximum(a, 1e-3)
        o, q = i // cells * c, i % cells * c
        light[o:o + c, q:q + c], cover[o:o + c, q:q + c] = np.where(a > 0, lump, 0.4), a
    save(OUT / "kit-clod.png", np.clip(light, 0, 1), cover)


def kick(cell=256, cells=8, grains=1_100_000):
    """Earth thrown up, from the side: jets of grains out of one place. The air stops the fine ones where they are and its eddies tear them into veils; the
    coarse ones fly on and fall. Sixty-four pictures for 1.3 s; 3 m wide and high, the place is 0.45 m above the lower edge."""
    rng = np.random.default_rng(5)
    wide, low, shots, dt = 3.0, 0.45, cells * cells, 1.3 / (cells * cells)
    jets = 60
    up, turn = np.radians(rng.uniform(8, 88, jets)), rng.uniform(0, 2 * np.pi, jets)
    way = np.stack([np.cos(up) * np.cos(turn), np.cos(up) * np.sin(turn), np.sin(up)], 1)
    reach = rng.uniform(0.35, 1.0, jets) ** 1.4 * 1.75 * (0.70 + 0.45 * np.sin(up))
    jet = rng.choice(jets, grains, p=(w := rng.uniform(0.3, 1, jets) ** 1.5) / w.sum())
    coarse = rng.random(grains) < 0.10
    drag = np.where(coarse, rng.uniform(1.0, 2.5, grains), rng.uniform(7, 13, grains)).astype(np.float32)
    v = way[jet] + rng.normal(size=(grains, 3)) * rng.uniform(0.015, 0.06, jets)[jet, None]
    v = (v * (reach[jet] * np.where(coarse, 3.2, 9.5) * (0.12 + 0.93 * rng.random(grains) ** 0.55))[:, None]).astype(np.float32)
    p = (rng.normal(size=(grains, 3)) * (0.10, 0.10, 0.03)).astype(np.float32)
    leaves = (0.13 * rng.random(grains) ** 1.5 * rng.uniform(0.2, 1, jets)[jet]).astype(np.float32)      # not all at once, or it starts as a ball
    fall = np.where(coarse, 9.0, 0.35 * rng.random(grains) + 0.05).astype(np.float32)
    weight = np.where(coarse, 0.5, 1.0) * (0.5 + 0.5 * rng.random(grains))
    k = rng.normal(size=(14, 3)) * np.geomspace(2.2, 13, 14)[:, None]                 # eddies: waves across their own direction
    push = np.cross(k, rng.normal(size=(14, 3)))
    push /= np.linalg.norm(push, axis=1)[:, None] * np.linalg.norm(k, axis=1)[:, None] ** 0.55
    phase, spin = rng.uniform(0, 2 * np.pi, 14), rng.uniform(-5, 5, 14)
    light, cover, deep, ahead = np.zeros((cell * cells,) * 2), np.zeros((cell * cells,) * 2), 10, 3
    for i in range(-ahead, shots):                                                     # the first moments are a small dome: not shown
        t = (i + ahead + 1) * dt
        wind = np.zeros_like(p)
        for a, b, c, d in zip(k.astype(np.float32), push.astype(np.float32), phase, spin):
            wind += np.sin(p @ a + np.float32(c + d * t))[:, None] * b
        wind *= 0.9 * np.exp(-1.1 * t)
        wind[:, 2] += 0.15 * np.exp(-3 * t)
        some = np.clip(t + 0.03 - leaves, 0, dt)                                       # how much of this step it is in the air
        stop = np.exp(-drag * some)[:, None]
        v = v * stop + wind * (1 - stop)
        v[:, 2] -= np.where(coarse, fall * some, fall * (1 - stop[:, 0]))
        p += v * some[:, None]
        if i < 0:
            continue
        n = np.stack([(p[:, 1] / 2.4 + 0.5) * deep, (0.5 - (p[:, 2] - wide / 2 + low) / wide) * cell, (p[:, 0] / wide + 0.5) * cell], 1).astype(int)
        ok = ((n >= 0) & (n < (deep, cell, cell))).all(1) & (some > 0)
        d = np.bincount((n[ok, 0] * cell + n[ok, 1]) * cell + n[ok, 2], weight[ok], deep * cell * cell).reshape(deep, cell, cell)
        for axis in (1, 2):
            d = 0.25 * np.roll(d, 1, axis) + 0.5 * d + 0.25 * np.roll(d, -1, axis)
            d = 0.25 * np.roll(d, 1, axis) + 0.5 * d + 0.25 * np.roll(d, -1, axis)
        d *= 0.25 * cell * cell / grains
        shade = np.exp(-0.20 * (np.cumsum(d, 1) - 0.5 * d))                            # light from above
        through = np.exp(-(np.cumsum(d, 0) - 0.5 * d))
        a, lit = 1 - np.exp(-d.sum(0)), ((1 - np.exp(-d)) * through * shade).sum(0)
        near = np.asarray(Image.fromarray(a.astype(np.float32), "F").resize((cell // 12,) * 2, Image.BOX).resize((cell, cell), Image.BICUBIC)).clip(0)
        a = np.clip(a * np.clip((a + 0.03) / (near + 0.03), 0.2, 1.6) ** 1.2, 0, 1)            # jets and the gaps between them
        old = np.clip((i / shots - 0.20) / 0.80, 0, 1)
        lit = 0.30 + 0.70 * np.clip(lit / np.maximum(a, 1e-3), 0, 1)
        a = np.clip((a - 0.30 * old ** 1.5) / (1 - 0.25 * old), 0, 1) * (1 - old ** 2)     # goes from its thin places
        x, y = grid(cell)
        a *= np.clip((1 - np.abs(x)) / 0.08, 0, 1) * np.clip((1 - np.abs(y)) / 0.08, 0, 1) * np.clip((1 - y - 0.04) / 0.22, 0, 1) ** 0.8
        o, q = i // cells * cell, i % cells * cell
        light[o:o + cell, q:q + cell], cover[o:o + cell, q:q + cell] = np.where(a > 0.004, lit, 0.6), 0.92 * a
    save(OUT / "kit-kick.png", light, cover)


OUT = Path(sys.argv[1] if len(sys.argv) > 1 else Path(__file__).resolve().parent.parent / "vfx")
ALL = dict(spike=spike, ribbon=ribbon, fork=fork, ring=ring, sigil=sigil, star=star, swirl=swirl, beam=beam, bolt=bolt, cracks=cracks, heat=heat, embers=embers, rime=rime, ash=ash,
           pool=pool, gleam=gleam, clod=clod, kick=kick)

if __name__ == "__main__":
    with ProcessPoolExecutor(4) as workers:
        for done in [workers.submit(ALL[name]) for name in sys.argv[2:] or ALL]:
            done.result()
