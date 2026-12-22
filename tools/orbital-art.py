# SPDX-License-Identifier: MIT
"""Paints Orbital Strike's still sprites: the black star's disc and corona, the stroke of its rings and sigils, and torn cloud.

  python3 -I tools/orbital-art.py [vfx folder]      -> orbital-void, orbital-corona, orbital-stroke and orbital-cloud .png

The corona follows photographs of a total eclipse: a hair-thin bright limb, then streamers that thin out as they leave it.
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image

LIMB = 0.30        # the disc's radius in the corona picture, as a share of half its width. orbital-void.png's disc is 0.90.


def noise(x, seed, period):
    """Smooth, periodic value noise on a circle."""
    r = np.random.default_rng(seed).random(period)
    i = np.floor(x).astype(int)
    f = x - i
    f = f * f * (3 - 2 * f)
    return r[i % period] * (1 - f) + r[(i + 1) % period] * f


def save(path, rgb, a):
    im = (np.concatenate([np.clip(rgb, 0, 1), np.clip(a, 0, 1)[..., None]], -1) * 255 + 0.5).astype(np.uint8)
    # BC7 shares its lowest bit between colour and alpha: an odd colour would cook to an alpha of 1/255, a square around the sprite
    im[..., :3] &= np.where(im[..., 3:] == 0, 254, 255).astype(np.uint8)
    Image.fromarray(im, "RGBA").save(path, optimize=True)


def grid(n):
    v = (np.arange(n) + 0.5) / n * 2 - 1
    return np.meshgrid(v, v)


def corona(n=1024):
    x, y = grid(n)
    r, a = np.hypot(x, y), np.arctan2(y, x) / (2 * np.pi) + 0.5
    out = np.maximum((r - LIMB) / (1 - LIMB), 0)
    # streamers bend a little and grow finer away from the limb
    bend = a + 0.012 * np.sin(out * 5 + a * 2 * np.pi * 3)
    broad = noise(bend * 11, 3, 11) * 0.65 + noise(bend * 23, 4, 23) * 0.35
    fine = noise(bend * 90, 5, 90) * 0.5 + noise(bend * 210, 6, 210) * 0.3 + noise(bend * 470, 7, 470) * 0.2
    reach = 0.10 + 0.62 * broad ** 2.4
    rays = np.exp(-out / reach) * (0.42 + 0.95 * fine ** 1.6)
    limb = np.exp(-(np.maximum(r - LIMB, 0) / 0.0075) ** 1.1) + 0.45 * np.exp(-np.maximum(r - LIMB, 0) / 0.035)
    # beads: the last sunlight between the mountains of the limb
    beads = np.exp(-(np.maximum(r - LIMB, 0) / 0.018) ** 2) * np.clip(noise(a * 61, 8, 61) - 0.70, 0, 1) * 4
    inside = np.clip((r - LIMB + 0.004) / 0.006, 0, 1)
    light = (0.62 * rays + 0.95 * limb + beads) * inside * (lambda f: f * f * (3 - 2 * f))(np.clip((0.99 - r) / 0.45, 0, 1))
    warm = np.clip(out * 2.4 + 0.10, 0, 1)[..., None]
    rgb = (1 - warm) * np.array([1.0, 0.985, 0.95]) + warm * np.array([1.0, 0.80, 0.52])
    # a thin rose rim, as the chromosphere shows
    rose = np.exp(-((r - LIMB - 0.010) / 0.006) ** 2)[..., None] * 0.55
    rgb = rgb * (1 - rose) + np.array([1.0, 0.42, 0.55]) * rose
    save(OUT / "orbital-corona.png", rgb * np.clip(light / 0.02, 0, 1)[..., None], light)


def void(n=256):
    x, y = grid(n)
    r = np.hypot(x, y)
    a = np.clip((0.90 - r) / 0.022 + 0.5, 0, 1)
    save(OUT / "orbital-void.png", np.ones((n, n, 3)), a)


def stroke(n=128):
    """One stretch of a drawn line: solid across the middle, a faint halo, ends that overlap without a bead."""
    x, y = grid(n)
    ends = np.clip((1 - np.abs(y)) / 0.14, 0, 1)
    ends = ends * ends * (3 - 2 * ends)
    core = np.clip((0.30 - np.abs(x)) / 0.14 + 0.5, 0, 1)
    halo = np.clip(1 - np.abs(x), 0, 1) ** 2.6 * 0.42
    save(OUT / "orbital-stroke.png", np.ones((n, n, 3)), np.maximum(core, halo) * ends)


def cloud(n=512):
    """A torn wisp with no edge anywhere, so hundreds can overlap into one sky."""
    rng = np.random.default_rng(29)
    f = np.hypot(*np.meshgrid(np.fft.fftfreq(n), np.fft.fftfreq(n)))
    f[0, 0] = 1
    field = lambda power: np.fft.ifft2(np.fft.fft2(rng.standard_normal((n, n))) * f ** -power * (f > 1.5 / n)).real
    norm = lambda q: (q - q.mean()) / q.std()
    big, small = norm(field(1.9)), norm(field(1.35))
    x, y = grid(n)
    r = np.hypot(x * 1.05, y * 1.05) + 0.13 * big
    body = np.clip(1 - r, 0, 1) ** 1.25
    a = np.clip(body * (1.05 + 0.55 * big + 0.30 * small), 0, 1) * np.clip((1 - np.maximum(abs(x), abs(y))) / 0.18, 0, 1)
    light = np.clip(0.80 + 0.13 * norm(np.roll(big, 9, 0) - big) + 0.07 * small, 0.35, 1)
    save(OUT / "orbital-cloud.png", np.repeat(light[..., None], 3, -1), a)


if __name__ == "__main__":
    OUT = Path(sys.argv[1] if len(sys.argv) > 1 else Path(__file__).resolve().parent.parent / "vfx")
    corona()
    void()
    stroke()
    cloud()
