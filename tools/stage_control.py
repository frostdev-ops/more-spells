# SPDX-License-Identifier: MIT
"""How tools/looks.py films the spells of plants, poison, shroud and control that no other stage fits: something called to a place, a cloud that
rolls forward, a beam that drinks. The entries are in looks/film-control.json. The caster stands at 0 and looks along +z; seconds and metres."""
import math

CHEST = 1.15


def side(z, away, height, eye=2.6):
    """The view of somebody who stands to the right of z."""
    return dict(eye=[away, eye, z - 2.5], target=[0, height, z])


def summon(s):
    """Something is called to "at" (x, z, one or more) and stands there; "from" seconds after the release it is seen. "place" is played at each, "wear" for "lasts"."""
    d = s.d
    for i, (x, z) in enumerate(d["at"]):
        s.moment("place", s.go + i * d.get("apart", 0), (x, .03, z))
        for p in s.parts.get("wear", []):
            for later in s.beats(p, d["lasts"]):
                s.plays.append(s.play(p, s.go + i * d.get("apart", 0) + later, [x, 1.0, z], stop=s.go + d["lasts"]))
    s.kicks.append((s.go, d["at"][0][1]))
    return dict(foes=[[x, z, 0] for x, z in d["at"]], views=dict(side=side(d["at"][0][1], d.get("away", 11.0), d.get("height", 1.5))))


def rolling(s):
    """A zone that moves away from the caster: from "ahead" metres, "speed" metres a second, for "lasts". Pieces with "every" are played where it is
    at that moment, the others go with it. "foes" (x, z) stand still and are hit every "tick" seconds while it is over them."""
    d, end = s.d, s.go + s.d["lasts"]
    where = lambda t: d["ahead"] + d["speed"] * max(t - s.go, 0)
    for p in s.parts.get("place", []):
        for later in s.beats(p, d["lasts"]):
            at = s.go + later
            if p.get("every"):
                s.plays.append(s.play(p, at, [0, .03, where(at)]))
            else:
                s.plays.append(s.play(p, at, [0, .03, where(at)], path=[[at, 0, .03 + p.get("up", 0), where(at)], [end, 0, .03 + p.get("up", 0), where(end)]], stop=end))
    for x, z in d["foes"]:
        t, inside = s.go, []
        while t < end:
            if math.hypot(x, z - where(t)) < d["radius"]:
                inside.append(t)
            t += d["tick"]
        for t in inside:
            s.moment("hit", t, (x, 0, z))
        for p in s.parts.get("wear", []) if inside else []:
            s.plays.append(s.play(p, inside[0], [x, 1.0, z], stop=inside[-1] + 1.5))
    s.kicks.append((s.go, d["ahead"]))
    return dict(foes=[[x, z, 170] for x, z in d["foes"]], views=dict(side=side(d["ahead"] + 5, d.get("away", 19.0), 1.4, 3.2)))


def drink(s):
    """A beam that is held for "hold" seconds and pulls: "trace" runs from the foe at "reach" to the caster's hand. "hit" on the foe and "land" at the
    hand every "tick" seconds."""
    d, hand = s.d, s.hand
    foe = (0, CHEST, s.reach - .25)
    x, y, z = (b - a for a, b in zip(foe, hand))
    flat = math.hypot(x, z)
    yaw, pitch, length = math.degrees(math.atan2(x, z)), math.degrees(math.atan2(y, flat)), math.hypot(flat, y)
    end = s.go + d["hold"]
    for p in s.parts.get("trace", []):
        for later in s.beats(p, d["hold"]):
            s.plays.append(s.play(p | dict(pitch=pitch + p.get("pitch", 0)), s.go + later, list(foe), yaw, line=length, stop=end))
    n = 0
    while n * d["tick"] < d["hold"]:
        s.moment("hit", s.go + n * d["tick"], (0, 0, s.reach))
        for p in s.parts.get("land", []):
            s.plays.append(s.play(p, s.go + n * d["tick"], list(hand)))
        n += 1
    for p in s.parts.get("wear", []):
        s.plays.append(s.play(p, s.go, [0, 1.0, s.reach], stop=end))
    s.kicks.append((s.go, 2.0))
    return dict(foes=[[0, s.reach, 180]], views=dict(side=side(s.reach / 2, 11.0, 1.3)))


STAGES = dict(summon=summon, rolling=rolling, drink=drink)
