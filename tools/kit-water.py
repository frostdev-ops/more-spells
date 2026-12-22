# SPDX-License-Identifier: MIT
"""Water, wind, the ray and the plates of the library of looks, all in neutral grey: python3 -I tools/kit-water.py <folder> [spray pool gleam gust ray plate]

  spray  vfx/kit-spray.png  8 x 8, plays once, 0.9 s, 3.4 m wide: water struck in the air. Some fifty thousand drops leave in threads, are slowed by the air and
         fall; every picture is what a camera with a 60th of a second would have seen of them, with the light from above
  pool   vfx/kit-pool.png   a shallow puddle from above: wet soil round it, a thin bright edge, a dark even surface with a dull sky in it
  gleam  vfx/kit-gleam.png  4 x 4, loops: the light on the rings that drops leave on that very puddle
  gust   vfx/kit-gust.png   8 columns, 4 rows, loops: fine dust in a gust, streaming up the picture, the way a stretched sprite flies
  ray    vfx/kit-ray.png    8 beside each other, plays once: a thread of heat from the bottom to the top that flares, thins and falls to pieces
  plate  vfx/kit-plate.png  4 x 4 thin plates of glass or ice, one picture each

Needs only NumPy, so it runs in Blender's Python too.
"""
import struct
import sys
import zlib
from pathlib import Path

import numpy as np

F = np.float32


def save(path, grey, alpha=None):
    """8 bit PNG; without alpha the picture is for "additive": grey is the alpha as well"""
    grey = np.clip(grey, 0, 1)
    alpha = grey if alpha is None else np.clip(alpha, 0, 1)
    px = (np.stack([grey, grey, grey, alpha], -1) * 255 + .5).astype(np.uint8)
    h, w = px.shape[:2]
    raw = np.concatenate([np.zeros((h, 1), np.uint8), px.reshape(h, -1)], 1).tobytes()

    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))
    Path(path).write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))
    print(path, px.shape, "mean alpha %.3f" % alpha.mean())


def blur(a, s, wrap=False):
    """a round blur, s in pixels"""
    if s <= 0:
        return a
    pad = 0 if wrap else int(3 * s) + 1
    b = np.pad(a, pad) if pad else a
    fy, fx = np.fft.fftfreq(b.shape[0]), np.fft.rfftfreq(b.shape[1])
    k = np.exp(-2 * (np.pi * s) ** 2 * (fy[:, None] ** 2 + fx[None] ** 2))
    out = np.fft.irfft2(np.fft.rfft2(b) * k, b.shape)
    return (out[pad:-pad, pad:-pad] if pad else out).astype(F)


def noise(shape, scale, rng, wrap=True):
    """smooth noise that repeats, about -1 to 1; scale (down, across) is the size of a lump in pixels"""
    fy, fx = np.fft.fftfreq(shape[0]), np.fft.rfftfreq(shape[1])
    k = np.exp(-2 * np.pi ** 2 * ((scale[0] * .35 * fy[:, None]) ** 2 + (scale[1] * .35 * fx[None]) ** 2))
    a = np.fft.irfft2(np.fft.rfft2(rng.normal(size=shape)) * k, shape)
    return (a / (a.std() * 2 + 1e-9)).astype(F)


def fbm(shape, scale, rng, octaves=5, gain=.5):
    return sum(noise(shape, (scale[0] / 2 ** i, scale[1] / 2 ** i), rng) * gain ** i for i in range(octaves))


def soft(x, a=0., b=1.):
    x = np.clip((x - a) / (b - a), 0, 1)
    return x * x * (3 - 2 * x)


def sheet(pictures, cols):
    rows = len(pictures) // cols
    return np.concatenate([np.concatenate(pictures[r * cols:(r + 1) * cols], 1) for r in range(rows)], 0)


# ---- water struck in the air
def spray(out, cell=256, pictures=64, seconds=.9, window=3.4, middle=-.05):
    rng, big = np.random.default_rng(11), cell * 2
    d, v0, drag, born, dies, size, start = [], [], [], [], [], [], []

    def add(way, speed, k, t0, life, r, at):
        v0.append(way * speed[:, None]); drag.append(k); born.append(t0); dies.append(life); size.append(r); start.append(at)

    def ways(n, low):
        y, a = rng.uniform(low, 1, n), rng.uniform(0, 2 * np.pi, n)
        r = np.sqrt(1 - y * y)
        return np.stack([r * np.cos(a), y, r * np.sin(a)], 1)
    # the threads: bundles leave together, each a string of drops whose head is fastest, so it draws out and tears
    bundles = ways(26, -.35)
    pace = rng.uniform(2.6, 7.4, 26) * (.62 + .38 * np.clip(bundles[:, 1], 0, 1))
    for b, p in zip(bundles, pace):
        for _ in range(rng.integers(2, 6)):
            n = int(rng.integers(60, 150))
            way = b + rng.normal(0, .17, 3)
            way = way / np.linalg.norm(way) + rng.normal(0, 1, (n, 3)) * (.006 + .030 * rng.random((n, 1)) ** 4)
            f = rng.random(n) ** .75
            wavy = .5 + .5 * np.sin(f * rng.uniform(12, 40) + rng.uniform(0, 6))      # it is thick and thin, and tears where it is thin
            r = rng.gamma(2.0, .5, n) * (.35 + .9 * wavy)
            add(way, p * rng.uniform(.75, 1.15) * (.18 + .82 * f), rng.uniform(.9, 1.7) + .55 / (r + .35), rng.uniform(0, .035) + .03 * (1 - f), rng.uniform(.45, 1.15, n), r,
                way * .10 + rng.normal(0, .03, (n, 3)))
    # the skin of water between them tears: holes open in it, and what was there draws together into a net of threads round them
    n = 20000
    w = ways(n, -.45)
    waves, phase = rng.normal(0, 5.5, (7, 3)), rng.uniform(0, 6.28, 7)
    f, g = np.zeros(n), np.zeros((n, 3))
    for q, c in zip(waves, phase):
        f += np.sin(w @ q + c)
        g += np.cos(w @ q + c)[:, None] * q
    pull = f[:, None] * g / (np.sum(g * g, 1)[:, None] + 6)
    net = w - pull * np.minimum(1, .30 / (np.linalg.norm(pull, axis=1) + 1e-6))[:, None]
    lump = .5 + .5 * np.sin(w[:, 0] * 5 + 2 * np.sin(w[:, 1] * 4)) * np.sin(w[:, 2] * 4 + 2 * np.sin(w[:, 0] * 3))
    add(net + rng.normal(0, .012, (n, 3)), (1.5 + 3.2 * lump) * (1 + .5 * np.clip(w[:, 1], 0, 1)) * rng.uniform(.94, 1.04, n), np.full(n, 2.6), rng.uniform(0, .02, n),
        (.12 + .62 * np.exp(-(f / .9) ** 2)) * rng.uniform(.5, 1.1, n), rng.uniform(.26, .60, n), w * .12)
    n = 9000
    w = ways(n, -.5) + rng.normal(0, .15, (n, 3))
    add(w, rng.gamma(3., .9, n) * (.6 + .5 * np.clip(w[:, 1], 0, 1)), rng.uniform(4.5, 9, n), rng.uniform(0, .07, n), rng.uniform(.3, 1.1, n), rng.uniform(.10, .24, n), w * .1)
    v0, at = np.concatenate(v0).astype(F), np.concatenate(start).astype(F)
    drag, born, dies, size = (np.concatenate([np.broadcast_to(x, len(y)) for x, y in zip(l, start)]).astype(F) for l in (drag, born, dies, size))
    print(len(size), "drops")
    side = np.array([[1, 0, 0], [0, np.cos(.2), -np.sin(.2)]], F)                      # the eye looks down a little
    sort = np.digitize(size, [.25, .6, 1.2, 2.2])
    wide = [.55, .75, 1.05, 1.6, 2.4]                                                 # how wide each sort is, in half pixels of the sheet
    shots = []
    for i in range(pictures):
        t = (i + .35) / pictures * seconds
        tau, hot = np.zeros((big, big), F), np.zeros((big, big), F)
        for c in range(5):
            m, k = np.zeros(big * big), 9
            who = (sort == c) & (born < t) & (t < born + dies)
            if not who.any():
                continue
            fade = 1 - soft(t - born[who], .55 * dies[who], dies[who])
            for s in range(k):                                                        # what the shutter saw
                age = np.maximum(t - born[who] + (s / (k - 1) - .5) / 60, 0)
                e = (1 - np.exp(-drag[who] * age)) / drag[who]
                p = at[who] + v0[who] * e[:, None]
                p[:, 1] -= 9.81 * (age - e) / drag[who]
                x, y = (side @ p.T)
                px, py = x / window * big + big / 2, big / 2 - (y - middle) / window * big
                ix, iy = np.floor(px - .5).astype(int), np.floor(py - .5).astype(int)
                fx, fy = px - .5 - ix, py - .5 - iy
                for dx, wx in ((0, 1 - fx), (1, fx)):
                    for dy, wy in ((0, 1 - fy), (1, fy)):
                        ok = (ix + dx >= 0) & (ix + dx < big) & (iy + dy >= 0) & (iy + dy < big)
                        m += np.bincount((iy[ok] + dy) * big + ix[ok] + dx, (wx * wy * fade)[ok], big * big)
            m = blur(m.reshape(big, big).astype(F) / k, wide[c])
            tau += m * [.22, .55, 3.2, 10, 24][c]
            if c > 1:
                hot += m * [0, 0, 3, 12, 28][c]
        tau = np.maximum(tau, 0)
        # light from above and the left: thick water is brighter on that side and darker on the other, what lies under much of it gets less, and
        # single drops flash
        body = np.log1p(blur(tau, 1.6))
        gy, gx = np.gradient(body)
        gy2, gx2 = np.gradient(np.log1p(blur(tau, 7)))
        relief = np.clip((gx * .5 + gy * .85) * 1.5, -1, 1) * .16 + np.clip((gx2 * .5 + gy2 * .85) * 9, -1, 1) * .20
        deep = np.cumsum(blur(tau, 4), 0)
        light = .54 + .20 * np.exp(-.012 * deep) + relief + .28 * (1 - np.exp(-.8 * np.maximum(hot, 0))) * np.exp(-.25 * blur(tau, 5))
        a = .96 * (1 - np.exp(-.62 * tau))
        edge = soft(np.minimum.reduce(np.broadcast_arrays(np.arange(big)[:, None], np.arange(big)[None], big - 1 - np.arange(big)[:, None], big - 1 - np.arange(big)[None])).astype(F), 2, 26)
        a *= edge
        pre, a = ((x.reshape(cell, 2, cell, 2).mean((1, 3))) for x in (light * a, a))
        spread = blur(pre, 2.5) / (blur(a, 2.5) + 1e-3)
        shots.append((np.where(a > .02, pre / np.maximum(a, .02), np.clip(spread, .3, 1)), a))
    save(out / "kit-spray.png", sheet([s[0] for s in shots], 8), sheet([s[1] for s in shots], 8))


# ---- a puddle, and the light on it
def basin(n):
    """how deep the water stands, below 0 on dry ground, for a puddle that fills the picture"""
    rng = np.random.default_rng(5)
    y, x = (np.mgrid[0:n, 0:n].astype(F) + .5) / n * 2 - 1
    x = x + .10 * noise((n, n), (n * .5, n * .5), rng)
    y = y + .10 * noise((n, n), (n * .5, n * .5), rng)
    r = np.sqrt(x * x + y * y)
    rough = .17 * noise((n, n), (n * .42, n * .42), rng) + .10 * noise((n, n), (n * .16, n * .16), rng) + .035 * fbm((n, n), (n * .05, n * .05), rng, 4)
    h = .80 - r + rough * (1 - soft(r, .84, .99))
    return np.where(h > 0, h * soft(1 - r, 0, .12), h) - (1 - soft(1 - r, 0, .10)) * .3


def pool(out, n=1024):
    rng, h = np.random.default_rng(6), basin(n)
    gy, gx = np.gradient(blur(h, 2))
    slope = -(gx * -.55 + gy * -.83) / (np.hypot(gx, gy) + 1e-6)                       # which way the shore looks
    water, wet = soft(h, 0, .012), soft(h, -.085, -.004) * (.75 + .25 * noise((n, n), (n * .03, n * .03), rng))
    rim = np.exp(-((h - .010) / .0075) ** 2)                                          # the water stands up at its edge and catches the light on one side
    sky = .5 + .5 * np.clip(fbm((n, n), (n * .30, n * .55), rng, 4) * .9, -1, 1)
    depth = soft(h, 0, .30)
    grey = .13 + .10 * (1 - depth) + .20 * soft(sky, .35, .95) + rim * (.10 + .55 * np.clip(slope, 0, 1) ** 2)
    alpha = np.maximum(water * (.70 + .20 * depth), np.clip(wet, 0, 1) * .42)
    save(out / "kit-pool.png", np.where(water > .02, grey * water + .05 * (1 - water), .05), alpha)


def gleam(out, cell=256, pictures=16):
    rng, big = np.random.default_rng(8), cell * 2
    h = basin(1024)[::1024 // big, ::1024 // big]
    inside = soft(h, .012, .06)
    y, x = (np.mgrid[0:big, 0:big].astype(F) + .5) / big * 2 - 1
    spots, apart = [], .50
    while len(spots) < 6:                                                              # where drops fall; closer together if there is no room
        a, b = rng.uniform(-.75, .75, 2)
        apart *= .998
        if h[int((b + 1) / 2 * big), int((a + 1) / 2 * big)] > .06 and all(np.hypot(a - p[0], b - p[1]) > apart for p in spots):
            spots.append((a, b, len(spots) / 6 + rng.uniform(-.03, .03), rng.uniform(.6, 1)))
    swell = [(rng.integers(5, 12) * (1 if rng.random() < .5 else -1), rng.integers(5, 12), rng.integers(1, 3), rng.uniform(0, 6.28)) for _ in range(9)]
    torn = soft(fbm((big, big), (big * .10, big * .10), rng, 3), -.45, .55)
    shots = []
    for i in range(pictures):
        t = i / pictures
        up = sum(np.sin(np.pi * (kx * x + ky * y) + 2 * np.pi * w * t + p) for kx, ky, w, p in swell) * .0011          # a breath of wind on it
        for a, b, t0, strong in spots:
            age = (t - t0) % 1.
            r, front = np.hypot(x - a, y - b), .02 + .40 * age
            pack = np.exp(-((r - front) / (.020 + .040 * age)) ** 2)
            up = up + strong * .0075 * pack * np.sin((r - front) * 135) * np.exp(-2.6 * age) * soft(age, 0, .04) / np.sqrt(.25 + 6 * r)
        gy, gx = np.gradient(up * big / 2)
        glint = np.clip(-(gx * -.55 + gy * -.83) * 3.4 - .12, 0, None) ** 1.7 * (.35 + .65 * torn)
        shots.append(np.clip(glint * inside, 0, 1).reshape(cell, 2, cell, 2).mean((1, 3)))
    save(out / "kit-gleam.png", sheet(shots, 4))


# ---- fine dust in a gust
def gust(out, w=256, h=128, pictures=32):
    rng, period = np.random.default_rng(21), w * 2
    y, x = np.mgrid[0:h, 0:w].astype(F)
    x, y = (x + .5) / w * 2 - 1, (y + .5) / h * 2 - 1
    layers = [(fbm((h, period), (h * .055 * s, w * .55 * s), rng, 3, .6), k) for s, k in ((1, 1), (.6, 2), (1.7, 1))]
    puffs = [(noise((h, period), (h * .5, w * .5), rng), k) for k in (1, 2)]
    shots = []
    for i in range(pictures):
        t = i / pictures
        a = np.zeros((h, w), F)
        bend = (.16 * np.sin(2 * np.pi * (x[0] * .35 + t)) + .10 * x[0]) * h / 2              # the whole gust waves
        for (n, k), much in zip(layers, (1, .7, .8)):
            line = np.roll(n, int(round(period * k * t)), 1)[:, :w]
            a += much * soft(line, .30, 1.15)
        puff = sum(np.roll(n, int(round(period * k * t)), 1)[:, :w] for n, k in puffs) * .5
        a = (a + .16) * soft(puff, -.55, .75)
        rows = np.arange(h)[:, None] + bend[None]
        lo = np.clip(np.floor(rows).astype(int), 0, h - 2)
        f = np.clip(rows - lo, 0, 1)
        cols = np.broadcast_to(np.arange(w)[None], (h, w))
        a = a[lo, cols] * (1 - f) + a[lo + 1, cols] * f
        a *= soft(1 - np.abs(x), 0, .55) * np.exp(-(y / (.42 - .10 * x)) ** 2 * 1.4) * soft(1 - np.abs(y), 0, .2)
        shots.append(np.rot90(1 - np.exp(-1.15 * a)))
    alpha = sheet(shots, 8)
    save(out / "kit-gust.png", np.full_like(alpha, .92), alpha)


# ---- a shaft of light
def ray(out, w=128, h=1024, pictures=8):
    """A thread of heat from end to end, in eight moments: it flares, throws torn licks along its way, thins out and breaks into glowing pieces."""
    rng = np.random.default_rng(31)
    y, x = np.mgrid[0:h, 0:w].astype(F)
    x, v = (x + .5) / w * 2 - 1, 1 - (y + .5) / h                                       # v runs with the light, up the picture
    wander = [(noise((h, 4), (h * .16, 99), rng)[:, :1], 1), (noise((h, 4), (h * .05, 99), rng)[:, :1], 2)]
    knots = [(noise((h, 4), (h * .09, 99), rng)[:, :1], 2), (noise((h, 4), (h * .025, 99), rng)[:, :1], 3)]
    licks = [(fbm((h, w), (h * .11, w * .22), rng, 5, .62), 2), (fbm((h, w), (h * .045, w * .10), rng, 4, .6), 3)]
    gaps = fbm((h, 4), (h * .070, 99), rng, 3, .5)[:, :1]
    run = lambda n, k, t: np.roll(n, -int(round(h * k * t * .5)), 0)
    shots = []
    for i in range(pictures):
        t = i / (pictures - 1)
        line = .022 * run(*wander[0], t) + .014 * run(*wander[1], t)                     # hardly: three of these lie crosswise and have to meet in the middle
        fat = np.clip(.55 + .55 * run(*knots[0], t) + .30 * run(*knots[1], t), .10, 1.6)   # hot knots run along it, thin places between them
        broken = soft(gaps * .8 + .5 * fat + 1.5 - 2.6 * np.clip((t - .25) / .75, 0, 1), 0, 1.0)   # in the end it falls to pieces, each drawn out to a point
        r = x - line
        thin = 1 - .55 * t
        core = np.exp(-(r / (.075 * fat * thin * broken + .008)) ** 2) * (.35 + .75 * fat)
        tongue = run(*licks[0], t) * .60 + run(*licks[1], t) * .30 - np.abs(r) * (2.3 + 1.6 * t) + .60 * fat
        torn = np.clip(tongue, 0, 1.2) ** 1.4 * np.exp(-(r / .50) ** 2) * .75
        halo = np.exp(-(np.abs(r) / .30) ** 1.3) * .10 * (.4 + .8 * fat)
        ends = soft(v, 0, .02) * soft(1 - v, 0, .05)
        a = (core * 1.5 + torn * (1 - .6 * t) + halo * (1 - t)) * ends * broken * soft(1 - np.abs(x), 0, .25)
        shots.append(1 - np.exp(-1.5 * a))
    save(out / "kit-ray.png", sheet(shots, 8))


def plate(out, n=256):
    """Sixteen thin plates of glass or ice: four to six corners, an almost clear face, one bright edge, here and there a crack"""
    rng = np.random.default_rng(7)
    y, x = np.mgrid[0:n, 0:n].astype(F)
    x, y = (x + .5) / n * 2 - 1, 1 - (y + .5) / n * 2
    shots = []
    for _ in range(16):
        k = rng.integers(4, 7)
        a = np.sort((np.arange(k) + rng.uniform(-.28, .28, k)) / k * 2 * np.pi + rng.uniform(0, 6.3))
        r = rng.uniform(.62, .90, k)
        px, py = r * np.cos(a) * rng.uniform(.62, 1.0), r * np.sin(a)
        d, side = np.full((n, n), 9., F), np.zeros((n, n), F)
        warp = .012 * noise((n, n), (18, 18), rng, False)
        for j in range(k):
            x0, y0, x1, y1 = px[j], py[j], px[(j + 1) % k], py[(j + 1) % k]
            ex, ey = x1 - x0, y1 - y0
            far = np.hypot(ex, ey)
            e = ((x - x0) * -ey + (y - y0) * ex) / far + warp                            # inside is positive
            lit = .35 + .65 * max(0, (ex * .9 - ey * .45) / far * .5 + .5)                # an edge catches the light or it doesn't
            side, d = np.where(e < d, lit, side), np.minimum(d, e)
        inside, grain, tilt = soft(d, 0, .018), fbm((n, n), (90, 26), rng, 5, .55), rng.uniform(0, 6.3)
        across = np.cos(tilt) * x + np.sin(tilt) * y
        edge = np.exp(-(d / .030) ** 2) * side * (.75 + .25 * noise((n, n), (40, 40), rng, False)) + np.exp(-np.abs(d - .085) / .020) * .30 * side
        face = .07 + .07 * across + .06 * np.clip(grain, 0, 1) + .12 * np.exp(-d / .10)
        crack = np.exp(-((across - .10 * grain - rng.uniform(-.3, .3)) / .010) ** 2) * .30 * soft(fbm((n, n), (50, 50), rng, 3, .5), -.1, .5)
        shots.append(np.clip((edge + face + crack) * inside, 0, 1))
    save(out / "kit-plate.png", sheet(shots, 4))


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    folder = Path(args[0])
    folder.mkdir(parents=True, exist_ok=True)
    for name in args[1:] or ["spray", "pool", "gleam", "gust", "ray", "plate"]:
        globals()[name](folder)
