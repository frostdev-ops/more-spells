# SPDX-License-Identifier: MIT
"""Models and renders the solid things of blocks/kit-more.json: Blender 5 without a window, processor only, some seconds each. One PNG a picture; kit-more-sheets.py lays
them out as vfx/kit-more-<name>.png.

  blender -b --factory-startup -P tools/kit-more-models.py -- FRAMES [berry link grasp feather guardian shard sword blade]

berry     a wild raspberry in its own colours, one slow turn, 16 pictures
link      a link of an old chain: broad, narrow, and the same two with other wear
grasp     a hand of bones closes, 16 pictures
feather   a down feather that rocks as it sinks, 16 pictures for ever
guardian  a hooded guardian with a sword, the robe moves in the wind, 8 pictures for ever
shard     a long splinter, point up, one turn about its long axis, 16 pictures for ever. No piece uses it, so its sheet is not in vfx/
sword     a broad sword, point up: its flat side, and turned a little
blade     the spirit blade, point down, 2 m long, as it sways to and fro about its long axis: 8 pictures from one side to the other, each twice: lit, and which part of it is what
"""
import math
import random
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index("--") + 1:]
OUT = Path(args[0])
NAMES = args[1:] or ["berry", "link", "grasp", "feather", "guardian", "shard", "sword", "blade"]
TAU = math.tau


def scene(w, h, tall, samples=24, sun=3.2, sky=0.55, key=(0.9, -0.5, 0.75)):
    """An empty stage, seen from -y, z up; "tall" metres fit into the picture's height."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s = bpy.context.scene
    s.render.engine = "CYCLES"
    s.cycles.device, s.cycles.samples, s.cycles.use_denoising = "CPU", samples, False
    s.cycles.max_bounces = 5
    s.render.threads_mode, s.render.threads = "FIXED", 6
    s.render.resolution_x, s.render.resolution_y, s.render.film_transparent = w, h, True
    s.render.image_settings.file_format, s.render.image_settings.color_mode = "PNG", "RGBA"
    s.view_settings.view_transform = "Standard"
    s.world = bpy.data.worlds.new("w")
    s.world.use_nodes = True
    back = next((n for n in s.world.node_tree.nodes if n.type == "BACKGROUND"), None) or s.world.node_tree.nodes.new("ShaderNodeBackground")
    out = next((n for n in s.world.node_tree.nodes if n.type == "OUTPUT_WORLD"), None) or s.world.node_tree.nodes.new("ShaderNodeOutputWorld")
    s.world.node_tree.links.new(back.outputs[0], out.inputs[0])
    back.inputs[0].default_value, back.inputs[1].default_value = (0.8, 0.9, 1, 1), sky
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.type, cam.data.ortho_scale = "ORTHO", tall * max(w / h, 1)
    cam.location, cam.rotation_euler = (0, -10, 0), (math.pi / 2, 0, 0)
    s.collection.objects.link(cam)
    s.camera = cam
    light = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    light.data.energy, light.data.angle = sun, 0.35
    light.rotation_euler = Vector((-key[0], -key[1], key[2])).to_track_quat("Z", "Y").to_euler()
    s.collection.objects.link(light)
    return s


def matter(name, color, rough=0.5, metal=0.0, glow=0.0, coat=0.0, through=0.0, bump=0.0, grain=8.0, rim=0.0, alpha=1.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    t = m.node_tree
    b = next((n for n in t.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if b is None:
        b, o = t.nodes.new("ShaderNodeBsdfPrincipled"), t.nodes.new("ShaderNodeOutputMaterial")
        t.links.new(b.outputs[0], o.inputs[0])
    def put(names, value):
        for n in names:
            if n in b.inputs:
                b.inputs[n].default_value = value
                return
    put(["Base Color"], (*color, 1)), put(["Roughness"], rough), put(["Metallic"], metal), put(["Coat Weight"], coat), put(["Coat Roughness"], 0.08)
    put(["Emission Color"], (*color, 1)), put(["Emission Strength"], glow), put(["Subsurface Weight"], through), put(["Subsurface Radius"], (0.10, 0.03, 0.03)), put(["Alpha"], alpha)
    if bump:
        n, u = t.nodes.new("ShaderNodeTexNoise"), t.nodes.new("ShaderNodeBump")
        n.inputs["Scale"].default_value, n.inputs["Detail"].default_value = grain, 6
        u.inputs["Strength"].default_value, u.inputs["Distance"].default_value = bump, 0.05
        t.links.new(n.outputs[0], u.inputs["Height"]), t.links.new(u.outputs[0], b.inputs["Normal"])
    if rim:                                                      # a ghost glows where one looks along its skin
        w, r = t.nodes.new("ShaderNodeLayerWeight"), t.nodes.new("ShaderNodeMapRange")
        w.inputs["Blend"].default_value = 0.35
        r.inputs["To Min"].default_value, r.inputs["To Max"].default_value = 0.0, 1.0
        e = t.nodes.new("ShaderNodeMath")
        e.operation = "MULTIPLY"
        e.inputs[1].default_value = rim
        t.links.new(w.outputs["Facing"], r.inputs[0]), t.links.new(r.outputs[0], e.inputs[0]), t.links.new(e.outputs[0], b.inputs["Emission Strength"])
    return m


def mesh(name, verts, faces, m, smooth=True, parent=None):
    d = bpy.data.meshes.new(name)
    d.from_pydata([tuple(v) for v in verts], [], faces)
    d.materials.append(m)
    for p in d.polygons:
        p.use_smooth = smooth
    d.update()
    o = bpy.data.objects.new(name, d)
    bpy.context.scene.collection.objects.link(o)
    o.parent = parent
    return o


def lathe(name, profile, m, around=16, fold=None, parent=None, matrix=None):
    """profile: (radius, z) from the bottom to the top. fold(angle, z): a factor on the radius."""
    verts, faces = [], []
    for r, z in profile:
        for i in range(around):
            a = TAU * i / around
            q = r * (fold(a, z) if fold else 1)
            verts.append(Vector((q * math.cos(a), q * math.sin(a), z)))
    for j in range(len(profile) - 1):
        for i in range(around):
            k = (i + 1) % around
            faces.append((j * around + i, j * around + k, (j + 1) * around + k, (j + 1) * around + i))
    if matrix:
        verts = [matrix @ v for v in verts]
    return mesh(name, verts, faces, m, parent=parent)


def ball(name, at, r, m, squash=(1, 1, 1), parent=None, n=14):
    b = bmesh.new()
    bmesh.ops.create_uvsphere(b, u_segments=n, v_segments=n // 2 + 2, radius=r)
    d = bpy.data.meshes.new(name)
    b.to_mesh(d), b.free()
    d.materials.append(m)
    for p in d.polygons:
        p.use_smooth = True
    o = bpy.data.objects.new(name, d)
    bpy.context.scene.collection.objects.link(o)
    o.location, o.scale, o.parent = at, squash, parent
    return o


def tube(name, points, r, m, closed=False, parent=None, taper=None):
    c = bpy.data.curves.new(name, "CURVE")
    c.dimensions, c.bevel_depth, c.bevel_resolution, c.resolution_u = "3D", r, 3, 2
    s = c.splines.new("POLY")
    s.points.add(len(points) - 1)
    for i, (p, q) in enumerate(zip(s.points, points)):
        p.co = (*q, 1)
        p.radius = taper(i / (len(points) - 1)) if taper else 1
    s.use_cyclic_u, s.use_smooth = closed, True
    c.materials.append(m)
    o = bpy.data.objects.new(name, c)
    bpy.context.scene.collection.objects.link(o)
    o.parent = parent
    return o


def hub(name="hub"):
    o = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(o)
    return o


def shoot(name, i):
    folder = OUT / name
    folder.mkdir(parents=True, exist_ok=True)
    bpy.context.scene.render.filepath = str(folder / f"{i:02}.png")
    bpy.ops.render.render(write_still=True)


def berry():
    scene(128, 128, 1.75, 40, sun=3.4, sky=0.6)
    red, green = matter("red", (0.50, 0.012, 0.030), 0.24, coat=0.7, through=0.25), matter("green", (0.10, 0.24, 0.035), 0.55)
    turn, rng = hub(), random.Random(4)
    n = 58
    for i in range(n):                                            # drupelets on an egg, by the golden angle
        z = 1 - 1.84 * (i + 0.5) / n
        a, r = i * 2.39996, math.sqrt(1 - z * z)
        ball("d", (0.47 * r * math.cos(a), 0.47 * r * math.sin(a), -0.56 * z - 0.06), 0.152 * rng.uniform(0.9, 1.1), red, parent=turn)
    ball("core", (0, 0, -0.06), 0.5, red, (0.86, 0.86, 1.05), turn)
    for i in range(6):
        a = TAU * i / 6 + rng.uniform(-0.2, 0.2)
        pts, faces = [], []
        for k in range(7):
            f = k / 6
            w, out = 0.13 * math.sin(math.pi * min(f * 0.92 + 0.08, 1)) * (1 - f * 0.4), 0.06 + 0.46 * f
            at = Vector((out * math.cos(a), out * math.sin(a), 0.52 + 0.20 * math.sin(2.4 * f) - 0.05 * f))
            side = Vector((-math.sin(a), math.cos(a), 0)) * w
            pts += [at - side + Vector((0, 0, 0.03)), at, at + side + Vector((0, 0, 0.03))]
            if k:
                q = 3 * k
                faces += [(q - 3, q - 2, q + 1, q), (q - 2, q - 1, q + 2, q + 1)]
        mesh("sepal", pts, faces, green, parent=turn)
    tube("stem", [(0, 0, 0.5), (0.02, 0.01, 0.66), (0.07, 0.02, 0.80)], 0.035, green, parent=turn)
    for i in range(16):
        turn.rotation_euler = (math.radians(24) + 0.10 * math.sin(TAU * i / 16), 0.22, TAU * i / 16)
        shoot("berry", i)


def link():
    s = scene(128, 256, 2.12, 48, sun=5.5, sky=0.10, key=(0.8, -0.35, 0.8))
    for i in range(4):
        for o in [o for o in bpy.data.objects if o.type in ("CURVE", "MESH")]:
            bpy.data.objects.remove(o)
        old = matter(f"iron{i}", (0.34, 0.34, 0.35), 0.48, metal=0.35, bump=1.0, grain=(4.5, 6, 8, 5)[i], rim=0.16)
        w, h, pts = 0.27, 0.70, []
        for k in range(96):
            a = TAU * k / 96
            pts.append((w * math.cos(a), 0, h * math.sin(a) / (abs(math.sin(a)) ** 0.25 + 1e-6) if abs(math.sin(a)) > 1e-3 else 0))
        o = tube("link", pts, 0.150, old, closed=True)
        o.data.bevel_resolution = 8
        o.rotation_euler = (0.10, 0.03, math.radians(14 if i % 2 == 0 else 78))
        shoot("link", i)


def grasp():
    scene(256, 256, 2.22, 32, sun=4.2, sky=0.16, key=(0.6, -0.35, 0.9))
    bone = matter("bone", (0.72, 0.72, 0.72), 0.6, bump=0.35, grain=9)
    def shape(long, thick):
        """A bone along +z: thick at the joints, thin between."""
        out = [(0.001, -0.10 * thick)]
        for k in range(13):
            f = k / 12
            out.append((thick * (0.52 + 0.48 * abs(2 * f - 1) ** 2.4) * (1.0 if f < 0.98 else 0.8), f * long))
        return out + [(0.001, long + 0.12 * thick)]
    # foot of each finger on the palm, how far it leans aside, lengths of its bones and of the bone in the palm, thickness
    fingers = [(-0.31, 0.20, (0.40, 0.27, 0.20), 0.60, 0.100), (-0.10, 0.06, (0.46, 0.31, 0.22), 0.66, 0.108), (0.11, -0.06, (0.43, 0.29, 0.21), 0.62, 0.102), (0.30, -0.21, (0.34, 0.22, 0.17), 0.54, 0.090)]
    def bones(curl, k):
        parts = []
        def add(m, long, thick):
            parts.append(lathe("b", shape(long, thick), bone, 12, matrix=m))
        root = Matrix.Translation((0.0, 0, -0.62)) @ Matrix.Rotation(math.radians(-14), 4, "X")
        for n, (x, lean, longs, palm, thick) in enumerate(fingers):
            late = min(max(curl * 1.45 - 0.15 * n, 0), 1)
            late = late * late * (3 - 2 * late)
            m = root @ Matrix.Translation((x * 0.72, 0.03 * abs(n - 1.5), 0.0)) @ Matrix.Rotation(-lean * 0.75, 4, "Y")
            add(m, palm, thick)
            m = m @ Matrix.Translation((0, 0, palm + 0.02))
            spread = lean * (1.15 - 0.9 * late)
            for j, long in enumerate(longs):
                bend = math.radians((-14, 6, 6)[j] + ((58, 74, 50)[j]) * late)
                m = m @ Matrix.Rotation(-spread if j == 0 else 0, 4, "Y") @ Matrix.Rotation(bend, 4, "X")
                add(m, long, thick * (0.92, 0.80, 0.66)[j])
                if j == 2:                                        # a claw
                    parts.append(lathe("c", [(thick * 0.55, long * 0.9), (thick * 0.36, long * 1.2), (0.002, long * 1.62)], bone, 8, matrix=m @ Matrix.Rotation(math.radians(10), 4, "X")))
                m = m @ Matrix.Translation((0, 0, long + 0.015))
        late = min(max(curl * 1.5 - 0.35, 0), 1)
        late = late * late * (3 - 2 * late)
        m = root @ Matrix.Translation((-0.20, -0.02, 0.02)) @ Matrix.Rotation(math.radians(-52 + 18 * late), 4, "Y") @ Matrix.Rotation(math.radians(8 + 34 * late), 4, "X")
        for j, long in enumerate((0.40, 0.34, 0.26)):
            add(m, long, 0.112 * (1, 0.88, 0.74)[j])
            m = m @ Matrix.Translation((0, 0, long + 0.015)) @ Matrix.Rotation(math.radians((14, 12, 0)[j] + (22, 34, 0)[j] * late), 4, "X") @ Matrix.Rotation(math.radians((16, 10, 0)[j] + 26 * late), 4, "Y")
            if j == 2:
                pass
        for x, z, r in ((-0.15, -0.03, 0.085), (-0.03, -0.05, 0.09), (0.09, -0.04, 0.085), (0.18, -0.02, 0.07), (-0.09, -0.15, 0.085), (0.04, -0.16, 0.09), (0.14, -0.13, 0.075)):
            parts.append(ball("w", root @ Vector((x, 0.01, z)), r, bone, (1, 0.8, 0.9), n=10))
        for x, thick in ((-0.10, 0.14), (0.12, 0.115)):           # the arm, out of the picture's foot
            add(root @ Matrix.Translation((x, 0.02, -0.95)) @ Matrix.Rotation(-x * 0.25, 4, "Y"), 0.74, thick)
        return parts
    for i in range(16):
        t = i / 15
        curl = 0.0 if t < 0.12 else min((t - 0.12) / 0.5, 1)
        for o in bones(curl - 0.10 * math.sin(math.pi * min(t / 0.24, 1)) * (t < 0.24), i):
            pass
        shoot("grasp", i)
        for o in [o for o in bpy.data.objects if o.type == "MESH"]:
            bpy.data.objects.remove(o)


def feather():
    scene(128, 128, 2.25, 48, sun=2.4, sky=0.75, key=(0.3, -0.4, 1))
    white, turn, rng = matter("white", (0.92, 0.92, 0.94), 0.8, through=0.0), hub(), random.Random(8)
    way = lambda f: Vector((0.20 * math.sin(2.2 * f) - 0.08, 0.16 * f * f, -0.98 + 1.96 * f))
    tube("shaft", [way(k / 24) for k in range(25)], 0.017, white, parent=turn, taper=lambda f: 1.25 - 0.95 * f)
    n = 64
    for side in (-1, 1):
        pts, faces = [], []
        for i in range(n):                                        # barbs: narrow ribbons that lean towards the point, looser at the foot
            f = 0.17 + 0.82 * i / (n - 1)
            foot = way(f)
            wide = (0.235 if side > 0 else 0.185) * math.sin(math.pi * min(0.08 + 0.92 * ((f - 0.17) / 0.83) ** 0.75, 1)) ** 0.7 + 0.03
            loose = max(0.42 - f, 0) * 2.2
            lean, lift = rng.uniform(0.9, 1.25) + 0.5 * f - loose * rng.uniform(0, 1.6), rng.uniform(-0.04, 0.08) + loose * rng.uniform(-0.2, 0.35)
            wide *= rng.uniform(0.86, 1.05) - 0.3 * (rng.random() < 0.06)
            old = None
            for k in range(6):
                g = k / 5
                at = foot + Vector((side * wide * g, 0.10 * g * g + lift * g * g, wide * lean * (0.35 * g + 0.65 * g * g)))
                thick = (0.036 - loose * 0.024) * (1 - 0.72 * g)
                a, b = len(pts), len(pts) + 1
                pts += [at + Vector((0, 0, thick / 2)), at - Vector((0, 0, thick / 2))]
                if old:
                    faces.append((*old, b, a))
                old = (a, b)
        mesh("barbs", pts, faces, white, parent=turn)
    for i in range(16):
        a = TAU * i / 16
        turn.rotation_mode = "XYZ"
        turn.rotation_euler = (math.radians(-38 + 16 * math.sin(2 * a)), math.radians(66 + 34 * math.sin(a)), math.radians(30 * math.cos(a) + 12))
        shoot("feather", i)


def guardian():
    scene(256, 512, 2.7, 40, sun=2.4, sky=0.16, key=(0.55, -0.35, 0.9))
    ghost, steel, dark = matter("ghost", (0.30, 0.30, 0.30), 0.8, rim=0.9), matter("steel", (0.55, 0.55, 0.55), 0.35, rim=1.0, metal=0.3), matter("dark", (0.004, 0.004, 0.004), 1.0)
    edge = matter("edge", (1, 1, 1), 0.4, glow=1.4)
    for i in range(8):
        for o in [o for o in bpy.data.objects if o.type in ("CURVE", "MESH")]:
            bpy.data.objects.remove(o)
        p = TAU * i / 8
        def robe(a, z):
            low = max(-0.05 - z, 0)
            return 1 + (0.05 + 0.11 * low) * math.sin(9 * a + 2.2 * z + p) + 0.07 * low * math.sin(4 * a - 3.1 * z - p) + 0.03 * math.sin(17 * a + p)
        lathe("robe", [(0.44 - 0.02 * k, -1.32 + 0.06 * k) for k in range(5)] + [(0.36 - 0.012 * k, -1.02 + 0.09 * k) for k in range(10)] + [(0.235, -0.10), (0.225, 0.02), (0.25, 0.16), (0.29, 0.32), (0.285, 0.44), (0.20, 0.55), (0.10, 0.60)], ghost, 96, robe)
        lathe("cloak", [(0.60 - 0.02 * k, -1.18 + 0.08 * k) for k in range(8)] + [(0.45 - 0.012 * k, -0.52 + 0.10 * k) for k in range(9)] + [(0.345, 0.40), (0.27, 0.54), (0.17, 0.62)], ghost, 96,
              lambda a, z: robe(a, z) * (1 if math.sin(a) > -0.55 else 0.80 + 0.2 * max(-0.55 - math.sin(a), 0)))
        for x in (-1, 1):                                          # shoulders, sleeves, hands on the hilt
            ball("shoulder", (0.30 * x, 0.0, 0.44), 0.15, steel, (1.1, 1.0, 0.8))
            ball("plate", (0.35 * x, -0.02, 0.39), 0.15, steel, (0.95, 1.0, 0.55))
            tube("sleeve", [(0.33 * x, -0.02, 0.38), (0.36 * x, -0.12, 0.14), (0.22 * x, -0.28, 0.00), (0.06 * x, -0.36, 0.03)], 0.075, ghost, taper=lambda f: 0.95 + 0.35 * math.sin(3 * f))
            ball("hand", (0.035 * x, -0.37, 0.05 + 0.03 * x), 0.048, steel)
        hood = [(0.02, 0.56), (0.15, 0.58), (0.185, 0.68), (0.19, 0.78), (0.17, 0.90), (0.115, 1.00), (0.05, 1.06), (0.004, 1.09)]
        lathe("hood", hood, ghost, 40, lambda a, z: 1 + 0.10 * max(-math.sin(a), 0) + 0.02 * math.sin(6 * a + p))
        ball("face", (0, -0.075, 0.76), 0.125, dark, (0.92, 0.95, 1.28))
        blade = [(-0.040, 0.0), (-0.036, -1.02), (0, -1.16), (0.036, -1.02), (0.040, 0.0)]
        front, back = [Vector((x, -0.40, -0.04 + z)) for x, z in blade], [Vector((x, -0.37, -0.04 + z)) for x, z in blade]
        ridge = [Vector((0, -0.415, -0.04)), Vector((0, -0.41, -1.12))]
        mesh("blade", front + back + ridge, [(0, 1, 11, 10), (1, 2, 11), (10, 11, 3, 4), (11, 2, 3), (5, 6, 7, 8, 9)], steel, smooth=False)
        tube("rim", [(x, -0.41, -0.04 + z) for x, z in blade], 0.0055, edge)
        tube("guard", [(-0.19, -0.39, -0.02), (-0.10, -0.39, -0.045), (0.10, -0.39, -0.045), (0.19, -0.39, -0.02)], 0.020, steel)
        tube("grip", [(0, -0.39, -0.04), (0, -0.39, 0.17)], 0.017, steel)
        ball("pommel", (0, -0.39, 0.19), 0.036, steel)
        shoot("guardian", i)


def shard():
    """Broken, not cut: two pieces grown together, facets of uneven width, a splintered end. Bright where two facets meet."""
    s = scene(128, 512, 2.0, 40, sun=5.0, sky=0.35, key=(0.8, -0.45, 0.6))
    s.cycles.samples = 48
    ice = matter("ice", (0.30, 0.31, 0.34), 0.14, coat=1.0, bump=0.9, grain=3.2, rim=0.30)
    edge = matter("edge", (0.8, 0.8, 0.8), 0.3, glow=0.25)
    all_, rng = hub("all"), random.Random(11)
    def splinter(name, n, wide, low, high, at, lean):
        turn = [TAU * (i + rng.uniform(-0.30, 0.30)) / n for i in range(n)]
        rows, move = [], Matrix.Translation(at) @ Matrix.Rotation(lean, 4, "Y")
        for f, w in ((0.0, 0.52), (0.10, 0.86), (0.30, 1.0), (0.52, 0.86), (0.76, 0.52), (0.92, 0.20)):
            z = low + (high - low) * f
            rows.append([move @ Vector((wide * w * rng.uniform(0.88, 1.1) * math.cos(a), wide * w * rng.uniform(0.88, 1.1) * math.sin(a),
                                        z + (rng.uniform(-0.16, 0.10) if f == 0 else rng.uniform(-0.04, 0.04)))) for a in turn])
        tip, end = move @ Vector((0.012, 0, high)), move @ Vector((0, 0, low + 0.10))
        verts = [v for row in rows for v in row] + [tip, end]
        faces = []
        for j in range(len(rows) - 1):
            for i in range(n):
                k = (i + 1) % n
                faces += [(j * n + i, j * n + k, (j + 1) * n + k), (j * n + i, (j + 1) * n + k, (j + 1) * n + i)]
        top = (len(rows) - 1) * n
        faces += [(top + i, top + (i + 1) % n, len(verts) - 2) for i in range(n)] + [((i + 1) % n, i, len(verts) - 1) for i in range(n)]
        mesh(name, verts, faces, ice, smooth=False, parent=all_)
        for i in range(n):
            tube(f"{name}{i}", [row[i] for row in rows] + [tip], 0.0060, edge, parent=all_, taper=lambda f, q=rng.uniform(0.1, 1.0), o=rng.uniform(0, 6): q * (0.55 + 0.45 * math.sin(7 * f + o)) * (1 - 0.6 * f))
    splinter("long", 6, 0.185, -0.90, 0.97, (0, 0, 0), 0.0)
    splinter("short", 5, 0.115, -0.96, 0.18, (0.085, 0.03, 0), 0.10)
    splinter("third", 4, 0.070, -0.80, -0.14, (-0.10, -0.05, 0), -0.16)
    for i in range(16):
        all_.rotation_euler = (0, 0, TAU * i / 16)
        shoot("shard", i)


def sword():
    """1.4 long; the blade broad enough to be known as one from 15 m."""
    scene(128, 512, 2.0, 64, sun=6.0, sky=0.50, key=(0.8, -0.35, 0.7))
    steel, dark, brass = matter("steel", (0.42, 0.44, 0.48), 0.26, metal=0.75, bump=0.15, grain=30), matter("dark", (0.05, 0.045, 0.045), 0.7), matter("brass", (0.30, 0.29, 0.27), 0.35, metal=0.8)
    edge, all_ = matter("edge", (0.95, 0.97, 1.0), 0.2, glow=0.55), hub()
    outline = [(-0.36, 0.105), (-0.10, 0.098), (0.30, 0.092), (0.66, 0.078), (0.82, 0.052), (0.965, 0.0)]      # height, half the width
    left, right = [Vector((-w, 0, z)) for z, w in outline], [Vector((w, 0, z)) for z, w in outline]
    front, back = [Vector((0, -0.030, z)) for z, w in outline], [Vector((0, 0.030, z)) for z, w in outline]
    n, faces = len(outline), []
    for k in range(n - 1):
        for a, b in ((0, 2), (2, 1), (1, 3), (3, 0)):             # left, right, front, back: a blade with a ridge on both sides
            faces.append((a * n + k, b * n + k, b * n + k + 1, a * n + k + 1))
    mesh("blade", left + right + front + back, faces, steel, smooth=False, parent=all_)
    for row in (left, right):
        tube("edge", row, 0.0075, edge, parent=all_)
    tube("fuller", [(0, -0.034, -0.36), (0, -0.034, 0.45)], 0.013, dark, parent=all_, taper=lambda f: 1 - 0.7 * f)
    tube("guard", [(-0.25, 0, -0.31), (-0.20, 0, -0.375), (-0.08, 0, -0.395), (0.08, 0, -0.395), (0.20, 0, -0.375), (0.25, 0, -0.31)], 0.034, brass, parent=all_, taper=lambda f: 0.75 + 0.5 * abs(2 * f - 1) ** 3)
    tube("grip", [(0, 0, -0.40), (0, 0, -0.80)], 0.030, dark, parent=all_)
    for i in range(6):
        tube("wire", [(0.032 * math.cos(a), 0.032 * math.sin(a), -0.46 - 0.05 * i - 0.02 * a / TAU) for a in [TAU * j / 12 for j in range(13)]], 0.006, brass, parent=all_)
    ball("pommel", (0, 0, -0.865), 0.062, brass, (1, 0.7, 1), parent=all_)
    for i, a in enumerate((12, 48)):
        all_.rotation_euler = (0, 0, math.radians(a))
        shoot("sword", i)


def blade():
    """A leaf-shaped blade with a cutting edge, a groove with signs in it, a guard that bends towards the point. 2.28 m fit into the picture; the point is 1.05 below its middle.
    Turned by SWAY * sin(22.5 degrees * (i - 3.5)): shaders/kit-more.hlsl, STAND, shows each where the sword has come to just that angle."""
    SWAY = 50
    def plain(name, color):                                      # only says which part this is
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        t = m.node_tree
        t.nodes.clear()
        e, o = t.nodes.new("ShaderNodeEmission"), t.nodes.new("ShaderNodeOutputMaterial")
        e.inputs[0].default_value = (*color, 1)
        t.links.new(e.outputs[0], o.inputs[0])
        return m
    outline = [(0.47, 0.140), (0.40, 0.130), (0.28, 0.118), (0.10, 0.112), (-0.10, 0.116), (-0.30, 0.127), (-0.48, 0.135), (-0.62, 0.131), (-0.74, 0.116), (-0.85, 0.090), (-0.94, 0.058), (-1.01, 0.025), (-1.05, 0.0)]
    outline = [(z0 + (z1 - z0) * i / 4, w0 + (w1 - w0) * i / 4) for (z0, w0), (z1, w1) in zip(outline, outline[1:]) for i in range(4)] + outline[-1:]
    across = [-1, -0.80, -0.36, -0.29, -0.15, 0, 0.15, 0.29, 0.36, 0.80, 1]                                # shares of half the width
    parts = ["edge", "steel", "steel", "groove", "groove", "groove", "groove", "steel", "steel", "edge"]
    signs = [[(-1, -1), (-1, 1), (1, 0.35), (-1, -0.2)], [(-1, 1), (1, -1), None, (1, 1), (0, 0)], [(0, 1), (0, -1), None, (-1, 0.5), (0, 0), (1, 0.5)], [(-1, -1), (0, 1), (1, -1)], [(1, 1), (-1, 0), (1, -1)], [(-1, 1), (-1, -1), (1, 1), (1, -1)]]
    for pass_ in ("lit", "part"):
        s = scene(256, 1024, 2.28, 48 if pass_ == "lit" else 16, sun=4.6, sky=0.30, key=(0.95, -0.62, 0.42))
        if pass_ == "lit":
            for at, power in (((-0.9, -0.25, 0.25), 2.6), ((0.1, -0.5, 1.0), 1.6)):
                light = bpy.data.objects.new("more", bpy.data.lights.new("more", "SUN"))
                light.data.energy, light.data.angle = power, 0.5
                light.rotation_euler = Vector((-at[0], -at[1], at[2])).to_track_quat("Z", "Y").to_euler()
                s.collection.objects.link(light)
            m = dict(steel=matter("steel", (0.50, 0.50, 0.50), 0.30, metal=0.80, bump=0.10, grain=14), edge=matter("edge", (0.80, 0.80, 0.80), 0.22, metal=0.7), groove=matter("groove", (0.30, 0.30, 0.30), 0.40, metal=0.7),
                     brass=matter("brass", (0.46, 0.46, 0.46), 0.30, metal=0.85, bump=0.12, grain=20), dark=matter("dark", (0.10, 0.10, 0.10), 0.6), sign=matter("sign", (0.9, 0.9, 0.9), 0.4), gem=matter("gem", (0.85, 0.85, 0.85), 0.12, coat=1.0))
        else:
            m = dict(steel=plain("steel", (0, 0, 0)), edge=plain("edge", (1, 0, 0)), groove=plain("groove", (0, 1, 0)), brass=plain("brass", (0, 0, 0)), dark=plain("dark", (0, 0, 0)), sign=plain("sign", (0, 0, 1)), gem=plain("gem", (0, 0, 1)))
        all_ = hub()
        def deep(q, z):                                          # how far the front stands out at this share of the width
            f, g = min((z + 1.05) / 1.1, 1), min(max((z + 0.72) / 0.40, 0), 1)
            thick, ends = 0.030 * (0.12 + 0.88 * f * (2 - f)), g * g * (3 - 2 * g)                          # the groove runs out where the point begins
            a = abs(q)
            if a > 0.80:
                return thick * 0.42 * (1 - a) / 0.20
            if a > 0.36:
                return thick * (0.42 + 0.58 * (0.80 - a) / 0.44)
            return thick * (1 - 0.55 * ends * min((0.36 - a) / 0.16, 1))
        for side in (-1, 1):
            verts = [Vector((q * w, side * deep(q, z), z)) for z, w in outline for q in across]
            n, faces = len(across), {}
            for j in range(len(outline) - 1):
                for i in range(n - 1):
                    faces.setdefault(parts[i], []).append((j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i))
            for name, some in faces.items():
                mesh(name, verts, some, m[name], smooth=False, parent=all_)
        for k, sign in enumerate(signs):                         # a sign is strokes between points, x and z from -1 to 1
            at, strokes = 0.315 - 0.140 * k, [[]]
            for q in sign:
                strokes.append([]) if q is None else strokes[-1].append((0.0215 * q[0], -deep(0, at) - 0.004, at + 0.046 * q[1]))
            for line in strokes:
                tube("sign", line, 0.0055, m["sign"], parent=all_)
        quillon = [(x, 0, 0.500 - 0.075 * (abs(x) / 0.215) ** 2.2) for x in [-0.215 + 0.43 * i / 24 for i in range(25)]]
        tube("guard", quillon, 0.030, m["brass"], parent=all_, taper=lambda f: 0.62 + 0.62 * (1 - abs(2 * f - 1)) ** 1.5 + 0.40 * max(abs(2 * f - 1) - 0.80, 0) / 0.2)
        for x in (-1, 1):
            ball("end", (0.213 * x, 0, 0.424), 0.030, m["brass"], (0.9, 0.9, 1.15), parent=all_)
            tube("wing", [(0.05 * x, 0, 0.505), (0.075 * x, 0, 0.545), (0.110 * x, 0, 0.568), (0.150 * x, 0, 0.574)], 0.013, m["brass"], parent=all_, taper=lambda f: 1.15 - 0.85 * f)
        lathe("block", [(0.001, 0.415), (0.030, 0.430), (0.052, 0.475), (0.056, 0.510), (0.040, 0.550), (0.026, 0.575)], m["brass"], 24, parent=all_)
        ball("gem", (0, -0.044, 0.492), 0.027, m["gem"], (0.9, 0.62, 1.35), parent=all_)
        lathe("grip", [(0.024, 0.56), (0.027, 0.62), (0.030, 0.69), (0.026, 0.77), (0.022, 0.83)], m["dark"], 20, parent=all_)
        for i in range(9):
            tube("wire", [(0.0300 * math.cos(a), 0.0300 * math.sin(a), 0.590 + 0.027 * i + 0.013 * a / TAU) for a in [TAU * j / 14 for j in range(15)]], 0.0048, m["brass"], parent=all_)
        lathe("pommel", [(0.022, 0.825), (0.036, 0.842), (0.030, 0.856), (0.050, 0.880), (0.060, 0.912), (0.050, 0.944), (0.024, 0.968), (0.016, 0.985), (0.012, 1.010), (0.001, 1.045)], m["brass"], 28, parent=all_)
        ball("gem", (0, -0.050, 0.912), 0.021, m["gem"], (1, 0.6, 1), parent=all_)
        for i in range(8):
            all_.rotation_euler = (0, 0, math.radians(SWAY * math.sin(math.radians(22.5 * (i - 3.5)))))
            shoot(f"blade-{pass_}", i)


for n in NAMES:
    dict(blade=blade, sword=sword, shard=shard, berry=berry, link=link, grasp=grasp, feather=feather, guardian=guardian)[n]()
