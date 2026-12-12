# SPDX-License-Identifier: MIT
"""Exercise the shipped shader hooks in Kiln's CPU simulator. Run from the mod root."""
import json
import math
import re
import subprocess
import sys
from pathlib import Path
from tempfile import TemporaryDirectory

kiln, cook = sys.argv[1:]
shaders = Path(kiln).resolve() / 'native/services/vfx/shaders'
sys.path.insert(0, str(shaders / 'test'))
from harness import Entry, P, World, emitter_block, sprite_block
from spvsim import Sim


def linked(name):
    with TemporaryDirectory() as temp:
        out = Path(temp) / 'linked.spv'
        subprocess.run([cook, 'shader', 'link', f'shaders/build/{name}.spv', '--out', str(out)],
                       check=True, stdout=subprocess.DEVNULL)
        return Sim(out.read_bytes())


def scene(module, params, life=1, dt=0.1):
    return World([
        Entry(emitter, depth=0, child=1, state_size=P['KE_STATE_SIZE'],
              params=emitter_block(duration=0.001, burst=4)),
        Entry(module, depth=1, parent=0, max_count=8, state_size=P['KS_STATE_SIZE'],
              params=sprite_block(life=(life, life), speed=(0, 0), user=params))
    ], position=(0, 0, 0), dt=dt)


emitter = Sim((shaders / 'build/kiln_emitter.spv').read_bytes())
effects = {}
for file in Path('blocks').glob('*.json'):
    data = json.loads(re.sub(r'^\s*//.*|\s+//.*', '', file.read_text(), flags=re.M))
    effects.update(data.get('vfx', {}))

for name, modes in [('aura', 6), ('field', 6)]:
    module = linked(name)
    paths = {}
    for effect in effects.values():
        for particle in effect['particles']:
            shader = particle.get('shader')
            if shader and shader['file'] == f'shaders/build/{name}.spv':
                args = shader['constants']
                paths.setdefault(args[0], args)
    assert set(paths) == set(range(modes)), paths
    for mode, args in paths.items():
        fixed, moving = scene(module, args), scene(module, args)
        for i in range(9):
            # Start still, sprint, then jump 26 m. No particle may remain behind.
            delta = (i * .6 + (26 if i >= 4 else 0), i * .3, -i * .4)
            moving.set_instance(position=delta)
            for world in (fixed, moving):
                world.tick(shuffle=False)
                world.check()
            a, b = fixed.draws(), moving.draws()
            assert len(a) == len(b) == 4, (name, mode, i, len(a), len(b))
            for p, q in zip(a, b):
                expected = [x + d for x, d in zip(p['position'], delta)]
                assert math.dist(q['position'], expected) < .0001, (name, mode, i, q['position'], expected)
                assert all(map(math.isfinite, (*q['scale'], *q['color'], q['alpha'])))
        print(f'{name} path {mode}: all four particles followed the emitter across nine updates')

# Exercise each authored orbital layer with its own lifetime. In particular a lost
# Vfx.Move packet should not stall the falling sheath. The simulated origin is fixed.
module = linked('orbital')
seen = set()
for name, effect in effects.items():
    if not name.startswith('orbital-'):
        continue
    assert effect['cullDistance'][0] >= 135 and 0 < effect['light']['radius'] <= 64
    for particle in effect['particles']:
        assert particle.get('mesh') != 'quad-xz'
        assert particle['texture'] in ('vfx/glow.png', 'vfx/orbital-impact-billow.png',
                                       'vfx/orbital-impact-plasma.png', 'vfx/orbital-impact-coal.png',
                                       'vfx/orbital-basalt.png', 'vfx/orbital-shale.png')
        if 'shader' not in particle:
            continue
        args = particle['shader']['constants']
        mode = args[0]
        life = particle['lifetime']
        if isinstance(life, list):
            life = max(life)
        dt = .05 if mode == 3 else min(life / 12, .1)
        world = scene(module, args, life, dt)
        if mode in (9, 10, 11) and 'billow' not in particle['texture']:
            animation = particle['flipbook']
            assert animation['rows'] * animation['columns'] == 64 and animation['fps'] > 0
        last = None
        for step in range(1, math.ceil(life / dt) + 2):
            world.tick(shuffle=False)
            world.check()
            draws = world.draws()
            if step * dt > life + .001:
                assert not draws, (name, mode, step)
            for item in draws:
                seen.add(mode)
                assert all(map(math.isfinite, (*item['position'], *item['scale'], *item['color'], item['alpha'])))
                x, y, z = item['position']
                assert math.hypot(x, z) < 80 and -9 < y < 130, (mode, x, y, z)
            if mode == 10:
                for item in draws:
                    assert abs(item['position'][1] - 4.905 * step * dt * (life - step * dt)) < .001
            if mode == 9 and args[1] < .1 and draws:
                # A front rock stays near one predicted fan trajectory through the arc.
                for item in draws:
                    x, y, z = item['position']
                    def near(i):
                        angle = 2.399963 * i + .22
                        end = 32 + 35 * ((i * .381966 + .27) % 1)
                        flight = 4.65 + i * .2
                        for lag in (0., .03, .06, .09):
                            t = max(0., step * dt - lag)
                            f = min(1., t / flight)
                            r = 5 + (end - 5) * f * (1.2 - .2 * f)
                            altitude = 4.905 * t * (flight - t)
                            if math.dist((x, y, z), (r * math.cos(angle), altitude, r * math.sin(angle))) < 4.5:
                                return True
                        return False
                    assert any(near(i) for i in range(17)), (step, x, y, z)
            if mode == 3 and step <= 51:
                assert len(draws) == 4 and args[2:4] == [110, 2.55]
                u = step * dt / 2.55
                center = 110 * (1 - u * (.32 + .68 * u))
                for d in draws:
                    assert abs(d['position'][1] - center) < args[4] + args[6] + .01
                if last:
                    assert all(d['position'][1] < old['position'][1] for old, d in zip(last, draws))
                last = draws
assert seen == set(range(12)), seen
print('Orbital Strike: all twelve paths visible and finite, descent within the timed sheath and clean expiry')
