#!/usr/bin/env python3
"""The game's part of the spells' looks.

looks/recipes.json says what every spell looks like. looks/on.json names the spells that wear that look in the game; a spell off the list keeps
today's. For each listed spell this script splits its recipe in two:

- what a block can carry goes into the spell's blocks (blocks/*.json): the cast look, the projectile, and the looks of a hit, a landing, a
  place, an area or a status. The game sends those to everybody itself, players who join later too. Today's looks in those places go.
- everything else goes into looks/show.json, which MoreSpells.dll embeds: pieces that wait, repeat, are turned or set aside, lines, what
  comes on a creature's feet, what code draws, and the camera and screen of the classes. src/Show/LookShow.cs plays it, and only that.
- a projectile that no block gives a look flies as the game's Ice Bolt, and bursts as one where it stops: content/looks.json takes that away.

Only looks change: "vfx", "vfxAhead", "vfxSpacing" and effects that are nothing but a look. Today's text of every block it dresses is kept in
looks/today.json; the block is always made from that text, so a second run gives the same, and a spell taken off the list gets it back byte
for byte.

    python3 -I tools/looks-blocks.py            check: exit 1 when a file it writes differs from the recipes
    python3 -I tools/looks-blocks.py --write    write them
    python3 -I tools/looks-blocks.py --resync   after something besides a look changed in a dressed block (a merge): take it into today's text
    python3 -I tools/looks-blocks.py --list     today's looks each spell lost and keeps, looks of the mod's own that nothing names
    python3 -I tools/looks-blocks.py --keeps FILE   write what keeps today's look, what is looped and what waits, for the designers

A player loses no sign: where today's block shows something at a moment the recipe has no line for, today's look stays there. So does a look of
its own on an effect that only sometimes happens ("chance": a disarm). A spell whose recipe names a piece this checkout hasn't got keeps
today's blocks until it has.
"""
import argparse
import copy
import json
import math
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import looks  # noqa: E402
import translations  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
UNTOUCHED = ("blink", "dimension-door", "orbital-strike")             # never dressed, whatever a list says
LOOKS = ("vfx", "vfxAhead", "vfxSpacing")                             # the keys of a block that are looks and nothing else
LOOK_ONLY = {"vfx", "on", "at", "aimRange", "onFail"}                 # an effect with no other key does nothing but show
ACTS = ("damage", "heal", "applies", "run", "dig", "cleanses")        # the effect of a list that carries its hit look
MOVED = ("at", "every", "yaw", "pitch", "long", "up", "ahead", "side", "nth")   # what no block can say: late, repeated, turned, set aside
PERSISTENT = ("volume-", "sky-", "ground-", "sigil", "column-")       # pieces that are a place: a zone that outlasts one plays it again
STRETCHED = ("shaders/build/kit.spv", "shaders/build/kit-more.spv")    # their spawn hook divides a particle's life by the play's "speed"
WEAR_HEIGHT = 1.0                                                     # over the feet: where tools/looks.py plays what somebody wears
BALL_HEIGHT = 0.8                                                     # over the ground: where a rolling thing that stays rides
WEAR_FIELDS = ("onHit", "onStart", "onImpact", "effects", "onCast")

# statuses whose looks src/Impacts/CharacterEffects.cs attaches, not their blocks
CODE_WORN = ("spirit-guardians-aura", "mage-armor-ward", "elemental-ward-resist", "false-life-ward", "armor-of-agathys-frost", "bless-blessing",
             "haste-quickened", "longstrider-stride", "feather-fall-ward", "fly-flight", "fly-landing", "light-orb", "word-of-recall-channel",
             "searing-strike-ready", "thunder-strike-ready")

# who wears a recipe's "wear": the status that says so. Empty: no status of the spell's lasts as long as the look, the show attaches it.
WEAR = {
    "mage-armor": ["mage-armor-ward"], "elemental-ward": ["elemental-ward-resist"], "greater-invisibility": ["greater-invisibility-veil"],
    "spirit-guardians": ["spirit-guardians-aura"], "warding-circle": ["warding-circle-ward"], "web": ["web-stuck"], "stinking-cloud": [],
    "word-of-recall": ["word-of-recall-channel"], "armor-of-agathys": ["armor-of-agathys-frost"], "false-life": ["false-life-ward"],
    "bless": ["bless-blessing"], "faerie-fire": ["faerie-fire-glow"], "cloudkill": ["cloudkill-choked"], "sunburst": ["sunburst-aura"],
    "shocking-darts": ["shocking-darts-shocked"], "venom-darts": ["venom-darts-venom"], "drenching-orb": ["drenching-orb-soaked"],
    "moonbeam": [], "searing-strike": ["searing-strike-ready"], "thunder-strike": ["thunder-strike-ready"], "chill-touch": ["chill-touch-withered"],
    "heat-metal": ["heat-metal-scorch"], "void-hunger": ["void-hunger-drag"], "thorn-lash": [], "hold-person": ["hold-person-held"],
    "slow": ["slow-slowed"], "longstrider": ["longstrider-stride"], "feather-fall": ["feather-fall-ward"], "haste": ["haste-quickened"],
    "fly": ["fly-flight", "fly-landing"], "light": ["light-orb"],
}

# the one look at a status's start or end that no line of a recipe says and today's would belong to another look: Hold Person's crystal shatters, its
# chains break; Word of Recall leaves in the game's Blink. {status: (the list, what its first effect shows and what is shown besides)}
ENDS = {
    "hold-person-held": ("onExpire", [
        {"name": "kit-hit-grit", "tint": "#6a6570", "size": 0.6, "offset": [0, 1.1, 0]},
        {"name": "kit-hit-star", "tint": "#a58bff", "size": 0.6, "offset": [0, 1.1, 0], "parameters": {"brightness": 0.5}},
    ]),
    **{status: ("onApply", [{"name": "kit-heal-bloom", "tint": "#ffd27a", "size": 1.4, "offset": [0, 1.1, 0]}])
       for status in ("word-of-recall-jump-ammo", "word-of-recall-jump")},
}

# a recipe with "own" keeps what only that spell has: these looks of today's stay where they are
OWN = {
    "spirit-guardians": ("spirit-arrival", "spirit-verdict", "spirit-fetter", "spirit-halo", "spirit-mercy"),
    "web": ("field-web", "field-snare"),
    "goodberry": ("field-harvest",),
    "slow": ("field-dial",),
    "chill-touch": ("impact-grasp",),
    "feather-fall": ("field-feathers", "ward-feather"),
    "blade-barrier": ("blade-barrier-whirl",),
}

# a blow struck while a status is on is reported to nobody: what no block can carry of its hit, these natives play (src/Show), run by the status.
# A native that only shows is as much a look as "vfx".
BLOW_RUNS = {"thunder-strike": ("more-spells.ThunderStrikeLook", ("thunder-strike-ready", "thunder-strike-arc-ready")),
             "searing-strike": ("more-spells.SearingStrikeLook", ("searing-strike-ready", "searing-strike-spread-ready"))}
SHOW_RUNS = tuple(run for run, _ in BLOW_RUNS.values())

# prismatic spray picks an element per foe, and the burst says which: the hit piece keeps the element's colour
TINT_BY_RUN = {"more-spells.PrismaticIsFire": "fire", "more-spells.PrismaticIsIce": "ice", "more-spells.PrismaticIsLightning": "spark",
               "more-spells.PrismaticIsPoison": "venom", "more-spells.PrismaticIsShroud": "shroud"}

# copies of the game's spells that get their own fall and landing as looks of their own names (content/core.json): only the cast is the show's
CAST_ONLY = ("meteor",)

# spells cast on oneself whose strikes come from code: the block's effects reach only the caster, so src/Impacts says who was struck
CODE_STRIKES = ("meteor-swarm",)


class Problem(Exception):
    pass


def number(v):
    return int(v) if isinstance(v, float) and v.is_integer() else v


def span(piece, speed=1):
    """How long one play of a piece is seen at this "speed", seconds; None: it loops."""
    longest = 0.0
    for p in piece.get("particles", []):
        if p.get("loop") or (not p.get("duration") and p.get("rate", 0) > 0):
            return None
        life = p.get("lifetime", 1)
        life = max(life) if isinstance(life, list) else life.get("max", 1) if isinstance(life, dict) else life
        if p.get("shader", {}).get("file", "").endswith(STRETCHED):
            life /= min(max(speed, 0.05), 16)           # the hook's own floor, Kiln's own ceiling for a factor
        longest = max(longest, p.get("delay", 0) + p.get("duration", 0) + life)
    return round(longest, 2)


# ------------------------------------------------------------------------------------------------------ what is a look ----

def name_of(ref):
    return ref if isinstance(ref, str) else (ref or {}).get("name")


def look_only(e):
    if not isinstance(e, dict):
        return False
    if e.get("run") in SHOW_RUNS:
        return set(e) <= {"run", "on"}
    return "vfx" in e and set(e) <= LOOK_ONLY and not e.get("onFail")


def bare(x):
    """A block without its looks: what must be the same before and after."""
    if isinstance(x, dict):
        out = {}
        for k, v in x.items():
            if k in LOOKS:
                continue
            w = bare(v)
            if (isinstance(v, list) and v and not w) or (k in ("cast", "style") and w == {}):
                continue
            out[k] = w
        return out
    if isinstance(x, list):
        return [bare(v) for v in x if not look_only(v)]
    return x


def ordered(x):
    """The same with looks-only effects last: they do nothing, so where they stand in a list says nothing."""
    if isinstance(x, dict):
        return {k: ordered(v) for k, v in x.items()}
    if isinstance(x, list):
        return [ordered(v) for v in x if not look_only(v)] + sorted((v for v in x if look_only(v)), key=lambda v: json.dumps(v, sort_keys=True))
    return x


def looks_of(x):
    """The looks a block has, in no particular order."""
    out = []

    def seek(v):
        if isinstance(v, dict):
            for k, w in v.items():
                if k in LOOKS:
                    out.append(json.dumps([k, w], sort_keys=True))
                else:
                    seek(w)
        elif isinstance(v, list):
            for w in v:
                if look_only(w):
                    out.append(json.dumps(w, sort_keys=True))
                else:
                    seek(w)
    seek(x)
    return sorted(out)


def shared(a, b):
    """How much two effects have in common, looks aside."""
    a, b = bare(a), bare(b)
    return sum(1 for k, v in a.items() if k in b and b[k] == v) if isinstance(a, dict) and isinstance(b, dict) else 0


def relook(now, old):
    """`now`'s block with `old`'s looks."""
    if isinstance(now, dict) and isinstance(old, dict):
        out = {k: relook(v, old.get(k)) for k, v in now.items() if k not in LOOKS}
        out.update({k: old[k] for k in LOOKS if k in old})
        out.update({k: v for k, v in old.items() if k not in now and isinstance(v, list) and v and all(look_only(i) for i in v)})
        return out
    if isinstance(now, list) and isinstance(old, list):
        real, olds = [v for v in now if not look_only(v)], [v for v in old if not look_only(v)]
        mate = {}                       # each effect's own old self: the same without looks, else the one it shares the most with
        for i, v in enumerate(real):
            for j, o in enumerate(olds):
                if j not in mate.values() and bare(o) == bare(v):
                    mate[i] = j
                    break
        for i, v in enumerate(real):
            free = [j for j in range(len(olds)) if j not in mate.values()]
            if i not in mate and free:
                best = max(free, key=lambda j: shared(olds[j], v))
                if shared(olds[best], v) or len(real) == len(olds) == 1:
                    mate[i] = best
        return [relook(v, olds[mate[i]]) if i in mate else v for i, v in enumerate(real)] + [v for v in old if look_only(v)]
    return now


# --------------------------------------------------------------------------------------- a block's text, edited where it stands ----

def render(v):
    if isinstance(v, dict):
        return "{ " + ", ".join(f"{json.dumps(k)}: {render(x)}" for k, x in v.items()) + " }" if v else "{}"
    if isinstance(v, list):
        if v and any(isinstance(x, (dict, list)) for x in v):
            return "[ " + ", ".join(render(x) for x in v) + " ]"
        return "[" + ", ".join(render(x) for x in v) + "]"
    return json.dumps(number(v), ensure_ascii=False)


def removal(text, start, end, before):
    """The span that takes one member or element out. `before`: where the one before it ends (None: it is the first)."""
    j = end
    while text[j] in " \t":
        j += 1
    if text[j] == ",":
        e = j + 1
        while text[e] in " \t":
            e += 1
        if text[e] in "\r\n":
            line = text.rfind("\n", 0, start) + 1
            if not text[line:start].strip():
                return line, text.index("\n", e) + 1
            while text[start - 1] in " \t":
                start -= 1
        return start, e
    return (start if before is None else text.index(",", before)), end


def between(text, node, sibling):
    """What goes before a member or element added to `node`: a line of its own, indented like `sibling`, where `node` has several."""
    line = text.rfind("\n", 0, sibling) + 1
    indent = text[line:sibling]
    return "\n" + indent if "\n" in text[node.start:node.end] and not indent.strip() else " "


def edits(node, want, text):
    """The text edits that make `node` say `want`, leaving comments and everything that stays as it was."""
    have = translations.plain(node)
    if have == want and type(have) is type(want):
        return []
    if node.kind == "object" and isinstance(want, dict) and node.members:
        members = node.members
        stays = [i for i, (k, _, _) in enumerate(members) if k in want]
        if stays:
            out = []
            for i, (key, start, value) in enumerate(members):
                if key not in want:
                    s, e = removal(text, start, value.end, next((members[j][2].end for j in reversed(stays) if j < i), None))
                    out.append((s, e, ""))
                elif key in LOOKS and translations.plain(value) != want[key]:
                    out.append((value.start, value.end, render(want[key])))     # a look is said anew as a whole
                else:
                    out += edits(value, want[key], text)
            keys = {k for k, _, _ in members}
            _, start, value = members[stays[-1]]
            gap = between(text, node, start)
            new = "".join(f",{gap}{json.dumps(k)}: {render(v)}" for k, v in want.items() if k not in keys)
            if new:
                out.append((value.end, value.end, new))
            return out
    if node.kind == "array" and isinstance(want, list) and node.value:
        items = node.value
        old = [translations.plain(i) for i in items]
        real_old = [i for i, v in enumerate(old) if not look_only(v)]
        real_new = [v for v in want if not look_only(v)]
        lo_old = [i for i, v in enumerate(old) if look_only(v)]
        lo_new = [v for v in want if look_only(v)]
        pairs = dict(zip(real_old, real_new)) | dict(zip(lo_old, lo_new))
        if len(real_old) == len(real_new) and pairs:
            out = []
            for i, item in enumerate(items):
                if i in pairs:
                    out += edits(item, pairs[i], text)
                else:
                    s, e = removal(text, item.start, item.end, next((items[j].end for j in sorted(pairs, reverse=True) if j < i), None))
                    out.append((s, e, ""))
            last = items[max(pairs)]
            gap = between(text, node, last.start)
            new = "".join(f",{gap}{render(v)}" for v in lo_new[len(lo_old):])
            if new:
                out.append((last.end, last.end, new))
            return out
    return [(node.start, node.end, render(want))]


def apply(text, spans):
    merged = []
    for start, end, repl in sorted(spans, key=lambda s: (s[0], s[1])):
        if merged and repl == "" and merged[-1][2] == "" and start < merged[-1][1]:
            merged[-1] = (merged[-1][0], max(merged[-1][1], end), "")
        else:
            merged.append((start, end, repl))
    for start, end, repl in reversed(merged):
        text = text[:start] + repl + text[end:]
    return text


def rewrite(text, want, who):
    """`text`, a block, made to say `want`."""
    out = apply(text, edits(translations.parse(text), want, text))
    got = translations.plain(translations.parse(out))
    try:
        json.loads(re.sub(r'("(?:\\.|[^"\\])*")|//[^\n]*', lambda m: m[1] or "", out))   # no comma left over
    except ValueError as e:
        raise Problem(f"{who}: the edited text is no JSON: {e}\n{out}") from e
    if ordered(got) != ordered(want):
        raise Problem(f"{who}: the edited text does not say what it should")
    return out


# ------------------------------------------------------------------------------------------------------------ the recipe ----

class Recipe:
    def __init__(self, name, book, pieces):
        self.name, self.book, self.pieces = name, book, pieces
        self.spell = book["spells"][name]
        self.left = {m: [looks.part(t, book, self.spell) for t in self.spell.get(m, [])] for m in looks.MOMENTS}
        self.moments = {m for m, ps in self.left.items() if ps}
        for p in (p for ps in self.left.values() for p in ps):
            if p["piece"] not in pieces:
                raise Problem(f"{name}: no piece {p['piece']} in blocks/kit*.json")

    def span(self, p):
        return span(self.pieces[p["piece"]], p.get("speed", 1))

    def plain(self, p):
        return not any(k in p for k in MOVED)

    def take(self, moment, fits=lambda p: True, many=True):
        """The parts of a moment a block can carry, taken out of the moment; what is left is the show's."""
        got = [p for p in self.left[moment] if self.plain(p) and fits(p)]
        got = got if many else got[:1]
        self.left[moment] = [p for p in self.left[moment] if not any(p is g for g in got)]
        return got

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
        if "for" in p:
            out["seconds"] = number(p["for"] / 1000)
        out.update(more)
        return out

    def ends(self, p, seconds):
        """What a piece that loops needs where nothing else ends it (an effect's look): how long, unless the line says."""
        return {"seconds": number(seconds)} if self.span(p) is None and "for" not in p else {}

    def shown(self, p, **more):
        """A part as looks/show.json has it."""
        piece = self.pieces[p["piece"]]
        out = {"piece": p["piece"]}
        for k in ("tint", "size", "speed", "brightness", "count", "for") + MOVED:
            if p.get(k) is not None:
                out[k] = number(p[k])
        seconds = self.span(p)
        if seconds is not None:
            out["seconds"] = seconds
        cull = piece.get("cullDistance")
        reach = max(cull) if isinstance(cull, list) else 0
        if reach > 120:
            out["radius"] = reach
        if p["piece"].startswith(looks.LOW):
            out["low"] = True
        for k, v in more.items():
            out.setdefault(k, v)
        return out


# ------------------------------------------------------------------------------------------------------------- one spell ----

def walk(effects):
    for e in effects or []:
        yield e
        yield from walk(e.get("then"))
        yield from walk((e.get("area") or {}).get("effects"))


def effect_lists(node):
    """Every list of effects a spell or a status block has."""
    for key in WEAR_FIELDS + ("onApply", "onTick"):
        if isinstance(node.get(key), list):
            yield node[key]
    for key, inner in (("delivery", WEAR_FIELDS), ("eternal", WEAR_FIELDS), ("onHitDealt", ("effects",)), ("absorbs", ("onAbsorb",))):
        if isinstance(node.get(key), dict):
            for k in inner:
                if isinstance(node[key].get(k), list):
                    yield node[key][k]


def statuses_of(spell, statuses):
    """The mod's statuses the spell's blocks give, through each other too."""
    out, todo = [], [spell]
    while todo:
        for effect in (e for one in effect_lists(todo.pop(0)) for e in walk(one)):
            a = effect.get("applies")
            a = a.get("status") if isinstance(a, dict) else a
            if isinstance(a, str) and a in statuses and a not in out:
                out.append(a)
                todo.append(statuses[a])
    return out


def struck(effects):
    """The lists of effects a self spell's areas put on foes."""
    for e in walk(effects):
        area = e.get("area")
        if isinstance(area, dict) and area.get("affects") == "enemies" and area.get("effects"):
            yield area["effects"]


def today_looks(spell, statuses, mine):
    """Every look today's blocks show: (the node that has it, the recipe moments that would say it, where)."""
    d = spell.get("delivery") or {}
    kind = d.get("type", "self")

    def on(e, moments, foe):
        """The moments that say an effect's look: a hit; at the aim or on a strike, a landing; on oneself, the sign that the cast took."""
        if e.get("at") == "aim" or str(e.get("run", "")).endswith(("LightningStrike", "LightningFork")):
            return ("hit", "land", "place")
        if kind == "self" and moments == ("hit",) and not foe:
            return ("hit", "place", "wear")
        return moments

    def effects(listed, moments, where, foe=False):
        for e in listed or []:
            if "vfx" in e:
                yield e, on(e, moments, foe), where
            area = e.get("area")
            if isinstance(area, dict):
                if "vfx" in area:
                    yield area, moments, where
                yield from effects(area.get("effects"), moments, where, foe or area.get("affects") == "enemies")
            yield from effects(e.get("then"), moments, where, foe)

    if "vfx" in (spell.get("cast") or {}):
        yield spell["cast"], ("cast",), "cast"
    if "vfx" in d:
        yield d, ("fly", "trace") if kind == "projectile" else ("place",), "delivery"    # a ray's line says where it flew
    for holder, label in ((spell, ""), (d, ""), (spell.get("eternal") or {}, "eternal ")):
        for key, moments in (("onCast", ("place",)), ("effects", ("hit",)), ("onStart", ("hit",)), ("onHit", ("hit",)), ("onImpact", ("land",))):
            yield from effects(holder.get(key), moments, label + key)
    for status in mine:
        block = statuses[status]
        if "vfx" in block:
            yield block, ("wear",), f"status {status}"
        for key in ("onApply", "onTick"):
            yield from effects(block.get(key), ("hit",), f"status {status} {key}")
        yield from effects((block.get("onHitDealt") or {}).get("effects"), ("hit",), f"status {status} onHitDealt")
        yield from effects((block.get("absorbs") or {}).get("onAbsorb"), ("hit",), f"status {status} onAbsorb")


def strip(effects, stays, gone):
    """Takes every look out of a list of effects. An effect that was nothing but a look goes with it."""
    out = []
    for e in effects:
        had = "vfx" in e and not stays(e)
        if had:
            gone.append(name_of(e.pop("vfx")))
        if isinstance(e.get("area"), dict):
            undress(e["area"], stays, gone)
        if "then" in e:
            e["then"] = strip(e["then"], stays, gone)
            if not e["then"]:
                del e["then"]
        if not (had and set(e) <= LOOK_ONLY and not e.get("onFail")):
            out.append(e)
    return out


def undress(node, stays, gone):
    """Takes today's looks out of a spell block, a status block or an area. What happens when a status ends is no moment of a recipe."""
    if "vfx" in node and not stays(node):
        gone.append(name_of(node.pop("vfx")))
        node.pop("vfxAhead", None)
    for key in WEAR_FIELDS + ("onApply", "onTick"):
        if isinstance(node.get(key), list):
            node[key] = strip(node[key], stays, gone)
            if not node[key]:
                del node[key]
    for key in ("cast", "delivery", "style", "eternal", "onHitDealt", "absorbs", "area"):
        if isinstance(node.get(key), dict):
            if key == "absorbs" and isinstance(node[key].get("onAbsorb"), list):
                node[key]["onAbsorb"] = strip(node[key]["onAbsorb"], stays, gone)
            else:
                undress(node[key], stays, gone)


def main_effect(effects):
    acting = [e for e in effects if any(k in e for k in ACTS)]
    return next((e for e in acting if "chance" not in e), acting[0] if acting else effects[0] if effects else None)


def on_hit(r, effects, parts):
    """Puts looks on a list of effects: the first on the effect that acts, the rest (and all, where a kept look sits) beside it."""
    target = main_effect(effects)
    for p in parts:
        low = p["piece"].startswith(looks.LOW)
        ref = r.ref(p, slot="root" if low else "chest", **r.ends(p, 1))
        if target is not None and "vfx" not in target:
            target["vfx"] = ref
        else:
            effects.append({"vfx": ref})


def place_timing(r, p, d):
    """How long a zone's own look lasts, and whether it plays again."""
    seconds, zone, tick = r.span(p), d.get("seconds", 0), d.get("tickEvery", 1)
    if seconds is None:
        return {}
    persistent = p["piece"].startswith(PERSISTENT)
    if "moves" in d:                                    # shown again where the zone is at every hit: each play lasts until the next but one
        return {"seconds": number(max(2 * tick, 2))} if persistent else {}
    if persistent and seconds < zone - 0.5:             # shorter than its zone: again and again on a tick of it, ending about when the zone does
        longest = math.floor(seconds / tick + 1e-6) * tick
        if longest >= max(tick, 0.5):
            plays = math.ceil(zone / longest - 1e-6)
            each = math.ceil(zone / plays / tick - 1e-6) * tick
            return {"loop": True, "seconds": number(round(each - 0.1, 2))}
    slowed = persistent and span(r.pieces[p["piece"]]) < zone       # longer than the zone only by its "speed": it ends with the zone
    if seconds > zone and not slowed:                   # a short zone must not cut its look off
        return {"seconds": number(seconds)}
    return {}


def dress(r, spell, statuses):
    """(the spell block as it should be, {status: block as it should be}, its entry in looks/show.json, what was noted)"""
    spell, statuses = copy.deepcopy(spell), copy.deepcopy(statuses)
    name, gone, kept, looped = r.name, [], [], []
    d = spell.get("delivery") or {}
    kind = d.get("type", "self")
    cast = spell.get("cast") or {}
    like = str(spell.get("like", ""))
    mine = statuses_of(spell, statuses)
    worn_by = statuses_of({k: v for k, v in spell.items() if k != "eternal"}, statuses)   # a look to wear goes on what the plain spell gives
    if name == "resurrection":                          # C# applies it to whoever it revives
        mine.append("resurrection-second-wind")
    if name == "word-of-recall":                        # C# picks the jump when the countdown is over
        mine += ["word-of-recall-jump-ammo", "word-of-recall-jump"]

    keep, rides = (), []
    if "own" in r.spell:
        keep = OWN.get(name)
        if keep is None:
            raise Problem(f"{name}: its recipe has a look of its own; say in OWN which of today's looks that is")

    aim = 0
    if kind == "zone" or cast.get("aim") == "ground":
        aim = d.get("aimRange") or cast.get("aimRange") or next((e.get("aimRange") for e in d.get("effects", []) if e.get("aimRange")), 30)
        if kind == "zone" and d.get("at") != "aim":
            aim = 0
    at_aim = lambda ref: {"at": "aim", "aimRange": aim, "onFail": [], "vfx": ref}   # noqa: E731

    # ---- today's looks out ----
    strikes = [e for e in walk(d.get("effects")) if str(e.get("run", "")).endswith("LightningStrike")]
    extra = [e for key in ("onHit", "effects") for e in (spell.get("eternal") or {}).get(key, []) if "vfx" in e and "damage" in e]
    staying = set()
    for node, moments, where in today_looks(spell, statuses, mine):
        if name_of(node["vfx"]) in keep:
            continue
        if not r.moments & set(moments) or "chance" in node:    # the recipe says nothing about it: it stays
            staying.add(id(node))
            kept.append((moments[0], where, name_of(node["vfx"])))
    stays = lambda node: id(node) in staying or name_of(node["vfx"]) in keep   # noqa: E731
    undress(spell, stays, gone)
    for status in mine:
        undress(statuses[status], stays, gone)

    add_cast = lambda effect: spell.setdefault("onCast", []).append(effect)   # noqa: E731

    # ---- the cast: a held stream's block refuses one ----
    if kind != "copy" and "_Channel_" not in like:
        for p in r.take("cast", lambda p: r.span(p) is not None, many=False):
            spell.setdefault("cast", {})["vfx"] = r.ref(p)

    # ---- what flies ----
    if kind == "projectile":
        for p in r.take("fly", many=False):
            d["vfx"] = r.ref(p)
    elif kind == "summon":              # what is called stands there with this look, for as long as it lives: Kiln's copy of its template has it
        for p in r.take("fly", many=False):
            d.setdefault("style", {})["vfx"] = r.ref(p)

    # ---- the place ----
    if kind == "zone":
        moving = "moves" in d
        if moving:          # what the zone carries with it, its "fly": the show holds it and moves it, as high as the recipe says
            rides = [p for p in r.left["fly"] if set(p) & set(MOVED) <= {"up"}][:1]
            r.left["fly"] = [p for p in r.left["fly"] if not any(p is q for q in rides)]
        # Kiln plays a moving zone's block look anew, a second long, at every hit: a looping one would pulse, so the show holds and moves it
        # where something rides, the zone's own pieces are the burst where it appears: cast at the aimed spot, never at every hit
        for p in r.take("place", lambda p: not moving or r.span(p) is not None, many=not moving or bool(rides) or "vfx" in d):
            if "vfx" not in d and not rides:
                timing = place_timing(r, p, d)
                if timing.get("loop"):
                    looped.append((p["piece"], r.span(p), d.get("seconds", 0), timing["seconds"]))
                d["vfx"] = r.ref(p, **timing)
                if d.get("shape") == "line" and p["piece"] == "volume-flame":       # a wall 5.2 m wide at size 1: copies that far apart
                    d["vfxSpacing"] = number(round(5 * p.get("size", 1), 2))
            else:
                ref = r.ref(p, **r.ends(p, d.get("seconds", 1)))
                add_cast(at_aim(ref) if aim else {"vfx": dict(ref, offset=[0, 0, number(d.get("ahead", 0))])})
    elif kind in ("around", "self", "summon", "copy") and name != "resurrection" and kind != "copy":
        count, ahead = d.get("count", 1), d.get("ahead", 0)
        spots = [number((i - (count - 1) / 2) * 1.5) for i in range(count)] if kind == "summon" else [0]
        for p in r.take("place"):
            ref = r.ref(p, **r.ends(p, 2))
            for i, x in enumerate(spots):
                if kind == "self" and aim:
                    add_cast(at_aim(ref))
                elif i == 0 and "vfx" not in d:
                    d["vfx"] = ref                      # at the caster's feet; a summon's: at the first summoned
                elif kind == "summon":
                    add_cast({"vfx": dict(ref, offset=[x, 0, number(ahead)])})
                else:
                    add_cast({"vfx": ref})
    elif kind == "cone":
        for p in r.take("place", lambda p: not p["piece"].startswith(looks.LOW), many=False):
            d["vfx"] = r.ref(p)

    # ---- a hit ----
    if kind == "self" and r.left["hit"]:                # a self spell strikes foes only through its areas, at once and with each tick of its status
        ticks = [(statuses[s].get("tickEvery", 1), foes) for s in mine for foes in struck(statuses[s].get("onTick"))]
        for p in list(r.left["hit"]):
            lists = [foes for tick, foes in ticks if tick * 1000 == p["every"]] if "every" in p else list(struck(d.get("effects")))
            for foes in lists:
                on_hit(r, foes, [p])
            if lists:
                r.left["hit"] = [q for q in r.left["hit"] if q is not p]
    wave = next((p for p in r.left["place"] + [looks.part(t, r.book, r.spell) for t in r.spell.get("place", [])] if p["piece"] == "wave-light"), None)
    waves = bool(wave and r.left["hit"])                # the friends are reached as the front passes: the show's
    proc = [(s, k, inner) for s in mine for k, inner in (("onHitDealt", "effects"), ("absorbs", "onAbsorb"))
            if isinstance(statuses[s].get(k), dict) and inner in statuses[s][k]] if kind == "self" else []
    if r.left["hit"] and not waves and name != "resurrection" and name not in CODE_STRIKES and kind != "copy":
        loops = r.take("hit", lambda p: r.span(p) is None and "for" not in p)    # stays as long as something says so
        element = [e for e in walk(d.get("effects")) if e.get("run") in TINT_BY_RUN]
        fits = lambda p: kind == "self" or not p["piece"].startswith(looks.LOW)      # noqa: E731
        if proc:                                        # the hit is the blow struck while the status is on
            got = r.take("hit")
            for s, k, inner in proc:
                on_hit(r, statuses[s][k][inner], got)
        elif element:
            for p in r.take("hit", fits, many=False):
                for e in element:
                    e["vfx"] = r.ref(dict(p, tint=r.book["tints"][TINT_BY_RUN[e["run"]]]), slot="chest")
        else:
            got = r.take("hit", fits)
            if got:
                key = "onHit" if kind == "projectile" else "effects"
                on_hit(r, d.setdefault(key, []), got)
        for p in loops:                                 # a mark that stays: on the status the hit gives
            if not worn_by:
                raise Problem(f"{name}: {p['piece']} loops and the hit gives no status to hold it")
            statuses[worn_by[0]]["vfx"] = r.ref(p, slot="head", offset=[0, 0.16, 0])

    if name in BLOW_RUNS and r.left["hit"]:
        run, holders = BLOW_RUNS[name]
        for s in holders:
            if s in statuses:
                statuses[s]["onHitDealt"]["effects"].append({"run": run})
                mine += [s] if s not in mine else []

    # ---- a landing ----
    if r.left["land"] and kind != "copy":
        low = lambda p: not p["piece"].startswith(looks.LOW)                          # noqa: E731
        if kind == "projectile":
            listed = d.get("onImpact", [])
            area = next((e["area"] for e in listed if isinstance(e.get("area"), dict)), None)
            for p in r.take("land", low):
                if area is not None and "vfx" not in area:
                    area["vfx"] = r.ref(p, **r.ends(p, 1))
                else:
                    d.setdefault("onImpact", []).append({"vfx": r.ref(p, **r.ends(p, 1))})
        elif kind == "zone" and strikes:                # it lands where the strike does
            for p in r.take("land", low, many=False):
                for e in strikes + extra:       # and the Eternal's extra strike, which had the look of its own too
                    e["vfx"] = r.ref(p, **r.ends(p, 1))
        elif kind == "zone" or (kind == "self" and aim and name != "meteor-swarm"):
            for p in r.take("land"):
                ref = r.ref(p, **r.ends(p, d.get("seconds", 2)))
                digs = next((e for e in d.get("effects", []) if e.get("at") == "aim" and "vfx" not in e), None) if kind == "self" else None
                if digs is not None:
                    digs["vfx"] = ref
                elif kind == "self":
                    d.setdefault("effects", []).append(at_aim(ref))
                else:
                    add_cast(at_aim(ref))

    # ---- what somebody wears ----
    show_wear, worn = [], {}
    if r.left["wear"]:
        wearers = WEAR.get(name, [] if kind == "copy" else worn_by[:1])
        coded = [s for s in wearers if s in CODE_WORN]
        if coded:
            for status in coded:
                worn[status] = [r.shown(p) for p in r.left["wear"]]
            r.left["wear"] = []
        elif wearers:                               # a status' look lasts as long as it and comes back with it: a line that ends is the show's
            status = wearers[0]
            for p in r.take("wear", lambda p: "for" not in p, many=False):
                statuses[status]["vfx"] = r.ref(p, offset=[0, WEAR_HEIGHT, 0])
        if r.left["wear"]:                              # the show holds these: a looping one as long as the status, or till the next hit
            lasts = statuses[wearers[0]].get("duration", statuses[wearers[0]].get("seconds")) if wearers else None
            lasts = lasts or d.get("tickEvery", 1) + 0.5
            show_wear = [r.shown(p, **({"for": int(lasts * 1000)} if r.span(p) is None else {})) for p in r.left["wear"]]
            r.left["wear"] = []

    for status in ENDS.keys() & set(mine):
        where, (first, *more) = copy.deepcopy(ENDS[status])
        statuses[status][where][0]["vfx"] = first
        statuses[status][where] += [{"vfx": v} for v in more]

    # ---- the show's entry ----
    show = {"class": r.spell["class"], "tint": r.book["tints"].get(r.spell.get("tint"), r.spell.get("tint")), "delivery": kind}
    if "kick" in r.book["classes"][r.spell["class"]]:
        show["kick"] = "land" if "land" in r.moments and (kind != "self" or name == "meteor-swarm") else "cast"
    if "blow" in r.spell:
        show["blow"] = r.spell["blow"]
    if keep:
        show["keep"] = list(keep)

    if kind == "self" and not proc and name not in ("meteor-swarm", "resurrection"):
        r.left["place"] += r.left["hit"] + r.left["land"]   # nothing reports a hit on oneself: what no block took comes with the cast
        r.left["hit"], r.left["land"] = [], []
    if kind == "zone":
        show["seconds"] = d.get("seconds", 0)
        if r.left["hit"]:
            show["tick"] = d.get("tickEvery", 1)
    elif kind != "copy" and any("every" in p for p in r.left["place"]):     # nothing in its block ends it: it repeats for as long as its film shows
        show["seconds"] = looks.films().get(name, {}).get("lasts")
        if not show["seconds"]:
            raise Problem(f"{name}: a line of \"place\" has \"every\", and looks/film-*.json doesn't say how long it lasts (\"lasts\")")
    if kind == "summon":
        show["ahead"] = d.get("ahead", 0)
    if aim:
        show["aim"] = aim
    if kind in ("around", "cone"):
        show["radius"] = d.get("radius") or d.get("range", 0)
    if waves:
        show["wave"] = {"size": number(wave.get("size", 1)), "speed": number(wave.get("speed", 1))}
    for moment in ("cast", "place", "trace", "hit", "land", "fly"):
        more = {"moves": {"speed": d["moves"]["speed"], "ahead": d.get("ahead", 0)}} if moment == "place" and "moves" in d else {}
        if r.left[moment] and not (name in CAST_ONLY and moment != "cast"):
            show[moment] = [r.shown(p, **more) for p in r.left[moment]]
    if rides:       # without "seconds": the show holds it for as long as the zone is there
        held = [r.shown(p, moves={"speed": d["moves"]["speed"], "ahead": d.get("ahead", 0)}) for p in rides]
        show["place"] = [{k: v for k, v in h.items() if k != "seconds"} for h in held] + show.get("place", [])
    if show_wear:
        show["wear"] = show_wear
    if worn:
        show["worn"] = worn
    return spell, {s: statuses[s] for s in mine}, show, {"gone": sorted(set(gone)), "kept": kept, "looped": looped}


# ------------------------------------------------------------------------------------------------------------- the files ----

def jsonc(path):
    return translations.plain(translations.parse(path.read_text(encoding="utf-8")))


class Tree:
    """The mod's blocks, and today's text of the dressed ones."""

    def __init__(self, root):
        self.root = root
        self.texts, self.where = {}, {}
        for path in sorted((root / "blocks").glob("*.json")):
            if path.name.startswith("kit"):
                continue
            text = path.read_text(encoding="utf-8")
            self.texts[path] = text
            top = translations.parse(text)
            for section in ("spells", "statuses"):
                found = top.member(section)
                for name, _, node in found[2].members if found else []:
                    self.where[section, name] = (path, node.start, node.end)
        items = jsonc(root / "content/core.json")["items"]["add"]
        self.copies = {i["name"].split(".", 1)[1]: i["guid"] for i in items}
        self.store = {}
        store = root / "looks/today.json"
        if store.exists():
            text = store.read_text(encoding="utf-8")
            top = translations.parse(text)
            for section in ("spells", "statuses"):
                found = top.member(section)
                for name, _, node in found[2].members if found else []:
                    self.store[section, name] = text[node.start:node.end]

    def current(self, key):
        path, start, end = self.where[key]
        return self.texts[path][start:end]

    def today(self, key):
        return self.store.get(key, self.current(key))


def stored(store):
    """looks/today.json: each block's text as it was, byte for byte."""
    if not store:
        return ""
    out = ["// Written by tools/looks-blocks.py: the blocks of the spells that wear their recipe's look, as they were before. Switching a spell",
           "// off in on.json puts its blocks back from here, byte for byte. Do not edit.", "{"]
    for section in ("spells", "statuses"):
        names = [n for s, n in store if s == section]
        body = ",\n".join(f"    {json.dumps(n)}: {store[section, n]}" for n in names)
        out.append(f'  "{section}": {{\n{body}\n  }}' + ("," if section == "spells" else ""))
    return "\n".join(out + ["}"]) + "\n"


def ice_bolts(spells):
    """content/looks.json: Kiln's projectile is a copy of the game's Ice Bolt, and so is its burst. Where the block gives the flight or the end
    no look (the show draws it, or there is none), the copy keeps the Ice Bolt's own; these rules leave it without one."""
    rules = {}
    for name, spell in sorted(spells.items()):
        d = spell.get("delivery") or {}
        if d.get("type") != "projectile":
            continue
        if not any("vfx" in e or "vfx" in (e.get("area") or {}) for e in d.get("onImpact", [])):       # Kiln's own test (Deliveries.cs, OnImpactHasVfx)
            rules[f"more-spells.{name}.impact"] = {"VfxComponentResource.vfx": "none"}
        if "vfx" not in d:
            rules[f"more-spells.{name}.projectile"] = {"VfxComponentResource.vfx": "none"}
    if not rules:
        return ""
    body = ",\n".join(f"    {json.dumps(n)}: {json.dumps(v)}" for n, v in rules.items())
    return ('{\n  "format": 1,\n  "comment": "Written by tools/looks-blocks.py: do not edit. The bolts whose flight or end has no look in their block '
            f'would show the game\'s Ice Bolt there.",\n  "templates": {{\n{body}\n  }}\n}}\n')


def build(root, book, on, resync=False):
    """({path: its text}, what each spell got and lost). Raises Problem."""
    tree, pieces = Tree(root), looks.kit()
    if resync:
        for key, old in list(tree.store.items()):
            now = tree.current(key)
            was, has = translations.plain(translations.parse(old)), translations.plain(translations.parse(now))
            if bare(was) != bare(has):
                # a block with today's looks (another branch's version of the file) is the new text for today, word for word
                if looks_of(has) == looks_of(was):
                    tree.store[key] = now
                    continue
                try:            # today's own text keeps its lines, so that switching off still gives the block as it was written
                    tree.store[key] = rewrite(old, relook(has, was), key[1])
                except Problem:
                    tree.store[key] = rewrite(now, relook(has, was), key[1])
    for key, old in tree.store.items():
        if key not in tree.where:
            raise Problem(f"{key[1]}: looks/today.json holds a block that is gone")
        was, has = translations.plain(translations.parse(old)), translations.plain(translations.parse(tree.current(key)))
        if bare(was) != bare(has):
            raise Problem(f"{key[1]}: something besides its looks differs from today's text in looks/today.json (run --resync to take it)")

    statuses = {n: translations.plain(translations.parse(tree.today(("statuses", n)))) for s, n in list(tree.where) if s == "statuses"}
    want, shows, report, owner, waiting, worn_blocks = {}, {}, {}, {}, {}, {}
    for name in on:
        if name in UNTOUCHED:
            raise Problem(f"{name} is never dressed")
        if name not in book["spells"]:
            raise Problem(f"{name}: no recipe")
        missing = sorted({p["piece"] for ps in looks.parts(name, book).values() for p in ps} - set(pieces))
        if missing:
            waiting[name] = missing
            continue
        r = Recipe(name, book, pieces)
        key = ("spells", name)
        if key in tree.where:
            spell = translations.plain(translations.parse(tree.today(key)))
        elif name in tree.copies:       # a copy of a game spell: no block to write into, the show plays it
            spell = {"delivery": {"type": "copy"}}
        else:
            raise Problem(f"{name}: no spell block and no copied spell of that name")
        new, changed, show, noted = dress(r, spell, statuses)
        if key in tree.where:
            if new != spell:
                want[key] = new
        else:
            show["guid"] = [g for g in (tree.copies.get(name), tree.copies.get(name + "-eternal")) if g]
        for status, block in changed.items():
            if block != statuses[status]:
                if status in owner:
                    raise Problem(f"{status}: both {owner[status]} and {name} dress it")
                owner[status] = name
                want["statuses", status] = block
        shows[name] = show
        worn_blocks[name] = new
        report[name] = noted

    edits_of, store = {}, {}
    for key, (path, start, end) in tree.where.items():
        if key in want:
            store[key] = tree.today(key)
            text = rewrite(store[key], want[key], key[1])
        elif key in tree.store:
            text = tree.store[key]
        else:
            continue
        if text != tree.current(key):
            edits_of.setdefault(path, []).append((start, end, text))
    texts = {path: apply(tree.texts[path], spans) for path, spans in edits_of.items()}

    classes = {k: {f: v for f, v in c.items() if f != "about"} for k, c in book["classes"].items() if "kick" in c}
    body = ",\n".join(f"    {json.dumps(n)}: {json.dumps(s, separators=(', ', ': '))}" for n, s in shows.items())
    show = ('{\n  "about": "Written by tools/looks-blocks.py from recipes.json for the spells in on.json. Do not edit.",\n'
            f'  "classes": {json.dumps(classes)},\n  "spells": {{\n{body}\n  }}\n}}\n')
    for path, text in ((root / "looks/show.json", show), (root / "looks/today.json", stored(store)), (root / "content/looks.json", ice_bolts(worn_blocks))):
        if text != (path.read_text(encoding="utf-8") if path.exists() else ""):
            texts[path] = text
    return texts, report, waiting


def keeps(report, waiting):
    """What the designers may want to fill: V/lanes/data/KEEPS.md."""
    out = ["# What tools/looks-blocks.py did where a recipe says nothing, or says less than a block needs", "",
           "## Keeps today's look", "", "No recipe line for the moment (or an effect that only sometimes happens). Give it a line and it goes.", "",
           "| Spell | Moment | Where in the block | Today's look |", "|---|---|---|---|"]
    out += [f"| {n} | {m} | {where} | {look} |" for n, got in report.items() for m, where, look in got["kept"]]
    out += ["", "## Zone pieces played again and again", "",
            "Shorter than their zone and not made as loops, so they may pulse or jump: look at them, or say `every=`.", "",
            "| Spell | Piece | Piece length | Zone length | Played again every |", "|---|---|---|---|---|"]
    out += [f"| {n} | {piece} | {length} s | {zone} s | {every + 0.1:g} s |" for n, got in report.items() for piece, length, zone, every in got["looped"]]
    out += ["", "## Waiting for pieces", "", "These keep today's look entirely until blocks/kit*.json in the checkout has the pieces.", "",
            "| Spell | Missing pieces |", "|---|---|"]
    out += [f"| {n} | {', '.join(missing)} |" for n, missing in waiting.items()]
    return "\n".join(out) + "\n"


def unused(root):
    """Looks of the mod's own that no block, content file or C# line names."""
    defined, text = {}, []
    for path in sorted((root / "blocks").glob("*.json")):
        data = jsonc(path)
        if not path.name.startswith("kit"):
            defined.update({n: path.name for n in data.get("vfx", {})})
        for section, value in data.items():
            if section != "vfx":
                text.append(json.dumps(value))
        text.append(json.dumps([v for v in data.get("vfx", {}).values()]))
    for path in [*root.glob("content/*.json"), *root.glob("src/**/*.cs")]:
        text.append(path.read_text(encoding="utf-8"))
    said = set(re.findall(r'[A-Za-z][A-Za-z0-9_.-]*', "\n".join(text)))
    return {n: f for n, f in defined.items() if n not in said and "more-spells." + n not in said}


def main():
    a = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    a.add_argument("--write", action="store_true")
    a.add_argument("--resync", action="store_true")
    a.add_argument("--list", action="store_true")
    a.add_argument("--keeps", type=Path, metavar="FILE")
    a.add_argument("--root", type=Path, default=ROOT, help="another checkout of the mod (the test's copy)")
    a.add_argument("--recipes", type=Path, help="other recipes, to try them")
    o = a.parse_args()
    root = o.root.resolve()
    try:
        book = json.loads((o.recipes or root / "looks/recipes.json").read_text())
        on = json.loads((root / "looks/on.json").read_text())["spells"]
        texts, report, waiting = build(root, book, on, o.resync)
    except (Problem, ValueError) as e:
        print(f"looks-blocks: {e}")
        return 1
    write = o.write or o.resync
    for path, text in texts.items():
        if write:
            if text:
                path.write_text(text, encoding="utf-8")
            else:
                path.unlink()
        print(f"{'wrote' if write else 'differs from the recipes'}: {path.relative_to(root)}")
    for name, missing in waiting.items():
        print(f"waits for pieces, keeps today's look: {name} ({', '.join(missing)})")
    if o.keeps:
        o.keeps.write_text(keeps(report, waiting), encoding="utf-8")
    if o.list:
        for name, got in report.items():
            print(f"{name}: today's looks gone: {', '.join(got['gone']) or '-'}; kept: {', '.join(f'{m} {look}' for m, _, look in got['kept']) or '-'}")
        print("looks of the mod's own that nothing names:", ", ".join(f"{n} ({f})" for n, f in sorted(unused(root).items())) or "-")
    print(f"looks-blocks: {len(on)} spells on, {len(waiting)} of them waiting for pieces")
    return 1 if texts and not write else 0


if __name__ == "__main__":
    sys.exit(main())
