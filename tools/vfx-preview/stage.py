# SPDX-License-Identifier: MIT
"""Draws one frame of the preview stage, off screen (EGL, OpenGL 4.6 with bindless textures)."""
import ctypes
import math
import os

os.environ.setdefault("PYOPENGL_PLATFORM", "egl")
import numpy as np  # noqa: E402
from OpenGL import EGL, GL  # noqa: E402
from OpenGL.EGL.EXT.device_enumeration import eglQueryDevicesEXT  # noqa: E402
from OpenGL.EGL.EXT.platform_base import eglGetPlatformDisplayEXT  # noqa: E402
from OpenGL.GL.ARB.bindless_texture import glGetTextureHandleARB, glMakeTextureHandleResidentARB  # noqa: E402

from OpenGL.raw.GL.VERSION.GL_1_3 import glCompressedTexImage2D  # noqa: E402  (PyOpenGL's own wrapper can't take bytes)

import shaders  # noqa: E402

NEAR = 0.1
BC7 = {"BC7_srgb_block": 0x8E8D, "BC7_unorm_block": 0x8E8C}   # COMPRESSED_SRGB_ALPHA_BPTC_UNORM, COMPRESSED_RGBA_BPTC_UNORM
SKIES = {
    # sun direction, strength, sun colour, haze, ambient, haze colour, zenith. "day" follows captures of the game: hazy and warm grey.
    "day": dict(sun=(0.45, 0.62, -0.38), power=1.55, color=(1.0, 0.93, 0.80), haze=0.0017, ambient=(0.42, 0.47, 0.55), fog=(0.52, 0.53, 0.52), zenith=(0.24, 0.36, 0.56)),
    "night": dict(sun=(0.3, 0.7, -0.4), power=0.10, color=(0.55, 0.68, 1.0), haze=0.0014, ambient=(0.045, 0.055, 0.085), fog=(0.030, 0.038, 0.056), zenith=(0.008, 0.011, 0.022)),
}


def program(vs, fs):
    p = GL.glCreateProgram()
    for kind, text in ((GL.GL_VERTEX_SHADER, vs), (GL.GL_FRAGMENT_SHADER, fs)):
        s = GL.glCreateShader(kind)
        GL.glShaderSource(s, text)
        GL.glCompileShader(s)
        if not GL.glGetShaderiv(s, GL.GL_COMPILE_STATUS):
            raise SystemExit(GL.glGetShaderInfoLog(s).decode())
        GL.glAttachShader(p, s)
    GL.glLinkProgram(p)
    if not GL.glGetProgramiv(p, GL.GL_LINK_STATUS):
        raise SystemExit(GL.glGetProgramInfoLog(p).decode())
    return p


def axes(q):
    x, y, z, w = q
    return ((1 - 2 * (y * y + z * z), 2 * (x * y + w * z), 2 * (x * z - w * y)),
            (2 * (x * y - w * z), 1 - 2 * (x * x + z * z), 2 * (y * z + w * x)),
            (2 * (x * z + w * y), 2 * (y * z - w * x), 1 - 2 * (x * x + y * y)))


class Stage:
    def __init__(self, width, height, sky="day", centre=(0, 0, 0), people=(), seed=5, device=0):
        self.w, self.h, self.sky, self.centre = width, height, SKIES[sky], centre
        devs = (EGL.EGLDeviceEXT * 8)()
        n = EGL.EGLint()
        eglQueryDevicesEXT(8, devs, ctypes.byref(n))
        d = eglGetPlatformDisplayEXT(0x313F, devs[device], None)
        EGL.eglInitialize(d, EGL.EGLint(), EGL.EGLint())
        EGL.eglBindAPI(EGL.EGL_OPENGL_API)
        cfg, k = (EGL.EGLConfig * 1)(), EGL.EGLint()
        EGL.eglChooseConfig(d, (EGL.EGLint * 3)(EGL.EGL_SURFACE_TYPE, EGL.EGL_PBUFFER_BIT, EGL.EGL_NONE), cfg, 1, k)
        ctx = EGL.eglCreateContext(d, cfg[0] if k.value else None, EGL.EGL_NO_CONTEXT, (EGL.EGLint * 7)(0x3098, 4, 0x30FB, 6, 0x30FD, 1, EGL.EGL_NONE))
        EGL.eglMakeCurrent(d, EGL.EGL_NO_SURFACE, EGL.EGL_NO_SURFACE, ctx)
        self.info = GL.glGetString(GL.GL_RENDERER).decode()
        GL.glClipControl(GL.GL_LOWER_LEFT, GL.GL_ZERO_TO_ONE)
        self.vao0 = GL.glGenVertexArrays(1)
        self.p = dict(ground=program(shaders.GROUND_VS, shaders.GROUND_FS), prop=program(shaders.PROP_VS, shaders.PROP_FS),
                      sky=program(shaders.SKY_VS, shaders.SKY_FS), sprite=program(shaders.SPRITE_VS, shaders.SPRITE_FS),
                      down=program(shaders.SCREEN_VS, shaders.DOWN_FS), up=program(shaders.SCREEN_VS, shaders.UP_FS),
                      final=program(shaders.SCREEN_VS, shaders.FINAL_FS))
        self._targets()
        self._land()
        self._props(people, seed)
        self.ubo, self.records, self.handles = GL.glGenBuffers(3)

    def set(self, sky, centre, people=(), seed=5):
        """Another score on the same stage."""
        self.sky, self.centre = SKIES[sky], centre
        for v, _, _ in self.props:
            GL.glDeleteVertexArrays(1, [v])
        self._props(people, seed)

    def _tex(self, w, h, fmt, filt=GL.GL_LINEAR):
        t = GL.glGenTextures(1)
        GL.glBindTexture(GL.GL_TEXTURE_2D, t)
        GL.glTexStorage2D(GL.GL_TEXTURE_2D, 1, fmt, w, h)
        for k, v in ((GL.GL_TEXTURE_MIN_FILTER, filt), (GL.GL_TEXTURE_MAG_FILTER, filt), (GL.GL_TEXTURE_WRAP_S, GL.GL_CLAMP_TO_EDGE), (GL.GL_TEXTURE_WRAP_T, GL.GL_CLAMP_TO_EDGE)):
            GL.glTexParameteri(GL.GL_TEXTURE_2D, k, v)
        return t

    def _fbo(self, *colors, depth=None):
        f = GL.glGenFramebuffers(1)
        GL.glBindFramebuffer(GL.GL_FRAMEBUFFER, f)
        for i, c in enumerate(colors):
            GL.glFramebufferTexture2D(GL.GL_FRAMEBUFFER, GL.GL_COLOR_ATTACHMENT0 + i, GL.GL_TEXTURE_2D, c, 0)
        if depth is not None:
            GL.glFramebufferTexture2D(GL.GL_FRAMEBUFFER, GL.GL_DEPTH_ATTACHMENT, GL.GL_TEXTURE_2D, depth, 0)
        assert GL.glCheckFramebufferStatus(GL.GL_FRAMEBUFFER) == GL.GL_FRAMEBUFFER_COMPLETE
        return f

    def _targets(self):
        self.hdr = self._tex(self.w, self.h, GL.GL_RGBA16F)
        self.depth = self._tex(self.w, self.h, GL.GL_DEPTH_COMPONENT32F, GL.GL_NEAREST)
        self.scene = self._fbo(self.hdr, depth=self.depth)
        self.particles = self._fbo(self.hdr)     # no depth attachment: the sprites read it
        self.mips = []
        w, h = self.w, self.h
        for _ in range(6):
            w, h = max(w // 2, 2), max(h // 2, 2)
            t = self._tex(w, h, GL.GL_RGBA16F)
            self.mips.append((t, self._fbo(t), w, h))
        self.ldr = self._tex(self.w, self.h, GL.GL_RGBA8)
        self.out = self._fbo(self.ldr)

    def _land(self):
        n = 420
        g = np.linspace(-1, 1, n, dtype=np.float32)
        verts = np.stack(np.meshgrid(g, g), -1).reshape(-1, 2)
        i = np.arange(n * n, dtype=np.uint32).reshape(n, n)
        idx = np.stack([i[:-1, :-1], i[1:, :-1], i[1:, 1:], i[1:, 1:], i[:-1, 1:], i[:-1, :-1]], -1).reshape(-1)
        self.land = GL.glGenVertexArrays(1)
        GL.glBindVertexArray(self.land)
        b, e = GL.glGenBuffers(2)
        GL.glBindBuffer(GL.GL_ARRAY_BUFFER, b)
        GL.glBufferData(GL.GL_ARRAY_BUFFER, verts.nbytes, verts, GL.GL_STATIC_DRAW)
        GL.glBindBuffer(GL.GL_ELEMENT_ARRAY_BUFFER, e)
        GL.glBufferData(GL.GL_ELEMENT_ARRAY_BUFFER, idx.nbytes, idx, GL.GL_STATIC_DRAW)
        GL.glEnableVertexAttribArray(0)
        GL.glVertexAttribPointer(0, 2, GL.GL_FLOAT, False, 0, None)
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
        self.props = []
        for mesh, places in ((cube, boxes), (cone, cones)):
            v = GL.glGenVertexArrays(1)
            GL.glBindVertexArray(v)
            b, i = GL.glGenBuffers(2)
            GL.glBindBuffer(GL.GL_ARRAY_BUFFER, b)
            GL.glBufferData(GL.GL_ARRAY_BUFFER, mesh.nbytes, mesh, GL.GL_STATIC_DRAW)
            for k in (0, 1):
                GL.glEnableVertexAttribArray(k)
                GL.glVertexAttribPointer(k, 3, GL.GL_FLOAT, False, 24, ctypes.c_void_p(12 * k))
            data = np.array(places, dtype=np.float32)
            GL.glBindBuffer(GL.GL_ARRAY_BUFFER, i)
            GL.glBufferData(GL.GL_ARRAY_BUFFER, data.nbytes, data, GL.GL_STATIC_DRAW)
            for k in (2, 3):
                GL.glEnableVertexAttribArray(k)
                GL.glVertexAttribPointer(k, 4, GL.GL_FLOAT, False, 32, ctypes.c_void_p(16 * (k - 2)))
                GL.glVertexAttribDivisor(k, 1)
            self.props.append((v, len(mesh), len(data)))

    def textures(self, bank):
        handles = [(0, 0)]
        for t in bank.textures:
            g = GL.glGenTextures(1)
            GL.glBindTexture(GL.GL_TEXTURE_2D, g)
            w, h, off = t["width"], t["height"], 0
            for level in range(t["levels"]):
                size = ((w + 3) // 4) * ((h + 3) // 4) * 16
                glCompressedTexImage2D(GL.GL_TEXTURE_2D, level, BC7[t["format"]], w, h, 0, size, ctypes.c_char_p(t["data"][off:off + size]))
                off, w, h = off + size, max(w // 2, 1), max(h // 2, 1)
            GL.glTexParameteri(GL.GL_TEXTURE_2D, GL.GL_TEXTURE_MAX_LEVEL, t["levels"] - 1)
            GL.glTexParameteri(GL.GL_TEXTURE_2D, GL.GL_TEXTURE_MIN_FILTER, GL.GL_LINEAR_MIPMAP_LINEAR)
            GL.glTexParameteri(GL.GL_TEXTURE_2D, GL.GL_TEXTURE_WRAP_S, GL.GL_CLAMP_TO_EDGE)
            GL.glTexParameteri(GL.GL_TEXTURE_2D, GL.GL_TEXTURE_WRAP_T, GL.GL_CLAMP_TO_EDGE)
            h64 = int(glGetTextureHandleARB(g))
            glMakeTextureHandleResidentARB(h64)
            handles.append((h64 & 0xffffffff, h64 >> 32))
        data = np.array(handles, dtype=np.uint32)
        GL.glBindBuffer(GL.GL_SHADER_STORAGE_BUFFER, self.handles)
        GL.glBufferData(GL.GL_SHADER_STORAGE_BUFFER, data.nbytes, data, GL.GL_STATIC_DRAW)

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
        data = np.array(rows, dtype=np.float32)
        GL.glBindBuffer(GL.GL_UNIFORM_BUFFER, self.ubo)
        GL.glBufferData(GL.GL_UNIFORM_BUFFER, data.nbytes, data, GL.GL_STREAM_DRAW)
        GL.glBindBufferBase(GL.GL_UNIFORM_BUFFER, 0, self.ubo)

        GL.glBindFramebuffer(GL.GL_FRAMEBUFFER, self.scene)
        GL.glViewport(0, 0, self.w, self.h)
        GL.glDepthMask(True)
        GL.glClearDepth(0.0)
        GL.glClear(GL.GL_DEPTH_BUFFER_BIT)
        GL.glDisable(GL.GL_BLEND)
        GL.glDisable(GL.GL_DEPTH_TEST)
        GL.glDisable(GL.GL_CULL_FACE)
        GL.glUseProgram(self.p["sky"])
        GL.glBindVertexArray(self.vao0)
        GL.glDrawArrays(GL.GL_TRIANGLES, 0, 3)
        GL.glEnable(GL.GL_DEPTH_TEST)
        GL.glDepthFunc(GL.GL_GREATER)
        GL.glUseProgram(self.p["ground"])
        GL.glBindVertexArray(self.land)
        GL.glDrawElements(GL.GL_TRIANGLES, self.land_n, GL.GL_UNSIGNED_INT, None)
        GL.glUseProgram(self.p["prop"])
        for v, n, k in self.props:
            GL.glBindVertexArray(v)
            GL.glDrawArraysInstanced(GL.GL_TRIANGLES, 0, n, k)
        GL.glDisable(GL.GL_DEPTH_TEST)

        if len(records):
            words = records.view(np.float32).reshape(len(records), 44)
            order = np.argsort(-np.einsum("ij,ij->i", words[:, 11:14], words[:, 11:14]), kind="stable")
            data = records[order]
            GL.glBindFramebuffer(GL.GL_FRAMEBUFFER, self.particles)
            GL.glUseProgram(self.p["sprite"])
            GL.glBindVertexArray(self.vao0)
            GL.glBindBuffer(GL.GL_SHADER_STORAGE_BUFFER, self.records)
            GL.glBufferData(GL.GL_SHADER_STORAGE_BUFFER, data.nbytes, data, GL.GL_STREAM_DRAW)
            GL.glBindBufferBase(GL.GL_SHADER_STORAGE_BUFFER, 1, self.records)
            GL.glBindBufferBase(GL.GL_SHADER_STORAGE_BUFFER, 2, self.handles)
            GL.glBindTextureUnit(0, self.depth)
            GL.glEnable(GL.GL_BLEND)
            GL.glBlendFunc(GL.GL_ONE, GL.GL_ONE_MINUS_SRC_ALPHA)
            GL.glDrawArraysInstanced(GL.GL_TRIANGLES, 0, 6, len(data))
            GL.glDisable(GL.GL_BLEND)

        GL.glBindVertexArray(self.vao0)
        source, w, h = self.hdr, self.w, self.h
        GL.glUseProgram(self.p["down"])
        for tex, fbo, mw, mh in self.mips:
            GL.glBindFramebuffer(GL.GL_FRAMEBUFFER, fbo)
            GL.glViewport(0, 0, mw, mh)
            GL.glBindTextureUnit(0, source)
            GL.glUniform2f(GL.glGetUniformLocation(self.p["down"], "texel"), 1 / w, 1 / h)
            GL.glDrawArrays(GL.GL_TRIANGLES, 0, 3)
            source, w, h = tex, mw, mh
        GL.glUseProgram(self.p["up"])
        GL.glEnable(GL.GL_BLEND)
        GL.glBlendColor(0, 0, 0, 0.62)
        GL.glBlendFunc(GL.GL_CONSTANT_ALPHA, GL.GL_ONE_MINUS_CONSTANT_ALPHA)
        for i in range(len(self.mips) - 1, 0, -1):
            tex, _, mw, mh = self.mips[i]
            _, fbo, tw, th = self.mips[i - 1]
            GL.glBindFramebuffer(GL.GL_FRAMEBUFFER, fbo)
            GL.glViewport(0, 0, tw, th)
            GL.glBindTextureUnit(0, tex)
            GL.glUniform2f(GL.glGetUniformLocation(self.p["up"], "texel"), 1 / mw, 1 / mh)
            GL.glDrawArrays(GL.GL_TRIANGLES, 0, 3)
        GL.glDisable(GL.GL_BLEND)
        p = self.p["final"]
        GL.glUseProgram(p)
        GL.glBindFramebuffer(GL.GL_FRAMEBUFFER, self.out)
        GL.glViewport(0, 0, self.w, self.h)
        GL.glBindTextureUnit(0, self.hdr)
        GL.glBindTextureUnit(1, self.mips[0][0])
        GL.glUniform2f(GL.glGetUniformLocation(p, "resolution"), self.w, self.h)
        GL.glUniform1f(GL.glGetUniformLocation(p, "bloomAmount"), bloom)
        GL.glUniform1i(GL.glGetUniformLocation(p, "count"), len(effects))
        if effects:
            GL.glUniform4fv(GL.glGetUniformLocation(p, "fx"), 6 * len(effects), np.array(effects, dtype=np.float32).reshape(-1))
        GL.glDrawArrays(GL.GL_TRIANGLES, 0, 3)
        GL.glPixelStorei(GL.GL_PACK_ALIGNMENT, 1)
        raw = GL.glReadPixels(0, 0, self.w, self.h, GL.GL_RGB, GL.GL_UNSIGNED_BYTE)
        return np.frombuffer(raw, dtype=np.uint8).reshape(self.h, self.w, 3)[::-1]
