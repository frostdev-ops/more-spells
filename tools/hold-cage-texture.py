#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
# Writes vfx/hold-cage.png: Hold Person's box of light as one camera-facing card. Grey on black (the particle's colour tints it, and the
# additive blend makes black clear): a tall rectangle with bright glowing edges, brighter corners, and a faint fill with soft vertical
# bands, so two cards fading in and out over each other shimmer. 256x256; the box takes the middle 53% across and 92% down, so a 2.6 m
# card is a box about 1.4 m wide and 2.4 m tall.
#   python3 tools/hold-cage-texture.py
import math
from pathlib import Path
from PIL import Image

N = 256
X0, X1, Y0, Y1 = 60, 196, 10, 246
EDGE = 2.5      # px: the edge line's half width
GLOW = 9.0      # px: how far its glow reaches


def value(x: float, y: float) -> float:
    inside = X0 <= x <= X1 and Y0 <= y <= Y1
    # distance to the nearest edge of the rectangle (inside or out)
    dx = max(X0 - x, 0.0, x - X1)
    dy = max(Y0 - y, 0.0, y - Y1)
    if inside:
        d = min(x - X0, X1 - x, y - Y0, Y1 - y)
    else:
        d = math.hypot(dx, dy)
    v = 0.0
    if d <= EDGE:
        v = 1.0
    else:
        v = math.exp(-((d - EDGE) / GLOW) ** 2) * 0.75
    # brighter corners
    cx = min(abs(x - X0), abs(x - X1))
    cy = min(abs(y - Y0), abs(y - Y1))
    corner = math.exp(-(cx * cx + cy * cy) / (2 * 14.0 ** 2))
    v = max(v, corner)
    if inside:
        bands = 0.5 + 0.5 * math.sin(x * 0.21) * math.sin(y * 0.045 + 1.3)
        v = max(v, 0.10 + 0.10 * bands)
    return min(v, 1.0)


def main() -> None:
    im = Image.new("RGB", (N, N))
    px = im.load()
    for y in range(N):
        for x in range(N):
            g = int(round(value(x + 0.5, y + 0.5) * 255))
            px[x, y] = (g, g, g)
    out = Path(__file__).resolve().parent.parent / "vfx" / "hold-cage.png"
    im.save(out)
    print(out)


if __name__ == "__main__":
    main()
