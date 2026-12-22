// SPDX-License-Identifier: MIT
// The native sequence places each explosion at its own random point, 1 m above the
// surface. Its WaitTime is 0.5 s. Animate toward *that* anchor even when no one is hit.
#include "kiln_hooks.hlsl"

void seed(inout KilnSprite s, KilnContext c)
{
    s.aux = kiln_random(s);
    // +0.125: a real flame's flipbook starts anywhere, so no two in a wake are the same picture
    if (frac(c.user0.x) > 0.1f) { s.age = 8.0f * frac(s.aux * 2309.43f); s.life += s.age; }
}

void fly(inout KilnSprite s, KilnContext c)
{
    // mode, radius, initial altitude or rise, flight seconds.
    // For the wake, user1.x is the oldest sample (seconds behind the leading edge).
    float4 p = c.user0;
    float u = s.aux, v = frac(u * 79.17f), w = frac(u * 883.79f);
    float a = 6.283185f * u, age = s.age - (frac(p.x) > 0.1f ? 8.0f * frac(u * 2309.43f) : 0.0f);
    p.x = floor(p.x);
    float3 pos, tangent;
    if (p.x < 1.5f) {
        bool tail = p.x > 0.5f;
        float lag = tail ? w * c.user1.x : 0.0f;
        float t = saturate((age - lag) / p.w);
        float h = p.z * (1.0f - t * (0.56f + 0.44f * t));
        // A common incoming direction keeps the volley parallel. The front of the
        // rock tumbles toward the ground, followed by an unravelling plume.
        float3 axis = float3(-0.31f, 1.0f, 0.19f);
        float3 centre = axis * h - float3(0, 0.72f, 0);
        if (tail) {
            float r = p.y * (0.22f + w * (0.32f + 0.68f * v));
            a += 10.5f * w - 8.0f * age;
            pos = centre + float3(r * cos(a), r * (v - 0.5f), r * sin(a));
        } else {
            float z = 2.0f * v - 1.0f;
            float xy = sqrt(saturate(1.0f - z * z));
            float r = p.y * (0.75f + 0.25f * w);
            a += 10.5f * age;
            pos = centre + r * float3(xy * cos(a), xy * sin(a), z);
        }
        tangent = -axis;
    } else if (p.x < 2.5f) {
        // A hot spray opens, crests and falls back into the strike. Vary both
        // launch angle and speed, so there is no travelling horizontal ring.
        float t = c.t;
        float r = p.y * (0.2f + 0.8f * w);
        float rise = p.z * (0.12f + v * 0.88f);
        float3 radial = float3(cos(a), 0, sin(a));
        pos = radial * (r * t * (1.45f - 0.45f * t));
        pos.y = 4.0f * rise * t * (1.0f - t) - 0.65f;
        tangent = radial * (r * (1.45f - 0.9f * t));
        tangent.y = 4.0f * rise * (1.0f - 2.0f * t);
    } else {
        // After the core breaks up, individual hot wisps roll outward and upward.
        float t = c.t;
        float r = p.y * (0.2f + 0.8f * w) * (0.25f + 0.75f * t);
        a += (2.0f + v * 2.0f) * t;
        pos = float3(r * cos(a) + 0.6f * t * t, p.z * (0.22f + 0.78f * v) * t - 0.54f, r * sin(a));
        tangent = float3(-0.4f * sin(a), 1, 0.4f * cos(a));
    }
    // World-up is independent of the cursor's collision normal on a wall or slope.
    s.position = c.origin + pos * c.scale;
    s.velocity = tangent * c.scale;
}

void cool(inout KilnLook l, KilnSprite s, KilnContext c)
{
    if (floor(c.user0.x) == 1.0f) {
        float w = frac(s.aux * 883.79f);
        float dt = s.age - (frac(c.user0.x) > 0.1f ? 8.0f * frac(s.aux * 2309.43f) : 0.0f) - w * c.user1.x;
        l.alpha *= saturate(dt * 35.0f) * saturate((c.user0.w - dt) * 22.0f) * (1.0f - w * 0.73f);
        l.color *= float3(1.0f, 1.0f - 0.82f * w, 1.0f - 0.96f * w);
    }
}

#define KILN_SPAWN seed
#define KILN_UPDATE fly
#define KILN_DRAW cool
#include "kiln_hooks_main.hlsl"
