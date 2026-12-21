#!/usr/bin/env python3
"""Paint the 0.3.0 spells' icons from the painted set, so they keep its look.

The set's icons are painted 256 x 256 RGBA images; an Eternal's is its spell's with the gold infinity badge at the bottom. No painter
was at hand for 0.3.0, so the seven new spells are made from the set's own paint, deterministically:
  - the four darts: Magic Missile's darts turned to their element's colour;
  - Drenching Orb: Flaming Sphere's swirl repainted as water;
  - Warding Circle: Elemental Ward's shield in gold over Mass Healing Word's ripples;
  - Resurrection: Moonbeam's shaft of light in gold, under Mass Healing Word's cross.
Each Eternal gets the badge, lifted from the set's 66 pairs (each pixel from a pair whose spell leaves that pixel clear, so it is exact).

    python3 -I tools/derived-icons.py           # writes assets/icons/<spell>.png and <spell>-eternal.png
    python3 -I tools/derived-icons.py --check   # also proves the lifted badge rebuilds every existing Eternal
Then python3 tools/spell-icons.py --write maps them. Needs Pillow and NumPy.
It writes only those fourteen files, the same pictures each run.
When a painted icon replaces one, take its spell out of NEW (and out of paint()) first, or the next run paints over it.
"""
import argparse
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

ICONS = Path(__file__).resolve().parents[1] / "assets" / "icons"
SIZE = 256
NEW = ["fire-darts", "frost-darts", "shocking-darts", "venom-darts", "drenching-orb", "warding-circle", "resurrection"]


def load(name):
    image = Image.open(ICONS / f"{name}.png").convert("RGBA")
    if image.size != (SIZE, SIZE):
        raise SystemExit(f"{name}.png is not {SIZE} x {SIZE}")
    return image


def pixels(image):
    return np.asarray(image).astype(np.float64) / 255.0


def image_of(rgba):
    return Image.fromarray(np.clip(np.rint(rgba * 255.0), 0, 255).astype(np.uint8), "RGBA")


# ---------------------------------------------------------------------------------------------------- the badge -----

def originals():
    """The spells of the painted set that have an Eternal, not the ones this script makes."""
    return sorted(p.name[: -len("-eternal.png")] for p in ICONS.glob("*-eternal.png") if p.name[: -len("-eternal.png")] not in NEW)


def badge():
    """The Eternal badge as an RGBA layer: inside the box where pairs differ, each pixel from the pair whose spell is clear there."""
    names = originals()
    bases = np.stack([np.asarray(load(n)) for n in names])
    eternals = np.stack([np.asarray(load(n + "-eternal")) for n in names])
    differ = (bases != eternals).any(axis=(0, 3))
    ys, xs = np.nonzero(differ)
    y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
    alpha = bases[:, y0:y1, x0:x1, 3]
    pick = alpha.argmin(axis=0)
    if alpha.min(axis=0).max() != 0:
        raise SystemExit("no pair leaves every pixel of the badge clear: the badge can't be lifted exactly")
    layer = np.zeros((SIZE, SIZE, 4), np.uint8)
    rows, cols = np.indices(pick.shape)
    layer[y0:y1, x0:x1] = eternals[pick, rows + y0, cols + x0]
    return Image.fromarray(layer, "RGBA"), names


def with_badge(base, layer):
    return Image.alpha_composite(base, layer)


def check(layer, names):
    worst = 0
    for name in names:
        made = np.asarray(with_badge(load(name), layer)).astype(np.int16)
        worst = max(worst, int(np.abs(made - np.asarray(load(name + "-eternal")).astype(np.int16)).max()))
    print(f"the lifted badge rebuilds the {len(names)} painted Eternals to within {worst}/255 a channel")
    if worst > 8:   # a few levels of rounding where the badge's soft edge meets the paint
        raise SystemExit("the badge is not the one the set uses")


# ------------------------------------------------------------------------------------------------------ colour -----

def hue_shift(image, degrees, saturation=1.0, value=1.0):
    """Turns every hue by degrees (and scales saturation and brightness), keeping the paint's light and shade and its alpha."""
    rgba = pixels(image)
    rgb, a = rgba[..., :3], rgba[..., 3:]
    hi, lo = rgb.max(axis=2), rgb.min(axis=2)
    chroma = hi - lo
    hue = np.zeros_like(hi)
    nz = chroma > 1e-9
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    m = nz & (hi == r)
    hue[m] = ((g - b)[m] / chroma[m]) % 6
    m = nz & (hi == g) & (hi != r)
    hue[m] = (b - r)[m] / chroma[m] + 2
    m = nz & (hi == b) & (hi != r) & (hi != g)
    hue[m] = (r - g)[m] / chroma[m] + 4
    hue = (hue / 6 + degrees / 360.0) % 1.0
    v = np.clip(hi * value, 0, 1)
    s = np.where(hi > 1e-9, chroma / np.maximum(hi, 1e-9), 0)
    s = np.clip(s * saturation, 0, 1)
    c = v * s
    h6 = hue * 6
    x = c * (1 - np.abs(h6 % 2 - 1))
    zero = np.zeros_like(c)
    sector = np.floor(h6).astype(int) % 6
    table = [(c, x, zero), (x, c, zero), (zero, c, x), (zero, x, c), (x, zero, c), (c, zero, x)]
    out = np.zeros_like(rgb)
    for i, (rr, gg, bb) in enumerate(table):
        m = sector == i
        out[..., 0][m], out[..., 1][m], out[..., 2][m] = rr[m], gg[m], bb[m]
    out += (v - c)[..., None]
    return image_of(np.concatenate([out, a], axis=2))


def gradient_map(image, stops, gamma=1.0):
    """Repaints by brightness through colour stops [(0..1, "#rrggbb"), ...], keeping the paint's shading and its alpha. A gamma below 1
    lifts the middle tones."""
    rgba = pixels(image)
    light = rgba[..., :3] @ np.array([0.2126, 0.7152, 0.0722])
    lo, hi = np.percentile(light[rgba[..., 3] > 0.2], [1, 99.5])
    light = np.clip((light - lo) / max(hi - lo, 1e-6), 0, 1) ** gamma
    at = np.array([p for p, _ in stops])
    colours = np.array([[int(c[i:i + 2], 16) / 255.0 for i in (1, 3, 5)] for _, c in stops])
    rgb = np.stack([np.interp(light, at, colours[:, k]) for k in range(3)], axis=2)
    return image_of(np.concatenate([rgb, rgba[..., 3:]], axis=2))


def crop_layer(image, box, fade=0):
    """Only the part of the image inside box (x0, y0, x1, y1), or inside any of a list of boxes, its edges faded over fade pixels; the
    rest is clear."""
    rgba = pixels(image)
    ys, xs = np.indices((SIZE, SIZE))
    keep = np.zeros((SIZE, SIZE))
    for x0, y0, x1, y1 in box if isinstance(box, list) else [box]:
        inside = np.minimum.reduce([xs - x0, x1 - xs, ys - y0, y1 - ys]).astype(np.float64)
        keep = np.maximum(keep, np.clip(inside / fade, 0, 1) if fade else (inside >= 0).astype(np.float64))
    rgba[..., 3] *= keep
    return image_of(rgba)


def bright_part(image, box, lo, hi):
    """Only the bright paint inside box: alpha rises from brightness lo to hi, so a shape lifts out of its own glow and its neighbours'."""
    rgba = pixels(crop_layer(image, box))
    light = rgba[..., :3] @ np.array([0.2126, 0.7152, 0.0722])
    rgba[..., 3] *= np.clip((light - lo) / (hi - lo), 0, 1)
    return image_of(rgba)


def glow(layer, radius, colour, strength):
    """A soft halo of colour around a layer's shape, as the set's lights have."""
    alpha = np.asarray(layer.getchannel("A").filter(ImageFilter.GaussianBlur(radius))).astype(np.float64) / 255.0
    rgb = np.broadcast_to(np.array([int(colour[i:i + 2], 16) / 255.0 for i in (1, 3, 5)]), (SIZE, SIZE, 3))
    return image_of(np.concatenate([rgb, np.clip(alpha * strength, 0, 1)[..., None]], axis=2))


def placed(image, scale, centre):
    """The image scaled about its own middle and its middle put at centre, on a clear canvas."""
    size = round(SIZE * scale)
    small = image.resize((size, size), Image.LANCZOS)
    canvas = Image.new("RGBA", (SIZE, SIZE))
    canvas.alpha_composite(small, (round(centre[0] - size / 2), round(centre[1] - size / 2)))
    return canvas


def layered(*layers):
    out = Image.new("RGBA", (SIZE, SIZE))
    for layer in layers:
        out = Image.alpha_composite(out, layer)
    return out


GOLD = [(0, "#2a1704"), (0.35, "#8a5a12"), (0.62, "#e0a83e"), (0.82, "#ffd97a"), (1, "#fff8e2")]
BRIGHT_GOLD = [(0, "#3a2306"), (0.28, "#a8741c"), (0.52, "#f0c457"), (0.76, "#ffe7a3"), (1, "#ffffff")]
WATER = [(0, "#04132f"), (0.3, "#0c3f8f"), (0.58, "#1f86d8"), (0.8, "#6fd2ff"), (1, "#effcff")]


def paint():
    missile = load("magic-missile")
    sphere = load("flaming-sphere")
    ward = load("elemental-ward")
    ripples = load("mass-healing-word")
    moonbeam = load("moonbeam")
    # Mass Healing Word's middle cross: its arms, and its stem below them, clear of the two small crosses beside it
    cross = gradient_map(bright_part(ripples, [(84, 22, 176, 100), (106, 22, 154, 128)], 0.42, 0.62), BRIGHT_GOLD)
    icons = {
        # Magic Missile's magenta (hue about 320) turned to each element's colour
        "fire-darts": hue_shift(missile, 62, saturation=1.25, value=1.1),
        "frost-darts": hue_shift(missile, -122, saturation=0.85, value=1.05),
        "shocking-darts": hue_shift(missile, 92, saturation=0.95, value=1.12),
        "venom-darts": hue_shift(missile, 118, saturation=1.0, value=0.88),
        "drenching-orb": gradient_map(sphere, WATER),
        # the ripples of Mass Healing Word (its lower half, faded at the top), a golden shield standing in them
        "warding-circle": layered(
            gradient_map(crop_layer(ripples, (0, 138, SIZE, SIZE), fade=18), GOLD),
            placed(gradient_map(ward, BRIGHT_GOLD, gamma=0.7), 0.7, (128, 112))),
        # Moonbeam's shaft without its moon, in gold, and Mass Healing Word's middle cross where the moon was
        "resurrection": layered(
            gradient_map(crop_layer(moonbeam, (0, 88, SIZE, SIZE), fade=26), GOLD),
            glow(cross, 9, "#ffc65a", 1.6),
            cross),
    }
    return icons


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--check", action="store_true", help="prove the lifted badge rebuilds every painted Eternal first")
    args = parser.parse_args()
    layer, names = badge()
    if args.check:
        check(layer, names)
    for name, icon in paint().items():
        icon.save(ICONS / f"{name}.png", optimize=True)
        with_badge(icon, layer).save(ICONS / f"{name}-eternal.png", optimize=True)
    print(f"wrote {len(NEW) * 2} icons to {ICONS}")


if __name__ == "__main__":
    main()
