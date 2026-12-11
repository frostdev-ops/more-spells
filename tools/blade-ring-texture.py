# More Spells, Blade Barrier: the ring texture (additive: light on black), redrawn as sickle blades laid along the ring, each with a
# fading whirl trail behind it. The quad is 12 m, so the blades sit 4 to 6 m out, where the ring's damage is.
import math
from PIL import Image, ImageDraw, ImageFilter, ImageChops
out = '/home/jame/Work/kiln-mods/more-spells/vfx/'
S = 2048; C = S / 2; px = C / 6.0             # pixels per metre
R = 5.0 * px
ring = Image.new('L', (S, S), 0); d = ImageDraw.Draw(ring)
N = 8
for i in range(N):
    a0 = 2 * math.pi * i / N
    span = math.radians(26)
    outer, inner = [], []
    for k in range(41):
        t = k / 40
        a = a0 + span * t                     # the blade runs forward (counter-clockwise on screen with y down: increasing angle)
        w = math.sin(math.pi * t ** 0.6) ** 1.6
        hook = 0.5 * px * t ** 2.5             # the leading tip hooks outward: a sickle
        ro = R + 0.32 * px * w + hook
        ri = R - 0.04 * px * w + hook * 0.9
        outer.append((C + ro * math.cos(a), C + ro * math.sin(a)))
        inner.append((C + ri * math.cos(a), C + ri * math.sin(a)))
    d.polygon(outer + inner[::-1], fill=255)
    # the whirl trail: dots along the ring behind the blade, thinner and dimmer
    tr = Image.new('L', (S, S), 0); dt = ImageDraw.Draw(tr)
    for k in range(90):
        t = k / 90
        a = a0 - math.radians(28) * t
        r = 0.16 * px * (1 - t) + 2
        v = int(170 * (1 - t) ** 1.5)
        x, y = C + (R + 0.12 * px) * math.cos(a), C + (R + 0.12 * px) * math.sin(a)
        dt.ellipse([x - r, y - r, x + r, y + r], fill=v)
    ring = ImageChops.lighter(ring, tr); d = ImageDraw.Draw(ring)
halo = ring.filter(ImageFilter.GaussianBlur(7))
img = ImageChops.add(ring, ImageChops.multiply(halo, Image.new("L", ring.size, 160)))
img = img.resize((1024, 1024), Image.LANCZOS)
Image.merge('RGB', (img, img, img)).save(out + 'blade-ring.png')
img.resize((512, 512)).save('/tmp/ms-ring-preview.png')
print('ok')
