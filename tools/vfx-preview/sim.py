# SPDX-License-Identifier: MIT
"""Runs a cooked mod's VFX tick by tick on the GPU and hands back what the game would be told to draw.

Kiln's own test harness does the work (native/services/vfx/shaders/test in a Kiln checkout): the real cooked modules, with this mod's
hook shaders linked in, on real dispatches. Nothing here re-implements a particle. KILN_SRC names the checkout and KILN_OUT the folder
with libvfxgpu (build.sh beside this file). KILN_GAME stays unset: no game file is read.
"""
import os
import struct
import sys
from pathlib import Path

import numpy as np

os.environ.pop("KILN_GAME", None)
SRC = Path(os.environ["KILN_SRC"])
sys.path.insert(0, str(SRC / "native/services/vfx/shaders/test"))
sys.path.insert(0, str(SRC / "tools/vfxcook"))
sys.path.insert(0, str(SRC / "tools/kfc"))
# Until Kiln's own Vulkan runner can draw and runs on macOS, the copies in kiln-patched/ stand in (build.sh picks the same way).
if "vg_cmd_pass_begin" not in (SRC / "native/services/vfx/shaders/gpu/vfxgpu.cpp").read_text():
    sys.path.insert(0, str(Path(__file__).resolve().parent / "kiln-patched"))

import gpu  # noqa: E402
import harness  # noqa: E402
import kfc.contenthash  # noqa: E402
from cooked import Cooked, blob_name  # noqa: E402
from harness import KU  # noqa: E402

# Kiln's two meshes at the places its harness leaves for them: 1 faces the eye, 2 lies flat. The renderer knows both by these numbers.
MESH = {"quad": 1, "quad-xz": 2}
MESHES = [(0, 0, 0, 0, 0.0)] + [(0, 0, 6, 4, 0.7071)] * 2

# A module is parsed once, not once per particle block.
_sims = {}
_Sim = harness.Sim


def _cached(code):
    key = bytes(code)
    if key not in _sims:
        _sims[key] = _Sim(code)
    return _sims[key]


harness.Sim = _cached

RECORD = 176
CAP = 16384
KU_CAMERA_WORLD = 0x2a4
KU_CAMERA_POS = 0x294


class Bank:
    """A cooked mod: its effects by name and its textures by slot (slot 0 is plain white)."""

    def __init__(self, folder, device=None):
        # the cook has checked every file against its name; doing it again here takes 20 s, and nobody reads the answer
        kfc.contenthash.content_hash = lambda data: None
        self.cooked = Cooked(folder)
        self.cooked.problems.clear()
        # the report writes a hash's words without leading zeros, the harness looks them up with them
        self.cooked.blobs = {"-".join([k.split("-")[0], *(w.zfill(8) for w in k.split("-")[1:])]): v for k, v in self.cooked.blobs.items()}
        self.textures = []
        for meta, _, t in self.cooked.by_type("keen::RenderTextureResource"):
            data = self.cooked.blobs[blob_name(t["content"]["hash"])]
            self.cooked.slots[meta["guid"]] = len(self.textures) + 1
            self.textures.append(dict(width=t["width"], height=t["height"], levels=t["levelCount"], format=t["format"], data=data))
        self.meshes = {r["guid"]: MESH[r["what"].split()[-1]] for r, _, _ in self.cooked.by_type("keen::VfxMeshResource")}
        self.effects = {}
        for meta, _, v in self.cooked.by_type("keen::VfxResource"):
            info = self.cooked.names[meta["guid"]]
            self.effects[info["name"]] = v
        # part of the Vulkan device's name
        self.device = device or os.environ.get("KILN_VFX_DEVICE") or ("Apple" if sys.platform == "darwin" else "NVIDIA")

    def start(self, names):
        """Pipelines for the effects a score plays: the harness wants every module up front."""
        codes = {}
        for n in names:
            for e in self.cooked.entries(self.effects[n])[0]:
                codes[bytes(e.code)] = True
        self.gpu = gpu.start(self.device, list(codes), int(os.environ.get("KILN_VFX_VALIDATE") or 0))

    def play(self, name, position, rotation=(0, 0, 0, 1), scale=1.0, params=None, seed=1):
        return Play(self, name, position, rotation, scale, params or {}, seed)


class Play:
    def __init__(self, bank, name, position, rotation, scale, params, seed):
        v = bank.effects[name]
        entries, data = bank.cooked.entries(v)
        data = bytearray(data)
        for x in v["meshes"]:
            struct.pack_into("<I", data, x["patchPoint"]["resourceDataRange"]["start"], bank.meshes[x["mesh"]])
        self.name = name
        self.w = gpu.GpuWorld(entries, resource=bytes(data), meshes=MESHES, cap=CAP, light_cap=8, position=tuple(position), seed=seed)
        self.w.set_instance(position=tuple(position), flags=1, scale=(scale,) * 3, orientation=tuple(rotation))
        if params:
            self.w.set_play(**params)
        self.position, self.rotation, self.scale = tuple(position), tuple(rotation), scale
        self.age = 0.0
        self.kill = v["killTimeInSeconds"]
        self.cull = (v["cullingDistanceMin"], v["cullingDistanceMax"])
        self.stopped = False
        self.peak = 0

    def move(self, position, rotation=None):
        self.position = tuple(position)
        if rotation is not None:
            self.rotation = tuple(rotation)
        self.w.set_instance(position=self.position, flags=0 if self.stopped else 1, scale=(self.scale,) * 3, orientation=self.rotation)

    def stop(self):
        self.stopped = True
        self.w.set_instance(position=self.position, flags=0, scale=(self.scale,) * 3, orientation=self.rotation)

    def tick(self, eye, look):
        u = self.w.buf[(1, 0)]
        for i in range(4):
            u.put_f32(KU["camera_orientation"] + 4 * i, look[i])
        for i in range(3):
            u.put_f32(KU_CAMERA_POS + 4 * i, eye[i])
            u.put_u32(KU_CAMERA_WORLD + 4 * i, int(round(eye[i] * 131072.0)) & 0xffffffff)
        self.w.tick(shuffle=False)
        self.age += 1 / 60
        n = self.w.counter(self.w.draw_counters["count"])
        nl = self.w.counter(self.w.draw_counters["light"])
        self.peak = max(self.peak, n)
        far = np.linalg.norm(np.subtract(self.position, eye)) > self.cull[1]
        if far:
            n = nl = 0   # the game drops the whole effect past its culling distance
        recs = np.frombuffer(self.w.buf[harness.TRANSPARENT[3]].data, dtype=np.uint8, count=n * RECORD).reshape(n, RECORD).copy()
        lights = np.frombuffer(self.w.buf[harness.LIGHTS].data, dtype=np.uint8, count=nl * 52).reshape(nl, 52).copy()
        return recs, [_light(b) for b in lights]

    @property
    def alive(self):
        return any(self.w.counter(self.w.active_counter(c)) for c in self.w.chunks)

    def close(self):
        self.w.close()


def _light(raw):
    b = raw.tobytes()
    x, y, z = struct.unpack_from("<3f", b, 0)
    r2, r, g, red, _, blue = struct.unpack_from("<6e", b, 12)
    flags = struct.unpack_from("<I", b, 44)[0]
    return dict(pos=(x, y, z), radius=r, color=(red, g, blue), fog=1 - ((flags >> 8) & 255) / 255)
