# SPDX-License-Identifier: MIT
"""How tools/looks.py films spells that break out all round the caster at once. The entries are in looks/film-force.json.
The caster stands at 0 and looks along +z; seconds and metres."""
import math


def around(s):
    """"place" at the caster's feet; everybody in "foes" (x, z) is struck: all at once, or with "front" (metres a second) when it passes them. The blow
    (kick, breath of colour) comes with the recipe's "blow". "away": how far off the side view stands."""
    d = s.d
    s.moment("place", s.go, (0, .03, 0))
    s.moment("land", s.go, (0, .03, 0))
    blow = 0 if s.today else s.spell.get("blow", 0) / 1000
    for x, z in d["foes"]:
        late = blow + (math.hypot(x, z) / d["front"] if d.get("front") and not s.today else 0)
        s.moment("hit", s.go + late, (x, 0, z))
        for p in s.parts.get("wear", []):
            s.plays.append(s.play(p, s.go + late, [x, 1.0, z], stop=s.go + late + d.get("worn", 2.0)))
    s.kicks.append((s.go + blow, 0))
    away = d.get("away", 13.0)
    return dict(foes=[[x, z, 180] for x, z in d["foes"]], views=dict(caster=dict(target=[.1, 1.3, s.reach]), side=dict(eye=[away, d.get("eye", 2.6), -2.5], target=[0, d.get("height", 1.3), 0])))


STAGES = dict(around=around)
