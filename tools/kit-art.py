# SPDX-License-Identifier: MIT
"""Paints the library's drawn sprites, neutral white and grey: kit-spike (a thorn or an icicle), kit-ribbon (a streaked band), kit-crack (a
jagged line) and kit-fork (sixteen forks of lightning, 4 x 4: played over a tenth of a second they flicker).

  python3 -I tools/kit-art.py [vfx folder]
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image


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
    """From a to b by halves, each half pushed aside: the points of a crooked line."""
    line = [np.array(a, float), np.array(b, float)]
    for _ in range(depth):
        new = [line[0]]
        for p, q in zip(line, line[1:]):
            d = q - p
            new += [(p + q) / 2 + np.array([-d[1], d[0]]) * rng.normal(0, sway), q]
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
    save(OUT / "kit-fork.png", np.ones((n, n)), book)


def crack(n=256):
    """One stretch of a crack along y: crooked, thick and thin, with splinters. Its ends run into the next stretch."""
    x, y = grid(n)
    rng = np.random.default_rng(12)
    a = np.zeros((n, n))
    main = crooked(rng, (0, -1), (0, 1), 5, 0.20)
    r, u = near(x, y, main)
    a = np.clip((0.085 * (0.45 + 1.1 * noise(u * 9, 5, 9)) - r) / 0.05 + 0.5, 0, 1)
    for k in range(5):
        p = main[rng.integers(3, len(main) - 4)]
        t = rng.choice((-1, 1)) * rng.uniform(0.5, 1.1)
        r, u = near(x, y, crooked(rng, p, p + rng.uniform(0.25, 0.6) * np.array([np.sin(t), rng.choice((-1, 1)) * np.cos(t)]), 3, 0.2))
        a = np.maximum(a, np.clip((0.05 * (1 - u) - r) / 0.04 + 0.5, 0, 1) * (1 - 0.5 * u))
    r, _ = near(x, y, main)
    a = np.maximum(a, 0.30 * np.exp(-r / 0.10))
    ends = np.clip((1 - np.abs(y)) / 0.12, 0, 1) * np.clip((1 - np.abs(x)) / 0.15, 0, 1)
    save(OUT / "kit-crack.png", np.ones((n, n)), a * ends)


if __name__ == "__main__":
    OUT = Path(sys.argv[1] if len(sys.argv) > 1 else Path(__file__).resolve().parent.parent / "vfx")
    spike()
    ribbon()
    fork()
    crack()
