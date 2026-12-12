#!/usr/bin/env python3
"""Draw Orbital Strike's inventory texture from scratch with NumPy and Pillow."""
from math import cos, sin, pi, tau
from pathlib import Path
from random import Random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT = Path(__file__).resolve().parents[1] / "assets/icons/orbital-strike.png"
S = 4
N = S * 256
rng = Random(37)
u = rng.uniform
Y, X = np.mgrid[:N, :N].astype(np.float32) / S + 0.5 / S
X -= 128.5
rgb = np.zeros((N, N, 3), np.float32)


def glow(field, color):
    for channel, value in enumerate(color):
        rgb[:, :, channel] += field * value


def halo(x, y, rx, ry, color):
    glow(np.exp(-((X - x) / rx)**2 - ((Y - y) / ry)**2), color)


def plane():
    global image, brush
    image = Image.new("RGB", (N, N))
    brush = ImageDraw.Draw(image)


def points(path):
    return [(round((x + 128.5) * S), round(y * S)) for x, y in path]


def poly(path, color):
    brush.polygon(points(path), color)


def stroke(path, color, width):
    brush.line(points(path), color, round(S * width), joint="curve")


def emit(strength, *blooms):
    rgb[:] += np.asarray(image) * strength
    for radius, weight in blooms:
        rgb[:] += np.asarray(image.filter(ImageFilter.GaussianBlur(radius * S))) * weight


def star(x, y, r, color):
    poly([(x, y-r), (x+r*.15, y-r*.15), (x+r*.76, y), (x+r*.14, y+r*.16),
          (x, y+r), (x-r*.14, y+r*.16), (x-r*.76, y), (x-r*.15, y-r*.15)], color)


def orbit(rx, ry, cy, tilt, lo, hi, color, width):
    path = [(rx*cos(t), cy+ry*sin(t)+tilt*cos(t)) for t in np.linspace(lo, hi, 140)]
    stroke(path, color, width)


def shard(x, y, w, h, angle, hot):
    # Fractured stone with its sunward edge picked out in molten gold.
    def p(a, b):
        return x+a*w*cos(angle)-b*h*sin(angle), y+a*w*sin(angle)+b*h*cos(angle)
    tip, sun, base, back = p(-.2,-1), p(-.86,-.18), p(.23,1), p(.9,.03)
    mid = p(.07,-.14)
    poly([tip, sun, mid], hot)
    poly([tip, mid, back], (101, 69, 109))
    poly([sun, mid, base], (108, 50, 32))
    poly([base, mid, back], (42, 28, 63))
    stroke([tip, sun, base], "#ffb44c", .63)


# Fractal solar wind behind the upper aperture and splintered indigo rays behind the blast.
noise = np.zeros_like(X)
for n, gain in [(12, .6), (35, .28), (92, .2), (250, .16), (740, .12)]:
    seed = np.random.default_rng(n).normal(size=(n, n)).astype(np.float32)
    noise += np.asarray(Image.fromarray(seed).resize((N, N), Image.Resampling.BICUBIC)) * gain
impact = 171
sky = 49
veil = np.exp(-(((X/57)**2 + ((Y-74)/72)**2)) * 1.28)
glow(veil * np.maximum(0, 1+noise), (48, 22, 97))
halo(0, impact, 64, 32, (112, 39, 7))
halo(0, sky, 48, 17, (38, 39, 142))
plane()
for i in range(138):
    t, r = u(0, tau), u(39, 114)
    x, y = r*cos(t), impact-abs(r*sin(t))*.91
    poly([(0, impact), (x, y), (x*.67 + u(-6,6), y*.67 + impact*.33)],
         rng.choice(["#231050", "#120837", "#0c2163", "#170732"]))
for side in (-1, 1):
    for i in range(38):
        r = u(6, 49)*side
        poly([(r, u(30, 73)), (r*.7, u(65, 148)), (r*.56, impact)],
             rng.choice(["#631eae", "#111448", "#373197", "#125ca9"]))
emit(.41, (4, .46))

# A tilted heavenly aperture. A narrow orbital arc crosses in front of it.
plane()
for r, v, w, color in [(74,20,1,"#8b64ff"), (69,18,2.8,"#4ba3ff"), (62,16,1,"#fbf9ff"),
                       (51,13,3,"#f19633"), (48,12,1.5,"#fff4ad"), (39,10,1,"#dea7ff")]:
    orbit(r, v, sky, -5, 0, tau, color, w)
for i in range(36):
    a = i*tau/36
    r = 80 if i%3 == 0 else 73
    stroke([(58*cos(a), sky+15*sin(a)-5*cos(a)), (r*cos(a), sky+.28*r*sin(a)-5*cos(a))],
           "#ffce75" if i%3 == 0 else "#82baff", 1.3 if i%3 == 0 else .55)
orbit(79, 9, sky, 23, 0, tau, "#e5bf77", .9)
for a in [0, .21, .85, 1.23, 1.76]:
    star(69*cos(pi*a), sky + 18*sin(pi*a)-5*cos(pi*a), u(5, 10), "#fffbd4")
star(0, sky, 35, "#fff9bf")
emit(.98, (1.6, .76), (4.7, .54))
halo(0, sky, 28, 7, (240, 114, 16))

# Layer the blue and violet electric sheath under a hot band of amber and a white core.
along = np.clip((Y-sky)/(impact-sky), 0, 1)
gate = np.clip((Y-38)/14, 0, 1) * np.clip((185-Y)/14, 0, 1)
width = 6.4 + 8*(along-.51)**2 + 4.8*along**8
for r, color in [(3.7, (25, 22, 80)), (2, (16, 23, 85)), (1.37, (255, 113, 5)), (.87, (610, 482, 257))]:
    glow(np.exp(-np.abs(X/(width*r))**4) * gate, color)
plane()
for side in (-1, 1):
    for i in range(7):
        a = side*u(12, 34)
        poly([(a, u(34, 77)), (a*.7, u(71, 125)), (a*.65, u(124, 173))],
             rng.choice(["#5dcbff", "#d2a7ff", "#ffec9b"]))
    for i in range(2):
        edge = [(side*24, sky)]
        for j in range(1, 14):
            edge += [(side*(22 + 7*sin(j*1.3+i) + u(-5, 5)), sky + j*8.8)]
        stroke(edge, "#9efaff" if i else "#dfabff", 1 if i else 1.7)
for i in range(3):
    orbit(28+i*5, 6+i*1.2, 86+i*30, -10, -.34*pi, 1.23*pi,
          ["#bff7ff", "#ffe8a2", "#be91ff"][i], 1.2)
emit(.96, (1.55, .66), (4, .41))
# Separate the sun-hot core, its golden edge and the cold, ionised gas outside.
distance = np.abs(X)/width
sheath = gate * np.exp(-((distance-1.43)/.6)**2)
rgb[:, :, 2] *= 1 - .85*sheath
rgb[:, :, 1] *= 1 - .43*sheath
fringe = gate * np.exp(-((distance-3)/1.23)**2)
rgb[:, :, 0] *= 1-.78*fringe
rgb[:, :, 1] *= 1-.44*fringe
glow(fringe * (.5 + .45*np.sin(Y*.09)), (2, 113, 145))

# Scorched plateau, jagged facets and glowing faults spreading out from the strike.
plane()
for i in range(48):
    a, b = tau*i/48, tau*(i+1)/48
    def rim(t, r):
        return cos(t)*r, impact+sin(t)*r*.46
    lo, far = rim(a, u(69, 104)), rim(b, u(70, 101))
    peak = rim((a+b)/2, u(29, 78))
    poly([(0, impact), lo, far], rng.choice(["#281842", "#4b2946", "#382048", "#432141"]))
    poly([(0, impact), lo, peak], rng.choice(["#673644", "#a34f28", "#572456"]))
    poly([(0, impact), rim(a+.02, u(24,62)), lo], rng.choice(["#ffcc6d", "#ff7424", "#cd5282"]))
emit(.9, (1.45, .5))
plane()
for r, v, w, color in [(102, 36, 2, "#9c5bff"), (98, 34, 1.5, "#8defff"),
                       (84, 26, 3.4, "#ff8520"), (83, 25, 1.3, "#fff7b0"), (63, 18, 1, "#ffda7b")]:
    orbit(r, v, impact, 0, 0, tau, color, w)
emit(1, (2.2, 1.15), (8, .55))

# A crown of ejecta and sparks, longest on the diagonals for a strong silhouette at inventory size.
plane()
for side in (-1, 1):
    for i in range(39):
        length, a = u(38, 113), u(.07, 1.39)
        x, y = side*length*cos(a), impact-length*sin(a)*.85
        w = side*u(1.3, 12)
        root = side*u(3, 25)
        poly([(root, impact+4), (x, y), (.56*x-w, .58*y+.42*impact)],
             rng.choice(["#e24913", "#91375b", "#8861e7", "#ff8d1a"]))
        poly([(root, impact+4), (x, y), (.56*x-.42*w, .53*y+.47*impact)],
             rng.choice(["#ffb128", "#ff7213", "#ffdb66"]))
    for i in range(34):
        a, r = u(-.45, 1.49), u(47,116)
        x, y = side*r*cos(a), impact-r*sin(a)*.83
        stroke([(x,y), (x*1.055, y+(y-impact)*.06)], rng.choice(["#ffe68c", "#ff7b13", "#abd6ff"]), u(.5, 1.8))
emit(.97, (2, .72), (6, .44))
# Keep a distinct wedge of gold at the base of the column.
corona = np.exp(-((Y-impact+12)/26)**2 - ((np.abs(X)-34)/22)**2)
rgb[:, :, 2] *= 1 - .81*corona
rgb[:, :, 1] *= 1 - .48*corona
halo(0, impact, 40, 10, (147, 62, 7))
halo(0, impact, 26, 9, (344, 254, 125))
plane()
for side in (-1, 1):
    for i in range(11):
        a, r = u(.25, 1.25), u(62, 106)
        shard(side*r*cos(a), impact-r*sin(a), u(1.4,5), u(2.8,7), side*a, "#ffeda3")
    for i in range(14):
        a, r = u(.19, 1.2), u(66,109)
        shard(side*r*cos(a), impact+r*.48*sin(a), u(2,7), u(4,10), side*(a+1), "#f39643")
# The stone facets occlude the luminous shockwave below them.
rgb[np.any(np.asarray(image), axis=2)] *= .08
emit(1.08, (1.2, .34))
plane()
for side in (-1, 1):
    for i in range(21):
        star(side*u(12,80), u(26, 140), u(.65, 3.8), rng.choice(["#b6e5ff", "#ffebc3"]))
    star(side*96, impact, 9, "#fff6b1")
star(0, impact, 28, "#fffef8")
emit(1.03, (1.4, .33))

# Smooth highlight rolloff. Retain translucent coloured light at the edges rather than a dark backing tile.
energy = np.maximum(0, rgb*(1 + .145*noise[...,None]))
color = 1 - np.exp(-(energy/240)**1.52)
alpha = np.minimum(1, color.max(axis=2)*1.8)
alpha *= np.clip(np.minimum.reduce([123-np.abs(X), Y-6, 237-Y])/16, 0, 1)
rgba = np.concatenate([color/np.maximum(.55, alpha[...,None]), alpha[...,None]], axis=-1)
canvas = Image.fromarray(np.uint8(255*np.clip(rgba, 0, 1)))
brush = ImageDraw.Draw(canvas)

# The inventory's Eternal badge. Its lower point is two pixels above the canvas edge.
poly([(0,192), (47,224), (0,254), (-47,224)], "#e2a34b")
poly([(0,198), (38,224), (0,248), (-38,224)], "#122334")
stroke([(23.4*sin(t), 223.5+11.1*sin(2*t)) for t in np.linspace(0, tau, 300)], "#fff2ae", 6.8)
canvas.resize((256, 256), Image.Resampling.LANCZOS).save(OUT, optimize=True)
