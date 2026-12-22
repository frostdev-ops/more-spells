#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
"""Real gas for the library of looks: Blender's Mantaflow burns and blows it, and this script looks through it.

    blender -b --factory-startup -noaudio --python-exit-code 3 -P tools/kit-gas.py -- bake  <shot> <cells> <cache>
    blender -b --factory-startup -noaudio --python-exit-code 3 -P tools/kit-gas.py -- look  <shot> <cache> <out.npz>

bake simulates a shot on the processor and leaves OpenVDB files. look adds up the gas along the line of sight, picture by picture, and
writes what the pictures are made of (light by heat, soot, and how much light from above gets there). tools/kit-sheets.py turns
that into the mod's pictures on any computer, so colours can be changed without a new simulation.
"""
import math, os, random, sys, time
import numpy as np

FPS = 60
# box: metres (x, y, z); foot: how far the floor of the box is below the piece's place; frames: pictures
SHOTS = {
    "fireball": dict(kind="ball", box=(4.6, 4.6, 5.2), foot=1.5, frames=72, seed=23, drops=110, size=(0.015, 0.085), fuel=(0.7, 1.3), burn=0.55,
                     soot=2.4, curl=(0.7, 1.0), heat=5.0, pull=2.7, core=0.34, core_fuel=1.2, spread=0.42, reach=1.35, stray=0.22, drag=8.0, feed=(3, 18),
                     rough=4.0, thick=(48, 1.1, 35)),
    "flame": dict(kind="flame", box=(1.9, 1.9, 3.4), foot=0.2, frames=150, seed=5, wicks=11, wide=0.30, size=(0.045, 0.10), fuel=(0.2, 0.5, 0.9, 1.3), burn=1.1,
                  soot=0.6, curl=(0.4, 0.8), heat=4.0, pull=2.0, thick=(8, 1.6, 8)),
    "dust": dict(kind="dust", box=(9.0, 9.0, 2.0), foot=0.0, frames=90, seed=5, jets=230, size=(0.02, 0.06), reach=(0.8, 3.3), start=0.6, drag=5.0,
                 feed=(8, 30), amount=(0.3, 1.0), rough=1.6, curl=0.12, thick=(0.7, 0, 0.45), loose=0.014, grains=9000000, settle=0.03, flat={9: 4.7, 22: 6.5, 50: 7.4},
                 picture=1.0, deep=2.0),
}


def scene(shot, cells, cache):
    import bpy
    from mathutils import Vector
    s = SHOTS[shot]
    kind = s["kind"]
    rng = random.Random(s["seed"])
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    sc = bpy.context.scene
    sc.render.fps = FPS
    sc.frame_start, sc.frame_end = 1, s["frames"]
    bx, by, bz = s["box"]

    def fluid(o, kind):
        m = o.modifiers.new("Fluid", "FLUID")
        m.fluid_type = kind
        bpy.context.view_layer.update()
        return m.domain_settings if kind == "DOMAIN" else m.flow_settings if kind == "FLOW" else m.effector_settings

    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, bz / 2 - s["foot"]))
    dom = bpy.context.object
    dom.scale = (bx, by, bz)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    d = fluid(dom, "DOMAIN")
    d.domain_type = "GAS"
    d.resolution_max = cells
    d.use_adaptive_domain = False
    d.use_adaptive_timesteps = True
    d.cfl_condition = 3.0
    d.timesteps_min, d.timesteps_max = 1, 4
    d.cache_type = "ALL"
    d.cache_directory = cache
    d.cache_frame_start, d.cache_frame_end = 1, s["frames"]
    d.cache_data_format = "OPENVDB"
    d.openvdb_data_depth = "16"
    for side in ("front", "back", "left", "right", "top"):
        setattr(d, "use_collision_border_" + side, False)
    d.use_collision_border_bottom = kind != "ball"

    def flow(o, kind, **k):
        f = fluid(o, "FLOW")
        f.flow_type, f.flow_behavior = kind, "INFLOW"
        f.surface_distance = k.pop("skin", 0.6)
        f.subframes = k.pop("sub", 2)
        for a, b in k.items():
            setattr(f, a, b)
        return f

    def on(f, ranges):
        f.use_inflow = False
        f.keyframe_insert("use_inflow", frame=0)
        for a, b in ranges:
            f.use_inflow = True
            f.keyframe_insert("use_inflow", frame=a)
            f.use_inflow = False
            f.keyframe_insert("use_inflow", frame=b)

    def ball(r, at):
        bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=2, radius=r, location=at)
        return bpy.context.object

    if kind == "ball":
        # burning drops thrown out of the middle: each leaves a sheet of flame that the heat then lifts and tears
        d.alpha, d.beta = 0.0, s["heat"]
        sc.gravity = (0, 0, -9.81 * s["pull"])
        d.vorticity, d.flame_vorticity = s["curl"]
        d.burning_rate, d.flame_smoke = s["burn"], s["soot"]
        d.flame_ignition, d.flame_max_temp = 1.4, 3.0
        core = ball(s["core"], (0, 0, 0))
        on(flow(core, "FIRE", fuel_amount=s["core_fuel"], density=0.0, use_initial_velocity=True, velocity_normal=3.0, velocity_random=2 * s["rough"]), [(1, 5)])
        n = s["drops"]
        for i in range(n):
            y = 1 - 2 * (i + 0.5) / n
            y = 0.12 + 0.88 * y if y > 0 else y * 0.8 + 0.1
            a = i * 2.399963 + rng.uniform(-0.4, 0.4)
            q = math.sqrt(max(1 - y * y, 0))
            way = Vector((q * math.cos(a), q * math.sin(a), y + rng.uniform(-0.15, 0.15))).normalized()
            far = s["reach"] * rng.uniform(0.2, 1.15)
            begin = way * 0.10 + Vector([rng.gauss(0, 0.5) for _ in range(3)]) * s["spread"]     # not all from one point, or it is a star
            side = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))) * 0.35
            bend = [(rng.uniform(9, 26), rng.uniform(0, math.tau)) for _ in range(3)]
            o = ball(rng.uniform(*s["size"]), (0, 0, 0))
            for f in range(1, s["feed"][1] + 3):
                t = (f - 1) / FPS
                stray = Vector([math.sin(t * w + b) - math.sin(b) for w, b in bend]) * s["stray"] * far
                o.location = begin + way * far * (1 - math.exp(-s["drag"] * t)) + side * t * far + stray + Vector((0, 0, -1.5 * t * t))
                o.keyframe_insert("location", frame=f)
            on(flow(o, "FIRE", fuel_amount=rng.uniform(*s["fuel"]), density=0.0, use_initial_velocity=True, velocity_factor=0.7,
                    velocity_normal=0.3, velocity_random=s["rough"]), [(1, rng.randint(s["feed"][0], s["feed"][1] if y > 0.25 else (s["feed"][0] + s["feed"][1]) // 2))])
    elif kind == "flame":
        # a fire that keeps burning: a few wicks that flicker, so that tongues tear off
        d.alpha, d.beta = 0.0, s["heat"]
        sc.gravity = (0, 0, -9.81 * s["pull"])
        d.vorticity, d.flame_vorticity = s["curl"]
        d.burning_rate, d.flame_smoke = s["burn"], s["soot"]
        d.flame_ignition, d.flame_max_temp = 1.4, 3.0
        for i in range(s["wicks"]):
            a, r = i * 2.4, s["wide"] * math.sqrt((i + 0.3) / s["wicks"])
            o = ball(rng.uniform(*s["size"]), (r * math.cos(a), r * math.sin(a), 0.0))
            for f in range(1, s["frames"] + 1, 3):
                o.location = (r * math.cos(a) + rng.uniform(-0.05, 0.05), r * math.sin(a) + rng.uniform(-0.05, 0.05), rng.uniform(-0.03, 0.05))
                o.keyframe_insert("location", frame=f)
            fl = flow(o, "FIRE", density=0.0, use_initial_velocity=True, velocity_coord=(0, 0, 0.8), velocity_random=0.8)
            for f in range(1, s["frames"] + 1, 4):
                fl.fuel_amount = rng.choice(s["fuel"])
                fl.keyframe_insert("fuel_amount", frame=f)
    elif kind == "dust":
        # a blow on the ground: the air runs out flat over the floor and drags thin veils of dust with it
        d.alpha, d.beta = 0.01, 0.0
        d.vorticity = s["curl"]
        n = s["jets"]
        for i in range(n):
            a = (i + rng.uniform(-0.6, 0.6)) * math.tau / n + 0.10 * math.sin(i * 0.7)
            way = Vector((math.cos(a), math.sin(a) * s["box"][1] / s["box"][0], 0))
            far, low = rng.uniform(*s["reach"]), rng.uniform(0.02, 0.10)
            up = 0.12 * rng.random() ** 2
            o = ball(rng.uniform(*s["size"]), (0, 0, 0))
            for f in range(1, s["feed"][1] + 3):
                t = 1 - math.exp(-s["drag"] * (f - 1) / FPS)
                o.location = way * (s["start"] + far * t) + Vector((0, 0, low + up * t))
                o.keyframe_insert("location", frame=f)
            on(flow(o, "SMOKE", density=rng.uniform(*s["amount"]), temperature=0.0, use_initial_velocity=True, velocity_factor=1.0, velocity_normal=0.1,
                    velocity_random=s["rough"]), [(1, rng.randint(*s["feed"]))])
    return dom


def bake(shot, cells, cache):
    import bpy
    t = time.time()
    dom = scene(shot, cells, cache)
    bpy.context.view_layer.objects.active = dom
    with bpy.context.temp_override(object=dom, active_object=dom, selected_objects=[dom]):
        bpy.ops.fluid.bake_all()
    print("baked", shot, cells, "in", round(time.time() - t, 1), "s", flush=True)


HEAT = 7                               # steps of heat the light is kept apart in


def blur(a, axis, r):
    k = np.exp(-0.5 * (np.arange(-int(3 * r + 1), int(3 * r + 1) + 1) / r) ** 2).astype(np.float32)
    k /= k.sum()
    n = len(k) // 2
    a = np.moveaxis(a, axis, 0)
    pad = np.concatenate([np.zeros((n,) + a.shape[1:], np.float32), a, np.zeros((n,) + a.shape[1:], np.float32)])
    out = np.zeros_like(a)
    for i, w in enumerate(k):
        out += w * pad[i:i + len(a)]
    return np.moveaxis(out, 0, axis)


def grains(shot, cache, out):
    """Dust: a gas solver smears it, so grains lie on the ground and go where the simulated air takes them. What isn't stirred isn't seen."""
    import glob
    from concurrent.futures import ThreadPoolExecutor
    import openvdb
    s = SHOTS[shot]
    files = sorted(glob.glob(cache + "/data/*.vdb"))
    cell = max(s["box"]) / int(cache.rsplit("-", 1)[1])
    dims = [int(round(b / cell)) for b in s["box"]]
    half = np.array([s["box"][0] / 2, s["box"][1] / 2, 0], np.float32)
    rng = np.random.default_rng(s["seed"])
    n = s["grains"]
    # the ground gives in patches and rays, not evenly
    a, r = rng.random(n) * math.tau, s["start"] * 0.5 + (s["reach"][1] * 1.02 - 0.1) * rng.random(n) ** 0.8
    rays = np.interp(a, np.linspace(0, math.tau, 361), np.r_[(w := rng.random(360) ** 2.2), w[0]])
    keep = rng.random(n) < 0.10 + 0.90 * rays
    a, r = a[keep], r[keep]
    p = np.stack([r * np.cos(a), r * np.sin(a), 0.015 + 0.10 * rng.random(len(a)) ** 2], 1).astype(np.float32) + half
    weight = (0.4 + 0.6 * rng.random(len(p))).astype(np.float32)
    stirred = np.zeros(len(p), np.float32)
    parts = np.array_split(np.arange(len(p)), 12)
    top = np.array(dims) - 1.001
    high = s["picture"]
    side, up = 256, 64
    speed, flat, tick = [], [], [0]

    def step(ix, v, dt):
        def at(q):
            res = np.empty_like(q)
            for c in range(3):
                g = q / cell - 0.5
                g[:, c] += 0.5
                g = np.clip(g, 0, top)
                i = g.astype(np.int32)
                f = g - i
                k = (i[:, 0] * dims[1] + i[:, 1]) * dims[2] + i[:, 2]
                flat = v[c]
                X, Y = dims[1] * dims[2], dims[2]
                z = f[:, 2]
                lo = (flat[k] * (1 - z) + flat[k + 1] * z) * (1 - f[:, 1]) + (flat[k + Y] * (1 - z) + flat[k + Y + 1] * z) * f[:, 1]
                hi = (flat[k + X] * (1 - z) + flat[k + X + 1] * z) * (1 - f[:, 1]) + (flat[k + X + Y] * (1 - z) + flat[k + X + Y + 1] * z) * f[:, 1]
                res[:, c] = lo * (1 - f[:, 0]) + hi * f[:, 0]
            return res
        q = p[ix]
        u = at(q + 0.5 * dt * at(q))
        u[:, 2] -= s["settle"]
        q = q + dt * u
        q += s["loose"] / 3 ** 0.5 * np.minimum(stirred[ix], 1.0)[:, None] * np.random.default_rng(int(ix[0]) + 7919 * tick[0]).standard_normal(q.shape, np.float32)
        q[:, 2] = np.maximum(q[:, 2], 0.004)
        p[ix] = q
        stirred[ix] += dt * np.sqrt((u * u).sum(1))

    views = []
    with ThreadPoolExecutor(12) as pool:
        for f in files:
            g = {x.name: x for x in openvdb.readAll(f)[0]}["velocity"]
            v = np.zeros(dims + [3], np.float32)
            g.copyToArray(v)
            v *= cell                  # the solver counts in cells
            speed.append(float(np.abs(v).max()))
            v = [v[..., c].ravel() for c in range(3)]
            v = [np.concatenate([x, np.zeros(1, np.float32)]) for x in v]
            for _ in range(3):
                tick[0] += 1
                list(pool.map(lambda ix: step(ix, v, 1 / FPS / 3), parts))
            w = weight * np.clip((stirred - 0.03) * 5, 0, 1) ** 2
            # seen from above, and slices of the ring from the side
            def pile(q, across, deep, tall, shape):
                ix = np.stack([(q[:, 0] / across + 0.5) * shape[0], (q[:, 1] / deep + 0.5) * shape[1], q[:, 2] / tall * shape[2]], 1)
                ok = ((ix >= 0) & (ix < np.array(shape))).all(1)
                i = ix[ok].astype(np.int64)
                d = np.bincount((i[:, 0] * shape[1] + i[:, 1]) * shape[2] + i[:, 2], w[ok], shape[0] * shape[1] * shape[2]).reshape(shape).astype(np.float32)
                return d / (len(w) * across * deep * tall / (shape[0] * shape[1] * shape[2])) * 100.0
            q = p - half

            def above(wide, side=1024):
                d = pile(q, wide, wide, 1.2, (side, side, 6))
                d = blur(blur(d, 0, 1.3), 1, 1.3)
                t = s["thick"][0] * d * 0.2
                shade = np.exp(-s["thick"][2] / s["thick"][0] * (np.cumsum(t[:, :, ::-1], 2)[:, :, ::-1] - 0.5 * t))
                through = np.exp(-(np.cumsum(t[:, :, ::-1], 2)[:, :, ::-1] - 0.5 * t))
                return np.stack([1 - np.exp(-t.sum(2)), ((1 - np.exp(-t)) * through * shade).sum(2)]).transpose(0, 2, 1)[:, ::-1]

            def run(turn):
                """a slice of the ring from the side, outwards is right; the window goes along with the front"""
                a = (np.arctan2(q[:, 1], q[:, 0]) - turn + math.pi) % math.tau - math.pi
                at = s["start"] + 0.80 * s["reach"][1] * (1 - math.exp(-s["drag"] * len(views) / FPS))
                r = np.hypot(q[:, 0], q[:, 1])
                h = np.stack([r - at + 0.55 * high, a * s["deep"] / 0.9, q[:, 2]], 1)
                d = pile(h, high * 2, s["deep"], high, (side, 16, side // 2))
                d = blur(blur(d, 0, 1.5), 2, 1.1)
                t = s["thick"][0] * d * (s["deep"] / 16)
                shade = np.exp(-s["thick"][2] / s["thick"][0] * (high / (side // 2)) / (s["deep"] / 16) * (np.cumsum(t[:, :, ::-1], 2)[:, :, ::-1] - 0.5 * t))
                through = np.exp(-(np.cumsum(t[:, ::-1], 1)[:, ::-1] - 0.5 * t))
                return np.stack([1 - np.exp(-t.sum(1)), ((1 - np.exp(-t)) * through * shade).sum(1)]).transpose(0, 2, 1)[:, ::-1]
            jobs = [pool.submit(run, x) for x in (0.0, 1.05, 2.1, 3.14, 4.2, 5.24)]
            if len(views) in s["flat"]:
                flat.append(above(s["flat"][len(views)]).astype(np.float16))
            views.append([j.result().astype(np.float16) for j in jobs])
    print(len(p), "grains; fastest air", ["%.2f" % x for x in speed[::8]], "height", np.percentile(p[:, 2][w > 0.5], [50, 90, 99]))
    np.savez(out, flat=np.stack(flat), **{"v%d" % v: np.stack([x[v] for x in views]) for v in range(len(views[0]))})


def look(shot, cache, out):
    import glob
    from concurrent.futures import ThreadPoolExecutor
    import openvdb
    s = SHOTS[shot]
    if s["kind"] == "dust":
        return grains(shot, cache, out)
    files = sorted(glob.glob(cache + "/data/fluid_data*.vdb"))
    cell = max(s["box"]) / int(cache.rsplit("-", 1)[1])
    dims = [int(round(b / cell)) for b in s["box"]]
    soot, fire, sun = s["thick"]          # per metre: soot, flame, and soot for the light from above

    def one(f):
        have = {g.name: g for g in openvdb.readAll(f)[0]}
        d, fl, t = (np.zeros(dims, np.float32) for _ in range(3))
        for name, a in (("density", d), ("flame", fl), ("temperature", t)):
            have[name].copyToArray(a)
        stat = [float(x) for x in (d.max(), d.mean(), fl.max(), fl.mean(), t.max())]
        shade = np.exp(-sun * cell * (np.cumsum(d[:, :, ::-1], 2)[:, :, ::-1] - 0.5 * d))
        d, fl, t, shade = (np.moveaxis(a, 1, 0) for a in (d, fl, t, shade))              # the line of sight first
        thick = (soot * d + fire * fl) * cell
        through = np.exp(-(np.cumsum(thick, 0) - 0.5 * thick))
        seen = (1 - np.exp(-thick)) * through
        img = [1 - np.exp(-thick.sum(0)), (seen * shade * (soot * d) / np.maximum(soot * d + fire * fl, 1e-6)).sum(0)]
        h = np.clip(t / 3.0 * (0.82 + 0.18 * fl), 0, 1) * (HEAT - 1)                     # what has just caught fire is hottest
        img += [(seen * np.clip(1 - np.abs(h - b), 0, 1)).sum(0) for b in range(HEAT)]
        img.append((seen * fl).sum(0))
        return stat, np.stack(img).transpose(0, 2, 1)[:, ::-1].astype(np.float16)        # channel, down, across

    with ThreadPoolExecutor(5) as pool:
        done = list(pool.map(one, files))
    for i in range(0, len(done), max(len(done) // 12, 1)):
        print(i, ["%.3g" % x for x in done[i][0]])
    np.savez(out, cell=cell, foot=s["foot"], v0=np.stack([x[1] for x in done]))


if __name__ == "__main__":
    a = sys.argv[sys.argv.index("--") + 1:]
    if a[0] == "bake":
        bake(a[1], int(a[2]), a[3])
    else:
        look(a[1], a[2], a[3])
