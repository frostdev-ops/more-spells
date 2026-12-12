#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
"""Draw the sky clock, ground laurel, molten seams and travelling sun. Requires librsvg."""
from math import cos, sin, pi
from pathlib import Path
from random import Random
from subprocess import run

OUT = Path(__file__).resolve().parents[1] / 'vfx'
WHITE, GOLD, ORANGE = '#fff9df', '#ffbe45', '#ff651d'
ICE, TEAL, JADE, IRIS = '#abfaff', '#4aebff', '#28e4bf', '#9257ef'


def paint(name, body, defs='', size=1024):
    # Supersaturate selected paths, then bake two scales of bloom to survive mipmapping at altitude.
    svg = f'''<svg xmlns="http://www.w3.org/2000/svg" width="{size}" height="{size}" viewBox="-512 -512 1024 1024">
    <defs>
      <filter id="diffuse" color-interpolation-filters="sRGB"><feGaussianBlur stdDeviation="10"/></filter>
      <filter id="halo" color-interpolation-filters="sRGB"><feGaussianBlur stdDeviation="2.9"/></filter>
      {defs}
      <g id="art" stroke-linecap="round" stroke-linejoin="round">{body}</g>
    </defs>
    <rect x="-512" y="-512" width="1024" height="1024" fill="black"/>
    <use href="#art" filter="url(#diffuse)" opacity=".92"/>
    <use href="#art" filter="url(#halo)" opacity=".8"/>
    <use href="#art"/>
    </svg>'''
    run(['rsvg-convert', '-o', OUT / f'orbital-sky-{name}.png'], input=svg.encode(), check=True)


def path(d, colour, width=0, opacity=1):
    stroke = f'fill="none" stroke="{colour}" stroke-width="{width}"' if width else f'fill="{colour}"'
    return f'<path d="{d}" {stroke} opacity="{opacity}"/>'


def filigree(d, tint, width=3):
    return path(d, tint, width*2.8, .3) + path(d, tint, width) + path(d, WHITE, width*.38)


def rotor(step, shape, shift=0):
    return ''.join(f'<g transform="rotate({shift+i*360/step})">{shape}</g>' for i in range(step))


def circle(radius, tint, stroke=0, opacity=1, dash='none'):
    c = f'fill="none" stroke="{tint}" stroke-width="{stroke}" stroke-dasharray="{dash}"' if stroke else f'fill="{tint}"'
    return f'<circle r="{radius}" {c} opacity="{opacity}"/>'


def tick(r, height, count, tint, width=2):
    return rotor(count, path(f'M0 -{r}v-{height}', tint, width))


def radial(name, stops):
    contents = ''.join(f'<stop offset="{t}" stop-color="{c}"/>' for t,c in stops)
    return f'<radialGradient id="{name}">{contents}</radialGradient>'


def rune_band(r, count, tint, scale=1):
    # Constructed glyphs: three heights and a reflected pair of branches form a radial alphabet.
    glyphs = [
        'M-11 9L0 -11L11 9M-6 1H6', 'M0 -11V11M-11 -6L0 1L11 -6',
        'M-9 -10L9 9V-10L-9 9Z', 'M-9 -10L10 0L-9 10ZM0 -11V11',
        'M0 -11L10 0L0 11L-10 0ZM0 -5V5', 'M-10 -10V10L10 -10V10',
        'M-11 5L0 -9L11 5M0 -9V11', 'M0 -11V11M-10 -6L0 0L-10 7M10 -6L0 0L10 7',
        'M-10 10L-3 -10L10 0H-11', 'M-10 -10L0 10L10 -10M0 2V-10',
        'M-10 -10L10 -2L-10 8M10 -2V9', 'M0 11V-11L-10 0H10L0 -11'
    ]
    body = ''
    for i in range(count):
        glyph = glyphs[(i * 5 + i // 4) % len(glyphs)]
        body += f'<g transform="rotate({(i+.5)*360/count}) translate(0 -{r}) scale({scale})">{path(glyph, tint, 3.6)}</g>'
    return body


def seal():
    # The outer stroke centre sits at 480 / 1024 of the billboard width.
    # At a 42 2/3 metre width this marks 20 metres from the cast point.
    art = circle(480, GOLD, 5) + circle(474, WHITE, 2) + circle(440, ORANGE, 3)
    art += tick(467, 5, 160, WHITE, 2.5) + tick(440, 29, 16, ORANGE, 4) + rune_band(455, 64, GOLD, .89)
    art += circle(428, GOLD, 1.8) + circle(408, TEAL, 2, .83, '3 9')
    # Inward-facing winged markers with a long needle pointing to the centre.
    needle = path('M0 -427L24 -392L0 -218L-24 -392Z', '#073b63', .0, .8)
    needle += filigree('M0 -438L34 -390L0 -236L-34 -390Z M0 -428V-185', TEAL, 4)
    needle += path('M0 -413L15 -388L0 -326L-15 -388Z', GOLD)
    needle += path('M0 -408L7 -387L0 -343L-9 -387Z', WHITE)
    wing = filigree('M17 -338Q38 -389 94 -401L58 -377L66 -377L31 -336L10 -299', ORANGE)
    wing += path('M28 -325L84 -384L54 -334L36 -320Z M23 -299L70 -340L39 -300Z', GOLD)
    art += rotor(8, needle + wing + f'<g transform="scale(-1 1)">{wing}</g>')
    # The two eight-point orbits meet at a compass of hammered gold.
    art += rotor(8, filigree('M0 -196Q76 -310 0 -410Q-76 -310 0 -196Z', IRIS, 4)
                 + path('M-15 -369L0 -408L15 -369L0 -302Z', '#b792ff', 3), 22.5)
    art += rotor(8, path('M0 -312L222 -224L230 0', TEAL, 2, .75))
    art += circle(228, IRIS, 5) + circle(217, GOLD, 2) + tick(212, 8, 96, GOLD)
    art += rotor(8, filigree('M0 -212L13 -146L62 -121L0 -134L-62 -121L-13 -146Z', GOLD, 4))
    art += circle(141, TEAL, 4) + circle(118, JADE, 2) + rune_band(129, 24, WHITE, .56)
    art += rotor(12, path('M0 -112L7 -75L0 -48L-7 -75Z', GOLD)) + circle(65, WHITE, 5)
    paint('seal', art)


def zenith():
    # Outer dial: lunar phases encased in spires, two separate edge scales, outsize lines for the view from below.
    art = circle(407, GOLD, 4) + circle(398, WHITE, 2) + circle(345, ORANGE, 8)
    art += circle(332, GOLD, 4) + tick(403, 13, 180, GOLD, 3) + tick(418, 14, 36, WHITE)
    art += tick(345, 49, 12, ORANGE, 6) + rune_band(373, 48, WHITE, 1.36)
    spire = filigree('M-34 -401L0 -489L34 -401M-102 -399Q-22 -445 0 -479Q22 -445 102 -399', GOLD, 4)
    spire += path('M0 -478L10 -427L0 -403L-10 -427Z', WHITE)
    spire += path('M-64 -420L-96 -448L-44 -430ZM64 -420L96 -448L44 -430Z', ORANGE)
    # Small eclipses silhouetted inside the twelve arches.
    lunar = path('M-35 -307A40 40 0 1 0 35 -307A37 37 0 0 1 -35 -307Z', GOLD)
    lunar += path('M0 -314L7 -293L21 -287L7 -283L0 -264L-7 -283L-21 -287L-7 -293Z', WHITE)
    lunar += filigree('M-50 -328Q-48 -256 0 -232Q48 -256 50 -328', ORANGE)
    art += rotor(12, spire + lunar)
    art += rotor(12, path('M-15 -330L0 -191L15 -330L0 -272Z', GOLD), 15)
    paint('zenith', art, size=512)


def iris():
    # A counter-rotating rosette of pointed petals and overlapping, nested blue blades.
    art = circle(469, IRIS, 8) + circle(449, ICE, 2.5) + tick(452, 12, 120, TEAL, 4)
    arc = path('M0 -426Q71 -257 0 -107Q-71 -257 0 -426Z', '#312171', 0, .7)
    arc += filigree('M0 -460Q80 -289 0 -101Q-80 -289 0 -460Z', IRIS, 9)
    arc += path('M0 -392Q56 -284 0 -165Q-56 -284 0 -392Z', TEAL, 4)
    arc += path('M0 -385L12 -307L0 -176L-12 -307Z', ICE)
    arc += path('M0 -451Q-139 -315 62 -125Q-102 -318 0 -451Z', JADE)
    art += rotor(12, arc)
    art += circle(173, TEAL, 6) + circle(157, ICE, 3) + circle(105, WHITE, 5)
    art += rune_band(133, 18, TEAL, 1.3) + tick(91, 13, 48, GOLD, 4)
    paint('iris', art, size=512)


def polar(dist, angle):
    return f'{dist*cos(angle):.2f} {dist*sin(angle):.2f}'


def fracture():
    # Forks travel away from point zero, tapering to thread-thin capillaries at the edge.
    rng = Random(126755)
    art = circle(488, 'url(#hot)')
    for i in range(19):
        theta = (i+rng.random()*.62)*2*pi/19
        limit = rng.uniform(275, 475)
        at = 26
        while at < limit:
            prev = polar(at, theta)
            at += rng.uniform(12, 40)
            theta += rng.uniform(-.13, .13)
            nxt = polar(min(limit, at), theta)
            power = max(.08, 1 - at / 500)
            art += path(f'M{prev} L{nxt}', '#cf2410', 22*power, .6)
            art += filigree(f'M{prev} L{nxt}', ORANGE, 8*power)
            if rng.random() < .34:
                turn = rng.choice((-.17, .17))
                crack = f'M{nxt}'
                for j in range(1, 5):
                    tip = polar(min(480, at+j*13), theta+j*turn*.49+rng.uniform(-.035, .035))
                    crack += f'L{tip}'
                art += filigree(crack, GOLD, power*3.4)
    paint('seams', art, radial('hot', [(0, WHITE), (.15, '#f9690f'), (.38, '#702515'), (.76, '#2b0503'), (1, '#000000')]), 512)


def sun():
    rng = Random(32722)
    # The outer swirl stays readable as the incandescent core moves. Broad and needle-like
    # jets alternate on the circumference, like solar prominences seen edge-on.
    art = circle(506, 'url(#burn)')
    for i in range(80):
        start = rng.randrange(141, 196)
        tip = rng.randrange(212, 381)
        sweep = rng.uniform(.13, .55)
        d = f'M{start} 0Q{polar(tip+46, sweep*.3)} {polar(tip,sweep)}Q{polar(tip,sweep*.72)} {polar(start-24,.17)}Z'
        art += rotor(1, path(d, rng.choice((ORANGE, GOLD, '#ff5314', '#e43a19')), 0, rng.uniform(.36,.96)), 4.5*i)
    for i in range(54):
        d = rng.uniform(208, 410)
        art += rotor(1, path(f'M180 0L{d} -5L184 -9Z', WHITE, 0, .67), i*6.666)
    for i in range(10):
        arc = 'M148 0C242 -6 227 -130 298 -104C376 -79 272 -30 295 32Q308 79 384 56'
        art += rotor(1, filigree(arc, rng.choice((TEAL, GOLD, WHITE)), rng.uniform(1.4, 4)), i*36)
    art += circle(233, 'url(#heart)')
    for i in range(45):
        art += rotor(1, path(f'M105 0Q240 0 193 {rng.randrange(42,154)}Q199 33 118 32Z', WHITE, 0, .85), i*8)
    paint('sun', art, radial('burn', [(0,WHITE), (.26,'#fff6a9'), (.4,ORANGE), (.53,'#951c12'), (.64,'#520f6c'), (1,'#000')])
          + radial('heart', [(0,'#ffffff'), (.56,WHITE), (.8,'#ffdc66'), (1,'#ff7b1c')]), 512)


def diffraction():
    # Anamorphic flare. No opaque centre, for use against either the sun or the beam.
    streak = path('M-501 0L-196 -5L0 -18L196 -5L501 0L161 7L0 20L-161 7Z', 'url(#ray)')
    art = circle(223, 'url(#glare)') + streak + path('M-464 -3H451', ICE, 2.5, .72)
    art += rotor(6, path('M0 0L-11 -42L0 -194L10 -42Z', WHITE, 0, .82), 30)
    for x, y, r, c in [(315,-12,22,TEAL), (343,-15,8,ICE), (-248,10,38,IRIS),(-395,15,18,IRIS)]:
        art += f'<g transform="translate({x} {y})">{circle(r, c, 3, .52)}{circle(r-2,c,0,.23)}</g>'
    paint('prism', art, radial('ray', [(0, WHITE), (.23, ICE), (.71, '#41abeb'), (1,'#360698')])
          + radial('glare', [(0,WHITE), (.15, WHITE), (.38,'#77ddff'), (1,'#000')]), 512)


if __name__ == '__main__':
    seal()
    zenith()
    iris()
    fracture()
    sun()
    diffraction()
