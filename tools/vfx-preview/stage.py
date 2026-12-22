# SPDX-License-Identifier: MIT
"""Draws one frame of the preview stage, off screen, with the Vulkan library the simulation runs on (libvfxgpu), so one version
serves Linux and macOS. The shaders are in shaders.py; glslangValidator compiles them at start."""
import ctypes
import hashlib
import math
import os
import shutil
import struct
import subprocess
import tempfile
from pathlib import Path

import numpy as np

import shaders
import sim  # noqa: F401  (puts Kiln's harness, or the copy beside this file, on the path)

import gpu

NEAR = 0.1
BC7 = {"BC7_srgb_block": 146, "BC7_unorm_block": 145}    # VkFormat
RGBA8, RGBA16F, D32F = 37, 97, 126
UNIFORM, STORAGE, IMAGE, SAMPLER = 6, 7, 2, 0            # VkDescriptorType
IMMUTABLE = 2                                            # vg_layout's flag for the library's own sampler: linear, clamped
GREATER, ALWAYS = 4, 7                                   # VkCompareOp
# per target: enable, source colour, destination colour, source alpha, destination alpha (VkBlendFactor)
OPAQUE = (0, 0, 0, 0, 0)
PREMULTIPLIED = (1, 1, 7, 1, 7)
BY_CONSTANT = (1, 10, 11, 10, 11)
DRAW_MS = 20000                                          # a frame's submit: large pictures with much overdraw take a while
SKIES = {
    # sun direction, strength, sun colour, haze, ambient, haze colour, zenith. "day" follows captures of the game: hazy and warm grey.
    "day": dict(sun=(0.45, 0.62, -0.38), power=1.55, color=(1.0, 0.93, 0.80), haze=0.0017, ambient=(0.42, 0.47, 0.55), fog=(0.52, 0.53, 0.52), zenith=(0.24, 0.36, 0.56)),
    "night": dict(sun=(0.3, 0.7, -0.4), power=0.10, color=(0.55, 0.68, 1.0), haze=0.0014, ambient=(0.045, 0.055, 0.085), fog=(0.030, 0.038, 0.056), zenith=(0.008, 0.011, 0.022)),
}


def axes(q):
    x, y, z, w = q
    return ((1 - 2 * (y * y + z * z), 2 * (x * y + w * z), 2 * (x * z - w * y)),
            (2 * (x * y - w * z), 1 - 2 * (x * x + z * z), 2 * (y * z + w * x)),
            (2 * (x * z + w * y), 2 * (y * z - w * x), 1 - 2 * (x * x + y * y)))


def compile_glsl(kind, text, folder):
    """SPIR-V of one stage, "vert" or "frag"; kept beside libvfxgpu, so that the same text is compiled once."""
    kept = Path(os.environ["KILN_OUT"]) / "glsl" / f"{hashlib.sha256((kind + text).encode()).hexdigest()}.spv"
    if kept.exists():
        return kept.read_bytes()
    tool = os.environ.get("GLSLANG") or shutil.which("glslangValidator") or "/opt/homebrew/bin/glslangValidator"
    out = Path(folder) / f"shader.{kind}.spv"
    r = subprocess.run([tool, "-V", "--target-env", "vulkan1.2", "--stdin", "-S", kind, "-o", str(out)], input=text, capture_output=True, text=True)
    if r.returncode:
        raise SystemExit(f"glslangValidator, {kind} shader:\n{r.stdout}{r.stderr}")
    kept.parent.mkdir(exist_ok=True)
    fresh = kept.with_suffix(f".{os.getpid()}")
    shutil.copyfile(out, fresh)
    fresh.replace(kept)
    return kept.read_bytes()


class Buf:
    """A buffer the host writes, grown when what goes in no longer fits."""

    def __init__(self, size, read=False):
        self.id, self.view = gpu.GPU.buffer(size, read)
        self.size = size
        self.bound = []   # (layout, binding)

    def bind(self, layout, binding):
        gpu.GPU.ok(gpu.GPU.lib.vg_bind_buffer(layout, 0, binding, self.id), "bind buffer")
        self.bound.append((layout, binding))

    def put(self, data):
        data = memoryview(np.ascontiguousarray(data)).cast("B")
        if len(data) > self.size:
            self.view.release()
            gpu.GPU.lib.vg_buffer_free(self.id)
            self.size = max(len(data), self.size * 2)
            self.id, self.view = gpu.GPU.buffer(self.size)
            for layout, binding in self.bound:
                gpu.GPU.ok(gpu.GPU.lib.vg_bind_buffer(layout, 0, binding, self.id), "bind buffer")
        self.view[:len(data)] = data


class Stage:
    def __init__(self, width, height, sky="day", centre=(0, 0, 0), people=(), seed=5):
        self.w, self.h, self.sky, self.centre = width, height, SKIES[sky], centre
        g = gpu.GPU      # started by the bank
        lib = g.lib
        if not hasattr(lib, "vg_cmd_pass_begin"):
            raise SystemExit(f"{gpu.OUT / gpu.LIBRARY} is older than this previewer: build it again with build.sh")
        lib.vg_graphics_pipeline.argtypes = [ctypes.c_int, ctypes.c_char_p, ctypes.c_size_t, ctypes.c_char_p, ctypes.c_char_p, ctypes.c_size_t, ctypes.c_char_p, ctypes.c_int,
                                             ctypes.POINTER(ctypes.c_int), ctypes.POINTER(ctypes.c_int), ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int,
                                             ctypes.POINTER(ctypes.c_double)]
        self.info = g.info.split(";")[0]
        self._targets()
        self.ubo = Buf(46 * 16)
        self.records = Buf(4096 * sim.RECORD)
        self.final_ubo = Buf(16 + 48 * 16)
        with tempfile.TemporaryDirectory() as folder:
            self._programs(folder)
        self._land()
        self.mesh = self.places = None
        self._props(people, seed)

    def set(self, sky, centre, people=(), seed=5):
        """Another score on the same stage."""
        self.sky, self.centre = SKIES[sky], centre
        self._props(people, seed)

    def _image(self, w, h, fmt, bytes_per_pixel, kind, pixels=None):
        return gpu.GPU.ok(gpu.GPU.lib.vg_image(w, h, 1, fmt, bytes_per_pixel, kind, pixels), "image")

    def _targets(self):
        self.hdr = self._image(self.w, self.h, RGBA16F, 8, 3)
        self.depth = self._image(self.w, self.h, D32F, 4, 4)
        self.mips = []
        w, h = self.w, self.h
        for _ in range(6):
            w, h = max(w // 2, 2), max(h // 2, 2)
            self.mips.append((self._image(w, h, RGBA16F, 8, 3), w, h))
        self.ldr = self._image(self.w, self.h, RGBA8, 4, 1)
        self.readback = Buf(self.w * self.h * 4, read=True)

    def _layout(self, *bindings, push=0):
        """bindings: (type, count, flags), numbered in this order."""
        return gpu.GPU.layout([list(bindings)], push)

    def _pipeline(self, layout, vs, fs, folder, target=RGBA16F, blend=OPAQUE, depth=0, compare=ALWAYS, write=False):
        v, f = compile_glsl("vert", vs, folder), compile_glsl("frag", fs, folder)
        ms = ctypes.c_double()
        p = gpu.GPU.lib.vg_graphics_pipeline(layout, v, len(v), b"main", f, len(f), b"main", 1, (ctypes.c_int * 1)(target), (ctypes.c_int * 5)(*blend),
                                             depth, compare, int(write), 0, 0, ctypes.byref(ms))
        return gpu.GPU.ok(p, "graphics pipeline")

    def _bind_image(self, layout, binding, image, element=0):
        gpu.GPU.ok(gpu.GPU.lib.vg_bind_image(layout, 0, binding, element, image), "bind image")

    def _programs(self, folder):
        uniform, storage, image, sampler = (UNIFORM, 1, 0), (STORAGE, 1, 0), (IMAGE, 1, 0), (SAMPLER, 1, IMMUTABLE)
        scene = dict(folder=folder, depth=D32F)
        self.sky_set = self._layout(uniform)
        self.sky_p = self._pipeline(self.sky_set, shaders.SKY_VS, shaders.SKY_FS, **scene)
        self.ground_set = self._layout(uniform, storage)
        self.ground_p = self._pipeline(self.ground_set, shaders.GROUND_VS, shaders.GROUND_FS, compare=GREATER, write=True, **scene)
        self.prop_set = self._layout(uniform, storage, storage)
        self.prop_p = self._pipeline(self.prop_set, shaders.PROP_VS, shaders.PROP_FS, compare=GREATER, write=True, **scene)
        for layout in (self.sky_set, self.ground_set, self.prop_set):
            self.ubo.bind(layout, 0)
        # bloom: one set per pass, since a set can't change between the draws of one command buffer
        self.down_sets = [self._layout(image, sampler, push=8) for _ in self.mips]
        self.up_sets = [self._layout(image, sampler, push=8) for _ in self.mips[1:]]
        for layout, source in zip(self.down_sets, [self.hdr] + [m for m, _, _ in self.mips]):
            self._bind_image(layout, 0, source)
        for layout, (source, _, _) in zip(self.up_sets, self.mips[1:]):
            self._bind_image(layout, 0, source)
        self.down_p = self._pipeline(self.down_sets[0], shaders.SCREEN_VS, shaders.DOWN_FS, folder)
        self.up_p = self._pipeline(self.up_sets[0], shaders.SCREEN_VS, shaders.UP_FS, folder, blend=BY_CONSTANT)
        self.final_set = self._layout(image, image, sampler, uniform)
        self._bind_image(self.final_set, 0, self.hdr)
        self._bind_image(self.final_set, 1, self.mips[0][0])
        self.final_ubo.bind(self.final_set, 3)
        self.final_p = self._pipeline(self.final_set, shaders.SCREEN_VS, shaders.FINAL_FS, folder, target=RGBA8)

    def _land(self):
        n = 420
        g = np.linspace(-1, 1, n, dtype=np.float32)
        verts = np.stack(np.meshgrid(g, g), -1).reshape(-1, 2)
        i = np.arange(n * n, dtype=np.uint32).reshape(n, n)
        idx = np.stack([i[:-1, :-1], i[1:, :-1], i[1:, 1:], i[1:, 1:], i[:-1, 1:], i[:-1, :-1]], -1).reshape(-1)
        self.land = Buf(verts.nbytes)
        self.land.put(verts)
        self.land.bind(self.ground_set, 1)
        self.land_index = Buf(idx.nbytes)
        self.land_index.put(idx)
        self.land_n = len(idx)

    def _props(self, people, seed):
        def solid(points, faces):
            out = []
            for f in faces:
                a, b, c = (np.array(points[k], dtype=np.float32) for k in f)
                n = np.cross(b - a, c - a)
                n = n / (np.linalg.norm(n) + 1e-9)
                mid = (a + b + c) / 3 - np.array([0, 0.5, 0])
                n = n if n @ mid >= 0 else -n
                out += [np.concatenate([v, n]) for v in (a, b, c)]
            return np.array(out, dtype=np.float32)
        box = [(x, y, z) for x in (-0.5, 0.5) for y in (0, 1) for z in (-0.5, 0.5)]
        quads = [(0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5)]
        cube = solid(box, [t for q in quads for t in (q[:3], (q[2], q[3], q[0]))])
        ring = [(0.5 * math.cos(a), 0, 0.5 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 9)]
        cone = solid(ring + [(0, 1, 0)], [(i, i + 1, 9) for i in range(8)])
        rnd = np.random.default_rng(seed)
        cx, _, cz = self.centre
        boxes, cones = [], []
        for x, z, yaw in people:
            boxes.append((x, z, yaw, 0, 0.46, 1.45, 0.30, 2))
            boxes.append((x, z, yaw, 1.48, 0.26, 0.30, 0.26, 3))
        for a, r in ((0.6, 48), (2.4, 58), (4.1, 95)):
            boxes.append((cx + r * math.cos(a), cz + r * math.sin(a), a, -0.5, 7, 4.5, 9, 3))
        n = 0
        while n < 900:
            r, a = 380 * math.sqrt(rnd.random()), rnd.random() * 2 * math.pi
            x, z = cx + r * math.cos(a), cz + r * math.sin(a)
            if r < 27 or math.sin(x * 0.043) + math.cos(z * 0.051 + x * 0.02) < 0.35 or any(math.hypot(x - p[0], z - p[1]) < 14 for p in people):
                n += 0.2
                continue
            t = 6 + 8 * rnd.random()
            boxes.append((x, z, 0, 0, 0.4, t * 0.4, 0.4, 1))
            cones.append((x, z, rnd.random() * 6, t * 0.16, t * 0.45, t * 0.9, t * 0.45, 0))
            n += 1
        mesh = np.concatenate([cube, cone])
        places = np.array(boxes + cones, dtype=np.float32)
        if self.mesh is None:
            self.mesh, self.places = Buf(mesh.nbytes), Buf(places.nbytes)
            self.mesh.bind(self.prop_set, 1)
            self.places.bind(self.prop_set, 2)
        self.mesh.put(mesh)
        self.places.put(places)
        # (vertices, instances, first vertex, first instance)
        self.props = [(len(cube), len(boxes), 0, 0), (len(cone), len(cones), len(cube), len(boxes))]

    def textures(self, bank):
        """The cooked textures as one array the sprite shader indexes by slot; slot 0 is plain white."""
        if not hasattr(bank, "images"):     # uploaded once, whatever the number of stages
            bank.images = self._upload(bank.textures)
        slots = bank.images
        self.sprite_set = self._layout((UNIFORM, 1, 0), (STORAGE, 1, 0), (IMAGE, 1, 0), (SAMPLER, 1, IMMUTABLE), (IMAGE, len(slots), 1))
        self.ubo.bind(self.sprite_set, 0)
        self.records.bind(self.sprite_set, 1)
        self._bind_image(self.sprite_set, 2, self.depth)
        for element, image in enumerate(slots):
            self._bind_image(self.sprite_set, 4, image, element)
        fs = shaders.SPRITE_FS.replace("#version 460\n", f"#version 460\n#define TEXTURES {len(slots)}\n", 1)
        with tempfile.TemporaryDirectory() as folder:
            self.sprite_p = self._pipeline(self.sprite_set, shaders.SPRITE_VS, fs, folder, blend=PREMULTIPLIED)

    def _upload(self, textures):
        g, lib = gpu.GPU, gpu.GPU.lib
        slots = [self._image(1, 1, RGBA8, 4, 0, ctypes.c_char_p(b"\xff\xff\xff\xff"))]
        for t in textures:
            w, h, size = t["width"], t["height"], 0
            for _ in range(t["levels"]):
                size += ((w + 3) // 4) * ((h + 3) // 4) * 16
                w, h = max(w // 2, 1), max(h // 2, 1)
            slots.append(g.ok(lib.vg_image_bc7(t["width"], t["height"], BC7[t["format"]], t["levels"], bytes(t["data"][:size]), size), "texture"))
        return slots

    def frame(self, t, view, records, lights, dig, effects, bloom=0.10):
        """view: (position, quaternion, vertical fov in degrees). dig: crater radius, depth, sear radius, sear depth, scorch.
        effects: kiln.screen's GPU rows (6 vec4 each). Returns H x W x 3, 8 bit."""
        eye, q, fov = view
        ax = axes(q)
        f = 1 / math.tan(math.radians(fov) / 2)
        s = self.sky
        sun = np.array(s["sun"]) / np.linalg.norm(s["sun"])
        lights = sorted(lights, key=lambda l: -max(l["color"]) * l["radius"])[:16]
        rows = [(*eye, t), (*ax[0], 0), (*ax[1], 0), (*ax[2], 0), (f * self.h / self.w, f, NEAR, self.w / self.h),
                (*sun, s["power"]), (*s["color"], s["haze"]), (*s["ambient"], 0), (*s["fog"], 0), (*s["zenith"], 0),
                (*self.centre, dig[0]), (dig[1], dig[2], dig[3], dig[4]), (len(lights), 0, 0, 0)]
        rows += [(*l["pos"], l["radius"]) for l in lights] + [(0, 0, 0, 0)] * (16 - len(lights))
        rows += [(*l["color"], 0) for l in lights] + [(0, 0, 0, 0)] * (16 - len(lights))
        self.ubo.put(np.array(rows, dtype=np.float32))
        fx = np.zeros((48, 4), np.float32)
        if effects:
            used = np.array(effects, dtype=np.float32).reshape(-1, 4)
            fx[:len(used)] = used
        self.final_ubo.put(np.frombuffer(struct.pack("<3fi", self.w, self.h, bloom, len(effects)) + fx.tobytes(), np.uint8))
        if len(records):
            words = records.view(np.float32).reshape(len(records), 44)
            # Far to near, and sprites at the same distance in the order the simulation wrote them: a black disc and the corona on the
            # same spot rely on it. Within one dispatch that order is the GPU's threads', so a few pixels can differ by 1 between runs.
            order = np.argsort(-np.einsum("ij,ij->i", words[:, 11:14], words[:, 11:14]), kind="stable")
            self.records.put(records[order])

        lib = gpu.GPU.lib
        black, share = (ctypes.c_float * 4)(), (ctypes.c_float * 4)(0.62, 0.62, 0.62, 0.62)
        gpu.GPU.begin()
        self._pass(self.hdr, depth=self.depth, clear=black)
        lib.vg_cmd_draw(self.sky_p, self.sky_set, 3, 1, 0, 0)
        lib.vg_cmd_draw_indexed(self.ground_p, self.ground_set, self.land_index.id, self.land_n, 1)
        for part in self.props:
            lib.vg_cmd_draw(self.prop_p, self.prop_set, *part)
        lib.vg_cmd_pass_end()
        if len(records):
            lib.vg_cmd_sample(self.depth)    # no depth attachment here: the sprites read it
            self._pass(self.hdr, keep=True, clear=black)
            lib.vg_cmd_draw(self.sprite_p, self.sprite_set, 6, len(records), 0, 0)
            lib.vg_cmd_pass_end()
        lib.vg_cmd_sample(self.hdr)

        w, h = self.w, self.h
        for layout, (mip, mw, mh) in zip(self.down_sets, self.mips):
            self._pass(mip, clear=black)
            self._texel(layout, w, h)
            lib.vg_cmd_draw(self.down_p, layout, 3, 1, 0, 0)
            lib.vg_cmd_pass_end()
            lib.vg_cmd_sample(mip)
            w, h = mw, mh
        for i in range(len(self.mips) - 1, 0, -1):
            _, mw, mh = self.mips[i]
            target = self.mips[i - 1][0]
            self._pass(target, keep=True, clear=black)
            lib.vg_cmd_blend_constants(share)
            self._texel(self.up_sets[i - 1], mw, mh)
            lib.vg_cmd_draw(self.up_p, self.up_sets[i - 1], 3, 1, 0, 0)
            lib.vg_cmd_pass_end()
            lib.vg_cmd_sample(target)
        self._pass(self.ldr, clear=black)
        lib.vg_cmd_draw(self.final_p, self.final_set, 3, 1, 0, 0)
        lib.vg_cmd_pass_end()
        lib.vg_cmd_copy_image(self.ldr, self.readback.id)
        gpu.GPU.submit(DRAW_MS)
        # out of the card's memory in one piece first: picking bytes from it one by one takes a second per picture
        pixels = bytes(memoryview(self.readback.view)[:self.w * self.h * 4])
        return np.frombuffer(pixels, dtype=np.uint8).reshape(self.h, self.w, 4)[:, :, :3].copy()

    def _pass(self, color, depth=-1, keep=False, clear=None):
        gpu.GPU.lib.vg_cmd_pass_begin(1, (ctypes.c_int * 1)(color), depth, int(keep), clear)

    def _texel(self, layout, w, h):
        gpu.GPU.lib.vg_cmd_push(layout, struct.pack("<2f", 1 / w, 1 / h), 8)
