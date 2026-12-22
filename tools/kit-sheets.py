#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
"""Turns what tools/kit-gas.py saw into the pictures of the library: python3 -I tools/kit-sheets.py <folder with the .npz> [name...]

Fire has two sheets with the same shapes: one with the colours of fire (vfx/kit-NAME.png), and one in grey that takes the play's tint
(vfx/kit-NAME-pale.png). Dust has one, in a pale grey with the light from above in it.
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image

OUT = Path(__file__).resolve().parents[1] / "vfx"
# how much a step of heat glows, and what a glow looks like: linear red, green, blue for so much of it. All of the way through a flame adds up, so it
# is white-yellow only where it is deep, and dark red where it is thin or nearly out.
GLOW = np.array([0, .02, .10, .40, 1.1, 2.4, 5.0], np.float32)
FIRE = np.array([[0, 0, 0, 0], [.04, .025, .002, 0], [.15, .20, .016, .001], [.45, .90, .115, .006], [1.1, 2.2, .46, .025], [2.2, 3.5, 1.10, .09],
                 [4.0, 5.0, 2.2, .30], [7.0, 6.0, 4.0, 1.3]], np.float32)
# the block's intensity: the most a pixel can give
BRIGHT = 6.0

# source, first and last picture (bend above 1: more pictures of the beginning), window in metres, its middle (across, above the piece's place)
SHEETS = {
    "fireball": dict(gain=2.2, src="fireball", first=8, last=48, bend=1.15, window=4.5, middle=(0.0, 1.15), rim=0.12, dome=1.3, die=0.55, torn=0.9, deep=0.9, cool=(0.20, 8.0, 0.55, 0.7),
                     soot=(0.08, 0.50, 1.08), spot=(0.50, 0.55, 0.07), bent=(0.45, 0.70, 0.40)),
    "fire": dict(gain=1.9, src="flame", first=40, last=104, bend=1, window=2.2, middle=(0.0, 0.88), rim=0.06, loop=16, foot=0.24, torn=0.35),
}


def srgb(x):
    x = np.clip(x, 0, 1)
    return np.where(x < 0.0031308, 12.92 * x, 1.055 * x ** (1 / 2.4) - 0.055)


def cut(layers, z, s, size):
    """the window out of a picture (channel, down, across), at the sheet's size"""
    cell, foot = float(z["cell"]), float(z["foot"])
    h, w = layers.shape[1:]
    x0 = w / 2 + (s["middle"][0] - s["window"] / 2) / cell
    y0 = h - (foot + s["middle"][1] + s["window"] / 2) / cell
    side = s["window"] / cell
    pad = int(side)
    out = []
    for a in layers:
        im = Image.fromarray(np.pad(a.astype(np.float32), pad), "F")
        out.append(np.asarray(im.resize((size, size), Image.BICUBIC, box=(x0 + pad, y0 + pad, x0 + pad + side, y0 + pad + side))))
    g = np.minimum(np.arange(size) + 0.5, size - np.arange(size) - 0.5) / size          # nothing touches the frame's edge
    g = np.clip(g / s["rim"], 0, 1)
    g = g * g * (3 - 2 * g)
    out = np.maximum(np.stack(out), 0) * g * g[:, None]
    if s.get("foot"):                  # where it burns is a row of round lumps: a flame begins thin
        up = s["middle"][1] + s["window"] * (0.5 - (np.arange(size) + 0.5) / size)
        across = ((np.arange(size) + 0.5) / size - 0.5) * s["window"]
        g = np.clip((up[:, None] + 0.06 - 1.1 * across[None] ** 2) / s["foot"], 0, 1)
        out = out * (g * g * (3 - 2 * g))
    if s.get("dome"):                  # smoke that rises out of the box would end in a straight line: it thins out under a round one
        x = (np.arange(size) + 0.5) / size * 2 - 1
        down = (np.arange(size) + 0.5) / size
        g = np.clip((down[:, None] - 0.05 - 0.22 * x[None] ** 2) * s["dome"] / 0.45, 0, 1)
        out = out * (g * g * (3 - 2 * g))
    return out


def bent(layers, cx, cy, much):
    """the picture with its outline pulled in and out round a middle, by a share that differs with the direction"""
    if much <= 0:
        return layers
    size = layers.shape[-1]
    y, x = ((np.mgrid[:size, :size] + 0.5) / size - np.array([cy, cx])[:, None, None])
    a = np.arctan2(y, x)
    f = 1 + much * (0.13 * np.cos(4 * a - np.pi) + 0.17 * np.cos(3 * a + 0.6) + 0.10 * np.cos(5 * a + 2.0) + 0.05 * np.sin(8 * a))
    v, u = (np.clip((c + q * f) * size - 0.5, 0, size - 1.001) for c, q in ((cy, y), (cx, x)))
    b, a = v.astype(int), u.astype(int)
    v, u = (v - b).astype(np.float32), (u - a).astype(np.float32)
    return (layers[:, b, a] * (1 - u) + layers[:, b, a + 1] * u) * (1 - v) + (layers[:, b + 1, a] * (1 - u) + layers[:, b + 1, a + 1] * u) * v


def fire(name, folder, size=256, grid=8):
    s = SHEETS[name]
    z = np.load(folder / f"{s['src']}.npz")
    v = z["v0"]
    n = grid * grid
    patchy = np.asarray(Image.fromarray(np.random.default_rng(4).normal(0, 0.16, (9, 9)).astype(np.float32), "F").resize((size, size), Image.BICUBIC))
    real, pale = (np.zeros((grid * size, grid * size, 4), np.float32) for _ in range(2))
    for i in range(n):
        def at(k):
            f = s["first"] + (s["last"] - s["first"]) * (np.sign(k) * (abs(k) / n) ** s["bend"])
            a = int(f)
            return v[a].astype(np.float32) * (1 - f + a) + v[a + 1].astype(np.float32) * (f - a)
        p = at(i)
        if s.get("loop") and i >= n - s["loop"]:                 # the end goes over into what came before the beginning
            w = (i - n + s["loop"] + 0.5) / s["loop"]
            p = p * (1 - w) + at(i - n) * w
        p = cut(p, z, s, size)
        cover, heat = np.clip(p[0], 0, 1), p[2:9]
        if s.get("die"):                                         # it goes from its thin edges inwards, not all at once
            gone = np.clip((i / n - s["die"]) / (1 - s["die"]), 0, 1) ** 1.5
            cover = np.clip((cover - gone) / (1 - 0.75 * gone), 0, 1) * (1 - 0.3 * gone)
        if s.get("bent"):                                        # gas out of a round source fills a square at first: pulled out here, in there
            cx, cy, over = s["bent"]
            heat, cover = bent(heat, cx, cy, max(0, 1 - i / n / over)), bent(cover[None], cx, cy, max(0, 1 - i / n / over))[0]
        y, x = (i // grid) * size, (i % grid) * size
        glow = np.tensordot(GLOW, heat, 1) * s["gain"]
        # deep inside everything is as bright as it gets: what is a little hotter or a little thinner than round about shows
        near = np.asarray(Image.fromarray(glow.astype(np.float32), "F").resize((size // 14,) * 2, Image.BOX).resize((size, size), Image.BICUBIC)).clip(0)
        rough = np.clip((glow + 0.05) / (near + 0.05), 0.2, 1.4)
        glow = glow * rough ** s["torn"]
        if s.get("deep"):                                        # white in the middle, orange and red towards the rim: a lobe out there is no second core
            wide = np.asarray(Image.fromarray(glow.astype(np.float32), "F").resize((size // 32,) * 2, Image.BOX).resize((size, size), Image.BICUBIC)).clip(0)
            glow = glow * np.clip(wide / max(np.quantile(wide, 0.985), 0.1), 0.12, 1) ** s["deep"]
        if s.get("cool"):                                        # the most it can glow sinks, so no spot stays bright when all round it is out
            t0, hot, t1, dim = s["cool"]
            most = wide * np.interp(i / n, [0.16, 0.34], [4.0, 1.3]) + 0.05
            glow = np.where(glow > 0.7 * most, 0.7 * most + 0.3 * most * np.tanh((glow - 0.7 * most) / (0.6 * most)), glow)
            cap = hot * (dim / hot) ** np.clip((i / n - t0) / (t1 - t0), 0, 1.3)
            glow = cap * (1 - np.exp(-glow / cap))
        if s.get("soot"):                                        # it goes black in patches, the cooler ones first; what is left glows in the cracks
            t0, t1, last = s["soot"]
            far = np.asarray(Image.fromarray(rough.astype(np.float32), "F").resize((size // 7,) * 2, Image.BOX).resize((size, size), Image.BICUBIC))
            edge = last * np.clip((i / n - t0) / (t1 - t0), 0, 1) ** 0.6
            g = (np.arange(size) + 0.5) / size
            sx, sy, sr = s["spot"]                               # one place stays hotter than all round it: seen in every ball it is a trade mark
            some = patchy + 0.40 * np.exp(-((g[None] - sx) ** 2 + (g[:, None] - sy) ** 2) / sr ** 2)
            keep = np.clip((0.5 * np.minimum(rough, 1.12) + 0.5 * np.minimum(far, 1.08) - edge - some * min(1, 3 * edge)) / 0.80 + 0.62, 0, 1)
            into = np.clip(3 * edge, 0, 1)                       # dark red at a patch's edge, yellow in its middle
            glow = glow * (1 - into + into * (0.03 + 1.9 * keep ** 2.4))
        for sheet, light in ((real, np.stack([np.interp(glow, FIRE[:, 0], FIRE[:, c]) for c in (1, 2, 3)], -1) / BRIGHT), (pale, np.stack([np.minimum(glow, BRIGHT)] * 3, -1) / BRIGHT)):
            a = np.maximum(cover, light.max(-1))
            c = light / np.maximum(a, 1e-4)[..., None]
            # the colour runs on where nothing is, or the filter draws a dark rim
            w = a[..., None] ** 2 + 1e-9
            far_c, far_w = (np.asarray(Image.fromarray((q * 1.0).astype(np.float32), "F").resize((size // 16, size // 16), Image.BOX).resize((size, size), Image.BILINEAR)) for q in ((c * w).sum(-1), w[..., 0]))
            soft = np.stack([np.asarray(Image.fromarray((c[..., k] * w[..., 0]).astype(np.float32), "F").resize((size // 16,) * 2, Image.BOX).resize((size, size), Image.BILINEAR)) for k in range(3)], -1) / np.maximum(far_w, 1e-9)[..., None]
            m = np.clip(a / 0.02, 0, 1)[..., None]
            sheet[y:y + size, x:x + size, :3] = c * m + soft * (1 - m)
            sheet[y:y + size, x:x + size, 3] = np.clip(a, 0, 1)
    for sheet, tail in ((real, ""), (pale, "-pale")):
        out = np.concatenate([srgb(sheet[..., :3]), sheet[..., 3:]], -1)
        Image.fromarray((out * 255 + 0.5).astype(np.uint8), "RGBA").save(OUT / f"kit-{name}{tail}.png", optimize=False, compress_level=6)
        print(f"kit-{name}{tail}.png")


def grey(cover, lit, floor):
    """pale grey under light from above: what lies deep is dark"""
    v = floor + (1 - floor) * np.clip(lit / np.maximum(cover, 1e-3), 0, 1)
    m = np.clip(cover / 0.02, 0, 1)
    v = v * m + 0.8 * (1 - m)
    return np.stack([srgb(v)] * 3 + [np.clip(cover, 0, 1)], -1)


def save(name, picture):
    Image.fromarray((picture * 255 + 0.5).astype(np.uint8), "RGBA").save(OUT / f"kit-{name}.png")
    print(f"kit-{name}.png")


def rim(n, part):
    g = np.clip((np.minimum(np.arange(n), n - 1 - np.arange(n)) + 0.5) / n / part, 0, 1)
    return g * g * (3 - 2 * g)


def dust(name, folder):
    z = np.load(folder / "dust.npz")
    # on the ground, three moments of one blow: vfx/kit-dust-1.png ... 3; the ring's edge in each is in RING, as a share of half the picture
    for i, p in enumerate(z["flat"].astype(np.float32)):
        n = p.shape[-1]
        soft = [np.asarray(Image.fromarray(q, "F").resize((n // (3 + i),) * 2, Image.BOX).resize((n, n), Image.BICUBIC)).clip(0) for q in p]
        cover = np.clip(soft[0], 0, 1) ** 1.15 * (0.95, 0.90, 0.95)[i]
        x = (np.arange(n) + 0.5) / n * 2 - 1
        far = np.hypot(x[None], x[:, None])
        h = np.histogram(far, 200, (0, 1), weights=cover)[0]
        print("  its ring ends at", round(float(np.interp(0.93, np.cumsum(h) / h.sum(), np.arange(200) / 200)), 3))
        save(f"dust-{i + 1}", grey(cover * np.clip((1 - far) / 0.06, 0, 1), cover * soft[1] / np.maximum(soft[0], 1e-3), 0.30))
    # standing on the ground and dragged sideways: 8 x 8 pictures of 256 x 128, one sheet runs to the right and one to the left
    for tail, view, way in (("right", "v4", 1), ("left", "v5", -1)):
        v = z[view]
        sheet = np.zeros((1024, 2048, 4), np.float32)
        up = np.arange(128)[::-1, None] / 128                     # 0 at the ground
        frame = np.clip(np.arange(256) / 100, 0, 1)[None] ** 1.5 * np.clip((255 - np.arange(256)) / 20, 0, 1)[None] * np.clip((1 - up) / 0.15, 0, 1) * np.clip((up + 0.02) / 0.22, 0, 1) ** 0.7
        for i in range(64):
            f = 9 + 75 * (i / 63) ** 1.1
            a = int(f)
            p = v[a].astype(np.float32) * (1 - f + a) + v[a + 1].astype(np.float32) * (f - a)
            thin = frame * (0.95 - 0.55 * up)
            y, x = i // 8 * 128, i % 8 * 256
            sheet[y:y + 128, x:x + 256] = grey(np.clip(p[0], 0, 1) * thin, p[1] * thin, 0.18)[:, ::way]
        save(f"dust-{tail}", sheet)


if __name__ == "__main__":
    folder = Path(sys.argv[1])
    for name in sys.argv[2:] or [*SHEETS, "dust"]:
        (dust if name == "dust" else fire)(name, folder)
