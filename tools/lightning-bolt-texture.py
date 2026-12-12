# More Spells, Call Lightning: vfx/lightning-bolt.png, a 2x2 flipbook of four jagged bolts (RGB, additive: light on black).
# Each frame is drawn top to bottom with forks, a white core and a blue glow. The particle that shows it turns its +y onto its
# motion (align velocity) and is stretched 100 m per m/s of it, so a frame 4 m wide becomes a bolt about 50 m tall standing on the
# strike point: the lower half is under the ground, the upper half reaches 25 m into the sky. The bolt fades out at both ends, so it
# reads the same whichever way up the game lays the frame.
# Run from anywhere: python3 tools/lightning-bolt-texture.py
import math, os, random
from PIL import Image, ImageDraw, ImageFilter, ImageChops

out = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'vfx')
F = 512                         # one frame
random.seed(7)


def path(x0, y0, x1, y1, rough, depth):
    pts = [(x0, y0), (x1, y1)]
    for _ in range(depth):
        nxt = [pts[0]]
        for (ax, ay), (bx, by) in zip(pts, pts[1:]):
            mx, my = (ax + bx) / 2, (ay + by) / 2
            seg = math.hypot(bx - ax, by - ay)
            mx += random.uniform(-1, 1) * rough * seg
            nxt += [(mx, my), (bx, by)]
        pts = nxt
    return pts


def frame():
    core = Image.new('L', (F, F), 0); dc = ImageDraw.Draw(core)
    main = path(F / 2 + random.uniform(-30, 30), -10, F / 2 + random.uniform(-30, 30), F + 10, 0.55, 7)
    # keep it inside the frame's middle 70%
    main = [(min(max(x, F * 0.15), F * 0.85), y) for x, y in main]
    dc.line(main, fill=255, width=7)
    for _ in range(random.randint(3, 5)):            # forks off the main bolt, thinner and shorter
        k = random.randint(len(main) // 6, len(main) * 5 // 6)
        x0, y0 = main[k]
        ang = random.uniform(0.25, 0.7) * random.choice((-1, 1))
        ln = random.uniform(0.08, 0.22) * F
        x1 = min(max(x0 + math.sin(ang) * ln, F * 0.05), F * 0.95)
        y1 = y0 + math.cos(ang) * ln * random.choice((-1, 1))
        dc.line(path(x0, y0, x1, y1, 0.5, 4), fill=170, width=3)
    glow = core.filter(ImageFilter.GaussianBlur(22)).point(lambda v: min(255, int(v * 3.2)))
    halo = core.filter(ImageFilter.GaussianBlur(6)).point(lambda v: min(255, int(v * 2.2)))
    # fade both ends: the top into the cloud, the bottom under the ground
    fade = Image.new('L', (F, F), 0); pf = fade.load()
    for y in range(F):
        t = y / (F - 1)
        v = int(255 * min(1.0, min(t, 1 - t) / 0.18))
        for x in range(F):
            pf[x, y] = v
    r = ImageChops.multiply(ImageChops.add(ImageChops.add(core, halo), glow.point(lambda v: int(v * 0.55))), fade)
    g = ImageChops.multiply(ImageChops.add(ImageChops.add(core, halo), glow.point(lambda v: int(v * 0.70))), fade)
    b = ImageChops.multiply(ImageChops.add(ImageChops.add(core, halo), glow), fade)
    return Image.merge('RGB', (r, g, b))


if __name__ == '__main__':
    sheet = Image.new('RGB', (F * 2, F * 2), 0)
    for i in range(4):
        sheet.paste(frame(), ((i % 2) * F, (i // 2) * F))
    sheet.save(os.path.join(out, 'lightning-bolt.png'))
    print('wrote lightning-bolt.png')
