# SPDX-License-Identifier: MIT
"""Lays the pictures of kit-more-models.py out as flipbooks: python3 -I tools/kit-more-sheets.py FRAMES [vfx folder [names]]"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter



def conjure(a, w):
    """A blade of light out of a rendered sword: its edges and the groove in its middle shine, the rest one looks through."""
    def blur(p, r): return np.asarray(Image.fromarray((np.clip(p, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r)), float) / 255
    h, out = a.shape[0], a.copy()
    y, x = np.mgrid[0:h, 0:w]
    v = y / h
    blade = np.clip((0.675 - v) / 0.01, 0, 1)
    for i in range(0, a.shape[1], w):
        s, light = a[:, i:i + w, 3], a[:, i:i + w, 0]
        edge = np.clip(1 - np.abs(blur(s, 5) - 0.62) / 0.30, 0, 1) ** 1.3 * s
        wide = np.maximum(s.sum(1, keepdims=True), 0.01)
        middle = (s * x).sum(1, keepdims=True) / wide
        vein = np.exp(-((x - middle) / (1.3 + 0.05 * wide)) ** 2) * np.clip((v - 0.10) / 0.25, 0, 1) * (blade > 0) * (wide > 4) * s
        shine = (0.20 + 0.55 * light * s) * (0.55 + 0.45 * blade) + edge * (0.75 * blade + 0.25) + 0.95 * vein
        out[:, i:i + w, :3] = np.maximum(np.clip(shine, 0, 1), 0.75 * (1 - s))[..., None]
        out[:, i:i + w, 3] = np.clip(s * (0.58 + 0.42 * np.maximum(edge * blade, vein)) + blur(s, 7) * (0.35 * blade + 0.10) * (1 - s), 0, 1)
    return out


def spirit(lit, part):
    """The spirit blade out of its two renders: cutting edge, signs and gems are light, the steel between them has a body one looks through a little, and a thin glow lies round it all."""
    def blur(p, r): return np.asarray(Image.fromarray((np.clip(p, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r)), float) / 255
    s, light = lit[..., 3], lit[..., :3] @ (0.30, 0.59, 0.11)
    edge, groove, sign = (part[..., i] * part[..., 3] for i in range(3))
    v = (np.arange(s.shape[0])[:, None] + 0.5) / s.shape[0]
    blade = np.clip((v - 0.285) / 0.02, 0, 1) * s                 # below the guard
    rim = np.clip(1 - blur(s, 4) * 1.02, 0, 0.5) * 2 * s          # what lies at the outline
    near = blur(sign, 8) * 1.1
    shine = 0.12 + 0.86 * np.clip(light, 0, 1) ** 1.35            # the metal
    shine = shine * (1 - 0.42 * groove) + edge * (0.34 + 0.30 * light) + 0.55 * rim * (0.35 + 0.65 * blade) + near * (0.55 * groove + 0.30) + 1.2 * sign
    shine += 0.10 * blade * np.clip((v - 0.80) / 0.2, 0, 1)       # the point is hotter
    halo = np.clip(blur(s, 6) * 0.80 - 0.02, 0, 1) * (1 - s)
    a = s * np.clip(0.86 + 0.14 * np.maximum.reduce([edge, rim, sign, 1 - blade]) - 0.03 * groove, 0, 1) + halo * 0.55
    return np.concatenate([np.repeat((np.clip(shine, 0, 1) * s + 0.86 * (1 - s))[..., None], 3, -1), np.clip(a, 0, 1)[..., None]], -1)


frames, out = Path(sys.argv[1]), Path(sys.argv[2] if len(sys.argv) > 2 else "vfx")
if (frames / "blade-lit").is_dir() and (len(sys.argv) < 4 or "blade" in sys.argv[3:]):
    pics = [spirit(*(np.asarray(Image.open(frames / f"blade-{k}/{i:02}.png").convert("RGBA"), float) / 255 for k in ("lit", "part"))) for i in range(8)]
    h, w = pics[0].shape[:2]
    v, u = np.mgrid[0:h, 0:w] + 0.5
    for p in pics:
        p[..., 3] *= np.clip(np.minimum(np.minimum(u, w - u), np.minimum(v, h - v)) / 14 - 0.15, 0, 1)
    a = np.concatenate(pics, 1)
    a[..., :3] *= a[..., 3:]                                      # half the size, each point counted by how much one sees of it
    a = a.reshape(h // 2, 2, 8 * w // 2, 2, 4).mean((1, 3))
    a[..., :3] = np.where(a[..., 3:] > 0, a[..., :3] / np.maximum(a[..., 3:], 1e-6), 0.86)
    im = (np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)
    im[..., :3] &= np.where(im[..., 3:] == 0, 254, 255).astype(np.uint8)
    Image.fromarray(im, "RGBA").save(out / "kit-more-blade.png", optimize=True)
    print("blade", im.shape)
    sys.argv[3:] = [n for n in sys.argv[3:] if n != "blade"] or sys.exit()
SHEETS = dict(berry=(4, 1.0), link=(4, 1.35), grasp=(4, 1.25), feather=(4, 1.0), guardian=(4, 1.0), shard=(4, 1.15), sword=(2, 1.0))      # columns, brightness. All but the berry in grey
for name in sys.argv[3:] or [n for n in SHEETS if (frames / n).is_dir()]:
    columns, bright = SHEETS[name]
    pics = [np.asarray(Image.open(p).convert("RGBA"), float) / 255 for p in sorted((frames / name).glob("*.png"))]
    a = np.concatenate([np.concatenate(pics[i:i + columns], 1) for i in range(0, len(pics), columns)], 0)
    if name != "berry":
        a[..., :3] = (a[..., :3] @ (0.30, 0.59, 0.11))[..., None]
    h, w = pics[0].shape[:2]
    y, x = np.mgrid[0:a.shape[0], 0:a.shape[1]]
    u, v = (x % w + 0.5) / w, (y % h + 0.5) / h
    edge = np.clip(np.minimum(np.minimum(u, 1 - u) * w, np.minimum(v, 1 - v) * h) / 3, 0, 1)
    if name == "grasp":
        edge = edge * np.clip((1 - v) / 0.20, 0, 1)               # the arm ends in nothing
    if name == "guardian":
        edge = edge * np.clip((1 - v) / 0.30, 0, 1) ** 1.4        # so does the robe
        lum = a[..., 0].copy()
        a[..., 3] *= np.clip(0.30 + 1.5 * lum, 0, 1)              # what gives light is solid, the rest one looks through
        a[..., 3] *= np.interp(v, (0.30, 0.55), (1, 0.62))        # head and shoulders are clearer than the robe
        a[..., :3] = np.clip(0.16 + 1.15 * lum, 0, 1)[..., None]
    if name == "sword":
        a = conjure(a, w)
    im = (np.concatenate([np.clip(a[..., :3] * bright, 0, 1), (a[..., 3] * edge)[..., None]], -1) * 255 + 0.5).astype(np.uint8)
    im[..., :3] &= np.where(im[..., 3:] == 0, 254, 255).astype(np.uint8)
    Image.fromarray(im, "RGBA").save(out / f"kit-more-{name}.png", optimize=True)
    print(name, im.shape)
