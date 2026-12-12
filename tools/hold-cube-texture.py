#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
# Writes vfx/hold-cube-face.png: one face of Hold Person's crystal cube (src/Impacts/HoldCube.cs plays five of them around the held one).
# Opaque deep-red crystal: darker in the middle, lighter toward a bevelled rim with a bright inner edge line, faint facet lines from the
# corners, a soft diagonal sheen and a little grain, so it reads as solid glassy stone and hides whatever is inside. RGBA, alpha 250
# everywhere but a 2 px clear margin (no bleed with the clamp sampler). 512x512.
#   python3 tools/hold-cube-texture.py
import math, random
from pathlib import Path
from PIL import Image, ImageFilter

N = 512
RIM = 0.075          # of the face: the bevel's width
random.seed(7)


def face() -> Image.Image:
    img = Image.new('RGBA', (N, N), (0, 0, 0, 0))
    px = img.load()
    for y in range(N):
        for x in range(N):
            u, v = (x + 0.5) / N, (y + 0.5) / N
            if min(x, y, N - 1 - x, N - 1 - y) < 2:
                continue
            edge = min(u, v, 1 - u, 1 - v)                     # 0 at the rim, 0.5 in the middle
            centre = 1 - min(1.0, math.hypot(u - 0.5, v - 0.5) / 0.7071)
            r, g, b = 120 + 40 * (1 - centre), 10 + 8 * (1 - centre), 18 + 10 * (1 - centre)
            # facets: faint lines from the corners to a point a little off the middle
            for cx, cy in ((0, 0), (1, 0), (0, 1), (1, 1)):
                dx, dy = 0.46 - cx, 0.43 - cy
                n = abs((u - cx) * dy - (v - cy) * dx) / math.hypot(dx, dy)
                t = ((u - cx) * dx + (v - cy) * dy) / (dx * dx + dy * dy)
                if 0 < t < 1 and n < 0.004:
                    k = 1 - n / 0.004
                    r, g, b = r + 50 * k, g + 18 * k, b + 22 * k
            # sheen: a soft diagonal band across the upper left
            d = (u + v - 0.62) / 0.12
            sheen = math.exp(-d * d) * 0.55
            r, g, b = r + 110 * sheen, g + 50 * sheen, b + 55 * sheen
            # bevel: lighter toward the rim, then a bright line where it meets the face
            if edge < RIM:
                k = 1 - edge / RIM
                r, g, b = r + 70 * k, g + 20 * k, b + 24 * k
            line = math.exp(-((edge - RIM) / 0.006) ** 2)
            r, g, b = r + 120 * line, g + 70 * line, b + 70 * line
            outer = math.exp(-((edge - 0.008) / 0.006) ** 2)
            r, g, b = r + 90 * outer, g + 50 * outer, b + 50 * outer
            grain = random.uniform(-6, 6)
            px[x, y] = (int(max(0, min(255, r + grain))), int(max(0, min(255, g + grain * 0.4))),
                        int(max(0, min(255, b + grain * 0.4))), 250)
    return img.filter(ImageFilter.SMOOTH)


if __name__ == '__main__':
    out = Path(__file__).resolve().parent.parent / 'vfx' / 'hold-cube-face.png'
    face().save(out)
    print(f'wrote {out}')
