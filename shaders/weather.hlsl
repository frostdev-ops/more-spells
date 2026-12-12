// SPDX-License-Identifier: MIT
// Field effects are world-up, even when a staff points into a valley. The
// carrier supplies the centre. Ground markers are separate terrain samples.
#include "kiln_hooks.hlsl"

void scatter(inout KilnSprite s, KilnContext c)
{
    s.aux = kiln_random(s);
}

// user0 = path, zone radius, height, path parameter. See each path for user1.
// s.aux chooses a point once. Rebuild its position and streak tangent together
// on each frame, so interpolation never depends on the server's tick rate.
void advect(inout KilnSprite s, KilnContext c)
{
    float4 p = c.user0, q = c.user1;
    float t = c.t, u = s.aux, v = frac(113.17f * u), w = frac(593.71f * u);
    float a = 6.283185f * u;
    float3 local, tangent;
    if (p.x < 0.5f) {
        // Billows. Speed, then depth, radial fill, drift and lift. Vary
        // angular speed with radius so the air shears through the volume.
        float r = sqrt(v) * p.y * q.y;
        a += p.w * s.age * (1.2f - 0.5f * v);
        float h = p.z + q.x * (w - 0.5f + 0.3f * sin(a * 3.0f + t * 4.0f)) + q.w * t;
        local = float3(r * cos(a) + q.z * (1.0f - t), h, r * sin(a));
        tangent = float3(-sin(a) * p.w, q.w + 0.21f, cos(a) * p.w);
    } else if (p.x < 1.5f) {
        // A crosswind drives the hail under the cloud. On contact, break
        // the streak and throw a glint *back into* the field on a parabola.
        float f = saturate(t / 0.73f), b = saturate((t - 0.73f) / 0.27f);
        float r = sqrt(v) * p.y * (1.0f - 0.12f * b);
        float x = p.w * (1.0f - f) * (0.7f + w * 0.3f);
        float h = p.z * (1.0f - f * f) + 0.06f + q.x * 4.0f * b * (1.0f - b) * (0.5f + w);
        local = float3(r * cos(a) + x, h, r * sin(a));
        tangent = t < 0.73f ? float3(-p.w, -2.0f * p.z * f, 0)
                            : float3(-cos(a), 1.6f * (1.0f - 2.0f * b), -sin(a));
    } else if (p.x < 2.5f) {
        // Silk. A spoke joins the centre to a high or low anchor. A second
        // family crosses between the same anchors, sagging between them.
        float index = floor(u * p.w);
        float along = frac(u * p.w);
        float arc = 6.283185f / p.w;
        float angle = index * arc;
        float next = angle + q.x * arc;
        float3 tip = float3(cos(angle) * p.y, p.z * (0.57f + 0.36f * sin(angle * 3.0f)), sin(angle) * p.y);
        float3 root = q.x == 0.0f ? float3(0, 0.34f * p.z, 0) :
            float3(cos(next) * p.y, p.z * (0.57f + 0.36f * sin(next * 3.0f)), sin(next) * p.y);
        float sag = p.z * (0.12f + 0.04f * sin(s.age * 3.2f + angle));
        local = lerp(root, tip, along) * saturate(s.age * q.y + 0.04f);
        local.y -= 4.0f * along * (1.0f - along) * sag;
        tangent = tip - root - float3(0, 4.0f * (1.0f - 2.0f * along) * sag, 0);
    } else if (p.x < 3.5f) {
        // Suspended time. Two opposing streams of sand pinch together,
        // nearly stop moving and finally drop. The waist is above the player.
        float clock = 0.32f * (1.0f - (1.0f - t) * (1.0f - t)) + 0.68f * t * t * t * t;
        float y = (2.0f * v - 1.0f) * (1.0f - clock);
        float r = p.y * sqrt(w) * (0.055f + 0.945f * abs(y));
        a += clock * p.w;
        local = float3(r * cos(a), p.z * (0.5f + 0.49f * y) * (1.0f - t * t * t * t), r * sin(a));
        tangent = float3(-sin(a), -y, cos(a));
    } else if (p.x < 4.5f) {
        // Broken faults propagate along a dozen crooked spokes at each
        // two-second damage step. No continuous surface spans a cliff.
        float r = sqrt(v);
        a = floor(u * p.w) * 6.283185f / p.w + 0.11f * sin(13.0f * r + a * 3.0f) + 0.1f * w;
        float f = saturate((frac(s.age * q.x) - 0.31f * r - 0.055f * w) * 1.75f);
        float kick = 4.0f * f * (1.0f - f);
        float d = r * p.y * (0.9f + 0.1f * f);
        local = float3(d * cos(a), 0.04f + kick * p.z * (0.2f + w * 0.8f), d * sin(a));
        tangent = float3(cos(a), 2.1f * (1.0f - 2.0f * f), sin(a));
    } else {
        // Tendrils unfurl from scattered roots. Keep all points of each
        // tendril on the same growth clock. A small sway survives maturity.
        float stem = floor(u * p.w), f = frac(u * p.w);
        float rise = f * saturate((s.age - 0.6f * frac(stem * 0.73f)) * 2.2f);
        float r = p.y * 0.87f * sqrt((stem + 0.5f) / p.w);
        float curl = 6.6f * rise + stem + 0.19f * sin(2.7f * s.age + stem);
        float h = p.z * (0.45f + 0.55f * frac(stem * 0.37f));
        local = float3(r * cos(stem * 2.4f), rise * h, r * sin(stem * 2.4f));
        local += float3(cos(curl), 0, sin(curl)) * q.x * rise;
        tangent = float3(-sin(curl) * 6.6f * q.x * rise, h, cos(curl) * 6.6f * q.x * rise);
    }
    s.position = c.origin + local * c.scale;
    s.velocity = normalize(tangent) * c.scale;
}

void illuminate(inout KilnLook l, KilnSprite s, KilnContext c)
{
    float path = c.user0.x;
    if (path == 1.0f) {
        float impact = saturate(1.0f - 14.0f * abs(c.t - 0.73f));
        l.color *= 1.0f + impact * 2.4f;
        l.scale.x *= 1.0f + impact * 1.6f;
        l.scale.y *= c.t < 0.73f ? 0.32f + c.t : 0.19f;
    } else if (path == 2.0f) {
        l.color *= 1.0f + 0.38f * sin(12.0f * s.aux + 3.4f * s.age);
    } else if (path == 4.0f) {
        float height = (s.position.y - c.origin.y) / max(c.scale * c.user0.z, 0.001f);
        l.alpha *= saturate((height - 0.06f) * 6.0f);
    }
}

#define KILN_SPAWN scatter
#define KILN_UPDATE advect
#define KILN_DRAW illuminate
#include "kiln_hooks_main.hlsl"
