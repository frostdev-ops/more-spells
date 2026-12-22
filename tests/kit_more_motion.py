# SPDX-License-Identifier: MIT
"""The pieces of blocks/kit-more.json (shaders/kit-more.hlsl) in Kiln's CPU simulator. Run from the mod root, like kit_motion.py:

  python3 -B tests/kit_more_motion.py <kiln checkout> <kiln-vfxcook> [part/parts]
"""
import json
import math
import re
import struct
import subprocess
import sys
from pathlib import Path
from tempfile import TemporaryDirectory

kiln, cook = sys.argv[1:3]
part, parts = map(int, (sys.argv[3] if len(sys.argv) > 3 else '1/1').split('/'))
shaders = Path(kiln).resolve() / 'native/services/vfx/shaders'
sys.path.insert(0, str(shaders / 'test'))
from harness import Entry, P, World, emitter_block, sprite_block  # noqa: E402
from spvsim import Sim  # noqa: E402

pieces = json.loads(re.sub(r'^\s*//.*', '', Path('blocks/kit-more.json').read_text(), flags=re.M))['vfx']
spare = Path('looks/spare')            # pieces no spell uses: not cooked, but their motions are still in the shader
aside = json.loads((spare / 'pieces-spare.json').read_text()) if spare.exists() else {}
aside = {k: v for k, v in aside.items() if v['from'] == 'kit-more'}
if aside:
    more = json.loads(re.sub(r'^\s*//.*', '', (spare / 'kit-spare.json').read_text(), flags=re.M))['vfx']
    pieces |= {'kit-' + k: more['kit-' + k] for k in aside}
    for p in (p for k in aside for p in more['kit-' + k]['particles'] if (spare / p['texture']).exists()):
        p['texture'] = str(spare / p['texture'])
MOTIONS = 'LINE RUN GLINT HAIL PLUME VINE THORN LEAF WEB GUY CHAIN HAND FEATHER BERRY PLATE GUARD STRAND VEIL RIM SWORD SPRAY STAND'.split()
KIT, MORE = 'shaders/build/kit.spv', 'shaders/build/kit-more.spv'
sims = {}
with TemporaryDirectory() as temp:
    for f in (KIT, MORE):
        out = Path(temp) / Path(f).name
        subprocess.run([cook, 'shader', 'link', f, '--out', str(out)], check=True, stdout=subprocess.DEVNULL)
        sims[f] = Sim(out.read_bytes())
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
        Entry(sims[p['shader']['file']], depth=1, parent=0, max_count=top, state_size=P['KS_STATE_SIZE'],
              params=sprite_block(life=pair(p['lifetime']), speed=(0, 0), size=curve(p['size']), alpha=curve(p.get('alpha', 1)), flags=flags, roll=roll,
                                  stretch=p.get('stretch', 0), accel=(0, -p.get('gravity', 0), 0), drag=p.get('drag', 0), user=p['shader']['constants']))
    ], dt=dt, cap=top, **{'position': (0, 0, 0), **more})


def layer(name, motion):
    return next(p for p in pieces[name]['particles'] if p['shader']['file'] == MORE and int(p['shader']['constants'][0]) == MOTIONS.index(motion))


# ---- every layer of every piece, alone: finite, in bounds, seen, gone in time; what it says about its picture is true
films = json.loads(Path('looks/pieces-more.json').read_text()) | aside
assert ['kit-' + n for n in films] == list(pieces), 'looks/pieces-more.json does not list the same pieces'
used, layers = set(), 0
for piece in pieces.values():
    used |= {int(p['shader']['constants'][0]) for p in piece['particles'] if p['shader']['file'] == MORE}
assert used == set(range(len(MOTIONS))), [MOTIONS[i] if i < len(MOTIONS) else i for i in set(range(len(MOTIONS))) ^ used]
for name, piece in list(pieces.items())[part - 1::parts]:
    assert piece.get('light', {'radius': 1})['radius'] <= 64, name
    for i, p in enumerate(piece['particles']):
        where, c, more = (name, i), p['shader']['constants'], p['shader']['file'] == MORE
        assert len(c) == 8, where
        with open(p['texture'], 'rb') as picture:
            head = picture.read(26)
        w_, h_ = struct.unpack('>II', head[16:24])
        assert w_ & (w_ - 1) == 0 == h_ & (h_ - 1), (where, 'sides are powers of two', w_, h_)
        assert p['blend'] == 'additive' or head[25] in (3, 4, 6), (where, 'has no alpha')
        book, held = p.get('flipbook', {}), more and c[7] != 0
        if held:                    # one picture of a flipbook is held: the age tells which, so nothing else may be read off it
            assert book['fps'] == .01 and abs(c[7]) <= book['columns'] * book['rows'], (where, 'pictures')
            assert not any(isinstance(p.get(k, 1), list) for k in ('size', 'alpha', 'color')), (where, 'has to be flat')
        layers += 1
        life = pair(p['lifetime'])[1]
        dt, shown = min(life, 14.) / 24, 0
        w = world(p, dt, burst=8, top=16)
        for step in range(1, 28):
            w.tick(shuffle=False)
            w.check()
            draws = w.draws()
            assert not (step * dt > life + .02 and draws), (where, step, 'outlives its life')
            for d in draws:
                assert all(map(math.isfinite, (*d['position'], *d['scale'], *d['color'], d['alpha']))), where
                assert max(map(abs, d['position'])) < 30 and max(d['scale']) < 16 and d['alpha'] < 1.6, (where, d['position'], d['scale'], d['alpha'])
                shown += d['alpha'] > .02
        assert shown, (where, 'is never seen')
print(f'More pieces: {len(list(pieces)[part - 1::parts])} of {len(pieces)}, {layers} layers, {len(MOTIONS)} motions in use: finite, in bounds, gone in time, pictures fit')


def cover(ds, p):                   # what lies over each other, as one number: light adds up, alpha covers
    if p['blend'] == 'additive':
        return sum(d['alpha'] for d in ds)
    return 1 - math.prod(1 - min(d['alpha'], 1) for d in ds)


# ---- what loops has no gap at any "speed": Kiln shortens lives by it, but not the time between two bursts
def looped(name, motion, speed):    # the first looped layers of a motion that show the same picture, together, from emitters that really loop
    ps = [q for q in pieces[name]['particles'] if q.get('loop') and int(q['shader']['constants'][0]) == MOTIONS.index(motion)]
    ps = [q for q in ps if (q['texture'], q['duration'], q['size']) == (ps[0]['texture'], ps[0]['duration'], ps[0]['size'])]
    entries = []
    for q in ps:
        w = world(q, 1 / 60, burst=1, top=2 * q['burst'] + 4)
        one, many = w.entries
        entries += [Entry(emitter, depth=0, child=len(entries) + 1, state_size=P['KE_STATE_SIZE'], params=emitter_block(duration=q['duration'], burst=q['burst'], loop=True)),
                    Entry(sims[q['shader']['file']], depth=1, parent=len(entries), max_count=2 * q['burst'] + 4, state_size=P['KS_STATE_SIZE'], params=many.params)]
    w = World(entries, dt=1 / 60, cap=256, position=(0, 0, 0))
    w.set_play(speed=speed)
    return w, ps[0]


LOOPS = [(*q, speed) for speed in (.5, 1, 2) for q in (('kit-bind-chain', 'CHAIN', 16), ('kit-aura-guardians', 'GUARD', 3), ('kit-ring-swords', 'SWORD', 8), ('kit-beam-hold', 'LINE', 1))]
for name, motion, count, speed in LOOPS[part - 1::parts]:
    w, p = looped(name, motion, speed)
    every, low, high, few = round(p['duration'] * 60), 9., 0., 99
    one_by_one = 22 if motion == 'SWORD' else 0                                # the swords come one after the other
    for tick in range(one_by_one * 2 + every + every // 2 if every < 100 else every + 45):      # past the first time one hands over to the next
        w.tick(shuffle=False)
        if tick < 9 + one_by_one or every > 100 and 40 < tick < every - 5:
            continue
        ds = sorted((d for d in w.draws() if d['alpha'] > .02), key=lambda d: math.atan2(d['position'][2], d['position'][0]))
        heaps = []                # what stands together, seen from the middle
        for d in ds:
            turn = math.atan2(d['position'][2], d['position'][0])
            if motion == 'LINE' and heaps or heaps and turn - heaps[-1][0] < math.pi / count:
                heaps[-1][1].append(d)
            else:
                heaps.append((turn, [d]))
        if len(heaps) > 1 and heaps[0][0] + math.tau - heaps[-1][0] < math.pi / count:
            heaps[0][1].extend(heaps.pop()[1])
        few = min(few, len(heaps))
        if motion in ('LINE', 'GUARD') and tick > 30:
            covers = [cover(h, p) for _, h in heaps]
            low, high = min(low, *covers, 9.), max(high, *covers, 0.)
    assert count - (count > 3) - (count > 10) <= few <= count, (name, 'at speed', speed, 'stands in', few, 'places of', count)
    assert high < 1.12 * low or not high, (name, 'at speed', speed, 'pulses', low, high)
print('Loops without a gap:', ', '.join(f'{name[4:]} at {speed:g}' for name, _, _, speed in LOOPS[part - 1::parts]))

# ---- the sword that stands there is one sword: many short lives in a relay, but it is never thin air, never two widths or heights at once, and nothing steps, also where the sway begins again
ps = [q for q in pieces['kit-spirit-blade']['particles'] if q['texture'] == 'vfx/kit-more-blade.png']
_, _, wide, every, _, sway, deg, pics = ps[0]['shader']['constants']
assert len(ps) * every == sway and all(q['duration'] == sway and q['lifetime'] == 2 * every and q.get('delay', 0) == i * every for i, q in enumerate(ps)), 'the relay has a gap'
for speed in (1, .5, 2)[part - 1::parts]:
    entries = []
    for q in ps:
        book = bytearray(world(q, 1 / 30).entries[1].params)     # with its flipbook, so that a draw tells which picture it shows
        struct.pack_into('<I', book, P['KS_FLIPBOOK'], q['flipbook']['columns'] | q['flipbook']['rows'] << 16)
        struct.pack_into('<f', book, P['KS_FLIPBOOK_FPS'], q['flipbook']['fps'])
        entries += [Entry(emitter, depth=0, child=len(entries) + 1, state_size=P['KE_STATE_SIZE'], params=emitter_block(duration=sway, delay=q.get('delay', 0), burst=1, loop=True)),
                    Entry(sims[q['shader']['file']], depth=1, parent=len(entries), max_count=2, state_size=P['KS_STATE_SIZE'], params=bytes(book))]
    w = World(entries, dt=1 / 30, cap=64, position=(0, 0, 0))
    w.set_play(speed=speed)
    covers, last, narrow, step, rise, apart = [], None, 9., 0., 0., 0.
    for tick in range(int((sway + 1.5) * 30) if speed == 1 else 150):
        w.tick(shuffle=False)
        ds = [d for d in w.draws() if d['alpha'] > .02]
        if tick < 18:
            continue
        assert 1 <= len(ds) <= 3, (tick, len(ds))
        covers.append(cover(ds, ps[0]))
        poses = [int(d['flipbookTime'] * pics) for d in ds]
        assert all(0 <= i < pics for i in poses), poses
        now = [d['scale'][0] / (ps[0]['size'] * wide) * math.cos(math.radians(deg) * math.sin(math.pi * ((i + .5) / pics - .5))) for d, i in zip(ds, poses)]      # cosine of how it is turned
        high = [d['position'][1] for d in ds]
        apart = max(apart, max(now) - min(now), max(high) - min(high))
        one = (sum(now) / len(now), sum(high) / len(high))
        if last:
            step, rise = max(step, abs(one[0] - last[0])), max(rise, abs(one[1] - last[1]))
        last, narrow = one, min(narrow, *now)
    assert min(covers) > .85 and apart < .03 and step < .025 * max(speed, 1) and rise < .012 * max(speed, 1) and narrow > math.cos(math.radians(deg)) - .02, (speed, min(covers), apart, step, rise, narrow)
    w.set_instance(position=(0, 0, 0), flags=0)
    for left in range(60):
        w.tick(shuffle=False)
        if not w.draws():
            break
    assert left <= 2 * every * 30 + 1, ('is still there after', left / 30)
    print(f'Spirit blade at speed {speed:g}: covers {min(covers):.0%} to {max(covers):.0%}, two pictures at most {apart * 100:.1f} cm or % apart, never narrower than {narrow:.0%}, gone {left / 30:.2f} s after the stop')
if part > 1:
    sys.exit()

# ---- what is held neither pulses nor shows where one play hands over to the next
p = layer('kit-beam-hold', 'LINE')
w, light = world(p, 1 / 60, burst=1, rate=1 / p['duration'], top=8), []
for tick in range(90):
    w.tick(shuffle=False)
    light.append(cover(w.draws(), p))
light = light[24:]
assert max(light) < 1.06 * min(light), ('the held beam pulses', min(light), max(light))
print(f'Held beam: even within {max(light) / min(light) - 1:.1%}')

# ---- a chain has no gap: neighbours are never further apart than a link is long, from the snap to the loop
p = layer('kit-bind-chain', 'CHAIN')
w, worst = world(p, 1 / 60, burst=p['burst'], top=p['burst'] + 8), 0
n = int(p['shader']['constants'][1])
for tick in range(40):
    w.tick(shuffle=False)
    ds = {}
    for d in w.draws():
        ds[round(math.degrees(math.atan2(d['position'][2], d['position'][0])))] = d
    ring = [ds[a] for a in sorted(ds)]
    worst = max(worst, 1 - len(ring) / n)
    r = [math.hypot(d['position'][0], d['position'][2]) for d in ring]
    assert max(r) < 2.2 and min(r) > .30, (tick, min(r), max(r))
assert worst < .1, ('places left empty', worst)
print(f'Chain: {n} links, no more than {worst:.0%} of the places empty, never smaller than the body')

# ---- who goes round somebody goes on for ever: where one play ends, the next stands in its place
for name, motion, count in (('kit-aura-guardians', 'GUARD', 3), ('kit-ring-swords', 'SWORD', 8)):
    ps = [q for q in pieces[name]['particles'] if q['shader']['file'] == MORE and int(q['shader']['constants'][0]) == MOTIONS.index(motion)]
    p = ps[0]
    c = p['shader']['constants']
    every, round_ = (c[6], c[3]) if motion == 'GUARD' else (c[5], c[3])
    steps = every / abs(round_) * count
    assert abs(steps - round(steps)) < .01, (name, 'does not come to the place of another', steps)
    assert p['duration'] == every and p['loop'] and p['lifetime'] > every * (1.5 if motion == 'SWORD' else 1), (name, 'is not born in step')
    assert all(q['maxCount'] >= q['burst'] * math.ceil(q['lifetime'] / every) for q in ps if q.get('burst')), (name, 'has no room for those who hand over')
print('Rounds: the guardians and the swords hand over in their places')


# ---- the hands of the dial stand still between ticks, and each tick is later than the one before
p = next(q for q in pieces['kit-ground-dial']['particles'] if int(q['shader']['constants'][0]) == MOTIONS.index('HAND'))
w, starts, last, way, a_tick = world(p, 1 / 60, burst=1, top=2), [], None, 0.0, math.radians(p['shader']['constants'][2])
for tick in range(180):
    w.tick(shuffle=False)
    (d,) = w.draws()
    turn = 2 * math.atan2(d['rotation'][2], d['rotation'][3])
    if last is not None:
        way += abs(a_tick) / a_tick * -((turn - last + math.pi) % math.tau - math.pi)
    last = turn
    if abs(way) > (len(starts) + .5) * abs(a_tick):              # half way to its next mark: a tick. The spring after it and the last tremble don't get that far
        starts.append(tick / 60)
gaps = [b - a for a, b in zip(starts, starts[1:])]
assert len(starts) >= 6 and all(b > a - .02 for a, b in zip(gaps, gaps[1:])), (starts, gaps)
print('Dial: the hand ticks at', ', '.join(f'{s:.2f}' for s in starts), 's, later each time')

# ---- hail comes from the windward side, lies on the ground, never under it
p = layer('kit-sky-hail', 'HAIL')
w, low, lean = world(p, 1 / 60, burst=24, top=32), 9, []
for tick in range(150):
    w.tick(shuffle=False)
    for d in w.draws():
        low = min(low, d['position'][1])
assert -.02 <= low < .15, low
print(f'Hail: comes down to {low:.2f} m and stays there')
