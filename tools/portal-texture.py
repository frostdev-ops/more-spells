# More Spells, Dimension Door: the portal's two textures (RGB, additive: light on black).
#  - vfx/portal-ring.png: the doorway's rim, a bright violet-white ring with a soft glow inside it. The particle that shows it is
#    stretched upright (align velocity on a slow rise), so the circle becomes a tall oval door, about 1.4 m wide and 2.5 m tall.
#  - vfx/portal-swirl.png: four arms of a vortex, brighter at the middle, that spin inside the door.
# Run from anywhere: python3 tools/portal-texture.py
import math, os
from PIL import Image, ImageFilter

out = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'vfx')
S = 512
C = S / 2


def ring():
    img = Image.new('L', (S, S), 0); p = img.load()
    rim, width = 0.40 * S, 0.035 * S
    for y in range(S):
        for x in range(S):
            r = math.hypot(x - C, y - C)
            v = 255 * math.exp(-((r - rim) / width) ** 2)                      # the rim
            if r < rim:
                v += 70 * (r / rim) ** 3                                       # glow rising toward the rim
            v += 60 * math.exp(-((r - rim) / (width * 3.5)) ** 2)              # its halo
            p[x, y] = int(min(255, v))
    img = img.filter(ImageFilter.GaussianBlur(1.5))
    return Image.merge('RGB', (img.point(lambda v: int(v * 0.80)), img.point(lambda v: int(v * 0.55)), img))


def swirl():
    img = Image.new('L', (S, S), 0); p = img.load()
    arms, edge = 4, 0.42 * S
    for y in range(S):
        for x in range(S):
            dx, dy = x - C, y - C
            r = math.hypot(dx, dy)
            if r > edge:
                continue
            a = math.atan2(dy, dx)
            t = r / edge
            phase = a * arms + 9.0 * t                                         # arms wind as they go out
            arm = (0.5 + 0.5 * math.cos(phase)) ** 3
            v = 200 * arm * (1 - t) ** 0.8 * min(1, t / 0.08) + 90 * (1 - t) ** 3
            p[x, y] = int(min(255, v))
    img = img.filter(ImageFilter.GaussianBlur(2.5))
    return Image.merge('RGB', (img.point(lambda v: int(v * 0.70)), img.point(lambda v: int(v * 0.40)), img))


if __name__ == '__main__':
    ring().save(os.path.join(out, 'portal-ring.png'))
    swirl().save(os.path.join(out, 'portal-swirl.png'))
    print('wrote portal-ring.png and portal-swirl.png')
