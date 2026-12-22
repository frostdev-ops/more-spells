# SPDX-License-Identifier: MIT
"""Bakes the library's moving materials on the GPU: two small gas simulations and seven ray-marched things, all neutral white and grey.

  python3 -I tools/kit-fluid.py [vfx folder] [name ...]      -> kit-flame, -burst, -wisp, -splash, -drop, -crystal, -sun, -shell, -leaf .png

Every picture is a flipbook (8 x 8, the leaf 4 x 4). flame, drop, crystal, sun and leaf loop; burst, wisp, splash and shell play once.
The flame's picture is half as wide as it is high. The gas is Orbital Strike's (tools/orbital-fluid.py). Needs PyOpenGL, NumPy, Pillow and an OpenGL 4.6 GPU.
"""
import importlib.util
import sys
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("orbital_fluid", HERE / "orbital-fluid.py")
gas = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(gas)
GL, HEAD = gas.GL, gas.HEAD
from PIL import Image  # noqa: E402

# a thread of smoke, standing, in air that is already turning
WISP_V = gas.SEED_V.replace("p * 9.0", "p * 5.5 + 3.7").replace("curl * 0.55 * smoothstep(0.30, 0.05, r)", "curl * 0.34 * smoothstep(0.50, 0.20, r) + vec3(0, 0.12, 0)")
WISP_S = HEAD + """layout(binding = 0, rg16f) uniform writeonly image3D s;
void main() { vec3 p = (vec3(gl_GlobalInvocationID) + 0.5) / float(imageSize(s).x) - 0.5; vec2 c = p.xz - 0.05 * vec2(sin(p.y * 11.0), cos(p.y * 8.0));
  float r = length(c) + 0.02 * fbm(p * vec3(20.0, 7.0, 20.0)); float d = smoothstep(0.048, 0.018, r) * smoothstep(0.36, 0.22, abs(p.y + 0.02));
  imageStore(s, ivec3(gl_GlobalInvocationID), vec4(d, 0.12 * d, 0, 0)); }"""
FILM = """#version 460
layout(local_size_x = 8, local_size_y = 8) in;
layout(binding = 0) uniform sampler3D s; layout(binding = 0, rgba32f) uniform writeonly image2D o; uniform int kind; uniform float t, zoom;
void main() { ivec2 c = ivec2(gl_GlobalInvocationID.xy); vec2 uv = (vec2(c) + 0.5) / vec2(imageSize(o)); float sum = 0.0, T = 1.0; const int K = 200;
  uv = 0.5 + (uv - 0.5) * zoom;
  for (int i = 0; i < K; i++) { vec3 p = vec3(uv.x, 1.0 - uv.y, (float(i) + 0.5) / float(K)); vec2 q = texture(s, p).xy; if (max(q.x, q.y) < 0.004) continue;
    float a, l;
    if (kind == 1) { float x = q.y * 1.35; a = 1.0 - exp(-q.x * 46.0 / float(K) * 4.0); l = 0.014 + 0.30 * exp(-t * 2.4) + 1.05 * pow(clamp(x, 0.0, 1.0), 1.5) * (0.35 + x); }
    else { a = 1.0 - exp(-q.x * 34.0 / float(K) * 4.0); float shade = 0.0; for (int k = 1; k <= 12; k++) shade += texture(s, p + vec3(0.18, 0.9, -0.28) * float(k) * 0.017).x; l = 0.22 + 0.78 * exp(-shade * 0.55); }
    sum += T * a * l; T *= 1.0 - a; if (T < 0.003) break; }
  imageStore(o, c, vec4(vec3(sum), 1.0 - T)); }"""

# Things with a surface. t: 0 to 1 over the book. x to the right, y up, the eye looks along -z.
SOLID = HEAD.replace("local_size_z = 8", "local_size_z = 1") + """layout(binding = 0, rgba32f) uniform writeonly image2D o; uniform float zoom;
const float TAU = 6.2831853; const vec3 L = normalize(vec3(-0.42, 0.72, 0.55));
mat3 rx(float a) { float c = cos(a), s = sin(a); return mat3(1, 0, 0, 0, c, s, 0, -s, c); }
mat3 ry(float a) { float c = cos(a), s = sin(a); return mat3(c, 0, -s, 0, 1, 0, s, 0, c); }
mat3 rz(float a) { float c = cos(a), s = sin(a); return mat3(c, s, 0, -s, c, 0, 0, 0, 1); }
float rnd(float x) { return fract(sin(x * 127.1) * 43758.5453); }
float smin(float a, float b, float k) { float h = max(k - abs(a - b), 0.0) / k; return min(a, b) - h * h * k * 0.25; }

float drop(vec3 p) { float a = TAU * t, r = length(p); vec3 d = p / max(r, 1e-4);
  float w = 0.15 * sin(2.0 * a) * (1.5 * d.y * d.y - 0.5) + 0.10 * cos(3.0 * a + 1.0) * (d.x * d.y) * 2.0 + 0.08 * sin(a + 2.0) * (1.5 * d.x * d.x - 0.5) + 0.05 * sin(4.0 * a) * sin(4.0 * d.y + 3.0 * d.x);
  return (r - 0.66 * (1.0 + w)) * 0.75; }
// a crown: fifteen uneven fingers of liquid thrown up and out. What is ahead in a finger leaves faster, so it draws out into a thread and tears.
float splash(vec3 p) { float e = 1e3, T = 0.06 + 1.12 * t, thin = smoothstep(0.12, 0.95, t); p = rx(-0.34) * p; p.y += 0.72;
  for (int i = 0; i < 15; i++) { float f = float(i), a = TAU * (f + 1.3 * rnd(f + 3.0)) / 15.0, vy = 1.15 + 1.85 * rnd(f + 11.0) * rnd(f + 13.0) + 0.5 * rnd(f + 17.0), vr = 0.34 + 0.62 * rnd(f + 23.0), fat = 0.6 + 0.8 * rnd(f + 29.0);
    vec3 out_ = vec3(cos(a), 0, sin(a)), side = vec3(-out_.z, 0, out_.x); if (length(p - out_ * clamp(dot(p, out_), 0.0, 1.3) - vec3(0, p.y, 0)) > 0.46) { e = min(e, 0.2); continue; }
    vec3 was = vec3(0); float was_r = 0.0;
    for (int k = 0; k < 7; k++) { float id = f * 7.0 + float(k), g = 1.0 - 0.125 * (float(k) + 0.8 * rnd(id + 2.0)), big = pow(rnd(id), 2.2), r = fat * (k == 0 ? 0.075 : 0.024 + 0.062 * big) * (1.0 - 0.35 * t);
      vec3 q = out_ * (0.16 + vr * T * (0.5 + 0.5 * g)) + side * (rnd(id + 5.0) - 0.5) * 0.16 * T + vec3(0, vy * g * T - 1.62 * T * T, 0); float under = smoothstep(-0.10, 0.02, q.y);
      e = smin(e, length(p - q) - r * under + (1.0 - under) * 0.2, 0.15 * (1.0 - 0.75 * thin));
      // the thread to the one behind it; every one breaks at its own time
      float last_ = 0.32 + 0.55 * rnd(id + 41.0); if (k > 0 && t < last_ && under > 0.5) { vec3 pa = p - was, ba = q - was; float h = clamp(dot(pa, ba) / max(dot(ba, ba), 1e-5), 0.0, 1.0);
        float w = min(r, was_r) * 0.62 * (1.0 - smoothstep(0.35 * last_, last_, t)) * (1.0 - 0.75 * sin(3.14159 * h) * thin); e = smin(e, length(pa - ba * h) - w, 0.05 * (1.0 - 0.6 * thin)); }
      was = q; was_r = r; } }
  float turn = atan(p.z, p.x), ring = 0.16 + 0.55 * sqrt(T) * (1.0 + 0.07 * sin(3.0 * turn + 1.0) + 0.05 * sin(7.0 * turn)), lip = 0.052 * (1.0 - smoothstep(0.25, 0.72, t)) * (0.75 + 0.45 * sin(5.0 * turn + 2.0) * thin);
  e = smin(e, length(vec2(length(p.xz) - ring, p.y)) - lip + 0.3 * step(0.70, t), 0.10);
  return e * 0.72; }
float body(vec3 p) { return kind == 4 ? drop(p) : splash(p); }

// a splinter: the inside of sixteen planes. Returns how far out the outermost plane is, the plane, and how close the next one comes (an edge)
vec3 facet(int i) { float f = float(i); if (i < 6) { float a = TAU * (f + 0.55 * rnd(f + 1.0)) / 6.0; return vec3(cos(a), 0.10 * (rnd(f + 5.0) - 0.5), sin(a)); }
  float a = TAU * (f + 0.7 * rnd(f + 9.0)) / 5.0, up = i < 11 ? 1.0 : -1.0; return normalize(vec3(cos(a), up * (0.42 + 0.35 * rnd(f + 31.0)), sin(a))); }
float depth(int i) { return i < 6 ? 0.20 + 0.10 * rnd(float(i) + 40.0) : 0.36 + 0.13 * rnd(float(i) + 60.0); }
bool splinter(vec3 e, vec3 d, bool inside, out float at, out vec3 n, out float edge) {      // e, d in its own space
  float a = -1e3, b = 1e3; int ia = 0, ib = 0;
  for (int i = 0; i < 16; i++) { vec3 m = facet(i); float dn = dot(m, d), h = (depth(i) - dot(m, e)) / dn; if (dn < 0.0) { if (h > a) { a = h; ia = i; } } else if (h < b) { b = h; ib = i; } }
  int id = inside ? ib : ia; at = inside ? b : a; n = facet(id); vec3 p = e + d * at; edge = 1e3;
  for (int i = 0; i < 16; i++) if (i != id) edge = min(edge, (depth(i) - dot(facet(i), p)) / max(length(cross(facet(i), n)), 0.05));
  return a < b; }

vec4 liquid(vec2 uv) { vec3 p = vec3(uv, 1.6); float d = 0.0; bool hit = false; float near = 1e3;
  for (int i = 0; i < 110; i++) { d = body(p); near = min(near, d); if (d < 0.003) { hit = true; break; } p.z -= max(d, 0.006); if (p.z < -1.6) break; }
  if (!hit) return vec4(0);
  vec2 e = vec2(0.006, 0); vec3 n = normalize(vec3(body(p + e.xyy) - body(p - e.xyy), body(p + e.yxy) - body(p - e.yxy), body(p + e.yyx) - body(p - e.yyx)));
  float rim = pow(1.0 - clamp(n.z, 0.0, 1.0), 2.6), spec = pow(max(dot(reflect(-L, n), vec3(0, 0, 1)), 0.0), 46.0), back = pow(max(dot(n, normalize(vec3(0.42, -0.62, 0.35))), 0.0), 3.0);
  float sky = smoothstep(-0.2, 1.0, n.y);
  return vec4(vec3(0.10 + 0.22 * sky + 0.55 * rim + 0.42 * back + 1.5 * spec), clamp(0.40 + 0.55 * rim + 0.3 * back + spec, 0.0, 1.0)); }

vec4 crystal(vec2 uv) { mat3 m = rz(0.5) * ry(TAU * t) * rx(0.35 * sin(TAU * t)) * rz(0.9); mat3 inv = transpose(m);
  vec3 e = inv * vec3(uv * 0.70, 2.0), d = inv * vec3(0, 0, -1), n; float at, edge; if (!splinter(e, d, false, at, n, edge)) return vec4(0);
  vec3 w = m * n; float l = 0.10 + 0.42 * pow(max(dot(w, L), 0.0), 1.4) + 1.3 * pow(max(dot(reflect(-L, w), vec3(0, 0, 1)), 0.0), 12.0), rim = pow(1.0 - clamp(w.z, 0.0, 1.0), 2.0);
  l += 0.32 * rim + 0.85 * smoothstep(0.022, 0.004, edge);
  vec3 p = e + d * at, r = refract(d, n, 1.0 / 1.31), n2; float at2, edge2; splinter(p, r, true, at2, n2, edge2); vec3 w2 = m * n2;      // the far side, seen through it
  l += 0.45 * smoothstep(0.030, 0.006, edge2) + 0.30 * pow(max(dot(w2, -L), 0.0), 2.0) + 0.10 * fbm(p * 9.0) * exp(-6.0 * abs(fbm(p * 4.0)));
  return vec4(vec3(max(l, 0.03)), clamp(0.62 + 0.38 * rim + 0.5 * smoothstep(0.022, 0.004, edge), 0.0, 1.0)); }

// noise that ends where it began: two runs, half a book apart, each silent when it starts over
float loop_(vec3 p, float v) { float a = t, b = fract(t + 0.5); float wa = 1.0 - abs(2.0 * a - 1.0); return (wa * fbm(p + vec3(0, 0, v * a)) + (1.0 - wa) * fbm(p + vec3(17.0, 5.0, v * b))) / sqrt(wa * wa + (1.0 - wa) * (1.0 - wa)); }
vec4 sun(vec2 uv) { float r = length(uv), R = 0.66;
  float a = atan(uv.y, uv.x); vec3 ring = vec3(cos(a), sin(a), 0.0);
  float lick = 0.5 + 0.9 * loop_(ring * 3.2 + vec3(0, 0, r * 3.0), 1.3), fine = 0.5 + 0.8 * loop_(ring * 9.0 + vec3(3.0, 1.0, r * 6.0), 2.2);
  float out_ = max(r - R, 0.0), glow = exp(-out_ / (0.028 + 0.075 * max(lick * fine, 0.0) * 1.7)) * smoothstep(0.99, 0.80, r);
  if (r > R) return vec4(vec3(0.42 + 0.5 * glow), glow * 0.95);
  vec3 n = vec3(uv, sqrt(max(R * R - r * r, 0.0))) / R; vec3 q = n * 2.7; q += 0.42 * vec3(loop_(q * 1.6, 0.7), loop_(q * 1.6 + 7.0, 0.7), loop_(q * 1.6 + 13.0, 0.7));
  float veins = 1.0 - abs(loop_(q, 0.8)) * 3.1, small = 1.0 - abs(loop_(q * 2.7, 1.2)) * 2.4; float hot = clamp(0.62 * veins + 0.38 * small, 0.0, 1.0); hot = pow(hot, 2.3);
  float limb = 1.0 - n.z; return vec4(vec3(0.05 + 0.92 * hot + 0.42 * pow(limb, 2.2)), 1.0); }

// fire: hot gas in a leaning, tearing column. The noise runs upwards faster than the eye follows and is drawn out along its way.
float two(vec3 p) { return 0.62 * vn(p) + 0.30 * vn(p * 2.1 + 5.3) + 0.08 * vn(p * 4.7 + 1.9); }      // smooth: a flame is a sheet, not hair
float flow(vec3 p, float v) { float a = t, b = fract(t + 0.5), wa = 1.0 - abs(2.0 * a - 1.0); return (wa * two(p - vec3(0, v * a, 0)) + (1.0 - wa) * two(p + vec3(17.0, 5.0, 9.0) - vec3(0, v * b, 0))) / sqrt(wa * wa + (1.0 - wa) * (1.0 - wa)); }
vec4 flame(vec2 uv) { float y = 0.5 * (uv.y + 1.0), sum = 0.0, T = 1.0; const int K = 100; float dither = rnd(uv.x * 91.7 + uv.y * 37.3);
  float R = 0.120 * smoothstep(-0.10, 0.16, y) * pow(max(1.0 - 0.88 * y, 0.0), 0.70);
  vec2 lean = 0.17 * y * vec2(flow(vec3(1.0, y * 1.7, 3.0), 4.4), flow(vec3(7.0, y * 1.7, 1.0), 4.4));
  for (int i = 0; i < K; i++) { vec3 p = vec3(uv.x * 0.25, y, 0.22 - (float(i) + dither) / float(K) * 0.44); vec2 c = p.xz - lean; if (length(c) > 0.21) continue;
    c += (0.012 + 0.115 * y) * vec2(flow(vec3(c.x * 7.0, y * 3.4, c.y * 7.0), 7.0), flow(vec3(c.y * 7.0 + 9.0, y * 3.4, c.x * 7.0 + 4.0), 7.0));
    float n = 1.0 - 2.7 * abs(flow(vec3(c.x * 13.0, y * 3.1, c.y * 13.0), 8.5)), h = 1.0 - length(c) / R - 0.22 * y + (n - 0.42) * (0.32 + 1.65 * y);
    float a = 1.0 - exp(-smoothstep(0.0, 0.48, h) * 0.22), l = 0.03 + 1.25 * pow(clamp(h * (1.0 - 0.45 * y), 0.0, 1.0), 2.0);
    sum += T * a * l; T *= 1.0 - a; if (T < 0.004) break; }
  float a = (1.0 - T) * smoothstep(1.0, 0.88, y) * smoothstep(0.0, 0.10, y); return vec4(vec3(sum / max(1.0 - T, 1e-3)), a); }

vec3 seat(int i, float n) { float y = 1.0 - 2.0 * (float(i) + 0.5) / n, a = 2.3999632 * float(i); return vec3(sqrt(1.0 - y * y) * cos(a), y, sqrt(1.0 - y * y) * sin(a)); }
// a shield, struck where the light starts: the cells light up as the shock runs round it
float skin(vec3 n, vec3 from) { float a = -1.0, b = -1.0; const int N = 150; for (int i = 0; i < N; i++) { float c = dot(n, seat(i, float(N))); if (c > a) { b = a; a = c; } else if (c > b) b = c; }
  float line = smoothstep(0.030, 0.004, acos(clamp(b, -1.0, 1.0)) - acos(clamp(a, -1.0, 1.0))), th = acos(clamp(dot(n, from), -1.0, 1.0)), f = 0.1 + 3.5 * pow(t, 0.75), d = f - th;
  float front = exp(-pow(d / 0.16, 2.0)), wake = step(0.0, d) * exp(-d * 1.25), cell = exp(-(1.0 - a) * 60.0);
  return line * (0.05 + 0.75 * wake + 0.9 * front) + front * (0.20 + 0.35 * cell) + 0.22 * wake * cell * exp(-3.0 * t); }
vec4 shell(vec2 uv) { float r = length(uv) / 0.94; if (r > 1.06) return vec4(0); vec3 from = normalize(vec3(0.34, 0.22, 0.91)); float edge = exp(-pow(max(r - 0.985, 0.0) / 0.018, 2.0));
  float z = sqrt(max(1.0 - r * r, 0.0)); vec3 n = vec3(uv / 0.94, z); float rim = pow(1.0 - z, 3.0) * edge;
  float l = r < 1.0 ? skin(n, from) + 0.35 * skin(vec3(n.xy, -z), from) : 0.0; float fade = smoothstep(0.0, 0.06, t) * (1.0 - smoothstep(0.62, 1.0, t));
  l = (l * (0.55 + 0.9 * rim) + 0.42 * rim) * fade; return vec4(vec3(1), clamp(l, 0.0, 1.0)); }

vec4 leaf(vec2 uv) { mat3 inv = transpose(rz(0.6) * rx(TAU * t) * ry(0.75 * sin(TAU * t)) * rz(-0.5)); vec3 e = inv * vec3(uv, 1.2), d = inv * vec3(0, 0, -1); float last = 0.0; vec3 p = e;
  for (int i = 0; i < 120; i++) { p = e + d * float(i) * 0.02; float s = p.z - 0.34 * p.x * p.x - 0.10 * p.y * p.y + 0.08;
    if (i > 0 && s * last <= 0.0) { float y = (p.y + 0.80) / 1.60, half_ = 0.42 * pow(max(sin(3.14159 * pow(clamp(y, 0.0, 1.0), 0.72)), 0.0), 0.85); if (y > 0.0 && y < 1.0 && abs(p.x) < half_) {
        vec3 n = normalize(vec3(-0.68 * p.x, -0.20 * p.y, 1.0)); n *= -sign(dot(n, d)); vec3 w = transpose(inv) * n; float rib = smoothstep(0.024, 0.008, abs(p.x)), v = abs(fract((p.y + 0.55 * abs(p.x)) * 5.5) - 0.5);
        float l = 0.24 + 0.46 * abs(dot(w, L)) + 0.5 * pow(max(dot(reflect(-L, w), vec3(0, 0, 1)), 0.0), 14.0) + 0.24 * rib + 0.10 * smoothstep(0.09, 0.02, v) - 0.10 * smoothstep(0.7, 1.0, abs(p.x) / half_);
        return vec4(vec3(l), smoothstep(0.0, 0.02, half_ - abs(p.x))); } }
    last = s; } return vec4(0); }

void main() { ivec2 c = ivec2(gl_GlobalInvocationID.xy); vec2 uv = ((vec2(c) + 0.5) / vec2(imageSize(o)) * 2.0 - 1.0) * vec2(1, -1); vec4 x;
  if (kind == 3 || kind == 4) x = liquid(uv); else if (kind == 5) x = crystal(uv); else if (kind == 6) x = sun(uv); else if (kind == 7) x = shell(uv); else if (kind == 9) x = flame(uv); else x = leaf(uv);
  imageStore(o, c, vec4(x.rgb * x.a, x.a)); }"""

BOOKS = dict(flame=(2048, 8), burst=(1024, 8), wisp=(1024, 8), splash=(1024, 8), drop=(512, 8), crystal=(1024, 8), sun=(2048, 8), shell=(1024, 8), leaf=(512, 4))
SOLIDS = dict(splash=3, drop=4, crystal=5, sun=6, shell=7, leaf=8, flame=9)


class Camera:
    def __init__(self, cell, ss):
        self.cell, self.ss, self.big = cell, ss, cell * ss
        self.t = GL.glGenTextures(1)
        GL.glBindTexture(GL.GL_TEXTURE_2D, self.t)
        GL.glTexStorage2D(GL.GL_TEXTURE_2D, 1, GL.GL_RGBA32F, self.big, self.big)

    def shoot(self, p, *inputs, **uniforms):
        gas.run(p, self.t, GL.GL_RGBA32F, (self.big // 8, self.big // 8, 1), *inputs, **uniforms)
        raw = np.zeros((self.big, self.big, 4), np.float32)
        GL.glGetTextureImage(self.t, 0, GL.GL_RGBA, GL.GL_FLOAT, raw.nbytes, raw)
        return raw.reshape(self.cell, self.ss, self.cell, self.ss, 4).mean((1, 3))


class Gas:
    def __init__(self, seed_v=None, seed_s=None):
        V, S, F = GL.GL_RGBA16F, GL.GL_RG16F, GL.GL_R32F
        n, m = gas.N, gas.M
        self.p = {k: gas.program(v) for k, v in dict(move=gas.ADVECT_V, div=gas.DIVERGE, jacobi=gas.JACOBI, project=gas.PROJECT, carry=gas.ADVECT_S).items()}
        self.v, self.v2, self.s, self.s2 = gas.volume(n, V), gas.volume(n, V), gas.volume(m, S), gas.volume(m, S)
        self.q, self.q2, self.d = (gas.volume(n, F) for _ in range(3))
        for t, fmt, kind in ((self.v, GL.GL_RGBA, V), (self.s, GL.GL_RG, S), (self.q, GL.GL_RED, F)):
            GL.glClearTexImage(t, 0, fmt, GL.GL_FLOAT, None)
        if seed_v:
            gas.run(gas.program(seed_v), self.v, V, n)
            gas.run(gas.program(seed_s), self.s, S, m)

    def step(self, dt, t):
        V, S, F, n, m, p, run = GL.GL_RGBA16F, GL.GL_RG16F, GL.GL_R32F, gas.N, gas.M, self.p, gas.run
        run(p["move"], self.v2, V, n, self.v, self.s, dt=dt, t=t)
        run(p["div"], self.d, F, n, self.v2, self.s, dt=dt, t=t)
        for _ in range(22):
            run(p["jacobi"], self.q2, F, n, self.q, self.d)
            run(p["jacobi"], self.q, F, n, self.q2, self.d)
        run(p["project"], self.v, V, n, self.v2, self.q)
        run(p["carry"], self.s2, S, m, self.v, self.s, dt=dt, t=t)
        self.s, self.s2 = self.s2, self.s


def burst(cam):
    g = Gas(gas.SEED_V.replace("p * 9.0", "p * 6.5 + 17.0"), gas.SEED_S.replace("p * 12.0", "p * 9.0 + 4.0"))
    film, t, shots = gas.program(FILM), 0.0, []
    for f in range(64):
        shots.append(cam.shoot(film, g.s, kind=1, t=t, zoom=gas.zoom(f)))
        dt = (0.006 + 0.020 * (f / 64)) / 3 * 1.6
        for _ in range(3):
            g.step(dt, t)
            t += dt
    return shots


def wisp(cam):
    g, film, t, shots = Gas(WISP_V, WISP_S), gas.program(FILM), 10.0, []
    for f in range(64):
        shots.append(cam.shoot(film, g.s, kind=2, t=t, zoom=0.92))
        for _ in range(3):
            g.step(0.0125, t)
            t += 0.0125
    return [s * np.array([1, 1, 1, 1]) * (1 - 0.75 * (i / 63) ** 2) for i, s in enumerate(shots)]


def main():
    args = sys.argv[1:]
    out = Path(args.pop(0)) if args and "/" in args[0] else HERE.parent / "vfx"
    gas.context()
    for name in args or BOOKS:
        size, n = BOOKS[name]
        cell = size // n
        cam = Camera(cell, max(2, 512 // cell))
        if name in SOLIDS:
            p = gas.program(SOLID)
            loops = name in ("flame", "drop", "crystal", "sun", "leaf")
            shots = [cam.shoot(p, kind=SOLIDS[name], t=f / (n * n) if loops else f / (n * n - 1)) for f in range(n * n)]
        else:
            shots = globals()[name](cam)
        edge = np.clip(np.minimum(np.arange(cell), cell - 1 - np.arange(cell)) / (cell * 0.05), 0, 1)
        edge = np.minimum.outer(edge, edge)
        book = np.zeros((size, size, 4), np.float32)
        for f, s in enumerate(shots):
            y, x = f // n * cell, f % n * cell
            book[y:y + cell, x:x + cell] = s * np.array([1, 1, 1, 1]) * 1.0
            book[y:y + cell, x:x + cell, 3] = np.clip(s[..., 3], 0, 1)
        a = book[..., 3]
        rgb = np.where(a[..., None] < 0.004, 0.0, book[..., :3] / np.maximum(a, 1e-3)[..., None])      # straight alpha: the draw multiplies by it
        # colour bleeds a little past the edge, or the mip chain draws a dark line round everything
        solid = a >= 0.02
        mean = float(rgb[..., 0][solid].mean())
        rgb = np.where(solid[..., None], rgb, mean)
        a = a * np.tile(edge, (n, n))
        srgb = np.where(rgb <= 0.0031308, rgb * 12.92, 1.055 * np.clip(rgb, 0, 1) ** (1 / 2.4) - 0.055)
        im = (np.concatenate([np.clip(srgb, 0, 1), a[..., None]], -1) * 255 + 0.5).astype(np.uint8)
        im[..., :3] &= np.where(im[..., 3:] == 0, 254, 255).astype(np.uint8)        # an odd colour would cook to an alpha of 1/255
        Image.fromarray(im, "RGBA").save(out / f"kit-{name}.png", optimize=True)
        print(f"kit-{name}: coverage", [round(float(a[y * cell:(y + 1) * cell].mean()), 3) for y in range(n)], flush=True)


if __name__ == "__main__":
    main()
