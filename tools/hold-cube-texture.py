#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
"""Draw Hold Person's glass, luminous fault lines and floor seal. Requires librsvg."""
from pathlib import Path
from random import Random
from subprocess import run

OUT = Path(__file__).resolve().parents[1] / 'vfx'


def draw(name, elements, size=512):
    doc = f'''<svg xmlns="http://www.w3.org/2000/svg" width="{size}" height="{size}" viewBox="0 0 512 512">
    <defs>
      <radialGradient id="ruby" r="55%">
        <stop stop-color="#640325" stop-opacity=".04"/>
        <stop offset=".58" stop-color="#a2002b" stop-opacity=".11"/>
        <stop offset=".9" stop-color="#ef0a36" stop-opacity=".39"/>
        <stop offset="1" stop-color="#6e001c" stop-opacity=".68"/>
      </radialGradient>
      <linearGradient id="frost" x2=".25" y2="1">
        <stop stop-color="#ffcec1"/><stop offset=".45" stop-color="#f83a51"/>
        <stop offset="1" stop-color="#930628" stop-opacity="0"/>
      </linearGradient>
      <linearGradient id="gold">
        <stop stop-color="#ff4254"/><stop offset=".48" stop-color="#fff2cb"/>
        <stop offset="1" stop-color="#ff424b"/>
      </linearGradient>
    </defs>{''.join(elements)}</svg>'''
    run(['rsvg-convert', '-o', OUT / f'{name}.png'], input=doc.encode(), check=True)


def stroke(path, color, width, opacity=1):
    return f'<path d="{path}" fill="none" stroke="{color}" stroke-width="{width}" opacity="{opacity}" stroke-linejoin="round"/>'


def glow(path, scale=1):
    # Draw in sRGB on black for additive blending. Keep a distinct core even after mipmapping.
    return ''.join(stroke(path, c, w*scale, a) for c, w, a in [
        ('#ec002a', 24, .13), ('#ff0329', 12, .23), ('#ff1234', 6, .6),
        ('#ff6349', 3, 1), ('#ffefcc', 1.4, 1)])


def crystal():
    rng = Random(6021)
    glass = ['<rect x="1" y="1" width="510" height="510" fill="url(#ruby)"/>']
    light = ['<rect width="512" height="512" fill="black"/>']
    for angle in range(0, 360, 90):
        rotation = f'<g transform="rotate({angle} 256 256)">'
        glass.append(rotation)
        light.append(rotation)
        # Uneven triangular facets along each edge, leaving the silhouette behind the pane clear.
        x = 3
        while x < 509:
            end = min(509, x + rng.randrange(23, 79))
            u = rng.randrange(x, end)
            height = rng.randrange(32, 110) + (55 if x < 95 or x > 395 else 0)
            tip = int(u + (256-u) * rng.uniform(.08, .36))
            glass.append(f'<path d="M{x} 3H{end}L{tip} {height}Z" fill="url(#frost)" opacity="{rng.uniform(.18,.65)}"/>')
            glass.append(f'<path d="M{x} 3L{u} 16L{tip} {height}Z" fill="#66001d" opacity=".44"/>')
            glass.append(stroke(f'M{end} 4L{tip} {height}', '#ffaca2', rng.uniform(.7, 2), .42))
            x = end
        # Branching fractures grow in from the rim, with occasional small diamond splinters.
        for origin in (48, 135, 361, 462):
            x, y = origin + rng.randrange(-20, 20), 5
            way = f'M{x} {y}'
            for step in range(rng.randrange(3, 7)):
                nx = x + (1 if x < 256 else -1) * rng.randrange(-13, 35)
                ny = y + rng.randrange(9, 29)
                if step == 2:
                    branch = f'M{x} {y}l{rng.choice([-33,33])} 15l-6 18'
                    light.append(glow(branch, .35))
                way += f'L{nx} {ny}'
                x, y = nx, ny
            light.append(glow(way, .5))
            glass.append(stroke(way, '#ff958d', 2, .65))
        glass.append(stroke('M3 3H509 M26 19H160 M352 19H486', '#ffd0a4', 2, .82))
        # Gilt corner fastenings and a suspended lozenge in the middle of the rim.
        light.append(glow('M2 3H510 M14 14H159L171 8H219L256 45L293 8H341L353 14H498', .9))
        light.append(glow('M9 9L29 79L79 29Z M21 21L40 55L55 40Z M61 61L104 29H133 M61 61L29 104V133', .85))
        light.append(glow('M207 28L233 54H279L305 28 M245 65L256 81L267 65 M256 50V96', .6))
        glass.append('<path d="M237 10L256 36L275 10L256 4Z M32 32L57 41L41 57Z" fill="url(#gold)"/>')
        for _ in range(28):
            x, y, r = rng.randrange(13, 500), rng.randrange(22, 134), rng.uniform(.6, 2.1)
            light.append(f'<path d="M{x} {y}l{r} {-2*r}l{r} {2*r}l{-r} {2*r}Z" fill="#ff956a"/>')
        glass.append('</g>')
        light.append('</g>')
    draw('hold-cube-face', glass)
    draw('hold-fissures', light)


def seal():
    elements = ['<rect width="512" height="512" fill="black"/>']
    for r, width, color in [(232, 10, '#6f0016'), (232, 2, '#ffc580'), (224, 3, '#ff2843'),
                            (179, 3, '#ff5445'), (171, 2, '#ffbc89'), (94, 2, '#c92944')]:
        elements.append(f'<circle cx="256" cy="256" r="{r}" fill="none" stroke="{color}" stroke-width="{width}"/>')
    for i in range(32):
        elements.append(f'<g transform="rotate({i*11.25} 256 256)">')
        if i % 4 == 0:
            elements.append(glow('M256 6L276 54L256 117L236 54Z M256 26V86 M248 56L256 45L264 56L256 67Z'))
            elements.append(stroke('M256 96L369 143L416 256 M256 116L396 256', '#ffc086', 2))
        else:
            elements.append(glow(['', 'M246 55L256 45L266 55L256 65V74', 'M246 68L256 44L266 68 M248 58H264',
                                  'M247 47L265 67V47L247 67Z'][i % 4], .7))
        elements.append('</g>')
    draw('hold-seal', elements)
    draw('hold-shard', ['<path d="M78 88L426 12L312 496L142 265Z" fill="#e62249"/>',
                        '<path d="M78 88L426 12L246 156Z" fill="#ffebcc"/>',
                        '<path d="M426 12L246 156L312 496Z" fill="#ff7482"/>',
                        '<path d="M142 265L246 156L312 496Z" fill="#8f072c"/>'], 64)


if __name__ == '__main__':
    crystal()
    seal()
