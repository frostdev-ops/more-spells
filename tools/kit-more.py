# SPDX-License-Identifier: MIT
"""Paints the pictures of blocks/kit-more.json, neutral white and grey unless a picture says otherwise. NumPy and Pillow, processor only, seconds each.

kit-more-hold   eight pictures of a held beam from end to end (up the picture): a thin uneven core, threads that leave it and come back, haze
kit-more-run    eight streaks with soft ends, for what runs along a line
kit-more-shaft  32 pictures, 0.9 s: light runs out from a point, stands in fine streaks beside each other, and goes from the start outwards
kit-more-vine   four pieces of a twisted, thorny vine, lit from above; they join end to end
kit-more-web    a spider's web from above in four rings, 2 x 2: each fills its picture, the rings' outer edges are at 0.30, 0.55, 0.80 and 1
kit-more-dial   the face of a clock from above
kit-more-hands  its long hand, its short hand, and the light a hand leaves behind on its way, 30 degrees of it. The middle of the clock is at the bottom
kit-more-plate  sixteen thin splinters of a ward, bright at the edges

  python3 -I tools/kit-more.py [vfx folder [names without "kit-more-"]]
"""
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT = Path(sys.argv[1] if len(sys.argv) > 1 else "vfx")


def save(name, light, a):
    """light: linear, 0 to 1; one number a pixel, or red, green and blue."""
    light = np.asarray(light)
    if light.ndim == 2:
        light = np.repeat(light[..., None], 3, -1)
    srgb = np.where(light <= 0.0031308, light * 12.92, 1.055 * np.clip(light, 1e-9, 1) ** (1 / 2.4) - 0.055)
    im = (np.concatenate([srgb, np.clip(a, 0, 1)[..., None]], -1).clip(0, 1) * 255 + 0.5).astype(np.uint8)
    im[..., :3] &= np.where(im[..., 3:] == 0, 254, 255).astype(np.uint8)      # an odd colour would cook to an alpha of 1/255
    Image.fromarray(im, "RGBA").save(OUT / f"kit-more-{name}.png", optimize=True)


def shine(name, a):
    """For what is only ever added to the scene: colour and alpha share the light, which gives it fine steps in the dark (see tools/kit-art.py)."""
    a = np.clip(a, 0, 1)
    a = np.sqrt(a * a / (a + 0.006) * 1.006)
    save(name, a, a)


def noise(x, seed, period):
    """Smooth, periodic value noise."""
    r = np.random.default_rng(seed).random(period)
    i = np.floor(x).astype(int)
    f = x - i
    f = f * f * (3 - 2 * f)
    return r[i % period] * (1 - f) + r[(i + 1) % period] * f


def noise2(x, y, seed, px, py):
    r = np.random.default_rng(seed).random((py, px))
    i, j = np.floor(x).astype(int), np.floor(y).astype(int)
    f, g = x - i, y - j
    f, g = f * f * (3 - 2 * f), g * g * (3 - 2 * g)
    at = lambda b, a: r[b % py, a % px]
    return (at(j, i) * (1 - f) + at(j, i + 1) * f) * (1 - g) + (at(j + 1, i) * (1 - f) + at(j + 1, i + 1) * f) * g


def soft(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)


def cell(w, h):
    """x -1 to 1 across, y 0 at the bottom to 1 at the top."""
    return np.meshgrid((np.arange(w) + 0.5) / w * 2 - 1, 1 - (np.arange(h) + 0.5) / h)


def sheet(pictures, columns):
    rows = [np.concatenate(pictures[i:i + columns], 1) for i in range(0, len(pictures), columns)]
    return np.concatenate(rows, 0)


def hold(w=128, h=1024, n=8):
    """A held beam that streams: a torn core, three loose strands that wind about it, fibres that leave it. Eight pictures for ever; everything in them comes twice along the
    line and moves on by whole parts of that, the core's gaps twice as fast as the strands."""
    x0, y = cell(w, h)
    v, out = 2 * y, []
    x = x0 / (0.34 + 0.66 * soft(y / 0.17))                      # it leaves the hand as one
    turn = lambda many, on, by: 2 * np.pi * (many * v - on * s) + by
    for k in range(n):
        s = k / n
        q = v - s
        flow, fine = noise(q * 6 + 60, 1001, 6), noise(q * 17 + 170, 1002, 17)
        mid = 0.05 * np.sin(turn(1, 1, 0)) + 0.035 * np.sin(turn(3, 1, 1.0)) + 0.05 * (noise(q * 9 + 90, 1003, 9) - 0.5)
        thick = 0.052 * (0.55 + 0.9 * noise(q * 5 + 50, 1004, 5))
        full = soft((0.72 * flow + 0.28 * fine - 0.33) / 0.24)
        a = (0.10 + 0.90 * full) * np.exp(-((x - mid) / thick) ** 2)
        a += 0.20 * (0.35 + 0.65 * full) * np.exp(-np.abs(x - mid) / 0.13)
        for i, (many, on, far) in enumerate(((2, 1, 0.36), (2, 1, 0.31), (3, 1, 0.25))):
            angle = turn(many, on, 2.1 * i)
            way = mid + far * np.sin(angle) * (0.60 + 0.55 * noise(q * 4 + 40 + i, 1010 + i, 4))
            thin = 0.020 + 0.034 * noise(q * 11 + 110 + i, 1020 + i, 11)
            torn = soft((noise(q * 7 + 70 + 2 * i, 1030 + i, 7) - 0.30) / 0.22)
            a += (0.52 + 0.30 * np.cos(angle)) * torn * np.exp(-((x - way) / thin) ** 2)
        rng = np.random.default_rng(1050)
        for i in range(9):                                       # fibres: they trail behind and lean outwards
            at, long, side, far = rng.random(), rng.uniform(0.10, 0.22), rng.choice((-1, 1)), rng.uniform(0.35, 0.75)
            f = ((at - q) % 1) / long                            # 0 at its head
            a += 0.62 * (f < 1) * soft(f / 0.10) * np.clip(1 - f, 0, 1) ** 1.3 * np.exp(-((x - mid - side * far * f ** 1.4) / (0.020 + 0.03 * f)) ** 2)
        mist = noise2(x * 3 + 30 + 0.6 * np.sin(turn(2, 1, 0)), q * 12 + 120, 1005, 32, 12)
        a += 0.17 * mist ** 1.5 * np.exp(-(x / 0.42) ** 2)
        a *= soft(y / 0.006) * soft((1 - y) / 0.012) * soft((1 - np.abs(x0)) / 0.2)
        out.append(a)
    a = sheet(out, n)
    save("hold", np.ones_like(a), a)


def run(w=64, h=512, n=8):
    x, y = cell(w, h)
    out = []
    for k in range(n):
        s = 2000 + 20 * k
        rng, a = np.random.default_rng(s), 0
        for i in range(rng.integers(2, 5)):
            at, long, high = rng.uniform(-0.45, 0.45), rng.uniform(0.45, 0.95), rng.uniform(0, 1)
            lo = high * (1 - long)
            f = np.clip((y - lo) / long, 0, 1)
            way = at + 0.16 * (noise(y * 3 + 5 * i, s + i, 32) - 0.5)
            thin = 0.028 + 0.05 * rng.random()
            a = a + rng.uniform(0.35, 1.0) * f ** 1.5 * soft((1 - f) / 0.18) * np.exp(-((x - way) / thin) ** 2) * (0.6 + 0.4 * noise(y * 14, s + 9 + i, 32))
        a = a + 0.16 * soft(y / 0.6) * soft((1 - y) / 0.35) * np.exp(-(x / 0.4) ** 2)
        out.append(a * soft((1 - np.abs(x)) / 0.3))
    a = sheet(out, n)
    save("run", np.ones_like(a), a)


def shaft(w=128, h=256, n=32):
    x, y = cell(w, h)
    rng = np.random.default_rng(31)
    side = np.linspace(-0.86, 0.86, 13) + rng.uniform(-0.05, 0.05, 13)
    wide, much = rng.uniform(0.022, 0.085, 13), rng.uniform(0.25, 1.0, 13)
    lo, hi = rng.uniform(0.0, 0.10, 13), rng.uniform(0.62, 0.98, 13)
    u = x / np.maximum(0.045 + 0.85 * y, 1e-3)                  # which streak: they all leave one point
    out = []
    for k in range(n):
        t = 0.9 * (k + 0.5) / n
        front, back = 1.12 * (1 - (1 - min(t / 0.15, 1)) ** 2), 1.15 * soft((t - 0.42) / 0.46)
        a = 0
        for i in range(13):
            glint = 0.72 + 0.28 * np.sin(2 * np.pi * (0.8 + 0.5 * much[i]) * t * 2 + 9 * i + 3 * y)
            mine = front * (0.86 + 0.14 * rng_table[i])
            env = soft((y - lo[i]) / 0.10 + 0.4) * soft((hi[i] - y) / 0.45) * soft((mine - y) / 0.16) * soft((y - back + 0.14 * rng_table[i]) / 0.22 + 1.0 * (back <= 0))
            a = a + much[i] * glint * env * np.exp(-(np.abs(u - side[i]) / (wide[i] + 0.03)) ** 1.5)
        body = 0.34 * np.exp(-(np.abs(u) / 0.72) ** 3) * soft((front - y) / 0.25) * soft((y - back) / 0.3 + 1.0 * (back <= 0)) * soft((0.95 - y) / 0.8)
        a = (0.62 * a + body) * (0.25 + 0.75 * np.exp(-1.9 * y)) * soft(y / 0.02) * soft((1 - np.abs(x)) / 0.12)
        out.append(a)
    a = sheet(out, 8)
    save("shaft", np.ones_like(a), a * 0.95)


def veil(w=256, h=1024, n=4):
    """A sheet of light that stands: a few broad folds with fine ones in them, soft on all sides, stronger above than at the ground."""
    x, y = cell(w, h)
    out = []
    for k in range(n):
        s = 5200 + 30 * k
        lean = 0.10 * (noise(y * 2.0 + 0.3, s, 16) - 0.5)
        broad = noise((x + lean) * 2.2 + 8, s + 1, 32)
        fine = noise((x + lean * 1.4) * 9 + 40, s + 2, 128) * 0.6 + noise((x + lean) * 23 + 90, s + 3, 256) * 0.4
        along = 0.80 + 0.20 * noise2((x + 1) * 2.5, y * 5, s + 4, 16, 16)
        a = (0.30 + 0.70 * broad ** 1.5) * (0.62 + 0.38 * fine) * along
        a = a * soft((1 - np.abs(x)) / 0.75) * soft((1 - y) / 0.30) * (0.35 + 0.65 * soft(y / 0.55)) * soft(y / 0.05)
        out.append(a / a.max())
    a = sheet(out, 4)
    save("veil", np.ones_like(a), a * 0.95)


rng_table = np.random.default_rng(77).random(64)


def vine(w=128, h=512, n=4):
    """Three stems wound about each other (whole turns, so the pieces join), bark in furrows, thorns on both sides."""
    x, y = cell(w, h)
    lights, alphas = [], []
    for k in range(n):
        s = 3000 + 50 * k
        rng = np.random.default_rng(s)
        best, light = np.full_like(x, -9.0), np.zeros_like(x)
        for i in range(3):
            phase = i / 3 * 2 * np.pi
            way = 0.17 * np.sin(2 * np.pi * y + phase) + 0.03 * np.sin(4 * np.pi * y + 2 * i)
            depth = np.cos(2 * np.pi * y + phase)
            half = (0.20, 0.165, 0.14)[i] * (1 + 0.16 * (noise(y * 8, s + i, 8) - 0.5))
            u = (x - way) / half
            inside = np.abs(u) < 1
            z = np.sqrt(np.clip(1 - u * u, 0, 1))
            furrow = noise2((u * 1.1 + 2) * 5, y * 6 + u, s + 5 + i, 32, 6) * 0.6 + noise2((u * 1.1 + 2) * 11, y * 16, s + 8 + i, 64, 16) * 0.4
            shade = (0.16 + 0.62 * np.clip(-0.55 * u + 0.75 * z, 0, 1)) * (0.45 + 0.85 * furrow) + 0.20 * np.exp(-((u + 0.55) / 0.13) ** 2) * furrow
            shade *= 0.55 + 0.45 * (depth * 0.5 + 0.5)
            top = np.where(inside, depth + 0.6 * z, -9)
            light, best = np.where(top > best, shade, light), np.maximum(top, best)
        edge = np.full_like(x, 9.0)                               # how far outside the stems, for a soft rim
        for i in range(3):
            phase = i / 3 * 2 * np.pi
            way = 0.17 * np.sin(2 * np.pi * y + phase) + 0.03 * np.sin(4 * np.pi * y + 2 * i)
            half = (0.20, 0.165, 0.14)[i] * (1 + 0.16 * (noise(y * 8, s + i, 8) - 0.5))
            edge = np.minimum(edge, np.abs(x - way) - half)
        a = np.clip(0.5 - edge * w / 2 / 1.5, 0, 1)
        for i in range(7):                                        # thorns: broad foot, bent point, always forwards
            d, foot = (-1) ** i, 0.07 + 0.86 * (i + rng.uniform(0.1, 0.9)) / 7
            long, lean = rng.uniform(0.34, 0.52), rng.uniform(0.035, 0.06)
            q = np.clip((d * x - 0.20) / long, 0, 1)
            mid = foot + lean * q ** 1.6 * 1.6
            thick = 0.030 * (1 - q) ** 1.1 + 0.0012
            v = (y - mid) / thick
            t = np.clip((1 - np.abs(v)) * thick * h / 1.4, 0, 1) * (d * x > 0.12) * (d * x < 0.20 + long)
            light = np.where(t > a, 0.30 + 0.45 * np.clip(v, 0, 1) + 0.35 * q, light)
            a = np.maximum(a, t)
        lights.append(np.clip(light, 0.015, 1)), alphas.append(a)
    save("vine", sheet(lights, n), sheet(alphas, n))


RINGS = (0.30, 0.55, 0.80, 1.0)


def web(n=512, over=4):
    """Radials at uneven angles, and turns of thread that hang through between them, towards the middle."""
    rng = np.random.default_rng(5)
    spokes = 17
    at = (np.arange(spokes) + rng.uniform(-0.24, 0.24, spokes)) * 2 * np.pi / spokes
    ends = rng.uniform(0.88, 1.0, spokes)
    middle = np.array([0.035, -0.02])
    lines = []                                                    # points, width in metres of an 8 m web, strength
    def spoke(i, r):
        b = 0.012 * np.sin(5 * r + i * 2.3)
        return middle * (1 - r) + r * np.stack([np.cos(at[i % spokes] + b), np.sin(at[i % spokes] + b)], -1)
    for i in range(spokes):
        r = np.linspace(0, ends[i], 60)[:, None]
        lines.append((np.stack([spoke(i, q) for q in r[:, 0]]), rng.uniform(0.030, 0.046), 1.0))
        if rng.random() < 0.45:                                   # some end in a fork
            a, b = spoke(i, ends[i] * 0.86), spoke(i, ends[i])
            side = rng.choice((-1, 1)) * 0.06 * np.array([-(b - a)[1], (b - a)[0]]) / np.linalg.norm(b - a)
            lines.append((np.array([a, (a + b) / 2 + side * 0.6, b + side * 1.5]), 0.032, 0.9))
    knots, turns = [], 15
    for k in range(turns):
        base = 0.065 + 0.84 * (k / (turns - 1)) ** 1.22
        for i in range(spokes):
            j = i + 1
            r0 = base * (1 + 0.05 * rng.uniform(-1, 1)) + 0.03 * i / spokes
            r1 = base * (1 + 0.05 * rng.uniform(-1, 1)) + 0.03 * j / spokes
            if r0 > ends[i] or r1 > ends[j % spokes] or rng.random() < 0.055:
                continue
            a, b = spoke(i, r0), spoke(j, r1)
            f = np.linspace(0, 1, 14)[:, None]
            deep = rng.uniform(0.10, 0.24) if rng.random() > 0.08 else 0.42
            lines.append((a * (1 - f) + b * f - (a + b) / 2 * deep * 4 * f * (1 - f) * 0.75, rng.uniform(0.020, 0.032), rng.uniform(0.6, 0.95)))
            if rng.random() < 0.12:
                lines.append((a * (1 - f) + b * f - (a + b) / 2 * (deep + 0.10) * 4 * f * (1 - f) * 0.75, 0.018, 0.6))
            knots.append((a, rng.uniform(0.016, 0.030)))
    out = []
    for q, edge in enumerate(RINGS):
        inner = RINGS[q - 1] if q else 0.0
        big, half = n * over, edge * 1.04
        im = Image.new("L", (big, big), 0)
        d = ImageDraw.Draw(im)
        to = lambda p: tuple(((np.asarray(p) / half) * 0.5 + 0.5) * big)
        px = lambda metres: max(metres / 4 / half * 0.5 * big, 1.1)
        for pts, wide, strong in lines:
            thin = wide / 4 / half * 0.5 * big                    # thinner than a pixel: fainter instead
            layer = int(255 * strong * min(thin / 1.1, 1))
            d.line([to(p) for p in pts], fill=layer, width=max(int(round(thin)), 1), joint="curve")
        for p, r in knots:
            c, s = to(p), px(r)
            d.ellipse([c[0] - s, c[1] - s, c[0] + s, c[1] + s], fill=235)
        a = np.asarray(im.filter(ImageFilter.GaussianBlur(0.8)).resize((n, n), Image.LANCZOS), float) / 255
        v = ((np.arange(n) + 0.5) / n * 2 - 1) * half
        x, y = np.meshgrid(v, v)
        r = np.hypot(x, y)
        mat = 0.34 * np.exp(-(r / 0.085) ** 2) * (0.35 + 0.9 * noise2(x * 60 + 200, y * 60 + 200, 9, 512, 512))
        a = np.clip(a * 1.25 + mat, 0, 1)
        ring = 1.0 if q == 0 else np.clip((r - inner) / 0.012 + 0.5, 0, 1)
        a *= ring * (1.0 if q == 3 else np.clip((edge - r) / 0.012 + 0.5, 0, 1))
        a *= np.clip((half - np.maximum(abs(x), abs(y))) / 0.01, 0, 1)
        out.append(a)
    a = sheet(out, 2)
    save("web", 0.62 + 0.38 * a, a)


def dial(n=1024):
    v = (np.arange(n) + 0.5) / n * 2 - 1
    x, y = np.meshgrid(v, -v)
    r, a = np.hypot(x, y), np.arctan2(x, y) / (2 * np.pi)
    px = 2 / n
    line = lambda d, w: np.exp(-(d / (w + 0.6 * px)) ** 2)
    out = 0.9 * line(r - 0.965, 0.0022) + 0.45 * line(r - 0.93, 0.0010) + 0.55 * line(r - 0.60, 0.0014) + 0.25 * line(r - 0.585, 0.0008) + 0.7 * line(r - 0.055, 0.002)
    out += 0.16 * np.exp(-((r - 0.965) / 0.030) ** 2) + 0.07 * np.exp(-((r - 0.60) / 0.05) ** 2)
    def marks(count, lo, hi, w, strong, skip=0):
        k = np.round(a * count)
        off = (a - k / count) * 2 * np.pi * r
        keep = np.ones_like(a) if not skip else (np.mod(k, skip) != 0)
        return strong * line(off, w) * soft((r - lo) / 0.006) * soft((hi - r) / 0.006) * keep
    out += marks(60, 0.895, 0.928, 0.0016, 0.75, 5) + marks(12, 0.80, 0.928, 0.0045, 1.0) + marks(12, 0.70, 0.785, 0.0014, 0.5) + marks(4, 0.60, 0.785, 0.0030, 0.8) + marks(120, 0.60, 0.615, 0.0012, 0.5)
    worn = 0.62 + 0.55 * noise2((x + 1) * 9, (y + 1) * 9, 3, 32, 32) * noise2((x + 1) * 31, (y + 1) * 31, 4, 64, 64) * 2
    shine("dial", np.clip(out * worn, 0, 1) * soft((1 - r) / 0.012))


def hands(w=256, h=512):
    x, y = cell(w, h)
    x = x * 0.5                                                  # in lengths of the picture
    px = 1.0 / h
    def body(half):
        d = np.abs(x) - half
        return np.clip(0.5 - d / px / 1.5, 0, 1), np.exp(-np.maximum(d, 0) / 0.012)
    out = []
    for long, w0, w1, eye in ((0.97, 0.016, 0.004, 0.70), (0.97, 0.030, 0.007, 0.62)):
        half = lerp(w0, w1, np.clip(y / long, 0, 1)) + 0.030 * np.exp(-((y - eye) / 0.045) ** 2)
        hole = np.exp(-((y - eye) / 0.026) ** 2) * 0.024
        a, glow = body(np.where(y < long, half, 0))
        a = a * np.clip((np.abs(x) - hole) / px / 1.5 + 0.5, 0, 1) * soft((long - y) / 0.01)
        ridge = 0.62 + 0.38 * np.exp(-(x / (half * 0.35 + 1e-4)) ** 2)
        a = a * ridge + 0.30 * glow * soft((long + 0.02 - y) / 0.04)
        out.append(np.clip(a, 0, 1) * soft(y / 0.01))
    r, a = np.hypot(x, y), np.degrees(np.arctan2(x, y))          # the hand is at +15 degrees, what it left lies behind it
    f = np.clip((a + 15) / 30, 0, 1)
    out.append(0.85 * f ** 2.2 * soft((15 - a) / 0.6) * soft((0.93 - r) / 0.05) * soft((r - 0.10) / 0.3))
    a = sheet(out + [np.zeros_like(out[0])], 4)                  # the fourth place is empty: sides must be powers of two
    shine("hands", a)


def lerp(a, b, f):
    return a + (b - a) * f


def plate(c=256, n=4):
    x, y = cell(c, c)
    y = y * 2 - 1
    out = []
    for k in range(n * n):
        rng = np.random.default_rng(700 + k)
        corners = rng.integers(5, 8)
        a = np.sort((np.arange(corners) + rng.uniform(-0.32, 0.32, corners)) * 2 * np.pi / corners)
        r = rng.uniform(0.52, 0.94, corners)
        p = np.stack([r * np.cos(a), r * np.sin(a) * rng.uniform(0.8, 1.0)], -1)
        d = np.full_like(x, 9.0)                                  # how far inside, a convex plate: the nearest edge
        shine = np.zeros_like(x)
        for i in range(corners):
            q, e = p[i], p[(i + 1) % corners] - p[i]
            m = np.array([-e[1], e[0]]) / np.linalg.norm(e)
            s = (x - q[0]) * m[0] + (y - q[1]) * m[1]
            shine = np.maximum(shine, np.exp(-(s / 0.022) ** 2) * (0.60 + 0.55 * np.clip(m @ (0.4, -0.9), 0, 1)))
            d = np.minimum(d, s)
        inside = np.clip(d * c / 2 / 1.4 + 0.5, 0, 1)
        slope = rng.uniform(0, 2 * np.pi)
        face = 0.035 + 0.10 * soft((x * np.cos(slope) + y * np.sin(slope)) * 0.7 + 0.5)
        scratch = noise2((x * np.cos(slope) + y * np.sin(slope) + 2) * 5, (y * np.cos(slope) - x * np.sin(slope) + 2) * 34, 800 + k, 64, 256) ** 4
        rim = 0.50 * np.exp(-np.maximum(d, 0) / 0.07)
        out.append(np.clip(face + 0.22 * scratch + rim * 0.55 + shine, 0, 1) * inside + 0.10 * np.exp(-np.maximum(-d, 0) / 0.05) * (1 - inside) * soft((1 - np.maximum(abs(x), abs(y))) / 0.06))
    a = sheet(out, n)
    save("plate", np.ones_like(a), a)


PICTURES = dict(hold=hold, run=run, shaft=shaft, vine=vine, veil=veil, web=web, dial=dial, hands=hands, plate=plate)

if __name__ == "__main__":
    names = sys.argv[2:] or list(PICTURES)
    with ProcessPoolExecutor(8) as pool:
        for job in [pool.submit(PICTURES[n]) for n in names]:
            job.result()
