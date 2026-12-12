// SPDX-License-Identifier: MIT
// A plant is three layers sharing the same curved stem. Each point picks its
// branch once, so the leaves and buds stay on the tips as the wind turns.
#include "kiln_hooks.hlsl"

void seed(inout KilnSprite s, KilnContext c)
{
    s.aux = kiln_random(s);
}

// user0: path, reach, height, turns in radians per second.
// user1: branches, root elevation, bend, seconds to unfurl.
void grow(inout KilnSprite s, KilnContext c)
{
    float4 p = c.user0, q = c.user1;
    float u = s.aux, v = frac(59.71f * u), w = frac(843.23f * u);
    float a = 6.283185f * u;
    float t = c.t, age = s.age;
    float r, y;
    float3 tangent = float3(0, 1, 0);
    if (p.x < 2.5f) {
        // Seed heads fold out on different beats. The tips have a common
        // sway, while individual leaves fan away from the stem.
        float branch = floor(u * q.x);
        float phase = branch * 2.399963f;
        float opening = saturate(age / q.w - 0.27f * frac(0.73f * branch));
        float growth = opening * (2.0f - opening);
        float f = (p.x < 1.5f ? frac(u * q.x) : 1.0f) * growth;
        float h = p.z * (0.68f + 0.32f * frac(0.59f * branch));
        float wind = sin(age * p.w + phase);
        float curl = 4.7f * f + phase;
        float bend = q.z * (sin(curl) + f * wind);
        a = phase + f * 0.09f;
        r = p.y * (0.42f + 0.47f * frac(0.87f * branch + 0.33f)) + bend;
        y = q.y + f * h;
        float slope = q.z * (4.7f * cos(curl) + wind);
        tangent = float3(slope * cos(a) - 0.09f * r * sin(a), h, slope * sin(a) + 0.09f * r * cos(a));
        if (p.x > 0.5f) {
            float twist = v * 6.283185f + wind * 0.5f;
            float spread = growth * (p.x < 1.5f ? 0.14f : 0.08f);
            r += spread * sin(twist);
            a += spread * cos(twist) / max(0.1f, r);
            y += spread * w;
            tangent = float3(sin(twist + a), 0.4f + 0.5f * w, cos(twist + a));
        }
    } else if (p.x < 3.5f) {
        // Canopy lights drift independently through the entire volume.
        a += age * p.w * (v - 0.5f);
        r = p.y * (0.12f + 0.72f * sqrt(w)) + q.z * sin(v * 21.0f + age * 1.2f);
        y = q.y + p.z * v + q.z * cos(28.0f * w + age * (1.1f + u));
    } else {
        // A spell opens at the hand, rises on its recipient, or sweeps in
        // sprays to the healing range. Stagger the fronts in 3 dimensions.
        float lift = sin(3.141593f * t);
        float reach = t * (2.0f - t);
        a += age * p.w * (0.4f + v);
        r = p.y * reach * (0.32f + 0.68f * w);
        y = q.y + p.z * (q.z * t + lift * (v - 0.24f));
        tangent = float3(cos(a), v * 1.5f - 0.5f, sin(a));
    }
    // The zone transform may be pitched. Plants always grow upwards.
    float scale = c.scale * c.play.size;
    s.position = c.origin + float3(r * cos(a), y, r * sin(a)) * scale;
    s.velocity = normalize(tangent) * scale;
}

void gleam(inout KilnLook l, KilnSprite s, KilnContext c)
{
    if (c.user0.x < 2.5f) {
        float rise = saturate(s.age / c.user1.w);
        l.scale *= 0.45f + 0.55f * rise;
        // A ripple of light climbs the stalks on each healing tick.
        float phase = c.user0.x < 1.5f ? frac(s.aux * c.user1.x) : 1.0f;
        l.color *= 1.0f + 0.33f * cos(6.283185f * (s.age - phase * 0.66f));
    } else if (c.user0.x < 3.5f) {
        float pulse = sin(42.0f * s.aux + s.age * (2.2f + s.aux));
        l.alpha *= 0.58f + 0.42f * pulse;
        l.scale *= 1.0f + 0.25f * pulse;
    }
}

#define KILN_SPAWN seed
#define KILN_UPDATE grow
#define KILN_DRAW gleam
#include "kiln_hooks_main.hlsl"
