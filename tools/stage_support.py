# SPDX-License-Identifier: MIT
"""How tools/looks.py films support spells: what somebody wears, one ally, a wave around the caster, a zone that stays. The entries are in
looks/film-support.json. The caster stands at 0 and looks along +z; seconds and metres."""
import math

CHEST, WORN = 1.25, 1.0          # over the feet: where threads end, where what somebody wears is played


def aim(a, b):
    """Yaw, pitch and length of the line from a to b."""
    x, y, z = (q - p for p, q in zip(a, b))
    flat = math.hypot(x, z)
    return math.degrees(math.atan2(x, z)), math.degrees(math.atan2(y, flat)), math.hypot(flat, y)


def side(s, away=15.0, height=1.5, middle=None, eye=2.6):
    """The view of somebody who stands 15 m to the right of the middle of it."""
    z = s.reach / 2 if middle is None else middle
    return dict(eye=[away, eye, z - 2.5], target=[0, height, z])


def threads(s, at, there):
    """The recipe's trace, from the hand to somebody's chest."""
    end = (there[0], CHEST, there[1])
    yaw, pitch, length = aim(s.hand, end)
    for p in s.parts.get("trace", []):
        s.plays.append(s.play(p | dict(pitch=pitch + p.get("pitch", 0)), at, list(s.hand), yaw, line=length))


def wear(s, x, z, at, until):
    """Today's worn looks are cut off when the status ends, the new ones fade."""
    for p in s.parts.get("wear", []):
        for later in s.beats(p, until - at):
            s.plays.append(s.play(p, at + later, [x, WORN, z], stop=until, **({"cut": until} if s.today else {})))


def kick(s, away):
    """What the class gives (kick, breath of colour) comes with the blow: the recipe's "blow", milliseconds after the release."""
    blows = 0 if s.today else s.spell.get("blow", 0)
    for b in blows if isinstance(blows, list) else [blows]:
        s.kicks.append((s.go + b / 1000, away))


def ally(s):
    """One spell, one friend at "friend" (x, z): a trace to them, a hit on them, what they wear for "worn" seconds. "place" is under their feet."""
    x, z = s.d["friend"]
    threads(s, s.go, (x, z))
    s.moment("place", s.go, (x, .03, z))
    s.moment("hit", s.go, (x, 0, z))
    wear(s, x, z, s.go, s.go + s.d.get("worn", 2.0))
    kick(s, z)
    return dict(foes=[[x, z, 180]], views=dict(side=side(s, s.d.get("away", 15.0))))


def friends(s):
    """Everybody around the caster, who counts too: "friends" (x, z). With a wave-light in the recipe each is hit when its front passes them, else
    all at once; what they wear starts at once. Its front at size 1: 10 m * (1 - exp(-1.3 t))."""
    d = s.d
    wave = next(((10 * p.get("size", 1), 13 * p.get("size", 1) * p.get("speed", 1)) for p in s.parts.get("place", []) if p["piece"] == "wave-light"), None)
    s.moment("place", s.go, (0, .03, 0))
    for x, z in [(0, 0)] * d.get("self", True) + [tuple(f) for f in d["friends"]]:
        away = math.hypot(x, z)
        late = -math.log(1 - min(away / wave[0], .95)) * wave[0] / wave[1] if wave else 0
        if away:
            threads(s, s.go, (x, z))
        s.moment("hit", s.go + late, (x, 0, z))
        wear(s, x, z, s.go, s.go + d.get("worn", 2.0))      # the game delays the hit only
    kick(s, 0)
    return dict(foes=[[x, z, 150 + 25 * i] for i, (x, z) in enumerate(d["friends"])], views=dict(side=side(s, d.get("away", 15.0), middle=d.get("middle"))))


def zone(s):
    """A place that stays for "lasts" seconds at the aim point; who stands in it ("inside": x, z from its middle) is hit every "every" seconds."""
    d = s.d
    s.moment("place", s.go, (0, .03, s.reach))
    for p in s.plays:
        if p["at"] >= s.go:
            p.setdefault("stop", s.go + d["lasts"])
    inside = [(x, s.reach + z) for x, z in d["inside"]]
    n = 0
    while n * d["every"] < d["lasts"] - .01:
        for x, z in inside:
            s.moment("hit", s.go + n * d["every"], (x, 0, z))
        n += 1
    for x, z in inside:
        wear(s, x, z, s.go, s.go + d["lasts"])
    kick(s, s.reach)
    return dict(foes=[[x, z, 160 + 40 * i] for i, (x, z) in enumerate(inside)] + [[x, s.reach + z, 200] for x, z in d.get("outside", [])],
                views=dict(side=side(s, d.get("away", 15.0), d.get("height", 1.5), s.reach)))


def self_(s):
    """The caster alone: a place under their feet, a hit on themselves, what they wear for "worn" seconds. "struck": when the hit comes, if not at the release;
    "foe" (x, z): who takes it, if not the caster. "own": what the spell keeps of its own (figures, swords), worn in both films."""
    d, foe = s.d, s.d.get("foe")
    s.moment("place", s.go, (0, .03, 0))
    for at in d.get("struck", [s.go]):
        s.moment("hit", at, (*foe[:1], 0, foe[1]) if foe else (0, 0, 0))
    wear(s, 0, 0, s.go, s.go + d.get("worn", 4.0))
    for p in s.own:
        s.plays.append(s.play(p, s.go, [0, WORN, 0], cut=s.go + d.get("worn", 4.0)))
    kick(s, 0)
    return dict(foes=[[*foe, 180]] if foe else [], views=dict(caster=dict(target=[.1, 1.5, 9]), side=side(s, d.get("away", 15.0), 1.3, 0)))


STAGES = dict(ally=ally, friends=friends, zone=zone, self=self_)
