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


def scene(module, params):
    return World([
        Entry(emitter, depth=0, child=1, state_size=P['KE_STATE_SIZE'],
              params=emitter_block(duration=0.001, burst=4)),
        Entry(module, depth=1, parent=0, max_count=8, state_size=P['KS_STATE_SIZE'],
              params=sprite_block(life=(1, 1), speed=(0, 0), user=params))
    ], position=(0, 0, 0), dt=0.1)


emitter = Sim((shaders / 'build/kiln_emitter.spv').read_bytes())
effects = {}
for file in Path('blocks').glob('*.json'):
    data = json.loads(re.sub(r'^\s*//.*|\s+//.*', '', file.read_text(), flags=re.M))
    effects.update(data.get('vfx', {}))

for name, modes in [('aura', 5), ('field', 6)]:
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
