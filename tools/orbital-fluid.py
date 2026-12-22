# SPDX-License-Identifier: MIT
"""Bakes Orbital Strike's fire and smoke: a small 3D fluid simulation on the GPU, filmed into two 8 x 8 flipbooks.

  python3 -I tools/orbital-fluid.py [vfx folder]      -> orbital-fire.png, orbital-smoke.png (2048 x 2048, 64 frames of 256)

One hot, turbulent ball bursts, tears itself apart and cools. The same run gives both books, seen from two sides: fire keeps its own
light with cold soot in front of it, smoke is the density alone, lit from above. Needs PyOpenGL, NumPy, Pillow and an OpenGL 4.6 GPU.
"""
import ctypes
import os
import sys
from pathlib import Path

os.environ["PYOPENGL_PLATFORM"] = "egl"
import numpy as np  # noqa: E402
from OpenGL import EGL, GL  # noqa: E402
from OpenGL.EGL.EXT.device_enumeration import eglQueryDevicesEXT  # noqa: E402
from OpenGL.EGL.EXT.platform_base import eglGetPlatformDisplayEXT  # noqa: E402
from PIL import Image  # noqa: E402

N, M, FRAMES, STEPS, SIZE = 128, 256, 64, 3, 256     # velocity cells, scalar cells, pictures, steps between two, pixels

HEAD = """#version 460
layout(local_size_x = 8, local_size_y = 8, local_size_z = 8) in;
uniform float t, dt; uniform int kind;
uint h(uvec3 q) { q = q * uvec3(1664525u, 22695477u, 1103515245u) + 1013904223u; q.x += q.y * q.z; q.y += q.z * q.x; q.z += q.x * q.y; q ^= q >> 16; return q.x + q.y * 7u + q.z * 13u; }
float vn(vec3 p) { ivec3 i = ivec3(floor(p)) + 4096; vec3 f = fract(p); f = f * f * f * (f * (f * 6.0 - 15.0) + 10.0); float s = 0.0;
  for (int k = 0; k < 8; k++) { ivec3 o = ivec3(k & 1, (k >> 1) & 1, k >> 2); vec3 w = mix(1.0 - f, f, vec3(o)); s += w.x * w.y * w.z * (float(h(uvec3(i + o)) & 0xffffffu) / 8388608.0 - 1.0); } return s; }
float fbm(vec3 p) { float a = 0.5, s = 0.0; for (int k = 0; k < 5; k++) { s += a * vn(p); p = p * 2.02 + 11.3; a *= 0.52; } return s; }
"""
# velocity in rgb, units: the box is 1 wide
SEED_V = HEAD + """layout(binding = 0, rgba16f) uniform writeonly image3D v;
vec3 pot(vec3 p) { return vec3(fbm(p), fbm(p + 31.7), fbm(p + 73.1)); }
void main() { vec3 p = (vec3(gl_GlobalInvocationID) + 0.5) / float(imageSize(v).x) - 0.5; float r = length(p), e = 0.01; vec3 q = p * 9.0;
  vec3 a = (pot(q + vec3(e, 0, 0)) - pot(q - vec3(e, 0, 0))) / (2.0 * e), b = (pot(q + vec3(0, e, 0)) - pot(q - vec3(0, e, 0))) / (2.0 * e), c = (pot(q + vec3(0, 0, e)) - pot(q - vec3(0, 0, e))) / (2.0 * e);
  vec3 curl = vec3(b.z - c.y, c.x - a.z, a.y - b.x);
  imageStore(v, ivec3(gl_GlobalInvocationID), vec4(curl * 0.55 * smoothstep(0.30, 0.05, r), 0)); }"""
SEED_S = HEAD + """layout(binding = 0, rg16f) uniform writeonly image3D s;
void main() { vec3 p = (vec3(gl_GlobalInvocationID) + 0.5) / float(imageSize(s).x) - 0.5; float r = length(p) + 0.075 * fbm(p * 12.0) + 0.02 * fbm(p * 38.0);
  float d = smoothstep(0.150, 0.115, r); imageStore(s, ivec3(gl_GlobalInvocationID), vec4(d, d * (0.9 + 0.45 * fbm(p * 21.0 + 5.0)), 0, 0)); }"""
ADVECT_V = HEAD + """layout(binding = 0) uniform sampler3D v; layout(binding = 1) uniform sampler3D s; layout(binding = 0, rgba16f) uniform writeonly image3D o;
vec3 V(vec3 p) { return texture(v, p).xyz; }
void main() { float n = float(imageSize(o).x), e = 1.0 / n; vec3 p = (vec3(gl_GlobalInvocationID) + 0.5) / n;
  vec3 m = p - 0.5 * dt * V(p); vec3 u = V(p - dt * V(m)) * exp(-0.55 * dt);
  // swirl kept alive: push along the edges of the vortices
  vec3 w[7]; vec3 at[7] = vec3[7](p, p + vec3(e, 0, 0), p - vec3(e, 0, 0), p + vec3(0, e, 0), p - vec3(0, e, 0), p + vec3(0, 0, e), p - vec3(0, 0, e));
  for (int i = 0; i < 7; i++) { vec3 a = V(at[i] + vec3(e, 0, 0)) - V(at[i] - vec3(e, 0, 0)), b = V(at[i] + vec3(0, e, 0)) - V(at[i] - vec3(0, e, 0)), c = V(at[i] + vec3(0, 0, e)) - V(at[i] - vec3(0, 0, e)); w[i] = vec3(b.z - c.y, c.x - a.z, a.y - b.x) * 0.5 * n; }
  vec3 g = vec3(length(w[1]) - length(w[2]), length(w[3]) - length(w[4]), length(w[5]) - length(w[6]));
  u += dt * 0.055 * cross(g / (length(g) + 1e-4), w[0]);
  vec2 q = texture(s, p).xy; u.y += dt * 0.35 * q.y;
  vec3 k = min(p, 1.0 - p); u *= smoothstep(0.0, 0.06, min(k.x, min(k.y, k.z)));
  imageStore(o, ivec3(gl_GlobalInvocationID), vec4(u, 0)); }"""
DIVERGE = HEAD + """layout(binding = 0) uniform sampler3D v; layout(binding = 1) uniform sampler3D s; layout(binding = 0, r32f) uniform writeonly image3D o;
void main() { ivec3 c = ivec3(gl_GlobalInvocationID); float n = float(imageSize(o).x); ivec3 M = ivec3(n - 1.0); ivec2 e = ivec2(1, 0);
  #define T(at_) texelFetch(v, clamp(at_, ivec3(0), M), 0)
  float d = T(c + e.xyy).x - T(c - e.xyy).x + T(c + e.yxy).y - T(c - e.yxy).y + T(c + e.yyx).z - T(c - e.yyx).z;
  float hot = texture(s, (vec3(c) + 0.5) / n).y;      // burning gas takes more room: this is what throws the ball open
  imageStore(o, c, vec4(0.5 * d * n - hot * 11.0 * exp(-t * 7.0) - hot * 0.55 * exp(-t * 1.4), 0, 0, 0)); }"""
JACOBI = HEAD + """layout(binding = 0) uniform sampler3D q; layout(binding = 1) uniform sampler3D d; layout(binding = 0, r32f) uniform writeonly image3D o;
void main() { ivec3 c = ivec3(gl_GlobalInvocationID); ivec3 M = imageSize(o) - 1; ivec2 e = ivec2(1, 0); float n = float(M.x + 1);
  #define P(at_) (any(lessThan(at_, ivec3(0))) || any(greaterThan(at_, M)) ? 0.0 : texelFetch(q, at_, 0).x)
  imageStore(o, c, vec4((P(c + e.xyy) + P(c - e.xyy) + P(c + e.yxy) + P(c - e.yxy) + P(c + e.yyx) + P(c - e.yyx) - texelFetch(d, c, 0).x / (n * n)) / 6.0, 0, 0, 0)); }"""
PROJECT = HEAD + """layout(binding = 0) uniform sampler3D v; layout(binding = 1) uniform sampler3D q; layout(binding = 0, rgba16f) uniform writeonly image3D o;
void main() { ivec3 c = ivec3(gl_GlobalInvocationID); ivec3 M = imageSize(o) - 1; ivec2 e = ivec2(1, 0); float n = float(M.x + 1);
  #define P(at_) texelFetch(q, clamp(at_, ivec3(0), M), 0).x
  vec3 g = vec3(P(c + e.xyy) - P(c - e.xyy), P(c + e.yxy) - P(c - e.yxy), P(c + e.yyx) - P(c - e.yyx)) * 0.5 * n;
  imageStore(o, c, vec4(texelFetch(v, c, 0).xyz - g, 0)); }"""
ADVECT_S = HEAD + """layout(binding = 0) uniform sampler3D v; layout(binding = 1) uniform sampler3D s; layout(binding = 0, rg16f) uniform writeonly image3D o;
void main() { float n = float(imageSize(o).x); vec3 p = (vec3(gl_GlobalInvocationID) + 0.5) / n; vec3 u = texture(v, p).xyz;
  vec3 b = p - dt * texture(v, p - 0.5 * dt * u).xyz; vec2 q = texture(s, b).xy;
  // the error of going back and forth, put back: keeps edges crisp
  vec2 r = texture(s, b + dt * texture(v, b + 0.5 * dt * u).xyz).xy, x = q + 0.5 * (texture(s, p).xy - r);
  vec2 lo = q, hi = q; for (int k = 0; k < 8; k++) { vec2 z = texture(s, b + (vec3(k & 1, (k >> 1) & 1, k >> 2) - 0.5) / n).xy; lo = min(lo, z); hi = max(hi, z); }
  q = clamp(x, lo, hi);
  q.x *= exp(-0.10 * dt); q.y = max(q.y - dt * (0.16 + 1.15 * q.y * q.y * exp(-t)), 0.0);
  imageStore(o, ivec3(gl_GlobalInvocationID), vec4(q, 0, 0)); }"""
FILM = """#version 460
layout(local_size_x = 8, local_size_y = 8) in;
layout(binding = 0) uniform sampler3D s; layout(binding = 0, rgba32f) uniform writeonly image2D o; uniform int kind; uniform float t, zoom;
vec3 body(float x) { x = clamp(x, 0.0, 1.2); return vec3(smoothstep(0.02, 0.42, x), 0.95 * smoothstep(0.16, 0.82, x) * smoothstep(0.10, 0.6, x), 0.8 * pow(smoothstep(0.42, 1.12, x), 1.6)); }
vec3 at(vec2 uv, float z) { return kind == 0 ? vec3(uv.x, 1.0 - uv.y, z) : vec3(1.0 - z, 1.0 - uv.y, uv.x); }
void main() { ivec2 c = ivec2(gl_GlobalInvocationID.xy); vec2 uv = 0.5 + ((vec2(c) + 0.5) / vec2(imageSize(o)) - 0.5) * zoom; vec3 sum = vec3(0); float T = 1.0; const int K = 200;
  for (int i = 0; i < K; i++) { vec3 p = at(uv, (float(i) + 0.5) / float(K)); vec2 q = texture(s, p).xy; if (q.x < 0.004) continue;
    float a = 1.0 - exp(-q.x * (kind == 0 ? 46.0 : 30.0) / float(K) * 4.0); vec3 col;
    if (kind == 0) { float x = q.y * 1.35; col = body(x) * (0.35 + 1.0 * x) + vec3(0.010, 0.009, 0.010) + vec3(0.42, 0.10, 0.015) * exp(-t * 2.6); }
    else { float shade = 0.0; for (int k = 1; k <= 14; k++) shade += texture(s, p + vec3(0.18, 0.9, -0.28) * float(k) * 0.017).x; col = vec3(0.20 + 0.80 * exp(-shade * 0.42)); }
    sum += T * a * col; T *= 1.0 - a; if (T < 0.003) break; }
  imageStore(o, c, vec4(sum, 1.0 - T)); }"""


def context():
    devs, n = (EGL.EGLDeviceEXT * 8)(), EGL.EGLint()
    eglQueryDevicesEXT(8, devs, ctypes.byref(n))
    d = eglGetPlatformDisplayEXT(0x313F, devs[0], None)
    EGL.eglInitialize(d, EGL.EGLint(), EGL.EGLint())
    EGL.eglBindAPI(EGL.EGL_OPENGL_API)
    cfg, k = (EGL.EGLConfig * 1)(), EGL.EGLint()
    EGL.eglChooseConfig(d, (EGL.EGLint * 3)(EGL.EGL_SURFACE_TYPE, EGL.EGL_PBUFFER_BIT, EGL.EGL_NONE), cfg, 1, k)
    c = EGL.eglCreateContext(d, cfg[0], EGL.EGL_NO_CONTEXT, (EGL.EGLint * 7)(0x3098, 4, 0x30FB, 6, 0x30FD, 1, EGL.EGL_NONE))
    EGL.eglMakeCurrent(d, EGL.EGL_NO_SURFACE, EGL.EGL_NO_SURFACE, c)


def program(text):
    s = GL.glCreateShader(GL.GL_COMPUTE_SHADER)
    GL.glShaderSource(s, text)
    GL.glCompileShader(s)
    if not GL.glGetShaderiv(s, GL.GL_COMPILE_STATUS):
        raise SystemExit(GL.glGetShaderInfoLog(s).decode())
    p = GL.glCreateProgram()
    GL.glAttachShader(p, s)
    GL.glLinkProgram(p)
    return p


def volume(n, fmt):
    t = GL.glGenTextures(1)
    GL.glBindTexture(GL.GL_TEXTURE_3D, t)
    GL.glTexStorage3D(GL.GL_TEXTURE_3D, 1, fmt, n, n, n)
    for k, v in ((GL.GL_TEXTURE_MIN_FILTER, GL.GL_LINEAR), (GL.GL_TEXTURE_MAG_FILTER, GL.GL_LINEAR), *((w, GL.GL_CLAMP_TO_BORDER) for w in (GL.GL_TEXTURE_WRAP_S, GL.GL_TEXTURE_WRAP_T, GL.GL_TEXTURE_WRAP_R))):
        GL.glTexParameteri(GL.GL_TEXTURE_3D, k, v)
    return t


def run(p, out, fmt, n, *inputs, **uniforms):
    GL.glUseProgram(p)
    for i, x in enumerate(inputs):
        GL.glBindTextureUnit(i, x)
    for k, v in uniforms.items():
        where = GL.glGetUniformLocation(p, k)
        (GL.glUniform1i if isinstance(v, int) else GL.glUniform1f)(where, v if isinstance(v, int) else float(v))
    GL.glBindImageTexture(0, out, 0, True, 0, GL.GL_WRITE_ONLY, fmt)
    GL.glDispatchCompute(*((n // 8,) * 3 if isinstance(n, int) else n))
    GL.glMemoryBarrier(GL.GL_ALL_BARRIER_BITS)


def zoom(f):
    # The window grows with the ball, so the first pictures use their pixels too. The blocks' size curves follow it.
    return 0.42 + 0.50 * (1 - np.exp(-f / 26))


def main():
    out = Path(sys.argv[1] if len(sys.argv) > 1 else Path(__file__).resolve().parent.parent / "vfx")
    context()
    V, S, F = GL.GL_RGBA16F, GL.GL_RG16F, GL.GL_R32F
    p = {k: program(v) for k, v in dict(seed_v=SEED_V, seed_s=SEED_S, move=ADVECT_V, div=DIVERGE, jacobi=JACOBI, project=PROJECT, carry=ADVECT_S, film=FILM).items()}
    v, v2, s, s2, q, q2, d = volume(N, V), volume(N, V), volume(M, S), volume(M, S), volume(N, F), volume(N, F), volume(N, F)
    run(p["seed_v"], v, V, N)
    run(p["seed_s"], s, S, M)
    big = SIZE * 2
    screen = GL.glGenTextures(1)
    GL.glBindTexture(GL.GL_TEXTURE_2D, screen)
    GL.glTexStorage2D(GL.GL_TEXTURE_2D, 1, GL.GL_RGBA32F, big, big)
    books = [np.zeros((SIZE * 8, SIZE * 8, 4), np.float32) for _ in range(2)]
    t = 0.0
    for f in range(FRAMES):
        for kind in (0, 1):
            run(p["film"], screen, GL.GL_RGBA32F, (big // 8, big // 8, 1), s, kind=kind, t=t, zoom=zoom(f))
            raw = np.zeros((big, big, 4), np.float32)
            GL.glGetTextureImage(screen, 0, GL.GL_RGBA, GL.GL_FLOAT, raw.nbytes, raw)
            raw = raw.reshape(SIZE, 2, SIZE, 2, 4).mean((1, 3))
            y, x = f // 8 * SIZE, f % 8 * SIZE
            books[kind][y:y + SIZE, x:x + SIZE] = raw
        # slow motion: most of what happens to a fireball happens at once
        dt = (0.006 + 0.020 * (f / FRAMES)) / STEPS * 1.6
        for _ in range(STEPS):
            run(p["move"], v2, V, N, v, s, dt=dt, t=t)
            run(p["div"], d, F, N, v2, s, dt=dt, t=t)
            for _ in range(22):
                run(p["jacobi"], q2, F, N, q, d)
                run(p["jacobi"], q, F, N, q2, d)
            run(p["project"], v, V, N, v2, q)
            run(p["carry"], s2, S, M, v, s, dt=dt, t=t)
            s, s2 = s2, s
            t += dt
    edge = np.minimum(np.arange(SIZE), SIZE - 1 - np.arange(SIZE)) / (SIZE * 0.07)
    edge = np.clip(edge, 0, 1)
    edge = np.tile(np.minimum.outer(edge, edge), (8, 8))
    for kind, name in ((0, "orbital-fire"), (1, "orbital-smoke")):
        b = books[kind]
        a = np.clip(b[..., 3], 0, 1)
        rgb = b[..., :3] / np.maximum(a, 1e-3)[..., None]          # straight alpha: the draw multiplies by it
        rgb = np.where(a[..., None] < 0.004, 0.02 if kind == 0 else 0.6, rgb)
        srgb = np.where(rgb <= 0.0031308, rgb * 12.92, 1.055 * np.clip(rgb, 0, 1) ** (1 / 2.4) - 0.055)
        im = np.concatenate([np.clip(srgb, 0, 1), (a * edge)[..., None]], -1)
        im = (im * 255 + 0.5).astype(np.uint8)
        im[..., :3] &= np.where(im[..., 3:] == 0, 254, 255).astype(np.uint8)      # an odd colour would cook to an alpha of 1/255
        Image.fromarray(im, "RGBA").save(out / f"{name}.png", optimize=True)
        print(name, "coverage", [round(float(a[y * SIZE:(y + 1) * SIZE].mean()), 3) for y in range(8)])


if __name__ == "__main__":
    main()
