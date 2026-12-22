# SPDX-License-Identifier: MIT
"""Vulkan GLSL of the preview stage: a stand-in landscape, the game's particle records, bloom, and kiln.screen's own maths.

Set 0 holds everything; a program's bindings are numbered in the order stage.py lays them out. The viewport is upside down, so clip
space has y up; row 0 of every target is the top of the picture, and a screen pass's uv starts there too."""

COMMON = """#version 460
layout(std140, set = 0, binding = 0) uniform Frame {
    vec4 eye;          // xyz, w seconds
    vec4 axisX, axisY, axisZ;
    vec4 lens;         // f/aspect, f, near, aspect
    vec4 sun;          // towards the sun, w strength
    vec4 sunColor;     // rgb, w haze density
    vec4 skyColor;     // ambient
    vec4 hazeColor;
    vec4 zenith;
    vec4 crater;       // xyz centre, w radius
    vec4 dig;          // x depth now, y sear radius, z sear depth, w scorch 0..1
    vec4 lightCount;
    vec4 lightPos[16]; // xyz, w radius
    vec4 lightColor[16];
};
// precise: the four corners of a cell must hash alike in the cells beside it. NVIDIA's Vulkan compiler rounds differently without it: seams in grass and clouds.
float hash(vec2 p) {
    precise vec2 q = fract(p * vec2(123.34, 456.21)); precise float d = q.x * (q.x + 45.32) + q.y * (q.y + 45.32);
    precise vec2 r = q + d; precise float h = fract(r.x * r.y); return h;
}
float vnoise(vec2 p) {
    vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
float fbm(vec2 p) { float a = 0.5, s = 0.0; for (int i = 0; i < 5; i++) { s += a * vnoise(p); p = p * 2.03 + 17.1; a *= 0.5; } return s; }
float ground(vec2 p) {
    vec2 q = p - crater.xz;
    float r = length(q);
    float flat_ = smoothstep(30.0, 260.0, r);
    float h = crater.y + (fbm(p * 0.06) - 0.5) * 1.2 * smoothstep(0.0, 14.0, r) + (fbm(p * 0.0065 + 3.7) - 0.42) * 95.0 * flat_ * flat_;
    if (dig.x > 0.0 && r < crater.w) h = min(h, crater.y - dig.x * (1.0 - r * r / (crater.w * crater.w)));
    if (dig.z > 0.0 && r < dig.y) h = min(h, crater.y - dig.z * (1.0 - r * r / (dig.y * dig.y)));
    return h;
}
vec4 project(vec3 world) {
    vec3 d = world - eye.xyz;
    vec3 v = vec3(dot(d, axisX.xyz), dot(d, axisY.xyz), dot(d, axisZ.xyz));
    return vec4(v.x * lens.x, v.y * lens.y, lens.z, v.z);
}
vec3 skyAt(vec3 dir) {
    float h = clamp(dir.y, -0.1, 1.0);
    vec3 c = mix(hazeColor.rgb, zenith.rgb, pow(clamp(h, 0.0, 1.0), 0.55));
    float s = max(dot(dir, sun.xyz), 0.0);
    c += sunColor.rgb * (pow(s, 900.0) * 6.0 + pow(s, 12.0) * 0.10);
    float cloud = smoothstep(0.45, 0.85, fbm(dir.xz / max(dir.y + 0.12, 0.05) * 1.3));
    return mix(c, c * 1.15 + sunColor.rgb * 0.05, cloud * smoothstep(0.02, 0.3, dir.y) * 0.7);
}
vec3 haze(vec3 c, float dist) { return mix(hazeColor.rgb, c, exp(-dist * sunColor.w)); }
vec3 lights(vec3 p, vec3 n) {
    vec3 sum = vec3(0);
    for (int i = 0; i < int(lightCount.x); i++) {
        vec3 d = lightPos[i].xyz - p;
        float r = max(lightPos[i].w, 0.01), q = length(d);
        float w = clamp(1.0 - pow(q / r, 4.0), 0.0, 1.0);
        sum += lightColor[i].rgb * w * w / (q * q + 1.0) * max(dot(n, d / max(q, 0.001)) * 0.8 + 0.2, 0.0);
    }
    return sum;
}
"""

GROUND_VS = COMMON + """
layout(std430, set = 0, binding = 1) readonly buffer Grid { vec2 grids[]; };
layout(location = 0) out vec3 world;
void main() {
    vec2 grid = grids[gl_VertexIndex];
    vec2 p = crater.xz + sign(grid) * pow(abs(grid), vec2(2.4)) * 1400.0;
    world = vec3(p.x, ground(p), p.y);
    gl_Position = project(world);
}"""

GROUND_FS = COMMON + """
layout(location = 0) in vec3 world;
layout(location = 0) out vec4 color;
void main() {
    float e = 0.35;
    float h = ground(world.xz);
    vec3 n = normalize(vec3(h - ground(world.xz + vec2(e, 0)), e, h - ground(world.xz + vec2(0, e))));
    float r = length(world.xz - crater.xz);
    float big = fbm(world.xz * 0.035), fine = fbm(world.xz * 1.7);
    vec3 grass = mix(vec3(0.045, 0.075, 0.022), vec3(0.10, 0.115, 0.04), big) * (0.65 + 0.7 * fine);
    vec3 dirt = mix(vec3(0.10, 0.075, 0.05), vec3(0.16, 0.13, 0.095), fine);
    vec3 a = mix(grass, dirt, smoothstep(0.52, 0.66, fbm(world.xz * 0.05 + 9.0)));
    a = mix(a, vec3(0.13, 0.12, 0.11) * (0.7 + 0.6 * fine), smoothstep(0.75, 0.55, n.y));
    float burnt = dig.w * smoothstep(crater.w * 1.55, crater.w * 0.8, r + (fine - 0.5) * 9.0);
    if (dig.x <= 0.0) burnt = max(burnt, smoothstep(dig.y * 1.5, dig.y * 0.8, r) * step(0.01, dig.z));
    a = mix(a, vec3(0.018, 0.015, 0.014) * (0.6 + fine), burnt);
    vec3 c = a * (sunColor.rgb * sun.w * max(dot(n, sun.xyz), 0.0) + skyColor.rgb * (0.6 + 0.4 * n.y) + lights(world, n));
    color = vec4(haze(c, distance(world, eye.xyz)), 1);
}"""

# Boxes and cones: the caster, bystanders, a hut and trees, so that size and speed can be read.
PROP_VS = COMMON + """
layout(std430, set = 0, binding = 1) readonly buffer Mesh { float mesh[]; };     // position, normal
layout(std430, set = 0, binding = 2) readonly buffer Places { float places[]; };
layout(location = 0) out vec3 world; layout(location = 1) out vec3 n; layout(location = 2) flat out float material;
void main() {
    int v = gl_VertexIndex * 6, i = gl_InstanceIndex * 8;
    vec3 at = vec3(mesh[v], mesh[v + 1], mesh[v + 2]), normal = vec3(mesh[v + 3], mesh[v + 4], mesh[v + 5]);
    vec4 place = vec4(places[i], places[i + 1], places[i + 2], places[i + 3]);       // xz, yaw, on the ground (1) or absolute y
    vec4 size = vec4(places[i + 4], places[i + 5], places[i + 6], places[i + 7]);    // xyz, material
    float c = cos(place.z), s = sin(place.z);
    vec3 p = at * size.xyz;
    p = vec3(p.x * c + p.z * s, p.y, -p.x * s + p.z * c);
    vec2 q = place.xy;
    world = vec3(q.x, ground(q) + place.w, q.y) + p;
    n = normalize(vec3(normal.x * c + normal.z * s, normal.y, -normal.x * s + normal.z * c));
    material = size.w;
    gl_Position = project(world);
}"""

PROP_FS = COMMON + """
layout(location = 0) in vec3 world; layout(location = 1) in vec3 n; layout(location = 2) flat in float material;
layout(location = 0) out vec4 color;
void main() {
    vec3 a = material < 0.5 ? vec3(0.03, 0.055, 0.022) : material < 1.5 ? vec3(0.07, 0.05, 0.035) : material < 2.5 ? vec3(0.32, 0.10, 0.07) : vec3(0.2, 0.17, 0.13);
    a *= 0.75 + 0.5 * fbm(world.xz * 2.0 + world.y);
    vec3 m = normalize(n);
    vec3 c = a * (sunColor.rgb * sun.w * max(dot(m, sun.xyz) * 0.8 + 0.2, 0.0) + skyColor.rgb * (0.7 + 0.3 * m.y) + lights(world, m));
    color = vec4(haze(c, distance(world, eye.xyz)), 1);
}"""

SKY_VS = COMMON + """
layout(location = 0) out vec2 ndc;
void main() { ndc = vec2((gl_VertexIndex & 1) * 4 - 1, (gl_VertexIndex >> 1) * 4 - 1); gl_Position = vec4(ndc, 0, 1); }"""
SKY_FS = COMMON + """
layout(location = 0) in vec2 ndc; layout(location = 0) out vec4 color;
void main() { color = vec4(skyAt(normalize(axisX.xyz * ndc.x / lens.x + axisY.xyz * ndc.y / lens.y + axisZ.xyz)), 1); }"""

# TransparentInstanceData, 176 bytes: the fields Kiln's module writes, decoded as the game's Transparent_Forward does.
SPRITE_VS = COMMON + """
layout(std430, set = 0, binding = 1) readonly buffer Records { uint rec[]; };
layout(location = 0) out vec2 uv; layout(location = 1) flat out int id; layout(location = 2) out float depth; layout(location = 3) out vec3 rel;
vec3 rot(vec4 q, vec3 v) { return v + 2.0 * cross(q.xyz, cross(q.xyz, v) + q.w * v); }
float f(int i) { return uintBitsToFloat(rec[id * 44 + i]); }
void main() {
    id = gl_InstanceIndex;
    vec2 c = vec2[4](vec2(0, 0), vec2(0, 1), vec2(1, 1), vec2(1, 0))[int[6](0, 1, 2, 2, 3, 0)[gl_VertexIndex]];
    vec3 local = vec3(c.x - 0.5, 0.5 - c.y, 0);
    if (rec[id * 44 + 5] == 2u) local = local.xzy;     // sim.MESH: quad-xz lies flat, the top of its picture ahead
    rel = rot(vec4(f(15), f(16), f(17), f(18)), local * vec3(f(19), f(20), f(21))) + vec3(f(11), f(12), f(13));
    uv = c;
    gl_Position = project(rel + eye.xyz);
    depth = gl_Position.w;
}"""
SPRITE_FS = COMMON + """
#extension GL_EXT_nonuniform_qualifier : require
layout(std430, set = 0, binding = 1) readonly buffer Records { uint rec[]; };
layout(set = 0, binding = 2) uniform texture2D sceneDepth;
layout(set = 0, binding = 3) uniform sampler smooth_;
layout(set = 0, binding = 4) uniform texture2D textures[TEXTURES];
layout(location = 0) in vec2 uv; layout(location = 1) flat in int id; layout(location = 2) in float depth; layout(location = 3) in vec3 rel;
layout(location = 0) out vec4 color;
float f(int i) { return uintBitsToFloat(rec[id * 44 + i]); }
void main() {
    vec2 st = uv;
    uint flip = rec[id * 44 + 43], flags = rec[id * 44 + 39];
    if (flip != 0u) {
        uint cols = flip & 0xffffu, rows = flip >> 16, frame = uint(fract(f(42)) * float(cols * rows));
        st = (vec2(frame % cols, frame / cols) + uv) / vec2(cols, rows);
    }
    uint image = rec[id * 44 + 6];
    vec4 tex = image != 0u ? texture(sampler2D(textures[nonuniformEXT(image)], smooth_), st) : vec4(1);
    float a = f(25) * tex.a;
    float z = lens.z / max(texelFetch(sampler2D(sceneDepth, smooth_), ivec2(gl_FragCoord.xy), 0).r, 1e-7);
    if (depth > z) discard;
    if (f(14) > 0.001) a *= clamp((z - depth) / f(14), 0.0, 1.0);
    vec3 c = vec3(f(22), f(23), f(24)) * tex.rgb;
    if ((flags & 2u) != 0u) {
        vec3 near_ = vec3(0);   // the fog volume holds ambient and point light: no direction there
        for (int i = 0; i < int(lightCount.x); i++) {
            float q = distance(lightPos[i].xyz, rel + eye.xyz), w = clamp(1.0 - pow(q / max(lightPos[i].w, 0.01), 4.0), 0.0, 1.0);
            near_ += lightColor[i].rgb * w * w / (q * q + 1.0) * 0.5;
        }
        c *= skyColor.rgb + sunColor.rgb * sun.w * 0.35 + near_;
    }
    float t = exp(-length(rel) * sunColor.w);
    bool add = (flags & 1u) != 0u;
    color = vec4((c * t + (add ? vec3(0) : hazeColor.rgb * (1.0 - t))) * a, add ? 0.0 : a);
}"""

SCREEN_VS = """#version 460
layout(location = 0) out vec2 uv;
void main() { uv = vec2((gl_VertexIndex & 1) * 2, (gl_VertexIndex >> 1) * 2); gl_Position = vec4(uv.x * 2 - 1, 1 - uv.y * 2, 0, 1); }"""
DOWN_FS = """#version 460
layout(location = 0) in vec2 uv; layout(location = 0) out vec4 color;
layout(set = 0, binding = 0) uniform texture2D picture; layout(set = 0, binding = 1) uniform sampler smooth_;
layout(push_constant) uniform Push { vec2 texel; };
void main() {
    vec3 s = texture(sampler2D(picture, smooth_), uv).rgb * 4.0;
    for (int i = 0; i < 4; i++) s += texture(sampler2D(picture, smooth_), uv + texel * vec2((i & 1) * 2 - 1, (i >> 1) * 2 - 1)).rgb;
    color = vec4(min(s / 8.0, vec3(60.0)), 1);
}"""
UP_FS = """#version 460
layout(location = 0) in vec2 uv; layout(location = 0) out vec4 color;
layout(set = 0, binding = 0) uniform texture2D picture; layout(set = 0, binding = 1) uniform sampler smooth_;
layout(push_constant) uniform Push { vec2 texel; };
void main() {
    vec3 s = vec3(0);
    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) s += texture(sampler2D(picture, smooth_), uv + texel * vec2(x, y)).rgb * float((2 - abs(x)) * (2 - abs(y)));
    color = vec4(s / 16.0, 1);
}"""
# Tone curve: a common filmic fit, not the game's (unknown here). Then kiln.screen's effects exactly as native/services/screen does them.
FINAL_FS = """#version 460
layout(location = 0) in vec2 uv; layout(location = 0) out vec4 color;
layout(set = 0, binding = 0) uniform texture2D picture; layout(set = 0, binding = 1) uniform texture2D bloom;
layout(set = 0, binding = 2) uniform sampler smooth_;
layout(std140, set = 0, binding = 3) uniform Final { vec2 resolution; float bloomAmount; int count; vec4 fx[48]; };
const vec3 L = vec3(0.2126, 0.7152, 0.0722);
vec3 spow(vec3 v, float k) { return sign(v) * pow(abs(v), vec3(k)); }
vec3 apply(int i, vec3 src, float edge) {
    vec4 grade = fx[i * 6], bal = fx[i * 6 + 1], tint = fx[i * 6 + 2], vig = fx[i * 6 + 3], shape = fx[i * 6 + 4], fill = fx[i * 6 + 5];
    vec3 c = src * grade.x * bal.rgb;
    c = 0.18 * spow(c / 0.18, grade.y);
    c = dot(c, L) + (c - dot(c, L)) * grade.z;
    c = spow(c, grade.w);
    c = mix(c, c * tint.rgb, tint.a);
    c = mix(c, vig.rgb, smoothstep(shape.x, shape.x + shape.y, edge) * vig.a);
    c = mix(c, fill.rgb, fill.a);
    return mix(src, c, shape.w);
}
void main() {
    vec3 c = texture(sampler2D(picture, smooth_), uv).rgb;
    c = mix(c, texture(sampler2D(bloom, smooth_), uv).rgb, bloomAmount);
    c = clamp(c * (2.51 * c + 0.03) / (c * (2.43 * c + 0.59) + 0.14), 0.0, 1.0);
    float aspect = resolution.x / resolution.y;
    float edge = length((uv - 0.5) * vec2(aspect, 1.0)) / (0.5 * sqrt(aspect * aspect + 1.0));
    for (int i = 0; i < count; i++) c = apply(i, c, edge);
    c = clamp(c, 0.0, 1.0);
    color = vec4(mix(c * 12.92, 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c)), 1);
}"""
