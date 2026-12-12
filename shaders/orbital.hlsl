// SPDX-License-Identifier: MIT
// Everything is measured in metres relative to a stationary world anchor. Every
// filament, bit of ejecta and convection cell keeps a stable phase for its life.
#include "kiln_hooks.hlsl"

void seed(inout KilnSprite s, KilnContext c)
{
    s.aux = kiln_random(s);
}

void travel(inout KilnSprite s, KilnContext c)
{
    // mode, radius, height, turns or speed, section width, phase, pitch, drift
    float4 p = c.user0, q = c.user1;
    float u = s.aux, v = frac(u * 127.63f), w = frac(u * 2309.43f);
    float pi = 3.14159265f, a = 2.0f * pi * u, t = c.t, age = s.age;
    float r, y;
    float3 tangent;
    if (p.x < 0.5f) {
        // An inward spiral with several rising vanes feeding the opening.
        float f = frac(w + age * q.w);
        a = floor(u * 7.0f) * 2.0f * pi / 7.0f + p.w * age + q.y + f * q.z;
        r = p.y * (1.0f - 0.81f * f) + (v - 0.5f) * q.x;
        y = (v - 0.6f) * p.z + sin(3.0f * a + age) * f * 1.35f;
        tangent = float3(-sin(a), 0.08f, cos(a));
    } else if (p.x < 1.5f) {
        // A continuous hot column and distinct counter-rotating helices along it.
        // Segments travel downward. At ignition the leading edge sweeps from the sky.
        float f = frac(v - age * q.w);
        a = floor(u * q.z) * 2.0f * pi / q.z + f * p.w + q.y * age;
        r = p.y + q.x * (w - 0.5f) + 0.13f * sin(17.0f * f - 9.0f * age);
        y = p.z * f;
        tangent = normalize(float3(-sin(a) * p.w * r, p.z, cos(a) * p.w * r));
    } else if (p.x < 2.5f) {
        // Draw fragments of air and stone inward under the beam.
        float f = frac(v + age * p.w);
        a += f * q.x;
        r = p.y * (1.0f - f * f);
        y = p.z * (0.1f + w) * f * f;
        tangent = normalize(float3(-cos(a), 0.2f + f, -sin(a)));
    } else if (p.x < 3.5f) {
        // One clock for the whole falling collar. Exactly the server's PulseAt
        // curve, with a trailing sheath that narrows toward the tip.
        float f = saturate(age / p.w);
        float d = 1.0f - f * (0.32f + 0.68f * f);
        // Keep the fastest surface roll below the initial descent speed.
        float b = 2.0f * pi * v + 3.6f * age;
        a += q.y * age;
        r = p.y + q.x * cos(b) + 0.38f * sin(5.0f * a);
        y = p.z * d + q.x * sin(b) + q.z * w * w;
        tangent = float3(-sin(a), 0, cos(a));
    } else if (p.x < 4.5f) {
        // A fast pressure dome. Separate, increasingly slow outer and inner surfaces.
        float f = 1.0f - (1.0f - t) * (1.0f - t) * (1.0f - t);
        float spread = f * (1.0f - q.x * w);
        r = p.y * sqrt(1.0f - v * v) * spread;
        y = p.z * v * spread;
        tangent = float3(cos(a), v, sin(a));
    } else if (p.x < 5.5f) {
        // The dusty bow wave rolls over itself as it spreads, with no planar ring.
        float b = 2.0f * pi * (v + t * p.w);
        float f = t * (2.0f - t);
        r = q.x + (p.y - q.x) * f + (cos(b) + w - 1.0f) * p.z;
        y = p.z * (1.15f + sin(b)) * (0.3f + 0.7f * f) + w * q.y;
        tangent = float3(cos(a), 0.25f, sin(a));
    } else if (p.x < 6.5f) {
        // Buoyant cap. The underside curls back inward as the crown flattens.
        float b = 2.0f * pi * v - p.w * t;
        float f = t * (2.0f - t);
        float cell = q.x * (0.34f + 0.66f * w) * (0.55f + f);
        a += 0.31f * t;
        r = p.y * (0.25f + 0.75f * f) + cell * cos(b) + 1.2f * sin(7.0f * a);
        y = q.y + p.z * f + cell * sin(b) + 1.6f * cos(5.0f * a);
        tangent = float3(cos(a), 0.5f, sin(a));
    } else if (p.x < 7.5f) {
        // Hot updraft widens into the underside of the cap.
        float f = frac(v + t * p.w);
        a += 1.9f * f + age;
        r = p.y * (0.34f + 0.5f * w + f * f * f) * (1.0f + 0.16f * sin(5.0f * a));
        y = (q.y + p.z * t * (2.0f - t)) * f;
        tangent = float3(-0.24f * sin(a), 1, 0.24f * cos(a));
    } else if (p.x < 8.5f) {
        // Lofts of incandescent grit carry their horizontal momentum across the rim.
        r = p.y * (0.24f + 0.76f * w) * t * (1.55f - 0.55f * t);
        y = p.z * (0.18f + 0.82f * v) * 4.0f * t * (1.0f - t);
        tangent = normalize(float3(p.y * cos(a), 4.0f * p.z * v * (1.0f - 2.0f * t), p.y * sin(a)));
    } else if (p.x < 9.5f) {
        // Seventeen fans, each with a heavy leading mass and a curling train of fragments.
        // Phase comes from one seed, so no per-frame jitter or server motion packets.
        float fan = min(16.0f, floor(u * 17.0f));
        float flight = 4.65f + 0.20f * fan;
        float lag = p.y * w * w;
        float sec = clamp(age - lag, 0.0f, flight);
        float f = sec / flight;
        float end = 32.0f + 35.0f * frac(fan * 0.381966f + 0.27f);
        float head = fan * 2.399963f + 0.22f;
        a = head + p.z * (v - 0.5f) + 0.023f * lag * sin(age * 3.0f + u);
        float spread = p.w * (w - 0.5f);
        r = 5.0f + (end - 5.0f + spread) * f * (1.20f - 0.20f * f);
        y = (4.905f + spread * 0.042f) * sec * (flight - sec) + lag * (v - 0.5f);
        tangent = float3(cos(a), 0.8f - 1.6f * f, sin(a));
    } else if (p.x < 10.5f) {
        // Secondary curtain of broken shale. Flight time sets launch speed for constant gravity.
        a += 0.27f * sin(11.0f * a);
        r = min(4.0f, p.y * 0.06f) + p.y * (0.35f + 0.65f * w) * t * (1.34f - 0.34f * t);
        y = 4.905f * age * max(0.0f, s.life - age);
        tangent = float3(cos(a), 1.0f - 2.0f * t, sin(a));
    } else {
        // Pieces of crust lift slowly during the sear. The last downstroke draws them into the core.
        float pull = t * t * t * t;
        a += t * (0.4f + v) + pull * 1.4f;
        r = p.y * (0.52f + 0.48f * w) * (1.0f - 0.93f * pull);
        y = (0.12f + 0.88f * v) * p.z * t * t * (1.0f - pull);
        tangent = float3(-sin(a), 1, cos(a));
    }
    float3 local = float3(r * cos(a), y, r * sin(a));
    s.position = c.origin + kiln_rotate(c.rotation, local * c.scale);
    s.velocity = kiln_rotate(c.rotation, tangent * c.scale);
}

void shape(inout KilnLook l, KilnSprite s, KilnContext c)
{
    float mode = c.user0.x;
    float v = frac(s.aux * 127.63f);
    if (mode == 1.0f) {
        float h = (s.position.y - c.origin.y) / c.user0.z;
        l.alpha *= saturate(12.0f * (h - 1.0f + s.age * 7.2f));
        l.color *= 0.85f + 0.15f * sin(25.0f * s.age + 14.0f * h);
    } else if (mode == 0.0f || mode == 2.0f || mode == 7.0f) {
        float f = mode == 0.0f ? frac(s.aux * 2309.43f + s.age * c.user1.w)
                  : frac(v + (mode == 7.0f ? c.t : s.age) * c.user0.w);
        l.alpha *= saturate(12.0f * min(f, 1.0f - f));
    }
    if (mode == 9.0f) {
        float flight = 4.65f + 0.20f * min(16.0f, floor(s.aux * 17.0f));
        float w = frac(s.aux * 2309.43f);
        float at = s.age - c.user0.y * w * w;
        l.alpha *= saturate(at * 9.0f) * saturate((flight - at) * 5.0f);
        if (at >= flight) l.visible = false;
    }
    if (mode >= 4.0f) {
        l.scale *= 0.67f + 0.53f * v;
        l.roll += 6.283185f * s.aux + (v - 0.5f) * s.age;
    }
}

#define KILN_SPAWN seed
#define KILN_UPDATE travel
#define KILN_DRAW shape
#include "kiln_hooks_main.hlsl"
