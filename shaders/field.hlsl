// SPDX-License-Identifier: MIT
// Short-lived spell volumes. The cone transform points down the actual cast
// (+Z), so its particles travel from the staff to the full width of the hit.
#include "kiln_hooks.hlsl"

void seed(inout KilnSprite s, KilnContext c)
{
    s.aux = kiln_random(s);
}

void travel(inout KilnSprite s, KilnContext c)
{
    float4 p = c.user0, q = c.user1;
    float t = c.t, u = s.aux, v = frac(73.71f * u), w = frac(1163.13f * u);
    float a = 6.283185f * u;
    float3 local, tangent;
    if (p.x < 0.5f) {
        // Fan: distance, angle from centre, emitter offset. Each band has
        // thickness in elevation and an independent rolling leading edge.
        float yaw = p.z * (q.x + q.y * (2.0f * u - 1.0f));
        float d = p.y * (0.76f + 0.24f * w) * (1.0f - (1.0f - t) * (1.0f - t));
        float lift = q.z * (v - 0.42f) + q.w * sin(7.0f * t + a);
        tangent = normalize(float3(sin(yaw), lift, cos(yaw)));
        local = tangent * d - float3(0, 0, p.w);
    } else if (p.x < 1.5f) {
        // Hail descends diagonally, ending inside the damage circle. After
        // impact each shard kicks up in a short outward ricochet.
        float r = sqrt(v) * p.y;
        float f = saturate(t / 0.8f), bounce = saturate((t - 0.8f) * 5.0f);
        float h = p.z * (1.0f - f * f) + bounce * (1.0f - bounce) * 1.65f;
        local = float3(r * cos(a) + (1.0f - f) * p.w, h + 0.05f, r * sin(a));
        tangent = normalize(float3(-0.22f, t < 0.8f ? -1.0f : 1.0f - 2.0f * bounce, 0.12f));
    } else if (p.x < 2.5f) {
        // Inward spiral. The last few points sink into the centre.
        a += t * (p.w + t * q.x);
        float r = p.y * (1.0f - t * t);
        local = float3(r * cos(a), p.z * (0.06f + v * sin(3.141593f * t)), r * sin(a));
        tangent = float3(-sin(a), 0, cos(a));
    } else if (p.x < 3.5f) {
        // Thorns emerge at staggered depths across the floor and lean away
        // from the centre. The different heights keep the perimeter porous.
        float r = sqrt(v) * p.y;
        float h = p.z * (0.27f + 0.73f * w) * saturate((t - u * 0.065f) * 17.0f);
        local = float3(r * cos(a), h * 0.45f, r * sin(a));
        tangent = float3(0.36f * cos(a), 1.0f, 0.36f * sin(a)) * h;
    } else {
        // Trace pieces run from -1 to +1 along local Y. Pin both ends of
        // each bend so neighbouring pieces touch even with different seeds.
        float b = p.z * u + q.x + p.w * t;
        float envelope = sin(3.141593f * u) * p.y;
        float x = sin(b), z = cos(b);
        if (p.x == 5.0f) {
            x = abs(frac(b) * 2.0f - 1.0f) - 0.5f;
            z = abs(frac(b * 0.67f) * 2.0f - 1.0f) - 0.5f;
        }
        local = float3(envelope * x, 2.0f * u - 1.0f, envelope * z);
        tangent = float3(0, 1, 0);
    }
    s.position = c.origin + kiln_rotate(c.rotation, local * c.scale);
    s.velocity = kiln_rotate(c.rotation, tangent * c.scale);
}

void fade(inout KilnLook l, KilnSprite s, KilnContext c)
{
    if (c.user0.x == 1.0f && c.t > 0.8f) {
        l.color *= 1.6f;
        l.scale.y *= 0.3f;
    }
    if (c.user0.x == 3.0f) l.alpha *= saturate((c.t - s.aux * 0.065f) * 18.0f);
}

#define KILN_SPAWN seed
#define KILN_UPDATE travel
#define KILN_DRAW fade
#include "kiln_hooks_main.hlsl"
