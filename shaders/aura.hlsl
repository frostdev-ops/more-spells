// SPDX-License-Identifier: MIT
// Each burst is one extended exposure. Rebuild it in the living emitter's
// frame every tick, including on the very first frame and after teleports.
#include "kiln_hooks.hlsl"

void seed(inout KilnSprite s, KilnContext c)
{
    s.aux = kiln_random(s);
}

// user0 = path, radius (m), vertical excursion (m), angular speed (rad/s)
// user1 = phase (rad), arc length (rad), elevation (m), path-specific parameter
// Path 0: inclined arcs, or a single fixed light when the radius is zero.
// Path 1: rising or falling helix. Path 2: guardian with a tapering, twisting tail.
// Path 3: pitched radial blade. Path 4: drifting points on a spherical shell.
// Path 5: doorway. Its frame faces the other end of the passage.
void follow(inout KilnSprite s, KilnContext c)
{
    float4 p = c.user0, q = c.user1;
    float u = s.aux;
    float a = p.w * s.age + q.x - u * q.y;
    float r = p.y;
    float h = q.z;
    float3 tangent = float3(-sin(a), 0.0f, cos(a));
    if (p.x == 5.0f) {
        // Two ropes twist around a vertical ellipse, with a narrower throat in
        // between. Follow the actual doorway yaw, including from the side.
        float phase = a * 5.0f - s.age * 2.7f + q.x;
        float depth = q.w * sin(phase);
        float width = r + 0.045f * cos(phase);
        float3 doorway = float3(width * cos(a), h + p.z * sin(a), depth);
        tangent = float3(-width * sin(a), p.z * cos(a), 5.0f * q.w * cos(phase));
        s.position = c.origin + kiln_rotate(c.rotation, doorway * c.scale);
        s.velocity = kiln_rotate(c.rotation, normalize(tangent) * c.scale);
        return;
    }
    if (p.x < 0.5f) {
        h += p.z * sin(a * q.w);
        tangent.y = p.z * q.w * cos(a * q.w) / max(r, 0.05f);
    } else if (p.x < 1.5f) {
        float t = frac(u + s.age * q.w);
        a = p.w * s.age + q.x - t * q.y;
        r *= 0.72f + 0.28f * sin(3.141593f * t);
        h += p.z * (t - 0.5f);
        tangent = float3(-sin(a), -p.z / max(0.05f, r * q.y), cos(a));
    } else if (p.x < 2.5f) {
        float curl = u * 14.0f - s.age * 4.0f;
        h += p.z * sin(2.0f * a) + q.w * u * sin(curl);
        r += q.w * u * cos(curl);
        tangent.y = 2.0f * p.z * cos(2.0f * a) / r;
    } else if (p.x < 3.5f) {
        // A single hot spine with a curved, fading cutting edge behind it.
        h += p.z * sin(a * 2.0f);
        tangent = float3(cos(a), q.w, sin(a));
    } else {
        float y = 2.0f * frac(u * 37.73f) - 1.0f;
        r *= sqrt(saturate(1.0f - y * y));
        h += p.z * y;
        tangent = float3(-sin(a), q.w, cos(a));
    }
    float3 local = float3(r * cos(a), h, r * sin(a));
    // Keep the orbit level even when the attached actor banks or turns.
    s.position = c.origin + local * c.scale;
    // Only the projected tangent is used, for the orientation of a streak.
    // Integration cannot accumulate displacement because follow runs after it.
    s.velocity = normalize(tangent) * c.scale;
}

void shape(inout KilnLook l, KilnSprite s, KilnContext c)
{
    float path = c.user0.x;
    if (path == 1.0f) {
        float rise = frac(s.aux + s.age * c.user1.w);
        l.alpha *= sin(3.141593f * rise);
    } else if (path == 4.0f) {
        l.alpha *= 0.62f + 0.38f * sin(s.aux * 38.0f + s.age * 3.5f);
    } else if (c.user1.y > 0.0f && c.user1.y < 6.28f) {
        float weight = 1.0f - s.aux;
        l.alpha *= weight;
        l.scale *= 0.48f + 0.52f * weight;
    }
}

#define KILN_SPAWN seed
#define KILN_UPDATE follow
#define KILN_DRAW shape
#include "kiln_hooks_main.hlsl"
