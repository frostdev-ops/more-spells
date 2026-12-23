#!/usr/bin/env python3
"""Brings the effect pictures under vfx/ to the sizes in tools/picture-sizes.json.

The game keeps the pictures of all effects in one small memory pool, and Kiln holds every picture of the mod for the whole session: too
large ones push the game's own out, and then other effects are invisible (0.3.1). So the list says how large each picture may be. The
scripts that make the pictures write them large. Run this after them.

    python3 -I tools/shrink.py            halve every picture that is larger than the list says, until it fits
    python3 -I tools/shrink.py --check    only compare (the offline tests do the same: tests/PictureSizes.cs)

A picture is halved exactly as Kiln's cook makes the next smaller level of a texture (native/services/vfx/cook/texture.cpp, `half`): the
mean of 2 x 2 pixels, colours in linear light, alpha as it is. So the smaller picture is what the game drew of the large one anyway
wherever it was small on the screen. Nothing is sharpened or repainted.

One thing is different, the edge of a sheet's cells. A sprite ends in the middle between its cell's outermost pixels and those of the cell
beside it, so it shows a little of that one: dust that lies on the bottom of one cell draws a thin line along the empty top of the cell below.
In a smaller picture that line is as many times thicker. So the pixels on both sides of a border between two cells get the smaller
alpha of the two, and those at the picture's own edge no more than the large picture has there. The blocks say how many cells a sheet has
(`flipbook`).
"""
import json
import re
import struct
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
LIST = ROOT / "tools/picture-sizes.json"


def size(path):
    return struct.unpack(">II", path.read_bytes()[16:24])


def half(pixels):
    """uint8 H x W x 3 or 4 -> half of both sides."""
    import numpy as np
    v = np.arange(256, dtype=np.float32) / np.float32(255)
    linear = np.where(v <= 0.04045, v / np.float32(12.92), ((v + np.float32(0.055)) / np.float32(1.055)) ** np.float32(2.4)).astype(np.float32)
    h, w, n = pixels.shape
    if h % 2 or w % 2:
        raise SystemExit("a side is odd")
    def mean(x):
        return (x[0::2, 0::2] + x[0::2, 1::2] + x[1::2, 0::2] + x[1::2, 1::2]) / np.float32(4)
    c = np.clip(mean(linear[pixels[:, :, :3]]), 0, 1)
    c = np.where(c <= 0.0031308, c * np.float32(12.92), np.float32(1.055) * c ** np.float32(1 / 2.4) - np.float32(0.055))
    out = [np.floor(c * 255 + 0.5)]
    if n == 4:
        out.append(np.floor(mean(pixels[:, :, 3:].astype(np.float32)) + 0.5))
    return np.concatenate(out, -1).astype(np.uint8)


def cells():
    """Picture -> (columns, rows), as the blocks that use it cut it up."""
    out = {}
    def walk(o):
        if isinstance(o, dict):
            if isinstance(o.get("texture"), str):
                book = o.get("flipbook") or {}
                out.setdefault(o["texture"], set()).add((book.get("columns", 1), book.get("rows", 1)))
            for v in o.values():
                walk(v)
        elif isinstance(o, list):
            for v in o:
                walk(v)
    for f in sorted((ROOT / "blocks").glob("*.json")):
        text = re.sub(r'("(?:\\.|[^"\\])*")|//[^\n]*', lambda m: m[1] or "", f.read_text())
        walk(json.loads(re.sub(r",(\s*[}\]])", r"\1", text)))
    several = [n for n, g in out.items() if len(g) > 1]
    if several:
        raise SystemExit(f"cut into different cells by different layers: {several}")
    return {n: next(iter(g)) for n, g in out.items()}


def clean_edges(small, large, columns, rows):
    """The outermost alpha of every cell: no more than the large picture has at the edge there, on either side of it."""
    import numpy as np
    n = large.shape[0] // small.shape[0]
    for count, was, now in ((columns, large[:, :, 3].T, small[:, :, 3].T), (rows, large[:, :, 3], small[:, :, 3])):  # .T: views, so the columns are lines too
        edge = lambda y: was[y].reshape(-1, n).mean(1, dtype=np.float32)
        side, last = len(now) // count, len(now)
        for y in range(0, last + 1, side):
            least = np.minimum(edge(max(y * n - 1, 0)), edge(min(y * n, last * n - 1)))
            for line in {max(y - 1, 0), min(y, last - 1)}:
                now[line] = np.minimum(now[line], np.floor(least + 0.5)).astype(np.uint8)


def shrink(path, want, grid):
    import numpy as np
    from PIL import Image
    im = Image.open(path)
    if im.mode not in ("RGB", "RGBA"):
        raise SystemExit(f"{path.name}: {im.mode}, not RGB or RGBA")
    px = large = np.asarray(im)
    while (px.shape[1], px.shape[0]) != want:
        px = half(px)
        if px.shape[1] < want[0] or px.shape[0] < want[1]:
            raise SystemExit(f"{path.name}: {im.size} does not halve to {want}")
    if px.shape[2] == 4:
        clean_edges(px, large, *grid)
    Image.fromarray(px, im.mode).save(path, optimize=True)


def main():
    listed = {k: tuple(v) for k, v in json.loads(LIST.read_text()).items()}
    there = {f"vfx/{p.name}": size(p) for p in sorted((ROOT / "vfx").glob("*.png"))}
    wrong = [f"{n}: not in tools/picture-sizes.json" for n in there if n not in listed] + [f"{n}: in the list, but there is no such picture" for n in listed if n not in there]
    larger = [n for n, s in there.items() if n in listed and s != listed[n]]
    if "--check" not in sys.argv[1:]:
        cut = cells()
        for n in larger:
            shrink(ROOT / n, listed[n], cut.get(n, (1, 1)))
            print(f"{n}: {there[n][0]}x{there[n][1]} -> {listed[n][0]}x{listed[n][1]}")
        larger = []
    wrong += [f"{n}: {there[n][0]}x{there[n][1]}, the list says {listed[n][0]}x{listed[n][1]} (python3 -I tools/shrink.py)" for n in larger]
    print("\n".join(wrong) or f"{len(listed)} pictures have their size")
    return 1 if wrong else 0


if __name__ == "__main__":
    sys.exit(main())
