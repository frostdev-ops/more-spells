# SPDX-License-Identifier: MIT
"""Lays the pictures of kit-more-models.py out as flipbooks: python3 -I tools/kit-more-sheets.py FRAMES [vfx folder [names]]"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image

frames, out = Path(sys.argv[1]), Path(sys.argv[2] if len(sys.argv) > 2 else "vfx")
SHEETS = dict(berry=(4, 1.0), link=(4, 1.35), grasp=(4, 1.25), feather=(4, 1.0), guardian=(4, 1.0), shard=(4, 1.15), sword=(2, 1.1))      # columns, brightness. All but the berry in grey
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
        a[..., :3] = np.clip(0.16 + 1.15 * lum, 0, 1)[..., None]
    im = (np.concatenate([np.clip(a[..., :3] * bright, 0, 1), (a[..., 3] * edge)[..., None]], -1) * 255 + 0.5).astype(np.uint8)
    im[..., :3] &= np.where(im[..., 3:] == 0, 254, 255).astype(np.uint8)
    Image.fromarray(im, "RGBA").save(out / f"kit-more-{name}.png", optimize=True)
    print(name, im.shape)
