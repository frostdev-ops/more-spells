# SPDX-License-Identifier: MIT
"""The library of looks (blocks/kit.json, shaders/kit.hlsl) in Kiln's CPU simulator. Run from the mod root, like particle_motion.py:

  python3 -B tests/kit_motion.py <kiln checkout> <kiln-vfxcook> [part/parts]

1/4 to 4/4 share the pieces between four processes; without it, one does them all.
"""
import json
import math
import re
import subprocess
import sys
from pathlib import Path
from tempfile import TemporaryDirectory

kiln, cook = sys.argv[1:3]
part, parts = map(int, (sys.argv[3] if len(sys.argv) > 3 else '1/1').split('/'))
shaders = Path(kiln).resolve() / 'native/services/vfx/shaders'
sys.path.insert(0, str(shaders / 'test'))
from harness import KU, UPDATE, Entry, P, World, emitter_block, sprite_block  # noqa: E402
from spvsim import Sim  # noqa: E402

pieces = json.loads(re.sub(r'^\s*//.*', '', Path('blocks/kit.json').read_text(), flags=re.M))['vfx']
spare = Path('looks/spare')            # pieces no spell uses: not cooked, but their motions are still in the shader
aside = json.loads((spare / 'pieces-spare.json').read_text()) if spare.exists() else {}
aside = {k: v for k, v in aside.items() if v['from'] == 'kit'}
if aside:
    more = json.loads(re.sub(r'^\s*//.*', '', (spare / 'kit-spare.json').read_text(), flags=re.M))['vfx']
    pieces |= {'kit-' + k: more['kit-' + k] for k in aside}
    for p in (p for k in aside for p in more['kit-' + k]['particles'] if (spare / p['texture']).exists()):
        p['texture'] = str(spare / p['texture'])
MOTIONS = 22
ANY, SHEET, TAIL, STROKE, HOLD, LOW, SHED, CROWN = .125, 5, 8, 12, 17, 19, 20, 21
FIRE, VIOLET = (255, 122, 46, 255), (154, 92, 255, 255)

with TemporaryDirectory() as temp:
    out = Path(temp) / 'kit.spv'
    subprocess.run([cook, 'shader', 'link', 'shaders/build/kit.spv', '--out', str(out)], check=True, stdout=subprocess.DEVNULL)
    kit = Sim(out.read_bytes())
emitter = Sim((shaders / 'build/kiln_emitter.spv').read_bytes())


def pair(v):
    return tuple(v) if isinstance(v, list) else (v, v)


def curve(v, n=P['KS_CURVE_SAMPLES']):
    v = v if isinstance(v, list) else [v, v]
    at = [i / (n - 1) * (len(v) - 1) for i in range(n)]
    return [v[int(x)] + (v[min(int(x) + 1, len(v) - 1)] - v[int(x)]) * (x - int(x)) for x in at]


def world(p, dt, burst=0, rate=0., top=64, **more):
    flags = 0 if 'mesh' in p else P['KS_FLAG_FACE_CAMERA'] | (P['KS_FLAG_ALIGN_VELOCITY'] if p.get('align') == 'velocity' else 0)
    roll = tuple(math.radians(x) for x in pair(p.get('roll', 0)))
    return World([
        Entry(emitter, depth=0, child=1, state_size=P['KE_STATE_SIZE'], params=emitter_block(duration=0. if rate else .001, burst=burst, rate=rate)),
        Entry(kit, depth=1, parent=0, max_count=top, state_size=P['KS_STATE_SIZE'],
              params=sprite_block(life=pair(p['lifetime']), speed=(0, 0), size=curve(p['size']), alpha=curve(p.get('alpha', 1)), flags=flags, roll=roll,
                                  stretch=p.get('stretch', 0), accel=(0, -p.get('gravity', 0), 0), drag=p.get('drag', 0), user=p['shader']['constants']))
    ], dt=dt, cap=top, **{'position': (0, 0, 0), **more})


def look(w, turn, tilt):                                # the eye: turned about the upright axis, looking down by tilt
    y, x = (0, math.sin(turn / 2), 0, math.cos(turn / 2)), (math.sin(tilt / 2), 0, 0, math.cos(tilt / 2))
    q = (y[3] * x[0], y[1] * x[3], -y[1] * x[0], y[3] * x[3])
    for k, v in enumerate(q):
        w.buf[UPDATE].put_f32(KU['camera_orientation'] + 4 * k, v)
    return q


def rolled(q, d):
    return 2 * math.atan2(sum(i * j for i, j in zip((q[1], -q[0], q[3], -q[2]), d['rotation'])), sum(i * j for i, j in zip(q, d['rotation'])))


# ---- every layer of every piece, alone
used, layers = set(), 0
for name, piece in pieces.items():
    used.update(int(p['shader']['constants'][0]) for p in piece['particles'])
assert used == set(range(MOTIONS)), set(range(MOTIONS)) ^ used
mine = dict(list(pieces.items())[part - 1::parts])
for name, piece in mine.items():
    assert name.startswith('kit-') and piece.get('light', {'radius': 1})['radius'] <= 64, name
    for i, p in enumerate(piece['particles']):
        where, c = (name, i), p['shader']['constants']
        assert p['shader']['file'] == 'shaders/build/kit.spv' and len(c) == 8, where
        assert Path(p['texture']).exists(), where
        assert p.get('mesh') == 'quad-xz' if int(c[0]) == SHEET else 'mesh' not in p or int(c[0]) == HOLD and c[4] == 0, (where, 'a flat picture')
        with open(p['texture'], 'rb') as picture:       # a PNG's colour type: a picture without alpha shows as a square unless it only adds light
            assert p['blend'] == 'additive' or picture.read(26)[25] in (3, 4, 6), (where, 'has no alpha')
        layers += 1
        bits = round(c[0] % 1 * 32)
        real, cold = bits & 2, bits & 1
        if real:                    # the picture in the colours of fire comes with a grey one for all other tints, the same but for its name
            twin = piece['particles'][i + 1]
            cools, greys = p.get('color'), twin.get('color')     # fire that cools goes through red, its twin through as many greys
            assert (cools is None) == (greys is None) and (cools is None or len(cools) == len(greys) and all(x[1:3] == x[3:5] == x[5:7] for x in greys)), (where, greys)
            assert twin == p | {'texture': p['texture'].replace('.png', '-pale.png'), 'shader': p['shader'] | {'constants': [c[0] - 1 / 32] + c[1:]}} | ({'color': greys} if greys else {}), where
        if bits & 4:                # the flipbook starts anywhere, so what is read off the age has to be flat
            assert not any(isinstance(p.get(k, 1), list) for k in ('size', 'alpha', 'color')) and p['flipbook'].get('fps'), where
        life = pair(p['lifetime'])[1]
        dt, shown = min(life, 3.) / 10, 0
        carried = int(c[0]) in (TAIL, SHED) or int(c[0]) == HOLD and c[2] > .5        # goes out when it stands still
        w, asleep = world(p, dt, burst=4), world(p, dt, burst=4) if real or cold else None
        if real or cold:
            w.set_play(color=FIRE if real else VIOLET)
            asleep.set_play(color=VIOLET if real else FIRE)
        if int(c[0]) == CROWN:      # asks where the eye is, and takes it that it looks down
            look(w, .7, .14)
        for step in range(1, 13):
            if carried:
                w.set_instance(position=(0, 0, 2 * step * dt))
            w.tick(shuffle=False)
            w.check()
            if asleep:
                asleep.tick(shuffle=False)
                assert not asleep.draws(), (where, 'both twins are awake')
            draws = w.draws()
            assert not (step * dt > life + .001 and draws), (where, step, 'outlives its life')
            for d in draws:
                assert all(map(math.isfinite, (*d['position'], *d['scale'], *d['color'], d['alpha']))), where
                assert max(map(abs, d['position'])) < 45 and max(d['scale']) < 26, (where, d['position'], d['scale'])
                shown += d['alpha'] > .01
                if int(c[0]) == LOW:
                    foot = (d['position'][1] - d['scale'][1] / 2) / d['scale'][1]
                    assert -.1 < foot <= 0 and d['position'][0] * c[3] > -.5, (where, 'dust off the ground or the wrong way round', foot, d['position'])
        assert shown, (where, 'is never seen')
print(f'Library: {len(mine)} of {len(pieces)} pieces, {layers} layers, {MOTIONS} motions in use: finite, in bounds, gone in time')

DT = 1 / 60
# ---- seen from the caster's place, the whole burning shape only changes gradually: where the way leads straight away from the eye, no single
# long flame may stand out to one side. The shape is what all flames cover on the screen: how much longer than wide, and which way it hangs
def shape(d, eye, turn, tilt, q):
    """(right, up, how much it shows) of a few points of a sprite on the screen, in shares of the distance"""
    x, y, z = (a - b for a, b in zip(d['position'], eye))
    across, away = x * math.cos(turn) - z * math.sin(turn), x * math.sin(turn) + z * math.cos(turn)
    up, far, roll = y * math.cos(tilt) + away * math.sin(tilt), away * math.cos(tilt) - y * math.sin(tilt), rolled(q, d)
    much = d['alpha'] * d['scale'][0] * d['scale'][1] / far ** 2
    return [((across + b * d['scale'][0] * math.cos(roll) - a * d['scale'][1] * math.sin(roll)) / far,
             (up + b * d['scale'][0] * math.sin(roll) + a * d['scale'][1] * math.cos(roll)) / far, much) for a in (-.36, -.18, 0, .18, .36) for b in (-.25, .25)] if far > .5 else []


def hangs(points, unit):
    """a vector towards the tail, as long as the shape is longer than wide, in heads"""
    all_ = sum(p[2] for p in points)
    x, y = (sum(p[i] * p[2] for p in points) / all_ for i in (0, 1))
    xx, yy, xy = (sum((p[i] - (x, y)[i]) * (p[j] - (x, y)[j]) * p[2] for p in points) / all_ for i, j in ((0, 0), (1, 1), (0, 1)))
    half, root = (xx + yy) / 2, math.hypot((xx - yy) / 2, xy)
    long, a = 2 * (math.sqrt(half + root) - math.sqrt(max(half - root, 0))) / unit, .5 * math.atan2(2 * xy, xx - yy)
    return long * math.cos(a), long * math.sin(a)


SUDDEN = .30                                             # heads; .06 to .61 in one picture is what a tail that jumps measures
eye, turn, tilt, heads = (1.5, 2.3, -3.9), -.078, .0445, {'kit-bolt-flame': .7, 'kit-bolt-shroud': .5}
for name, head in heads.items():
    burning = [p for p in pieces[name]['particles'] if int(p['shader']['constants'][0]) in (SHED, HOLD) and round(p['shader']['constants'][0] % 1 * 32) & 9 == 0 and not p['texture'].endswith('glow.png')]
    assert any(int(p['shader']['constants'][0]) == SHED for p in burning), name
    most, ways = 0., [b for i, b in enumerate((.42, -.65, .67, -.90) * 2) if i % parts == part - 1 and i // 4 == list(heads).index(name)]
    for bow in ways:                                    # the four ways of Fire Darts
        worlds = [world(p, DT, burst=p.get('burst', 0), rate=p.get('rate', 0), top=p['maxCount']) for p in burning]
        q, before = [(look(w, turn, tilt), w.set_play(color=FIRE))[0] for w in worlds][0], None
        for tick in range(28):
            f = tick / 27
            at = (.38 - .28 * f + 4 * bow * f * (1 - f), 1.25 + 2 * f * (1 - f), .45 + 13.25 * f)
            for w in worlds:
                w.set_instance(position=at)
                w.tick(shuffle=False)
            points = [x for w in worlds for d in w.draws() if d['alpha'] > .02 for x in shape(d, eye, turn, tilt, q)]
            assert points, (name, bow, tick, 'nothing burns')
            if tick % 2 == 0:                           # 30 pictures a second
                now = hangs(points, head / math.dist(at, eye))
                if before:                              # a line has no front: the smaller of the two changes counts
                    most = max(most, jump := min(math.dist(now, before), math.dist(now, (-before[0], -before[1]))))
                    if len(sys.argv) > 4: print(name, bow, tick, *(round(x, 2) for x in (*now, jump)))
                before = now
    if ways:
        print(f'{name}: from the caster the shape changes by {most:.2f} heads from picture to picture at most')
        assert most < SUDDEN, (name, most)

# ---- a tail hangs behind the flight whatever the effect's own rotation says, has no gaps, and goes when the flight ends
way = (.60, .24, -.763)
SPEED = 26.
tails = [(n, i, p) for n, x in pieces.items() for i, p in enumerate(x['particles']) if int(p['shader']['constants'][0]) == TAIL and p['shader']['constants'][5] < 1.5][part - 1::parts]
for name, i, p in tails:
    _, long, end, _, _, _, start, rise = p['shader']['constants']
    life = p['lifetime']
    assert not isinstance(life, list), (name, i, 'an even tail needs one lifetime')
    w = world(p, DT, rate=p['rate'], top=p['maxCount'] + 2)
    w.set_play(color=FIRE if round(p['shader']['constants'][0] % 1 * 32) & 2 else VIOLET)
    for tick in range(math.ceil(life / DT) + 12):
        head = [x * SPEED * DT * tick for x in way]
        w.set_instance(position=head)
        w.tick(shuffle=False)
    along = []
    for d in w.draws():
        rel = [a - b for a, b in zip(d['position'], head)]
        back = -sum(a * b for a, b in zip(rel, way))
        off = math.dist(rel, [-x * back for x in way])
        assert -.02 - rise <= back <= long + abs(rise) + .02 and off <= max(start, end) + abs(rise) + .03, (name, i, back, off)
        along.append((back, max(d['scale'][0], d['scale'][1] - p.get('stretch', 0) * .3)))
    along.sort()
    gap = max(b[0] - a[0] for a, b in zip(along, along[1:]))
    assert along[0][0] < .05 + long / life * (1 / p['rate'] + DT) and along[-1][0] > long * .85 and gap < .30, (name, i, along[0], along[-1], gap)
    for tick in range(9):
        w.tick(shuffle=False)
    assert not w.draws(), (name, i, 'hangs in the air after the flight')
print(f'Tails: {len(tails)} layers, straight behind the flight, widest gap under 0.30 m, gone 0.15 s after it ends')

if part > 1:
    sys.exit()

# ---- a stiff body (TAIL with 2) is whole from its second tick on, lies along the way, turns with it bit by bit, and goes when the flight ends
stiff = [(n, i, p) for n, x in pieces.items() for i, p in enumerate(x['particles']) if int(p['shader']['constants'][0]) == TAIL and p['shader']['constants'][5] > 1.5]
for name, i, p in stiff:
    _, long, wide, *_ = p['shader']['constants']
    w, before = world(p, DT, burst=p['burst'], top=p['maxCount']), None
    w.set_play(color=VIOLET)
    for tick in range(40):
        t = tick * DT
        head = [1.2 * math.sin(3 * t), 3.2 * t - 4.9 * t * t, SPEED * t]
        w.set_instance(position=head)
        w.tick(shuffle=False)
        draws = w.draws()
        if tick < 2:
            continue
        back = [math.dist(d['position'], head) for d in draws]
        assert len(draws) == p['burst'] and max(back) < long + wide + .02 and max(back) > .85 * long, (name, i, tick, len(draws), max(back, default=0))
        end = max(draws, key=lambda d: math.dist(d['position'], head))['position']
        points = [(h - e) / math.dist(end, head) for h, e in zip(head, end)]
        flies = [3.6 * math.cos(3 * t), 3.2 - 9.8 * t, SPEED]
        assert sum(a * b for a, b in zip(points, flies)) / math.hypot(*flies) > .985, (name, i, tick, 'does not fly point first', points)
        assert before is None or math.dist(points, before) < .06, (name, i, tick, 'jerks')
        before = points
    for tick in range(9):
        w.tick(shuffle=False)
    assert not w.draws(), (name, i, 'hangs in the air after the flight')
print(f'Stiff bodies: {len(stiff)} layers, point first, whole from the second tick, gone 0.15 s after the flight ends')

# ---- what a flight sheds stays near the way it took. It isn't aligned with it: nothing can tell a hook whether a way leads off or is seen from the side
shed = [(n, i, p) for n, x in pieces.items() for i, p in enumerate(x['particles']) if int(p['shader']['constants'][0]) == SHED]
assert shed
for name, i, p in shed:
    c, seen = p['shader']['constants'], 0
    assert 'align' not in p, (name, i, 'a shed flame that is aligned jumps where the way leads off')
    if round(c[0] % 1 * 32) & 8:
        continue                                        # smoke may drift off
    drift = .45 + .5 * (c[3] + c[5]) * pair(p['lifetime'])[1]     # what tears at it and lifts it may carry it off the way
    w, way = world(p, DT, burst=p.get('burst', 0), rate=p['rate'], top=p['maxCount']), []
    w.set_play(color=FIRE if round(c[0] % 1 * 32) & 2 else VIOLET)
    for tick in range(28):
        f = tick / 28
        way.append((.6 * math.sin(math.pi * f), 1.2 + 1.9 * f * (1 - f), 14 * f))
        w.set_instance(position=way[-1])
        w.tick(shuffle=False)
        for d in w.draws():
            if d['alpha'] > .02:
                seen += 1
                assert min(math.dist(d['position'], x) for x in way) < drift, (name, i, tick, 'far from the way', d['position'])
    assert seen > 60, (name, i, seen)
print(f'Shed flames: {len(shed)} layers, near the way of an arc, none aligned')

# ---- flames behind a round body are behind it from every side, however the eye is tilted, or not to be seen
crown = {'lifetime': 1., 'size': 1., 'align': 'velocity', 'stretch': .1, 'shader': {'constants': [CROWN, .4, .4, .5, .4, 0, 0, 0]}}
for turn in (0., .7, 1.9, 3.6):
    for tilt in (.03, .14, .38, .9):
        w = world(crown, 1 / 60, burst=48)
        look(w, turn, tilt)
        w.tick(shuffle=False)
        w.tick(shuffle=False)
        shown = [d for d in w.draws() if d['alpha'] > .02]
        assert len(shown) > 12 and all(d['position'][0] * math.sin(turn) + d['position'][2] * math.cos(turn) > 0 for d in shown), (turn, tilt, len(shown))
print('Crown: never in front of what it stands behind')

# ---- a sheet lies along the line and is as long; three a third of a turn apart stay so through every strike
line, turns = {'lifetime': 1., 'size': 2., 'mesh': 'quad-xz', 'fps': 7}, []
for i in range(3):
    w, seen = world(line | {'shader': {'constants': [SHEET + ANY, i / 3, 7, .1, 0, .3, 0, 0]}}, 1 / 60, burst=1), []
    w.set_instance(position=(0, 0, 0), scale=(1.4,) * 3)
    for tick in range(40):
        w.tick(shuffle=False)
        (d,), long = w.draws(), 14 * min((tick + 1) / 6, 1)
        assert math.dist(d['position'], (0, .42, long / 2)) < .01 and abs(d['scale'][2] - long) < .01 and abs(d['scale'][0] - 2) < .01, (i, tick, d)
        seen.append(2 * math.atan2(d['rotation'][2], d['rotation'][3]))
    turns.append(seen)
assert all(abs((b - a) % math.tau - math.tau / 3) < .01 for x in (0, 1) for a, b in zip(turns[x], turns[x + 1]))
assert len({round(math.cos(a), 2) for a in turns[0]}) == 5, turns[0]
print('Sheets: along the line from end to end, a third of a turn apart, at a new angle with every strike')

# ---- a line on the ground lies on the screen as the eye sees it, from any side, for a camera that looks down 22 degrees from 8.4 m away
tilt, worst, raw = math.atan2(.375, .927), 0., 0.
line = {'lifetime': 1., 'size': .01, 'align': 'velocity', 'stretch': 1., 'shader': {'constants': [STROKE, 2., 0, 24, 0, 0, 0, 0]}}
for turn in (0., .7, 1.9, 3.6):
    w = world(line, 1 / 60, burst=24)
    q = look(w, turn, tilt)
    w.tick(shuffle=False)

    def camera(v):                                      # right, up, away from the eye
        across, away = v[0] * math.cos(turn) - v[2] * math.sin(turn), v[0] * math.sin(turn) + v[2] * math.cos(turn)
        return across, v[1] * math.cos(tilt) + away * math.sin(tilt), away * math.cos(tilt) - v[1] * math.sin(tilt)

    for d in w.draws():
        at, r = d['position'], math.hypot(d['position'][0], d['position'][2])
        x, up, far = camera(at)
        a, b, c = camera((-at[2] / r, 0, at[0] / r))    # along the ring
        far += 8.4
        true = (a - x / far * c, b - up / far * c)
        roll = rolled(q, d)
        long = (d['scale'][1] - .01) / (2 * math.tau)
        worst = max(worst, math.dist((-math.sin(roll) * long, math.cos(roll) * long), true))
        raw = max(raw, math.dist((a, b), true))
assert worst < .06 < raw, (worst, raw)              # a strand's way is taken over a hundredth of it, so a ring's is a chord
print(f'Lines on the ground: drawn as the eye sees them, off by {worst:.1%} of their length at most (without the correction {raw:.0%})')
