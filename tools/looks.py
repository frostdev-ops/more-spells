# SPDX-License-Identifier: MIT
"""The spells' recipes (looks/recipes.json) against the library's pieces (blocks/kit.json). Format and rules: docs/VFX-LIBRARY.md.

  python3 -I tools/looks.py                 checks the recipes and says what each piece costs
  python3 -I tools/looks.py --table         the table of docs/VFX-LIBRARY.md (--write puts it there)
  python3 -I tools/looks.py --score SPELL   a score of that spell for tools/vfx-preview
"""
import argparse
import collections
import json
import math
import re
import struct
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MOMENTS = ("cast", "fly", "trace", "place", "hit", "land", "wear")
FACTORS = ("size", "speed", "brightness", "count")          # Kiln's per-play parameters: factors on what the piece says
PLACES = ("up", "ahead", "at", "yaw", "tint")               # metres, metres, milliseconds, degrees, a tint's name or #rrggbb
SCALED = ("rate", "burst")


def jsonc(path):
    """JSON with // comments, as Kiln's blocks have them."""
    text = Path(path).read_text()
    return json.loads(re.sub(r'("(?:\\.|[^"\\])*")|//[^\n]*', lambda m: m[1] or "", text))


def recipes():
    return json.loads((ROOT / "looks/recipes.json").read_text())


def kit():
    path = ROOT / "blocks/kit.json"
    return {k[4:]: v for k, v in jsonc(path)["vfx"].items()} if path.exists() else {}


def part(text, book, spell):
    """'hit-flame size=1.2 at=80' -> the piece and what this spell changes on it."""
    name, *rest = text.split()
    out = dict(piece=name, tint=spell.get("tint"))
    for word in rest:
        key, _, value = word.partition("=")
        if key not in FACTORS + PLACES or not value:
            raise ValueError(f"{text}: {word}")
        out[key] = value if key == "tint" else float(value)
    if out["tint"] is not None:
        out["tint"] = book["tints"].get(out["tint"], out["tint"])
        if not re.fullmatch(r"#[0-9a-f]{6}", out["tint"]):
            raise ValueError(f"{text}: no tint {out['tint']}")
    if any(not 0 <= out.get(k, 1) <= 16 for k in FACTORS):
        raise ValueError(f"{text}: a factor is 0 to 16")
    return out


def parts(name, book=None):
    book = book or recipes()
    spell = book["spells"][name]
    return {m: [part(t, book, spell) for t in spell.get(m, [])] for m in MOMENTS if spell.get(m)}


def users(book):
    use = collections.defaultdict(list)
    for name in book["spells"]:
        for piece in dict.fromkeys(p["piece"] for ps in parts(name, book).values() for p in ps):
            use[piece].append(name)
    return use


def life(p):
    v = p.get("lifetime", 1)
    return max(v) if isinstance(v, list) else v


def sprites(effect):
    """The most sprites a piece has alive at once, by its own numbers."""
    total = 0
    for p in effect.get("particles", []):
        n = p.get("burst", 0)
        if "rate" in p:
            n += p["rate"] * min(life(p), p.get("duration", 1e9))
        total += min(math.ceil(n), p.get("maxCount", 4096))
    return total


def texture(path):
    head = (ROOT / path).read_bytes()[16:24]
    w, h = struct.unpack(">II", head)
    return w * h * 4 / 3                                    # BC7 is a byte a pixel, with its mip chain


def check(book, pieces):
    problems = []
    for name, spell in book["spells"].items():
        if spell["class"] not in book["classes"]:
            problems.append(f"{name}: no class {spell['class']}")
        try:
            parts(name, book)
        except ValueError as e:
            problems.append(f"{name}: {e}")
    if problems:
        return problems
    use = users(book)
    for piece, spells in sorted(use.items()):
        if len(spells) < 2:
            problems.append(f"{piece}: only {spells[0]} uses it, so it is no library piece")
        if pieces and piece not in pieces:
            problems.append(f"{piece}: not in blocks/kit.json")
    problems += [f"kit-{p}: no recipe uses it" for p in pieces if p not in use]
    for name, spell in book["spells"].items():
        if spell["class"] != "everyday" or not pieces:
            continue
        got = parts(name, book)
        # what one cast has on screen at once: the flight and then its hit, never both. A place with a long life counts whole.
        most = max((sum(sprites(pieces[p["piece"]]) * p.get("count", 1) for p in got.get(m, []) if p["piece"] in pieces) for m in MOMENTS), default=0)
        if most > 400:
            problems.append(f"{name}: {most:.0f} sprites at one moment, an everyday spell has 400")
    return problems


def table(book):
    rows = ["| Spell | Class | In the hand | On the way | At the place | On who it hits | Where it lands, stays | Worn | Its own |", "|---|---|---|---|---|---|---|---|---|"]
    for name, spell in book["spells"].items():
        def cell(*moments):
            return ", ".join(re.sub(r" (at|yaw|up|ahead|size|brightness|tint|count|speed)=\S+", "", t) for m in moments for t in spell.get(m, []))
        def tidy(text):
            seen = collections.Counter(text.split(", "))
            return ", ".join(f"{k} ×{n}" if n > 1 else k for k, n in seen.items())
        rows.append(f"| {name} | {spell['class']} | " + " | ".join(tidy(cell(*m)) for m in (("cast",), ("fly", "trace"), ("place",), ("hit",), ("land",), ("wear",))) + f" | {spell.get('own', '')} |")
    return "\n".join(rows)


def main():
    a = argparse.ArgumentParser()
    a.add_argument("--table", action="store_true")
    a.add_argument("--write", action="store_true")
    a.add_argument("--score")
    o = a.parse_args()
    book, pieces = recipes(), kit()
    if o.table:
        text = table(book)
        if not o.write:
            print(text)
            return
        doc = ROOT / "docs/VFX-LIBRARY.md"
        head, rest = doc.read_text().split("<!-- recipes -->\n", 1)
        doc.write_text(head + "<!-- recipes -->\n" + text + "\n<!-- /recipes -->" + rest.split("<!-- /recipes -->", 1)[1])
        return
    problems = check(book, pieces)
    for p in problems:
        print("error:", p)
    use = users(book)
    print(f"{len(book['spells'])} spells, {len(use)} pieces, {len(pieces)} built")
    for name, effect in pieces.items():
        files = sorted({p["texture"] for p in effect["particles"] if "texture" in p})
        print(f"  kit-{name:16} {sprites(effect):5} sprites, {len(effect['particles'])} layers, {sum(map(texture, files)) / 1e6:5.2f} MB of textures, {len(use[name])} spells")
    sys.exit(bool(problems))


if __name__ == "__main__":
    main()
