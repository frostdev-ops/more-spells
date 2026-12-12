"""Draw the original additive particle maps from blocks/restoration.json. Needs librsvg's rsvg-convert."""
from pathlib import Path
import subprocess

VFX = Path(__file__).resolve().parents[1] / "vfx"


def stamp(name, size, paths):
    # Use the rich colour of a particle for the core. A second, soft copy of its linework catches motion.
    drawing = f'''<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink"
        width="{size}" height="{size}" viewBox="-512 -512 1024 1024">
      <defs>
        <filter id="bloom" filterUnits="userSpaceOnUse" x="-512" y="-512" width="1024" height="1024">
          <feGaussianBlur stdDeviation="{6 if size > 512 else 16}"/>
        </filter>
        <g id="ink" fill="white" stroke-linecap="round" stroke-linejoin="round">{paths}</g>
      </defs>
      <rect x="-512" y="-512" width="1024" height="1024" fill="black"/>
      <use xlink:href="#ink" filter="url(#bloom)" opacity=".75"/>
      <use xlink:href="#ink"/>
    </svg>'''
    subprocess.run(["rsvg-convert", "-o", VFX / f"mending-{name}.png"], input=drawing.encode(), check=True)


def wheel(n, paths):
    return "".join(f'<g transform="rotate({360 * i / n})">{paths}</g>' for i in range(n))


# The line at r=480 marks the actual boundary of the glade. Twelve laurel sprigs point into the safe area.
stamp("grove", 1024, '''
    <circle r="480" fill="none" stroke="#99ffe5" stroke-width="5"/>
    <circle r="462" fill="none" stroke="#9deec7" stroke-width="2.4" opacity=".7" stroke-dasharray="88 33"/>
''' + wheel(12, '''
    <path d="M-111 -448 Q-53 -449 0 -423 Q53 -449 111 -448" stroke="#fff2b1" stroke-width="3" fill="none"/>
    <path d="M0 -492 L10 -471 L0 -447 L-10 -471 Z" fill="#fff2b1"/>
    <path d="M0 -452 Q31 -423 0 -368 Q-31 -423 0 -452 Z M0 -432 Q-5 -411 0 -386 Q5 -411 0 -432" fill-rule="evenodd" fill="#c3ffdb"/>
''' + ''.join(f'''<g transform="scale({side} 1)">
      <path d="M13 -419 Q47 -428 80 -389 Q41 -391 13 -419" fill="#90edd0"/>
      <path d="M32 -435 Q49 -458 90 -447 Q64 -432 32 -435" fill="#fff1ac"/>
      <path d="M0 -370 Q27 -394 70 -375 Q126 -354 184 -319" stroke="#83cdaf" stroke-width="2" fill="none"/>
    </g>''' for side in [-1, 1])))

stamp("leaf", 128, '''
    <path fill-rule="evenodd" d="M-171 362 Q-437 -16 268 -432 Q389 162 -171 362
      M-149 305 Q-66 4 200 -326 Q-96 -18 -149 305"/>
    <path d="M-134 232 L-252 449 L-134 278"/>
''')

stamp("bloom", 256, '''
    <path d="M0 -380 L33 -74 L183 0 L33 49 L0 180 L-33 49 L-183 0 L-33 -74 Z"/>
    <path d="M0 223 L26 274 L0 371 L-26 274 Z"/>
''' + ''.join(f'''<g transform="scale({side} 1)">
    <path fill-rule="evenodd" d="M24 194 Q89 -83 429 -145 Q387 175 24 194
      M85 152 Q303 102 359 -76 Q183 -34 85 152"/>
    <path d="M99 -77 Q230 -123 278 -315 Q123 -247 99 -77 M85 230 Q173 195 235 234 Q164 258 85 230"/>
    <path d="M323 -284 L345 -233 L399 -216 L345 -202 L323 -144 L304 -202 L255 -216 L304 -233 Z"/>
    </g>''' for side in [-1, 1]))

# The antler motif sits in the upper part of the camera-facing quad to clear the creature's head.
stamp("quarry", 256, '''
    <path d="M0 -466 L143 -347 L0 -141 L-143 -347 Z" fill="none" stroke="white" stroke-width="28"/>
    <path d="M0 -399 L46 -344 L0 -241 L-46 -344 Z"/>
''' + ''.join(f'''<g transform="scale({side} 1)">
      <path d="M27 -108 L202 -348 L239 -443 L245 -346 L364 -435 L266 -294 L153 -206 L299 -248 L118 -136 Z"/>
    </g>''' for side in [-1, 1]))

stamp("flare", 256, '''
    <path d="M-471 283 Q-89 85 347 -417 Q65 -11 -471 283"/>
    <path d="M-334 367 Q-42 158 450 -282 Q193 34 -334 367" fill="#ffbf70"/>
    <path d="M-402 117 Q-102 -52 106 -296 Q-48 -63 -402 117" fill="#ff9c48"/>
    <path d="M6 -236 L37 -35 L287 -32 L41 7 L16 226 L-9 4 L-274 -8 L-17 -43 Z"/>
''')

stamp("fork", 256, '''
    <path d="M-100 -465 L99 -184 L9 -211 L154 6 L34 -17 L151 282 L106 214 L146 467
      L-21 107 L48 171 L-88 -104 L23 -67 L-123 -259 L-38 -233 Z"/>
    <path d="M-24 -48 L-189 -7 L-170 35 L-287 89 L-329 279 L-308 114 L-402 155
      L-237 27 L-262 -19 Z M74 -69 L223 -204 L202 -128 L325 -188 L397 -330 L334 -165 L161 -70 L163 -118 Z"/>
    <path d="M13 44 L168 90 L194 66 L301 153 L195 102 L190 127 Z"/>
''')
