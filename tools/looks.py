# SPDX-License-Identifier: MIT
"""The spells' recipes (looks/recipes.json) against the library's pieces (blocks/kit.json). Format and rules: docs/VFX-LIBRARY.md.

  python3 -I tools/looks.py                 checks the recipes and says what each piece costs
  python3 -I tools/looks.py --table         the table of docs/VFX-LIBRARY.md (--write puts it there)
  python3 -I tools/looks.py --scores DIR    scores for tools/vfx-preview: every piece (looks/gallery.json), alone and as its caster sees it, and
                                            the spells of looks/gallery.json and looks/film-*.json, new and as they are today
"""
import argparse
import collections
import functools
import importlib.util
import json
import math
import re
import struct
import sys
from pathlib import Path
from types import SimpleNamespace

ROOT = Path(__file__).resolve().parent.parent
MOMENTS = ("cast", "fly", "trace", "place", "hit", "land", "wear")
FACTORS = ("size", "speed", "brightness", "count")          # Kiln's per-play parameters: factors on what the piece says
PLACES = ("up", "ahead", "side", "at", "every", "for", "nth", "yaw", "pitch", "long", "tint")   # metres, metres, metres to the right, milliseconds, milliseconds, milliseconds (then it lets go), only this blow of several (the first is 1), degrees, degrees (90: upright), metres of a line, a tint's name or #rrggbb
LOW = ("ground-", "blast-", "wave-")                        # pieces that stand on the ground, wherever above it the spell struck
SCALED = ("rate", "burst")


def jsonc(path):
    """JSON with // comments, as Kiln's blocks have them."""
    text = Path(path).read_text()
    return json.loads(re.sub(r'("(?:\\.|[^"\\])*")|//[^\n]*', lambda m: m[1] or "", text))


def recipes():
    return json.loads((ROOT / "looks/recipes.json").read_text())


def kit():
    """The library's pieces: blocks/kit.json, and blocks/kit-*.json beside it."""
    return {k[4:]: v for path in sorted((ROOT / "blocks").glob("kit*.json")) for k, v in jsonc(path)["vfx"].items()}


def spare():
    """Pieces that no spell uses: looks/spare/kit-spare.json, written as in blocks/kit*.json. Neither cooked nor packed."""
    path = ROOT / "looks/spare/kit-spare.json"
    return {k[4:]: v for k, v in jsonc(path)["vfx"].items()} if path.exists() else {}


def gallery():
    """How the pieces are filmed: looks/gallery.json, and looks/pieces-*.json for those of blocks/kit-*.json (the same entries, piece by piece)."""
    shown = dict(json.loads((ROOT / "looks/gallery.json").read_text())["pieces"])
    for path in sorted((ROOT / "looks").glob("pieces-*.json")):
        shown |= json.loads(path.read_text())
    return shown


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


def beats(p, lasts):
    """When a line of a recipe is played, seconds after its moment: once, or with "every" again and again while the spell is held or its place lasts."""
    every = p.get("every", 0) / 1000
    return [i * every for i in range(max(math.ceil((lasts - p.get("at", 0) / 1000) / every), 1))] if every else [0.0]


def span(effect):
    """How long a piece is seen, seconds; what loops counts one second."""
    return max((p.get("delay", 0) + min(p.get("duration", 0), 10) + min(life(p), 10) for p in effect.get("particles", [])), default=0)


def sprites(effect):
    """The most sprites a piece has alive at once, by its own numbers."""
    total = 0
    for p in effect.get("particles", []):
        flags = p.get("shader", {}).get("constants", [0])[0] % 1
        if int(flags * 32 + 0.1) & 1:                       # the grey twin of a layer of real fire: a play wakes one of the two
            continue
        n = p.get("burst", 0)
        if "rate" in p:
            n += p["rate"] * min(life(p), p.get("duration", 1e9))
        total += min(math.ceil(n), p.get("maxCount", 4096))
    return total


def texture(path):
    head = (ROOT / path).read_bytes()[16:24]
    w, h = struct.unpack(">II", head)
    return w * h * 4 / 3                                    # BC7 is a byte a pixel, with its mip chain


def notes(book, pieces):
    """Nothing wrong with these: a piece may wait for its spells, or belong to one."""
    use = users(book)
    waiting = [p for p in pieces if p not in use]
    single = [f"{p} ({use[p][0]})" for p in pieces if len(use.get(p, ())) == 1]
    return [f"{what}: {', '.join(found)}" for what, found in (("no recipe uses", waiting), ("only one spell uses", single)) if found]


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
    aside = spare()
    problems += [f"{piece}: in {'looks/spare, which is not cooked' if piece in aside else 'no blocks/kit*.json'}" for piece in sorted(users(book)) if pieces and piece not in pieces]
    problems += [f"{piece}: in blocks/ and in looks/spare" for piece in sorted(set(aside) & set(pieces))]
    for name, spell in book["spells"].items():
        if spell["class"] != "everyday" or not pieces:
            continue
        got = parts(name, book)
        # what one cast has on screen at once: the flight and then its hit, never both. A place with a long life counts whole.
        def many(p):
            piece = pieces[p["piece"]]
            return sprites(piece) * p.get("count", 1) * max(span(piece) / p.get("speed", 1) / (p["every"] / 1000) if p.get("every") else 1, 1)
        most = max((sum(many(p) for p in got.get(m, []) if p["piece"] in pieces) for m in MOMENTS), default=0)
        if most > 400:
            problems.append(f"{name}: {most:.0f} sprites at one moment, an everyday spell has 400")
    return problems


def table(book):
    rows = ["| Spell | Class | In the hand | On the way | At the place | On who it hits | Where it lands, stays | Worn | Its own |", "|---|---|---|---|---|---|---|---|---|"]
    for name, spell in book["spells"].items():
        def cell(*moments):
            return ", ".join(re.sub(r" (at|yaw|up|ahead|side|every|for|nth|pitch|long|size|brightness|tint|count|speed)=\S+", "", t) for m in moments for t in spell.get(m, []))
        def tidy(text):
            seen = collections.Counter(text.split(", "))
            return ", ".join(f"{k} ×{n}" if n > 1 else k for k, n in seen.items())
        rows.append(f"| {name} | {spell['class']} | " + " | ".join(tidy(cell(*m)) for m in (("cast",), ("fly", "trace"), ("place",), ("hit",), ("land",), ("wear",))) + f" | {spell.get('own', '')} |")
    return "\n".join(rows)


# ---- scores for the previewer ----------------------------------------------------------------------------------------------------

def turn(yaw=0.0, pitch=0.0):
    """Degrees; +z is ahead, yaw turns it to +x, pitch lifts it."""
    y, p = math.radians(yaw) / 2, math.radians(-pitch) / 2
    return [math.cos(y) * math.sin(p), math.sin(y) * math.cos(p), -math.sin(y) * math.sin(p), math.cos(y) * math.cos(p)]


def param(p):
    out = {k: p[k] for k in FACTORS if k in p}
    if p.get("tint"):
        out["color"] = [int(p["tint"][i:i + 2], 16) for i in (1, 3, 5)] + [255]
    return out


def play(p, at, pos, yaw=0.0, line=None, **more):
    """One line of a recipe, played at a place. line: metres from here to there, for the pieces that are lines."""
    ahead, side, b, yaw = p.get("ahead", 0), p.get("side", 0), math.radians(yaw), yaw + p.get("yaw", 0)
    x, y, z = pos[0] + side * math.cos(b), pos[1], pos[2] - side * math.sin(b)
    a = math.radians(yaw)
    out = dict(vfx=("" if p.get("today") else "kit-") + p["piece"], at=round(at + p.get("at", 0) / 1000, 3), pos=[x + ahead * math.sin(a), y + p.get("up", 0), z + ahead * math.cos(a)],
               rot=turn(yaw, p.get("pitch", 0)), params=param(p), **more)
    if p["piece"].startswith("beam-"):
        out["scale"] = (p.get("long") or line or 10) / 10       # a line's scale is its length, its size only the thickness
    if "for" in p:
        out["stop"] = min(out.get("stop") or 1e9, round(out["at"] + p["for"] / 1000, 3))
    return out


def as_today(d, book):
    """What a film entry says about today's look, moment by moment, written like a recipe but with the names of the mod's own effects."""
    lines = {m: [t] if isinstance(t, str) else t for m, t in d["today"].items() if m in MOMENTS}
    return {m: [part(t, book, {}) | dict(today=True) for t in ts] for m, ts in lines.items()}


def two_tints(book, piece):
    """The first two different colours its spells give it, so the gallery shows what a tint does."""
    seen = []
    for name in users(book)[piece]:
        for ps in parts(name, book).values():
            seen += [p["tint"] for p in ps if p["piece"] == piece and p["tint"] not in seen]
    return (seen + [t for t in ("#a58bff", "#ffd27a") if t not in seen])[:2]


# How a piece stands: camera distance and height of what it looks at, where the two tints go. One tint at a time where two don't fit.
STAGES = dict(hand=(2.5, 1.25), flight=(4.8, 1.7), hit=(4.6, 1.1), blast=(14, 1.5), wave=(22, .6), line=(8.0, 1.5), cone=(9, 1.4), sky=(30, 7), place=(12, 1.4), ground=(5.6, .3), body=(3.9, 1.0), thing=(4.8, 1.2))


def piece_score(book, name, g):
    kind = g["stage"]
    distance, height = g.get("distance", STAGES[kind][0]), g.get("height", STAGES[kind][1])
    tints, plays, people = two_tints(book, name), [], []
    def add(i, pos, yaw=0.0, **more):
        plays.append(play(dict(piece=name, tint=tints[i]), .02, pos, yaw, seed=3 + i, **more))
    rising = dict(ground=2.9, wave=7.5, blast=4.0, place=3.4, cone=2.2, sky=3.0, line=1.2, hand=.5).get(kind, .7)
    if kind == "hand":
        for i, x in enumerate((-.75, .75)):
            people.append([x - .28, .25, 0])
            add(i, [x + .12, 1.2, -.15])
    elif kind == "flight":
        people.append([0, 1.2, 0])
        for i, (y, z) in enumerate(((1.25, 0), (2.35, .8))):
            add(i, [-9, y, z], 90, path=[[.02, -9, y, z], [.92, 9, y, z]], stop=.92)
    elif kind in ("hit", "thing"):
        people.append([0, .5, 0])
        for i, x in enumerate((-1.55, 1.55)):
            add(i, [x, 1.05, 0], 180 if name == "slash" else 0)
    elif kind == "blast":
        people.append([0, .5, 0])
        for i, x in enumerate((-5.4, 5.4)):
            add(i, [x, .05, 0])
    elif kind == "line":
        for i, (x, y, z) in enumerate(((-5, 1.25, 0), (-5, 1.25, 3.2))):
            people += [[x - .5, z + .1, 0], [-x + .4, z + .1, 0]]
            add(i, [x, y, z], 90, line=10)
    elif kind in ("place", "ground"):
        gap = g.get("gap", 3)
        people.append([0, .2, 0])
        for i, x in enumerate((-gap, gap)):
            add(i, [x, .03, 0])
    elif kind == "body":
        for i, x in enumerate((-1.3, 1.3)):
            people.append([x, 0, 0])
            add(i, [x, 1.0, 0])
    views = {}
    for sky, i in (("day", 0), ("night", 1)):
        eye = dict(eye=[0, height + rising, -distance], target=[0, height, 0], fov=50, people=people)
        if kind in ("wave", "sky", "cone"):       # too large for two: one tint by day, the other by night
            eye["people"] = [[-5.4, 0, 0], [4.4, 2.5, 0]] if kind == "cone" else [[0, 0, 0], [6, -5, 0], [-9, 4, 0]]
            add(i, [-4.8, 1.25, 0] if kind == "cone" else [0, .03, 0], 90 if kind == "cone" else 0, view=sky)
        views[sky] = eye
    return dict(seconds=g["seconds"], stills=g["stills"], crf=23, plays=plays, views=views)


def seen_score(book, name, g):
    """The same piece as the one who casts it sees it: from behind the right shoulder, at the place a spell would put it."""
    kind, hand, more, yaw = g["stage"], [.38, 1.25, .45], {}, 0
    reach = dict(hand=7, flight=14, hit=4.5, blast=9, wave=12, line=14, cone=8, sky=16, place=7, ground=5, body=8, thing=5)[kind]
    pos = dict(hand=hand, flight=hand, hit=[0, 1.05, reach], blast=[0, .05, reach], wave=[0, .03, 0], line=hand, cone=hand, sky=[0, .03, reach], place=[0, .03, reach],
               ground=[0, .03, reach], body=[0, 1.0, 0], thing=[0, 1.1, .6])[kind]
    if name == "sigil":
        pos = [0, .03, 0]
    if name.startswith("orb-"):
        pos = [.75, 1.75, .3]
    if kind == "flight":
        more = dict(path=[[.02, *hand], [.62, 0, 1.2, reach]], stop=.62)
    if kind == "line":
        more = dict(line=reach)
    tint = two_tints(book, name)[0]
    view = dict(eye=[1.5, 2.3, -3.9], target=[.1, 3.5 if kind == "sky" else 1.5, reach], fov=58, people=[[0, 0, 0], [0, reach, 0]])
    return dict(seconds=g["seconds"], stills=g["stills"], crf=23, plays=[play(dict(piece=name, tint=tint), .02, pos, yaw, seed=3, **more)], views=dict(caster=view))


@functools.cache
def stages():
    """Deliveries that tools/stage_*.py know how to film: each file has STAGES = {delivery: function}. The function gets what spell_score
    has worked out so far, adds to plays and kicks, and may return foes and what is different in a view (eye, target, people)."""
    found = {}
    for path in sorted((ROOT / "tools").glob("stage_*.py")):
        spec = importlib.util.spec_from_file_location(path.stem, path)
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        twice = set(found) & set(module.STAGES)
        if twice:
            raise SystemExit(f"{path.name}: {sorted(twice)} is already filmed by another file")
        found |= module.STAGES
    return found


def films():
    """How spells are filmed: the demo spells in looks/gallery.json, the others in looks/film-*.json (the same entries, spell by spell)."""
    shown = dict(json.loads((ROOT / "looks/gallery.json").read_text())["spells"])
    for path in sorted((ROOT / "looks").glob("film-*.json")):
        more = json.loads(path.read_text())
        twice = set(shown) & set(more)
        if twice:
            raise SystemExit(f"{path.name}: {sorted(twice)} is already filmed by another file")
        shown |= more
    return shown


def spell_score(book, name, d, today=False):
    """The caster stands at 0 and looks along +z. What the show would do (kick, breath of colour) comes from the spell's class."""
    spell, got = book["spells"][name], as_today(d, book) if today else parts(name, book)
    cls, go, reach = book["classes"][spell["class"]], d["release"], d["reach"]
    hand, plays, kicks, foes, shown = (.38, 1.25, .45), [], [], [[0, reach, 0]], {}
    for p in got.get("cast", []):
        plays.append(play(p, .05, hand))
    def moment(key, at, pos, yaw=0.0, line=None):
        for p in got.get(key, []):
            body = key == "hit"
            for later in beats(p, d.get("lasts", 0)):
                plays.append(play(p, at + later, [pos[0], pos[1] + (0 if p["piece"].startswith(LOW) else 1.05), pos[2]] if body else pos, yaw, line))
    if d["delivery"] == "projectile":
        for i in range(d["shots"]):
            at, side = go + i * d["every"], d["wander"] * (-1) ** i * (1 + .3 * i)
            end = (.10 * (-1) ** i, 1.15 + .12 * (i % 3), reach - .3)
            n, path = 12, []
            for k in range(n + 1):
                f = k / n
                path.append([round(at + f * reach / d["speed"], 4), hand[0] + (end[0] - hand[0]) * f + side * math.sin(math.pi * f) * .6, hand[1] + (end[1] - hand[1]) * f + .5 * math.sin(math.pi * f), hand[2] + (end[2] - hand[2]) * f])
            there = path[-1][0]
            for p in got.get("fly", []):
                plays.append(play(p, at, hand, path=path, stop=there))
            for p in got.get("land", []):
                # what stays on the ground is played once, under the foe; a stream of darts doesn't stack it
                if not p["piece"].startswith("ground-") or i == 0:
                    plays.append(play(p, there, [0, .03, reach - .2] if p["piece"].startswith(LOW) else end))
            for p in got.get("hit", []):
                plays.append(play(p, there, end))
        for p in got.get("wear", []):
            # what the foe wears from the first hit on; d["worn"]: how long after the last one
            plays.append(play(p, go + reach / d["speed"], [0, 1.0, reach], stop=there + d.get("worn", 2.0)))
    elif d["delivery"] == "cone":
        for p in got.get("place", []):
            low = p["piece"].startswith("ground-")
            plays.append(play(p, go, [0, .03, .6] if low else [.1, 1.2, .6]))
        foes = [[-1.6, 5.5, 0], [1.2, 7.5, 0], [-.4, 10.0, 0]]
        for x, z, _ in foes:
            moment("hit", go + z / 24, (x, 0, z))
        kicks.append((go, 1.0))
    elif d["delivery"] in stages():
        at = SimpleNamespace(d=d, spell=spell, parts=got, today=today, go=go, reach=reach, hand=hand, plays=plays, kicks=kicks, moment=moment, play=play, beats=beats, low=LOW,
                             own=[part(t, book, {}) | dict(today=True) for t in d.get("own", [])])
        shown = stages()[d["delivery"]](at) or {}
        foes = shown.get("foes", foes)
    else:
        moment("place", go + .1, (0, .03, reach))
        foes = [[x, reach + z, 0] for _, x, z in d["strikes"]] + [[2.6, reach + 2.4, 0]]
        for at, x, z in d["strikes"]:
            moment("land", at, (x, .03, reach + z))
            kicks.append((at, reach))
    views = {}
    for view, eye, target, far in (("caster", [1.5, 2.3, -3.9], [.1, 1.5, reach], 4), ("side", [reach * .62 + 2.2, 2.3, reach * .34], [0, 1.6 if d["delivery"] != "strikes" else 5.5, reach * .62], reach)):
        camera, screen = [], []
        if not today and "kick" in cls:
            for at, away in kicks:
                near = 1 - min(max(((away if view == "caster" else far) - cls["near"]) / (cls["far"] - cls["near"]), 0), 1)
                ms = cls["kickSeconds"] * 1000
                camera.append(dict(at=at * 1000, op="set", request=dict(duration=ms, blendOut=ms * .5, lens=58 + cls["lens"] * near, shake=dict(metres=cls["kick"] * near, hz=17, falloff=ms, seed=7))))
                tint = [int(book["tints"][spell["tint"]][i:i + 2], 16) / 255 for i in (1, 3, 5)]
                screen.append(dict(at=at * 1000, effect=dict(fadeIn=.0, seconds=.03, fadeOut=cls["tintSeconds"], strength=near, exposure=.35 * near, fill=[*tint, cls["tint"] * .5])))
        views[view] = dict(eye=eye, target=target, fov=58, people=[[0, 0, 0], *foes], camera=camera, screen=screen) | shown.get("views", {}).get(view, {})
    return dict(seconds=d["seconds"], stills=[], stillsBy=d["stills"], centre=[0, 0, reach * .5], plays=sorted(plays, key=lambda p: p["at"]), views=views)


def write_scores(book, pieces, out):
    shown = gallery()
    missing = set(pieces) ^ set(shown)
    if missing:
        raise SystemExit(f"looks/gallery.json (or looks/pieces-*.json) and blocks/kit*.json differ: {sorted(missing)}")
    out.mkdir(parents=True, exist_ok=True)
    for name, g in shown.items():
        (out / f"{name}.json").write_text(json.dumps(piece_score(book, name, g)))
        (out / f"seen-{name}.json").write_text(json.dumps(seen_score(book, name, g)))
    for name, d in films().items():
        (out / f"spell-{name}.json").write_text(json.dumps(spell_score(book, name, d)))
        if "none" not in d["today"]:
            (out / f"today-{name}.json").write_text(json.dumps(spell_score(book, name, d, today=True)))


def main():
    a = argparse.ArgumentParser()
    a.add_argument("--table", action="store_true")
    a.add_argument("--write", action="store_true")
    a.add_argument("--scores", metavar="DIR")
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
    if o.scores:
        write_scores(book, pieces, Path(o.scores))
        return
    problems = check(book, pieces)
    for p in problems:
        print("error:", p)
    for n in notes(book, pieces):
        print("note:", n)
    use = users(book)
    print(f"{len(book['spells'])} spells, {len(use)} pieces, {len(pieces)} built")
    for name, effect in pieces.items():
        files = sorted({p["texture"] for p in effect["particles"] if "texture" in p})
        print(f"  kit-{name:16} {sprites(effect):5} sprites, {len(effect['particles'])} layers, {sum(map(texture, files)) / 1e6:5.2f} MB of textures, {len(use[name])} spells")
    sys.exit(bool(problems))


if __name__ == "__main__":
    main()
