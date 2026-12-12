# More Spells, Blade Barrier: the whirling swords' textures, for a flat quad (quad-xz) 6 m across that turns about the caster. The VFX
# (blocks/greater-conjuration.json "blade-barrier-whirl") draws it 4.8 m across, 0.8 of this: pommels 1.28 m out, swords about 1 m long.
#  - vfx/sword-ring.png (RGBA, alpha blend): six swords laid flat, pointing out from the caster, hilts 1.6 m out and tips 2.8 m out:
#    a gold pommel, a leather grip, a gold crossguard, a steel blade with bright edges and a darker fuller, and a faint blue halo.
#  - vfx/sword-ring-trail.png (RGB, additive): a faint blur of each blade's sweep, the same on both sides of it, so it reads right
#    whichever way the ring turns; brightest at the tips, which move fastest. Narrow: the ring turns once every 3 s.
# Run from anywhere: python3 tools/sword-ring-texture.py
import math, os
from PIL import Image, ImageDraw, ImageFilter

out = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'vfx')
QUAD = 6.0                      # metres across, the particle's size
N = 6                           # swords
HILT = 1.6                      # metres from the centre to the pommel
LENGTH = 1.2                    # pommel to tip


def swords(S):
    SS = S * 2                  # drawn at twice the size, then halved: smooth edges
    C = SS / 2
    px = SS / QUAD

    def pt(a, s, t):
        u = (math.cos(a), math.sin(a)); v = (-math.sin(a), math.cos(a))
        r = HILT + s
        return (C + px * (r * u[0] + t * v[0]), C + px * (r * u[1] + t * v[1]))

    def poly(a, pts):
        return [pt(a, s, t) for s, t in pts]

    img = Image.new('RGBA', (SS, SS), (0, 0, 0, 0))
    halo = Image.new('L', (SS, SS), 0)
    dh = ImageDraw.Draw(halo)
    d = ImageDraw.Draw(img)

    def blade_outline(w0, w1, tip):
        # base half-width w0 at the guard (s 0.275), w1 near the tip (s 1.0), to a point at s = LENGTH
        return [(0.275, w0), (1.0, w1), (LENGTH - 0.02, 0.006), (LENGTH, 0.0), (LENGTH - 0.02, -0.006), (1.0, -w1), (0.275, -w0)]

    for i in range(N):
        a = 2 * math.pi * i / N
        dh.polygon(poly(a, blade_outline(0.06, 0.05, LENGTH)), fill=255)
        # blade: bright edge first, then the steel body, then the fuller
        d.polygon(poly(a, blade_outline(0.044, 0.038, LENGTH)), fill=(236, 243, 255, 255))
        d.polygon(poly(a, [(0.28, 0.033), (1.0, 0.028), (1.12, 0.0), (1.0, -0.028), (0.28, -0.033)]), fill=(178, 192, 214, 255))
        d.polygon(poly(a, [(0.30, 0.008), (0.95, 0.006), (0.98, 0.0), (0.95, -0.006), (0.30, -0.008)]), fill=(104, 120, 148, 255))
        # a glint along one edge
        d.polygon(poly(a, [(0.32, 0.038), (0.95, 0.033), (0.95, 0.026), (0.32, 0.031)]), fill=(255, 255, 255, 255))
        # crossguard with knobbed ends
        d.polygon(poly(a, [(0.235, 0.15), (0.275, 0.15), (0.275, -0.15), (0.235, -0.15)]), fill=(214, 172, 66, 255))
        d.polygon(poly(a, [(0.245, 0.14), (0.265, 0.14), (0.265, -0.14), (0.245, -0.14)]), fill=(240, 205, 110, 255))
        for t in (0.15, -0.15):
            cx, cy = pt(a, 0.255, t); r = 0.026 * px
            d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=(196, 152, 52, 255))
        # grip, wrapped in dark leather
        d.polygon(poly(a, [(0.05, 0.019), (0.235, 0.021), (0.235, -0.021), (0.05, -0.019)]), fill=(92, 58, 34, 255))
        for k in range(7):
            s = 0.065 + k * 0.025
            d.polygon(poly(a, [(s, 0.021), (s + 0.009, 0.021), (s + 0.009, -0.021), (s, -0.021)]), fill=(58, 36, 20, 255))
        # pommel
        cx, cy = pt(a, 0.03, 0.0); r = 0.036 * px
        d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=(206, 164, 62, 255))
        r2 = 0.016 * px
        d.ellipse([cx - r2, cy - r2 - 0.008 * px, cx + r2, cy + r2 - 0.008 * px], fill=(250, 224, 140, 255))

    halo = halo.filter(ImageFilter.GaussianBlur(0.05 * px))
    glow = Image.new('RGBA', (SS, SS), (150, 196, 255, 0))
    glow.putalpha(halo.point(lambda v: int(v * 0.55)))
    base = Image.alpha_composite(glow, img)
    return base.resize((S, S), Image.LANCZOS)


def trail(S):
    C = S / 2; px = S / QUAD
    img = Image.new('L', (S, S), 0)
    pix = img.load()
    half = math.radians(6)      # how far each side the blur reaches
    for y in range(S):
        for x in range(S):
            dx, dy = (x - C) / px, (y - C) / px
            r = math.hypot(dx, dy)
            if r < HILT + 0.3 or r > HILT + LENGTH + 0.05:
                continue
            a = math.atan2(dy, dx) % (2 * math.pi / N)
            off = min(a, 2 * math.pi / N - a)               # angle to the nearest blade
            if off > half:
                continue
            along = (r - HILT - 0.3) / (LENGTH - 0.25)      # 0 at the guard, 1 at the tip
            fall = math.exp(-((off / half) ** 2) * 3.0)
            edge = min(1.0, (HILT + LENGTH + 0.05 - r) / 0.12)
            v = 90 * fall * (0.2 + 0.8 * along ** 1.5) * edge
            pix[x, y] = int(max(0, min(255, v)))
    img = img.filter(ImageFilter.GaussianBlur(1.2))
    rgb = Image.merge('RGB', (img.point(lambda v: int(v * 0.80)), img.point(lambda v: int(v * 0.90)), img))
    return rgb


if __name__ == '__main__':
    swords(2048).save(os.path.join(out, 'sword-ring.png'))
    trail(1024).save(os.path.join(out, 'sword-ring-trail.png'))
    print('wrote sword-ring.png and sword-ring-trail.png')
