#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
"""Original seamless vertical light shaft. Three crossed quads per segment give it volume from every azimuth."""
from math import cos, exp, pi, sin
from pathlib import Path
from PIL import Image

size = 512
art = Image.new("RGB", (size, size))
for j in range(size):
    t = j / (size - 1)
    # Segment length 30 m, pitch 85/3 m. Fade through the overlapping 1.667 m at each end.
    fade = min(1, min(t, 1 - t) * 18) ** 0.5
    a = t * 2 * pi * 18 / 17
    for i in range(size):
        x = (i + .5) / size - .5
        d = abs(x)
        if d > .32: continue
        def gauss(offset, radius):
            return exp(-((x - offset) / radius) ** 2)
        white = 240 * exp(-(d / .035) ** 4)
        gold = 192 * gauss(0, .054)
        blue = 118 * gauss(0, .085)
        violet = 49 * gauss(0, .155)
        arc = fringe = 0
        for sign in (-1, 1):
            margin = .087 + .012*sin(3*a + sign) + .005*sin(10*a) + .002*sin(38*a)
            arc += 171 * gauss(sign * margin, .0025) + 70 * gauss(sign * margin, .010)
            for strand in range(3):
                center = sign * (.131 + .012*strand + .026*cos(a*(strand+1) + strand) + .004*sin(18*a))
                fringe += gauss(center, .0016) * (76 + 61*sin(4*a+strand+sign))
        rgb = (white + .8*gold + violet + fringe, white + .56*gold + .8*blue + arc + .52*fringe,
               white + blue + violet + arc + 1.35*fringe)
        art.putpixel((i, j), tuple(min(255, round(v * fade)) for v in rgb))
art.save(Path(__file__).resolve().parents[1] / 'vfx/orbital-beam.png')
