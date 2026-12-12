# SPDX-License-Identifier: MIT
"""Use the same two arguments as tests/particle_motion.py. Exercises linked code, not an equation reimplementation."""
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

looks = json.loads(re.sub(r'^\s*//.*', '', Path('blocks/meteor.json').read_text(), flags=re.M))['vfx']
emitter = Sim((shaders / 'build/kiln_emitter.spv').read_bytes())
with TemporaryDirectory() as temp:
    out = Path(temp) / 'linked.spv'
    subprocess.run([cook, 'shader', 'link', 'shaders/build/meteor.spv', '--out', str(out)], check=True)
    module = Sim(out.read_bytes())


def sample(mode, frames, dt):
    particle = next(p for fx in looks.values() for p in fx['particles']
                    if p['shader']['file'].endswith('/meteor.spv') and p['shader']['constants'][0] == mode)
    args = particle['shader']['constants']
    life = particle['lifetime']
    if isinstance(life, list):
        life = life[0]
    world = World([
        Entry(emitter, depth=0, child=1, state_size=P['KE_STATE_SIZE'],
              params=emitter_block(duration=0.001, burst=4)),
        Entry(module, depth=1, parent=0, max_count=8, state_size=P['KS_STATE_SIZE'],
              params=sprite_block(life=(life, life), speed=(0, 0), user=args))
    ], position=(7, 1, -8), dt=dt)
    positions = []
    for _ in range(frames):
        world.tick(shuffle=False)
        world.check()
        points = [d['position'] for d in world.draws()]
        assert all(math.isfinite(n) for point in points for n in point)
        positions.append(points)
    return positions


# The stone approaches its own native cursor spawn, 1 m up. At hit time all
# four samples must be close to the ground below the spawn, not the camera.
head = sample(0, 10, .05)
assert all(len(frame) == 4 for frame in head)
assert min(p[1] for p in head[0]) > 20
assert max(math.dist(p, (7, .28, -8)) for p in head[-1]) < .23
assert all(min(p[1] for p in a) > max(p[1] for p in b) for a, b in zip(head, head[1:]))
wake = sample(1, 13, .05)
assert all(len(frame) == 4 for frame in wake[3:9])
assert max(p[1] for p in wake[7]) > max(p[1] for p in head[7])
assert not wake[-1]
spray = sample(2, 9, .038)
assert all(len(frame) == 4 for frame in spray)
assert min(p[1] for p in spray[4]) > .5
assert max(p[1] for p in spray[4]) > max(p[1] for p in spray[-1])
ash = sample(3, 9, .115)
assert all(len(frame) == 4 for frame in ash)
assert min(p[1] for p in ash[-1]) > min(p[1] for p in ash[0])
print('Meteor: the flight converges at 0.5 s, the wake trails and clears, hot ejecta land and ash rises')
