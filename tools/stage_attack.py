# SPDX-License-Identifier: MIT
"""How tools/looks.py films attack spells that are no plain projectile, cone or strike: lines, held beams, a burst at the aim point, melee.
The entries are in looks/film-attack.json. The caster stands at 0 and looks along +z; seconds and metres."""
import math

BODY = 1.05          # the middle of somebody, over the feet


def aim(a, b):
    """Yaw, pitch and length of the line from a to b."""
    x, y, z = (q - p for p, q in zip(a, b))
    flat = math.hypot(x, z)
    return math.degrees(math.atan2(x, z)), math.degrees(math.atan2(y, flat)), math.hypot(flat, y)


def lay(s, p, at, a, b, **more):
    """One piece of a trace along the line from a to b. Today's traces are short pieces, 2 m each, that stand along their own up."""
    yaw, pitch, length = aim(a, b)
    if s.today:
        n = max(math.ceil(length / 2), 1)
        for i in range(n):
            f = (i + .5) / n
            s.plays.append(s.play(p | dict(pitch=pitch - 90), at, [u + (v - u) * f for u, v in zip(a, b)], yaw, **more))
        return
    s.plays.append(s.play(p | dict(pitch=pitch + p.get("pitch", 0)), at, list(a), yaw, line=length, **more))


def line(s):
    """A line that is there at once. "foes": x and z of everybody on it. "speed": something flies first and the line is drawn when it stops, or with
    "instant" at the release already. "through": it goes on behind the last foe, to the reach. "hold": seconds a beam is held; pieces with "every" are
    played again and again for as long."""
    d, hand, hold = s.d, s.hand, s.d.get("hold", 0)
    foes = [[x, z, 0] for x, z in d.get("foes", [[0, s.reach]])]
    end = (0, .1, s.reach) if d.get("through") else (0, 1.15, s.reach - .25)
    go = s.go
    if d.get("speed"):
        there = go + s.reach / d["speed"]
        for p in s.parts.get("fly", []):
            s.plays.append(s.play(p, go, list(hand), path=[[go, *hand], [there, *end]], stop=there))
        go = go if d.get("instant") else there
    for p in s.parts.get("trace", []):
        for later in s.beats(p, hold):
            lay(s, p, go + later, hand, end, **(dict(stop=go + hold) if hold and "every" not in p else {}))      # a piece that loops is held as long
    for x, z, _ in foes:
        reached = go + (z / d["speed"] if d.get("instant") else 0)
        for p in s.parts.get("hit", []):
            for later in s.beats(p, hold):
                s.plays.append(s.play(p, reached + later, [x, .03 if p["piece"].startswith(s.low) else BODY, z]))
        for p in s.parts.get("wear", []):
            s.plays.append(s.play(p, reached, [x, 1.0, z], stop=reached + hold + d.get("worn", 2.0)))
    for p in s.parts.get("land", []):
        low = p["piece"].startswith(s.low)
        # a line that goes through marks the ground under everybody it strikes
        for x, z in [(x, z) for x, z, _ in foes] if low and d.get("through") else [(end[0], end[2])]:
            for later in s.beats(p, hold):
                s.plays.append(s.play(p, go + later, [x, .03 if low else end[1], z]))
    s.kicks.append((go, 2.0))
    return dict(foes=foes)


def burst(s):
    """Something at the aim point: "place" there, "hit" on each foe ("foes": x and z from the middle) and "land" at the middle, both "late" seconds later.
    A reach of 0 is a spell around the caster, who then is the one that wears something. "views": what is different in a view. The kicks come at the
    recipe's "blow", milliseconds after the release, one or a list."""
    d, blows = s.d, s.spell.get("blow", 0)
    for p in s.parts.get("wear", []) if not s.reach else []:
        for later in s.beats(p, d.get("lasts", 2)):
            s.plays.append(s.play(p, s.go + later, [0, 1.0, 0], stop=s.go + d.get("lasts", 2)))
    foes = [[x, s.reach + z, 0] for x, z in d.get("foes", [[0, 0], [-1.8, 1.1], [2.1, -.6]])]
    s.moment("place", s.go, (0, .03, s.reach))
    s.moment("land", s.go + d.get("late", 0), (0, .03, s.reach))
    for p in s.parts.get("trace", []):
        lay(s, p, s.go, s.hand, (0, .3, s.reach))
    for x, z, _ in foes:
        s.moment("hit", s.go + d.get("late", 0), (x, 0, z))
        for p in s.parts.get("wear", []) if s.reach else []:
            s.plays.append(s.play(p, s.go + d.get("late", 0), [x, 1.0, z], stop=s.go + d.get("late", 0) + d.get("worn", 2.0)))
    for blow in blows if isinstance(blows, list) else [blows]:
        s.kicks.append((s.go + d.get("late", 0) + blow / 1000, s.reach))
    return dict(foes=foes, views=d.get("views", {}))


def swing(at, t):
    """Where the hand with the weapon is: at its side, and round in front of the body in the quarter second before each blow."""
    rest = (.42, 1.0, .25)
    for blow in at:
        f = (t - blow + .26) / .42
        if 0 <= f <= 1:
            a = math.radians(75 - 150 * f)
            out = math.sin(math.pi * f)
            x, y, z = .85 * math.sin(a), 1.2 + .25 * math.cos(math.pi * f), .35 + .75 * math.cos(a)
            return tuple(r + (q - r) * min(out * 1.6, 1) for r, q in zip(rest, (x, y, z)))
    return rest


def melee(s):
    """A charge for the weapon, then blows at "blows" (seconds) on a foe at "reach". "wear" stays in the hand that strikes."""
    d = s.d
    foe = [0, s.reach, 0]
    end = d["seconds"] - .4
    path = [[round(s.go + i / 60, 4), *swing(d["blows"], s.go + i / 60)] for i in range(int((end - s.go) * 60) + 1)]
    for p in s.parts.get("place", []):
        s.plays.append(s.play(p, s.go, [.42, 1.0, .25]))
    for p in s.parts.get("wear", []):
        s.plays.append(s.play(p, s.go, path[0][1:], path=path, stop=end))
    for blow in d["blows"]:
        for p in s.parts.get("hit", []):
            s.plays.append(s.play(p, blow, [0, .03 if p["piece"].startswith(s.low) else BODY, s.reach - .15]))
        s.kicks.append((blow, 2.0))
    side = dict(eye=[4.6, 1.9, -.6], target=[0, 1.15, s.reach * .6])
    return dict(foes=[foe], views=dict(caster=dict(eye=[1.35, 2.15, -2.9], target=[.0, 1.2, s.reach]), side=side))


STAGES = dict(line=line, burst=burst, melee=melee)
