#!/usr/bin/env python3
"""The game's part of the spells' looks.

looks/recipes.json says what every spell looks like. looks/on.json names the spells that wear that look in the game; a spell off the list keeps
today's. For each listed spell this script splits its recipe in two:

- what a block can carry goes into the spell's block (blocks/*.json): the cast look, the projectile, and one look per effect on a hit, a landing,
  an area or a status. The game sends those to everybody itself, players who join later too. Today's looks in those places are replaced.
- everything else goes into looks/show.json, which MoreSpells.dll embeds: pieces that wait, repeat, are turned or set aside, lines, what lies on the
  ground, what a second piece would need a slot for, what code draws, and the camera and screen of the classes. src/Show/LookShow.cs plays it.

    python3 -I tools/looks-blocks.py            check: exit 1 when blocks or looks/show.json differ from the recipes
    python3 -I tools/looks-blocks.py --write    write both

To switch a spell on, put its name into looks/on.json and run --write. To switch it off again, take the name out and restore its block from git.
"""
import argparse
import copy
import json
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import looks  # noqa: E402
import translations  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
ON, SHOW = ROOT / "looks/on.json", ROOT / "looks/show.json"
looks.PLACES = tuple(dict.fromkeys(looks.PLACES + ("every",)))   # "every" is Attack's word; harmless once looks.py has it

LOW = ("ground-", "blast-", "wave-")                  # pieces that stand on the ground, wherever above it the spell struck
MOVED = ("at", "every", "yaw", "pitch", "long", "up", "ahead")   # what no block can say: late, repeated, turned, set aside
KEPT = ("onExpire",)                                  # a status ending is no moment of a recipe: today's look stays
WEAR_HEIGHT = 1.0                                     # over the feet: where tools/looks.py plays what somebody wears

# statuses whose looks src/Impacts/CharacterEffects.cs attaches, not their blocks
CODE_WORN = ("spirit-guardians-aura", "mage-armor-ward", "elemental-ward-resist", "false-life-ward", "armor-of-agathys-frost", "bless-blessing",
             "haste-quickened", "longstrider-stride", "feather-fall-ward", "fly-flight", "fly-landing", "light-orb", "word-of-recall-channel",
             "searing-strike-ready", "thunder-strike-ready")

# prismatic spray picks an element per foe, and the burst says which: the hit piece keeps the element's colour
TINT_BY_RUN = {"more-spells.PrismaticIsFire": "fire", "more-spells.PrismaticIsIce": "ice", "more-spells.PrismaticIsLightning": "spark",
               "more-spells.PrismaticIsPoison": "venom", "more-spells.PrismaticIsShroud": "shroud"}


class Problem(Exception):
    pass


def span(piece):
    """How long one play of a piece is seen, seconds; None: it loops."""
    longest = 0.0
    for p in piece.get("particles", []):
        if p.get("loop") or (not p.get("duration") and p.get("rate", 0) > 0):
            return None
        life = p.get("lifetime", 1)
        life = max(life) if isinstance(life, list) else life.get("max", 1) if isinstance(life, dict) else life
        longest = max(longest, p.get("delay", 0) + p.get("duration", 0) + life)
    return round(longest, 2)


def number(v):
    return int(v) if isinstance(v, float) and v.is_integer() else v


class Recipe:
    def __init__(self, name, book, pieces):
        self.name, self.book, self.pieces = name, book, pieces
        self.spell = book["spells"][name]
        self.parts = {m: [looks.part(t, book, self.spell) for t in self.spell.get(m, [])] for m in looks.MOMENTS}
        for p in (p for ps in self.parts.values() for p in ps):
            if p["piece"] not in pieces:
                raise Problem(f"{name}: no piece {p['piece']} in blocks/kit.json")

    def plain(self, p):
        return not any(k in p for k in MOVED)

    def take(self, moment, fits=lambda p: True):
        """The first part of a moment a block can carry, taken out of the moment; what is left is the show's."""
        for i, p in enumerate(self.parts[moment]):
            if self.plain(p) and fits(p):
                return self.parts[moment].pop(i)
        return None

    def ref(self, p, **more):
        """A block's "vfx" for a part."""
        out = {"name": "kit-" + p["piece"]}
        if p.get("tint"):
            out["tint"] = p["tint"]
        if "size" in p:
            out["size"] = number(p["size"])
        factors = {k: number(p[k]) for k in ("speed", "brightness", "count") if k in p}
        if factors:
            out["parameters"] = factors
        out.update(more)
        return out

    def shown(self, p):
        """A part as looks/show.json has it."""
        piece = self.pieces[p["piece"]]
        out = {"piece": p["piece"]}
        for k in ("tint", "size", "speed", "brightness", "count") + MOVED:
            if p.get(k) is not None:
                out[k] = number(p[k])
        seconds = span(piece)
        if seconds is not None:
            out["seconds"] = seconds
        cull = piece.get("cullDistance")
        reach = max(cull) if isinstance(cull, list) else 0
        if reach > 120:
            out["radius"] = reach
        if p["piece"].startswith(LOW):
            out["low"] = True
        return out


def walk_effects(effects):
    for e in effects or []:
        yield e
        yield from walk_effects(e.get("then"))
        yield from walk_effects((e.get("area") or {}).get("effects"))


def strip(effects):
    """Takes every look out of a list of effects. An effect that was nothing but a look goes with it."""
    out = []
    for e in effects:
        had = e.pop("vfx", None)
        if isinstance(e.get("area"), dict):
            e["area"].pop("vfx", None)
            if "effects" in e["area"]:
                e["area"]["effects"] = strip(e["area"]["effects"])
        if "then" in e:
            e["then"] = strip(e["then"])
            if not e["then"]:
                del e["then"]
        if e or had is None:
            out.append(e)
    return out


def main_effect(effects):
    return next((e for e in effects if any(k in e for k in ("damage", "heal", "applies", "run", "dig", "cleanses"))), effects[0] if effects else None)


def put_list(holder, key, effects):
    if effects:
        holder[key] = effects
    else:
        holder.pop(key, None)


def applied(spell, statuses):
    """The mod's statuses the spell gives, in the order it gives them."""
    out = []
    lists = [(spell.get("delivery") or {}).get(k) for k in ("effects", "onHit", "onStart", "onImpact")]
    for effect in (e for one in lists for e in walk_effects(one)):
        a = effect.get("applies")
        a = a.get("status") if isinstance(a, dict) else a
        if isinstance(a, str) and a in statuses and a not in out:
            out.append(a)
    return out


def split(r, spell, statuses):
    """(the spell block as it should be, {status: block as it should be}, its entry in looks/show.json)"""
    spell, statuses = copy.deepcopy(spell), copy.deepcopy(statuses)
    name, own = r.name, "own" in r.spell
    d = spell.get("delivery") or {}
    kind = d.get("type", "self")
    like = str(spell.get("like", ""))
    mine = applied(spell, statuses)
    show = {"class": r.spell["class"], "tint": r.book["tints"].get(r.spell.get("tint"), r.spell.get("tint")), "delivery": kind}
    cls = r.book["classes"][r.spell["class"]]
    if "kick" in cls:
        show["kick"] = "land" if r.parts["land"] and kind not in ("self",) else "cast"
    if kind == "zone":
        show["seconds"] = d.get("seconds", 0)
    if kind == "summon":
        show["ahead"] = d.get("ahead", 0)
    aims = kind in ("zone",) or d.get("at") == "aim" or any(e.get("at") == "aim" for e in d.get("effects", [])) or "aim" in (spell.get("cast") or {})
    if aims:
        show["aim"] = d.get("aimRange") or (spell.get("cast") or {}).get("aimRange") or next((e.get("aimRange") for e in d.get("effects", []) if e.get("aimRange")), 30)

    # ---- today's looks out (a spell with an "own" look keeps what the recipe says nothing about) ----
    eternal = spell.get("eternal") if isinstance(spell.get("eternal"), dict) else {}
    held = copy.deepcopy((spell, statuses)) if own else None
    lists = [(d, k) for k in ("effects", "onHit", "onStart", "onImpact")] + [(spell, "onCast")] + [(eternal, k) for k in ("onCast", "onHit", "effects", "onImpact")]
    if isinstance(spell.get("cast"), dict):
        spell["cast"].pop("vfx", None)
    d.pop("vfx", None)
    d.pop("vfxAhead", None)
    for holder, key in lists:
        if key in holder:
            put_list(holder, key, strip(holder[key]))
    for status in mine:
        block = statuses[status]
        block.pop("vfx", None)
        for key, value in list(block.items()):
            if key in KEPT:
                continue
            if key in ("onApply", "onTick", "onHitDealt", "absorbs"):
                nodes = value if isinstance(value, list) else [value]
                for node in nodes:
                    if not isinstance(node, dict):
                        continue
                    node.pop("vfx", None)
                    for inner in ("effects", "onAbsorb"):
                        if inner in node:
                            node[inner] = strip(node[inner])
                    if isinstance(node.get("area"), dict):
                        node["area"].pop("vfx", None)
                        node["area"]["effects"] = strip(node["area"].get("effects", []))
                if isinstance(value, list):
                    put_list(block, key, [v for v in value if v])

    # ---- cast ----
    if kind != "copy" and "_Channel_" not in like:        # a held stream refuses a cast look in its block
        p = r.take("cast")
        if p:
            spell.setdefault("cast", {})["vfx"] = r.ref(p)

    # ---- flight ----
    if kind == "projectile":
        p = r.take("fly")
        if p:
            d["vfx"] = r.ref(p)
        if r.parts["fly"]:
            raise Problem(f"{name}: a projectile carries one piece, unmoved: {r.parts['fly']}")
    elif r.parts["fly"] and name != "meteor-swarm" and kind != "copy":
        raise Problem(f"{name}: \"fly\" on a delivery that doesn't fly ({kind})")

    # ---- place ----
    if kind in ("zone", "around", "summon", "cone"):
        p = r.take("place", lambda p: kind != "cone" or not p["piece"].startswith(LOW))
        if p:
            more = {}
            seconds = span(r.pieces[p["piece"]])
            if kind == "zone" and "moves" not in d and seconds is not None and seconds < d.get("seconds", 0) - 0.5:
                # a piece shorter than its zone plays again and again, on a tick of the zone
                tick = d.get("tickEvery", 1)
                beats = max(math.floor(seconds / tick + 1e-6), 1)
                more = {"loop": True, "seconds": number(round(beats * tick - 0.1, 2))}
            d["vfx"] = r.ref(p, **more)

    # ---- a hit ----
    worn_by_hit = [(s, k, inner) for s in mine for k, inner in (("onHitDealt", "effects"), ("absorbs", "onAbsorb"))
                   if isinstance(statuses[s].get(k), dict) and inner in statuses[s][k]]
    element = []
    if d.get("effects"):
        element = [e for e in walk_effects(d["effects"]) if e.get("run") in TINT_BY_RUN]
    if r.parts["hit"]:
        p = r.take("hit", lambda p: not p["piece"].startswith(LOW))
        if p:
            chest = r.ref(p, slot="chest")
            if worn_by_hit:                                  # the hit is the blow struck while the status is on
                for s, k, inner in worn_by_hit:
                    target = main_effect(statuses[s][k][inner])
                    if target is None:
                        statuses[s][k][inner] = [{"vfx": chest}]
                    else:
                        target["vfx"] = chest
            elif element:
                for e in element:
                    e["vfx"] = dict(chest, tint=r.book["tints"][TINT_BY_RUN[e["run"]]])
            else:
                key = "onHit" if kind == "projectile" else "effects"
                if kind != "copy":
                    target = main_effect(d.get(key) or [])
                    if target is None:
                        d[key] = [{"vfx": chest}]
                    else:
                        target["vfx"] = chest
                    for e in walk_effects(eternal.get("onHit")):
                        if "damage" in e or "heal" in e:
                            e["vfx"] = chest
                else:
                    r.parts["hit"].insert(0, p)

    # ---- a landing ----
    if r.parts["land"] and kind != "copy":
        low = lambda p: not p["piece"].startswith(LOW)  # noqa: E731
        if kind == "projectile":
            p = r.take("land", low)
            if p:
                listed = d.setdefault("onImpact", [])
                area = next((e for e in listed if isinstance(e.get("area"), dict)), None)
                if area:
                    area["area"]["vfx"] = r.ref(p)
                else:
                    listed.append({"vfx": r.ref(p)})
        elif kind in ("zone", "self") and d.get("effects"):
            target = main_effect(d["effects"])
            if target is not None and "vfx" not in target:
                p = r.take("land", low)
                if p:
                    target["vfx"] = r.ref(p)
                    for e in walk_effects(eternal.get("onHit")):
                        if "damage" in e:
                            e["vfx"] = r.ref(p)

    # ---- worn ----
    worn = {}
    carried = [s for s in mine if s in CODE_WORN]
    if r.parts["wear"]:
        for status in carried:
            worn[status] = [r.shown(p) for p in r.parts["wear"]]
        if not carried:
            if not mine:
                show["wear"] = [r.shown(p) for p in r.parts["wear"]]     # a status of the game: the show attaches them
            else:
                p = r.take("wear")
                if p:
                    statuses[mine[0]]["vfx"] = r.ref(p, offset=[0, WEAR_HEIGHT, 0])
                if r.parts["wear"]:
                    show["wear"] = [r.shown(p) for p in r.parts["wear"]]
    if worn:
        show["worn"] = worn
        show["replaces"] = ["worn"]

    # ---- "own": what the recipe filled stays filled, what it says nothing about comes back ----
    if own:
        spell, statuses = give_back((spell, statuses), held)

    # ---- the rest is the show's ----
    if kind == "self":   # nothing strikes anybody here as far as events tell: what a block couldn't take happens with the cast
        r.parts["place"] += r.parts["hit"] + r.parts["land"]
        r.parts["hit"], r.parts["land"] = [], []
    for moment in ("cast", "place", "trace", "hit", "land", "fly"):
        rest = r.parts[moment]
        if rest:
            show[moment] = [r.shown(p) for p in rest]
    return spell, statuses, show


def give_back(new, old):
    """Puts looks back where a spell with a look of its own had one and the recipe put none."""
    def fill(n, o):
        if isinstance(n, dict) and isinstance(o, dict):
            for k, v in o.items():
                if k == "vfx" and k not in n:
                    n[k] = v
                elif k in n:
                    fill(n[k], v)
                elif k in ("onCast", "onApply", "onTick", "onStart", "onHit", "effects"):
                    n[k] = v
        elif isinstance(n, list) and isinstance(o, list) and len(n) == len(o):
            for a, b in zip(n, o):
                fill(a, b)
    out = copy.deepcopy(new)
    fill(out[0], old[0])
    fill(out[1], old[1])
    return out


# ------------------------------------------------------------------------------------------- blocks, edited where they stand ----

def render(v):
    if isinstance(v, dict):
        return "{ " + ", ".join(f"{json.dumps(k)}: {render(x)}" for k, x in v.items()) + " }" if v else "{}"
    if isinstance(v, list):
        return "[ " + ", ".join(render(x) for x in v) + " ]" if v and any(isinstance(x, (dict, list)) for x in v) else \
            "[" + ", ".join(render(x) for x in v) + "]"
    return json.dumps(number(v), ensure_ascii=False)


def edits(node, want, text):
    """The text edits that make `node` say `want`, leaving comments and everything that stays as it was."""
    have = translations.plain(node)
    if have == want:
        return []
    if node.kind == "object" and isinstance(want, dict):
        out, members = [], node.members
        keys = [k for k, _, _ in members]
        for i, (key, start, value) in enumerate(members):
            if key in want:
                out += edits(value, want[key], text)
        gone = [i for i, k in enumerate(keys) if k not in want]
        new = [k for k in want if k not in keys]
        if gone and len(gone) == len(keys):
            return [(node.start, node.end, render(want))]
        for i in gone:
            _, start, value = members[i]
            after = next((members[j][1] for j in range(i + 1, len(members)) if j not in gone), None)
            if after is not None:                       # up to the next member that stays
                out.append((start, after, ""))
            else:                                       # the last ones: from the end of the last that stays
                last = max(j for j in range(i) if j not in gone)
                out.append((members[last][2].end, value.end, ""))
        out = merge(out)
        if new:
            stays = [i for i in range(len(members)) if i not in gone]
            end = members[stays[-1]][2].end
            out.append((end, end, "".join(f", {json.dumps(k)}: {render(want[k])}" for k in new)))
        return out
    if node.kind == "array" and isinstance(want, list) and len(want) == len(node.value):
        return [e for item, w in zip(node.value, want) for e in edits(item, w, text)]
    return [(node.start, node.end, render(want))]


def merge(spans):
    """Removals that overlap become one."""
    out = []
    for start, end, repl in sorted(spans, key=lambda s: (s[0], s[1])):
        if out and repl == "" and out[-1][2] == "" and start < out[-1][1]:
            out[-1] = (out[-1][0], max(out[-1][1], end), "")
        else:
            out.append((start, end, repl))
    return out


class Blocks:
    def __init__(self):
        self.files, self.spells, self.statuses = {}, {}, {}
        for path in sorted((ROOT / "blocks").glob("*.json")):
            if path.name == "kit.json":
                continue
            text = path.read_text(encoding="utf-8")
            root = translations.parse(text)
            self.files[path] = text
            for section, table in (("spells", self.spells), ("statuses", self.statuses)):
                found = root.member(section)
                if found:
                    for name, _, node in found[2].members:
                        table[name] = (path, node)
        core = ROOT / "content/core.json"
        items = translations.plain(translations.parse(core.read_text(encoding="utf-8")))["items"]["add"]
        self.copies = {i["name"].split(".", 1)[1]: i["guid"] for i in items}

    def plain(self, table, name):
        return translations.plain(getattr(self, table)[name][1])


def build(book, on, blocks):
    """({file: new text}, show.json's text). Raises Problem."""
    pieces = looks.kit()
    statuses = {n: blocks.plain("statuses", n) for n in blocks.statuses}
    changes, shows = {}, {}
    for name in on:
        if name not in book["spells"]:
            raise Problem(f"{name}: no recipe")
        if book["spells"][name].get("own") == "stays as it is":
            raise Problem(f"{name}: its recipe says it stays as it is")
        r = Recipe(name, book, pieces)
        if name in blocks.spells:
            spell = blocks.plain("spells", name)
            new, changed, show = split(r, spell, statuses)
            path, node = blocks.spells[name]
            changes.setdefault(path, []).extend(edits(node, new, blocks.files[path]))
            for status, block in changed.items():
                if block != statuses[status]:
                    statuses[status] = block
                    path, node = blocks.statuses[status]
                    changes.setdefault(path, []).extend(edits(node, block, blocks.files[path]))
        elif name in blocks.copies:       # a copy of a game spell: no block to write into, the show plays all of it
            _, _, show = split(r, {"delivery": {"type": "copy"}}, {})
            show["guid"] = [g for g in (blocks.copies.get(name), blocks.copies.get(name + "-eternal")) if g]
        else:
            raise Problem(f"{name}: no spell block and no copied spell of that name")
        shows[name] = show
    texts = {}
    for path, spans in changes.items():
        text = blocks.files[path]
        for start, end, repl in sorted(spans, key=lambda s: (s[0], s[1]), reverse=True):
            text = text[:start] + repl + text[end:]
        if text != blocks.files[path]:
            texts[path] = text
    classes = {k: {f: v for f, v in c.items() if f != "about"} for k, c in book["classes"].items() if "kick" in c}
    body = ",\n".join(f"    {json.dumps(n)}: {json.dumps(s, separators=(', ', ': '))}" for n, s in shows.items())
    show = ('{\n  "about": "Written by tools/looks-blocks.py from recipes.json for the spells in on.json. Do not edit.",\n'
            f'  "classes": {json.dumps(classes)},\n  "spells": {{\n{body}\n  }}\n}}\n')
    return texts, show


def main():
    a = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    a.add_argument("--write", action="store_true")
    a.add_argument("--recipes", metavar="FILE", help="other recipes, to try them")
    o = a.parse_args()
    book = json.loads(Path(o.recipes).read_text()) if o.recipes else looks.recipes()
    on = json.loads(ON.read_text())["spells"]
    try:
        texts, show = build(book, on, Blocks())
    except (Problem, ValueError) as e:
        print(f"looks-blocks: {e}")
        return 1
    if show != (SHOW.read_text() if SHOW.exists() else ""):
        texts[SHOW] = show
    for path, text in texts.items():
        if o.write:
            path.write_text(text, encoding="utf-8")
        print(f"{'wrote' if o.write else 'differs from the recipes'}: {path.relative_to(ROOT)}")
    print(f"looks-blocks: {len(on)} spells on")
    return 1 if texts and not o.write else 0


if __name__ == "__main__":
    sys.exit(main())
