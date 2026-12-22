# SPDX-License-Identifier: MIT
"""How tools/looks.py films fire, water and wind spells that no other stage can: a ball that rolls after a foe, stones that fall one after another,
and a breath that is held. The entries are in looks/film-fire.json. The caster stands at 0 and looks along +z; seconds and metres."""
import math


def nth(parts, i):
    """A recipe line with "nth" belongs to that blow only (the first is 1); after the highest one named the blows start again from the first."""
    most = max((int(p.get("nth", 0)) for p in parts), default=0)
    return [p for p in parts if not p.get("nth") or p["nth"] == i % most + 1]


def roll(s):
    """A ball that appears at the aim point and rolls: "track" = [seconds after the release, x, z] ... It lives "lasts" seconds and stands "up" metres high.
    "place" is where it appears, "fly" is shown again at every step ("tick" seconds) where it is then, "land" is left on the ground under it (use "every"), "hit" on "foes" = [x, z, seconds it is touched]."""
    d, up = s.d, s.d.get("up", .8)
    track = d["track"]

    def where(t):
        for (a, x, z), (b, u, w) in zip(track, track[1:]):
            if t <= b:
                f = max(t - a, 0) / (b - a)
                return x + (u - x) * f, z + (w - z) * f
        return track[-1][1:]

    x, z = where(0)
    s.moment("place", s.go, (x, .03, z))
    # the game puts a moving zone a step on at each hit and shows its effect again there, for as long as a hit takes
    tick = d.get("tick", .25)
    for p in s.parts.get("fly", []):
        if d.get("carried"):          # one showing that goes along with the zone
            y, steps = up + p.get("up", 0), [round(i * .05, 3) for i in range(int(d["lasts"] / .05) + 1)]
            s.plays.append(s.play(p, s.go, [x, y, z], stop=s.go + d["lasts"], path=[[round(s.go + t, 3), where(t)[0], y, where(t)[1]] for t in steps]))
            continue
        for i in range(int(d["lasts"] / tick)):
            x, z = where(i * tick)
            s.plays.append(s.play(p, s.go + i * tick, [x, up + p.get("up", 0), z], stop=s.go + (i + 1) * tick))
    for p in s.parts.get("land", []):
        for later in s.beats(p, d["lasts"]):
            x, z = where(later + p.get("at", 0) / 1000)
            s.plays.append(s.play(p, s.go + later, [x, .03, z]))
    for x, z, t in d["foes"]:
        s.moment("hit", s.go + t, (x, 0, z))
        for p in s.parts.get("wear", []):
            s.plays.append(s.play(p, s.go + t, [x, 1.0, z], stop=s.go + t + d.get("worn", 3.0)))
    s.kicks.append((s.go, s.reach))
    return dict(foes=[[x, z, 180] for x, z, _ in d["foes"]], views=dict(side=dict(eye=[13, 2.6, s.reach - 5], target=[0, 1.0, s.reach])))


def volley(s):
    """Stones from the sky, "stones" = [seconds after the release it lands, x, z from the aim point], each falling "fall" seconds from "sky" = [x, height, z]
    off its spot. "fly" is the stone, "land" its impact; "nth" in a line picks single stones."""
    d, (sx, sy, sz) = s.d, s.d["sky"]
    s.moment("place", s.go, (0, .03, s.reach))
    for i, (land, x, z) in enumerate(d["stones"]):
        there, z = s.go + land, s.reach + z
        path = []
        for k in range(16):
            t = k / 15
            f = t * t * .4 + t * .6
            path.append([round(there - d["fall"] * (1 - t), 4), x + sx * (1 - f), .3 + sy * (1 - f), z + sz * (1 - f)])
        # today's meteor carries its trail along its own up
        yaw, pitch = (math.degrees(math.atan2(sx, sz)), math.degrees(math.atan2(sy, math.hypot(sx, sz))) - 90) if s.today else (0, 0)
        for p in nth(s.parts.get("fly", []), i):
            s.plays.append(s.play(p | dict(pitch=pitch + p.get("pitch", 0)), path[0][0], path[0][1:], yaw, path=path, stop=there))
        for p in nth(s.parts.get("land", []), i):
            s.plays.append(s.play(p, there, [x, .03, z]))
        s.kicks.append((there, math.hypot(x, z)))
    foes = [[x, s.reach + z, 180] for x, z in d.get("foes", [[0, .4], [-3.2, 1.5], [3.4, -1.2]])]
    return dict(foes=foes, views=dict(caster=dict(target=[.1, d.get("look", 3.5), s.reach]), side=dict(eye=[d.get("away", 19), 3, s.reach - 7], target=[0, d.get("height", 5), s.reach])))


def breath(s):
    """A cone that is held for "hold" seconds: "place" and "trace" come from the hand towards the foes and are played again with "every"."""
    d, hand, hold = s.d, s.hand, s.d["hold"]
    foes = d.get("foes", [[-1.2, 6], [1.5, 8.5], [0, s.reach]])
    pitch = -math.degrees(math.atan2(hand[1] - 1.0, s.reach))
    for p in s.parts.get("place", []) + s.parts.get("trace", []):
        for later in s.beats(p, hold):
            s.plays.append(s.play(p | dict(pitch=p.get("pitch", 0) + pitch), s.go + later, list(hand)))
    for x, z in foes:
        there = z / d.get("speed", 24)
        for p in s.parts.get("hit", []):
            for later in s.beats(p, hold - there):
                s.plays.append(s.play(p, s.go + there + later, [x, .03 if p["piece"].startswith(s.low) else 1.05, z]))
        for p in s.parts.get("wear", []):
            s.plays.append(s.play(p, s.go + there, [x, 1.0, z], stop=s.go + hold + d.get("worn", 1.5)))
    for p in s.parts.get("land", []):
        for later in s.beats(p, hold):
            s.plays.append(s.play(p, s.go + later, [0, .03, s.reach * .7]))
    s.kicks.append((s.go, 2.0))
    return dict(foes=[[x, z, 180] for x, z in foes])


STAGES = dict(roll=roll, volley=volley, breath=breath)
