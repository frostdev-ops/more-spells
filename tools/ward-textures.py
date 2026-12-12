#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
"""Draw the More Spells body wards as additive light on black. Requires librsvg."""
from pathlib import Path
from subprocess import run


def save(name, body, size=256):
    # Bake the bloom into the small sprites. No custom material or post-processing pass.
    doc = f'''<svg xmlns="http://www.w3.org/2000/svg" width="{size}" height="{size}" viewBox="0 0 512 512">
      <defs>
        <filter id="a" x="-20%" y="-20%" width="140%" height="140%" color-interpolation-filters="sRGB">
          <feGaussianBlur stdDeviation="9"/>
        </filter>
        <filter id="b" x="-20%" y="-20%" width="140%" height="140%" color-interpolation-filters="sRGB">
          <feGaussianBlur stdDeviation="3"/>
        </filter>
        <g id="sprite" stroke-linecap="round" stroke-linejoin="round">{body}</g>
      </defs>
      <rect width="512" height="512" fill="#000"/>
      <use href="#sprite" filter="url(#a)" opacity=".86"/>
      <use href="#sprite" filter="url(#b)" opacity=".74"/>
      <use href="#sprite"/>
    </svg>'''
    file = Path(__file__).resolve().parents[1] / 'vfx' / f'ward-{name}.png'
    run(['rsvg-convert', '-o', file], input=doc.encode(), check=True)


def ink(d, color, alpha=1, width=0):
    paint = f'fill="none" stroke="{color}" stroke-width="{width}"' if width else f'fill="{color}"'
    return f'<path d="{d}" {paint} opacity="{alpha}"/>'


def edge(d, color, width=3):
    return ink(d, color, .38, width * 2.8) + ink(d, color, 1, width) + ink(d, '#fffaf0', .95, width * .48)


def jewel(x, y, halfwidth, halfheight, color):
    return (ink(f'M{x-halfwidth} {y}l{halfwidth} -{halfheight}l{halfwidth} {halfheight}l-{halfwidth} {halfheight}Z', color)
            + ink(f'M{x-halfwidth} {y}L{x} {y-halfheight}v{halfheight*1.5}Z', '#fffbdc', .9))


def pair(half):
    return half + f'<g transform="translate(512 0) scale(-1 1)">{half}</g>'


def mage():
    # Three interlocking pieces of glass armour. The luminous seams sit outside the shoulders.
    amethyst, iris = '#a369ff', '#c7acff'
    shield = ink('M49 197L104 138L171 125L134 190L88 245L71 281Z', '#6023e5', .55)
    shield += ink('M49 197L104 138L88 245Z M134 190L88 245L104 138Z', amethyst, .33)
    shield += edge('M71 281L49 197L104 138L171 125L133 190', amethyst, 5)
    shield += edge('M62 194L104 149L144 141M104 149L88 232', iris)
    shield += ink('M73 297L94 241L154 181L135 290L105 342Z', '#6422e1', .54)
    shield += ink('M73 297L130 222L105 342Z', iris, .21)
    shield += edge('M105 342L73 297L94 241L154 181L144 244M105 342L135 290', amethyst, 4)
    shield += edge('M114 351L146 289L156 336L146 403Z M73 324L103 373L127 388', iris)
    shield += edge('M57 175L88 141M61 276L51 247M132 149L168 84L176 110', iris, 2)
    shield += jewel(112, 261, 9, 22, '#ffde96') + jewel(55, 306, 4, 9, iris)
    shield += edge('M93 283L114 300L135 240 M83 259L109 209', '#ffcc81', 2)
    return pair(shield)


def elements():
    # Four coloured currents with a crest on each leading edge. Opposite corners stay distinct even at 60 px.
    flame = ink('M78 260C26 215 87 180 77 136Q96 147 94 169Q129 126 136 92Q162 134 107 218Z', '#ff5421', .78)
    flame += edge('M85 252Q58 227 81 192L88 217Q94 178 125 155Q111 181 117 188Q168 120 201 104', '#ff9a30', 6)
    frost = edge('M309 102Q362 118 402 176L435 238L430 179L409 156L396 140L398 167', '#67eaff', 5)
    frost += ink('M446 204L426 204L400 240L412 193L388 171L422 181L422 146Z', '#1483ea', .72)
    for x, y, w, h in [(420, 185, 13, 39), (450, 223, 8, 19), (409, 228, 6, 13), (386, 123, 6, 22)]:
        frost += jewel(x, y, w, h, '#a6ffff')
    bolt = edge('M429 275L361 347L403 336L325 416L356 373L334 378L394 306', '#b67bff', 7)
    bolt += edge('M375 356L398 361L406 349L436 352M399 306L391 282L402 257', '#efcfff', 2)
    venom = edge('M73 270Q105 365 197 408M88 300Q143 394 229 396', '#55ff93', 6)
    venom += ink('M98 313Q130 336 125 357Q106 397 82 354Q80 339 98 313Z', '#6beb49', .65)
    venom += edge('M92 337Q79 365 109 365M122 327Q147 315 143 300', '#ccff71')
    for x, y, r in [(134, 308, 11), (69, 321, 5), (161, 391, 11), (114, 289, 4)]:
        venom += f'<circle cx="{x}" cy="{y}" r="{r}" fill="none" stroke="#aeff78" stroke-width="3"/>'
    return flame + frost + bolt + venom + pair(edge('M65 222Q62 389 202 421 M71 173Q122 84 203 84', '#5affda', 2.5))


def life():
    # A spectral ribcage with a branching pulse of light between the bones.
    bone = '#ffdcac'
    ribs = edge('M99 156Q68 208 111 326L152 372M77 185Q59 225 74 265', '#ffac5e', 3)
    for i in range(4):
        x, y = 70 + i*i*5, 187 + 44*i
        ribs += ink(f'M{x} {y}q17 -29 94 -45q-50 24 -69 44q17 24 77 38q-64 -4 -102 -37Z', bone, .9)
        ribs += edge(f'M{x} {y}q18 -29 94 -45', '#fff5d9', 3)
    ribs += edge('M29 255H55L70 235L85 288L102 240L113 255H166', '#fff0e0', 3.3)
    ribs += jewel(118, 126, 6, 16, '#f8ffff') + jewel(51, 204, 4, 10, bone)
    return pair(ribs)


def ice():
    crystal = ''
    for x, y, w, h, turn in [(102, 257, 23, 138, -22), (137, 205, 15, 87, -3), (72, 281, 18, 83, -32),
                               (122, 326, 17, 82, -9), (154, 125, 8, 39, 14), (44, 179, 6, 27, -12)]:
        a, b = .58*w, .66*h
        crystal += f'<g transform="translate({x} {y}) rotate({turn})">'
        crystal += ink(f'M0 -{h} L{w} -{b}L{a} {b}L0 {h}L-{w} 0L-{a} -{b}Z', '#1668e4', .82)
        crystal += ink(f'M0 -{h}L{w} -{b}L0 {h}L-{a} -{b}Z', '#56caff', .44)
        crystal += ink(f'M0 -{h}L{w} -{b}L0 0Z M-{a} -{b}L0 0L-{w} 0Z', '#ddffff', .92)
        crystal += edge(f'M0 {h}L-{w} 0L0 -{h}L{w} -{b}L{a} {b}Z M0 -{h}V{h}', '#9ae8ff', 2.6)
        crystal += '</g>'
    return pair(crystal)


def bless():
    # The ring is an ellipse to keep the crown legible over the head even with a level camera.
    halo = edge('M47 244A209 46 0 1 1 465 244A209 46 0 1 1 47 244Z', '#ffbc36', 7)
    halo += edge('M65 249A191 52 0 0 0 447 249M82 223Q252 160 430 223', '#ffeb91', 3)
    for i in range(-7, 8):
        x = 256 + i * 26
        y = 198 + i*i*.46
        h = 84 if i == 0 else 51 if i % 3 == 0 else 21
        halo += ink(f'M{x-6} {y+3}L{x+i*3} {y-h}L{x+6} {y+3}Z', '#ffdb64', .94)
        halo += jewel(x+i*3, y-h-7, 3, 5, '#fffada')
    halo += jewel(256, 290, 14, 30, '#ffdf87')
    halo += pair(jewel(63, 247, 12, 31, '#fff4a0') + jewel(115, 285, 6, 13, '#fffad2'))
    return halo


def streaks():
    side = ''
    for x,y,r in [(24,302,135), (67,342,104), (104,373,77)]:
        side += ink(f'M{x} {y}q8 -39 {r} -113q-88 73 -93 102L{x+44} {y+22}Z', '#d4e5ff', .73)
        side += edge(f'M{x} {y}q8 -39 {r} -113 M{x+5} {y+8}l51 -11', '#ffffff', 5)
        side += jewel(x+12, y-52, 5, 10, '#ffffff')
    return pair(side)


def feather():
    vane = ink('M112 364Q100 96 436 36L379 164L281 220L340 199L303 255L177 297L262 288Q230 331 112 364Z',
               '#9bd1ff', .67)
    vane += edge('M69 461Q152 249 402 67 M147 194Q210 85 436 36Q403 136 379 164L281 220', '#ebfaff', 10)
    vane += edge('M136 333Q131 251 214 173M187 272L306 240M250 200L340 154M328 134L373 118', '#ffffff', 6)
    return vane


def wings():
    # Three rows of long primaries and coverts, split to keep hat, staff and back unobscured.
    half = ink('M198 274Q71 265 23 83Q26 241 64 263Q78 341 137 349L160 307Z', '#424ee8', .38)
    for i in range(7):
        x, y = 18 + i*i*3.1, 78 + i*49
        endx, endy = 185 + i*6, 233 + i*9
        half += ink(f'M{x} {y} Q{x+26} {y+67} {endx} {endy} Q{x+15} {y+139-i*12} {x} {y}Z',
                    '#6abfff', .7)
        half += edge(f'M{x} {y}Q{x+15} {y+139-i*12} {endx} {endy}', '#a9eeff', 4)
    half += edge('M195 277Q124 156 73 138Q96 202 167 253Q144 247 88 211Q109 251 145 262', '#ecd8ff', 5)
    half += edge('M117 188Q160 183 202 266M103 157L146 147L176 199', '#ffddb2', 3)
    half += jewel(139, 165, 9, 20, '#fff9dc') + jewel(54, 289, 5, 12, '#9ff5ff')
    return pair(half)


if __name__ == '__main__':
    save('mage', mage())
    save('elements', elements())
    save('life', life())
    save('agathys', ice())
    save('bless', bless())
    save('streaks', streaks())
    save('feather', feather(), 128)
    save('wings', wings(), 512)
