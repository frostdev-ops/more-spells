// SPDX-License-Identifier: MIT
// Five more motions for the library of looks (docs/VFX-LIBRARY.md), for places that last and for what is held, beside shaders/kit.hlsl and with its habits: the block's
// "shader".constants are user0 = (motion + flags, a, b, c) and user1 = (d, e, f, g). Metres and seconds, +y up, +z ahead. "size" scales a piece, "speed" its time.
// Flag, added to the motion's number: 0.25 dust (a fifth of the play's tint), 0.5 pale (half of it).
#include "kiln_hooks.hlsl"

static const float TAU = 6.28318531f;
static const float ROLL = 0.0f, SINK = 1.0f, TETHER = 2.0f, DRAW = 3.0f, BRAKE = 4.0f;

struct Part { float mode, u, v, w, x, age, life, t; float length; float4 p, q; bool dust, pale; };

float soft(float f) { f = saturate(f); return f * f * (3.0f - 2.0f * f); }
float quick(KilnContext c) { return max(c.play.speed, 0.05f); }

Part read(KilnSprite s, KilnContext c)
{
    Part k;
    k.p = c.user0; k.q = c.user1;
    k.mode = floor(k.p.x);
    uint bits = (uint)((k.p.x - k.mode) * 4.0f + 0.1f);
    k.pale = (bits & 2u) != 0u; k.dust = (bits & 1u) != 0u;
    k.u = s.aux;
    k.v = frac(k.u * 127.63f); k.w = frac(k.u * 2309.43f); k.x = frac(k.u * 41.17f + k.v * 3.1f);
    k.length = 10.0f * c.scale / max(c.scale * c.play.size, 0.001f);
    k.age = max(s.age, 0.0f) * quick(c); k.life = max(s.life * quick(c), 0.001f); k.t = saturate(k.age / k.life);
    return k;
}

// ROLL: how far round the roller something is; 0 its front, a quarter its top
float round_(Part k) { return TAU * k.v - k.q.x * k.age * (0.75f + 0.5f * k.x); }

float3 spot(Part k, float later)
{
    float4 p = k.p, q = k.q;
    if (k.mode != TETHER) k.age += later;
    k.t = saturate(k.age / k.life);
    if (k.mode == ROLL) {
        // a front like a breaking wave, bent forward: radius of the bend, half its angle, height | turning (rad/s, the top goes ahead), depth (share of the
        // height), how low it is at its ends (share), seconds until it stands
        float side = 2.0f * k.u - 1.0f, low = lerp(1.0f, q.z, side * side), up = soft(k.age / max(q.w, 0.01f) + 0.25f);
        float b = round_(k), r = 0.5f * p.w * low * (0.55f + 0.45f * k.w) * up, a = side * p.z + 0.05f * sin(9.0f * k.x + k.age * 0.6f);
        float out_ = p.y + (cos(b) - 0.7f) * r * q.y * 2.0f;
        return float3(out_ * sin(a), 0.12f * p.w * up + r * (1.0f + sin(b)), out_ * cos(a));
    }
    if (k.mode == TETHER) {
        // one chain from the ground to a body, a single sprite with "align": "velocity" and "stretch": 1. where it stands round the body (turns), how far
        // off, height it holds at | the body's radius, seconds it takes to get there, how much it shakes when it goes taut (m)
        float a = TAU * p.y, since = max(k.age - q.y, 0.0f), on = saturate(k.age / q.y);
        float2 out_ = float2(cos(a), sin(a));
        float3 foot = float3(out_.x * p.z, 0.0f, out_.y * p.z), body = float3(out_.x * q.x, p.w, out_.y * q.x);
        float3 end = lerp(foot, body, on * on) + float3(0.0f, 0.35f * sin(3.14159f * on) + q.z * exp(-7.0f * since) * sin(48.0f * since), 0.0f);
        return later > 0.5f ? end : 0.5f * (foot + end);
    }
    if (k.mode == DRAW) {
        // out of something at the far end of a line (the effect's scale is its length, 10 m at 1) and to its start: how far the strands bow out, strands,
        // wobble | how late they hurry (power), turning of the strands (rad/s), radius they leave from, height share of the bow
        float f = pow(k.t, q.x), s_ = floor(k.u * p.z), a = TAU * (s_ + 0.3f * sin(7.0f * s_)) / p.z + q.y * k.age;
        float r = p.y * (0.55f + 0.45f * sin(4.1f * s_ + 1.0f)) * pow(sin(3.14159f * pow(1.0f - f, 0.7f)), 1.0f) + p.w * (k.w - 0.5f) * (1.0f - 0.7f * f) + q.z * (k.x - 0.5f) * (1.0f - f);
        return float3(r * cos(a), abs(r * sin(a)) * q.w + 0.5f * p.w * (k.v - 0.5f) * (1.0f - f), (1.0f - f) * k.length);
    }
    if (k.mode == BRAKE) {
        // everything that turns round a middle and loses its way, as in thick air: radius, height, turning at the start (rad/s) | how hard it is braked (1/s),
        // inner radius (share), how far it sinks at the end (m), foot
        float a = TAU * k.u + p.w * (0.75f + 0.5f * k.x) * (1.0f - exp(-q.x * k.age)) / q.x, r = p.y * lerp(q.y, 1.0f, sqrt(k.v));
        return float3(r * cos(a), q.w + p.z * k.w - q.z * k.t * k.t + 0.05f * sin(k.age * 1.3f + 20.0f * k.v), r * sin(a));
    }
    // SINK, into something that hangs over the ground: radius it comes from, height it goes to, turns | height it comes from, how late it hurries (power),
    // radius it goes to, height it leaves the ground at (share of the way)
    float f = pow(k.t, q.y), r = lerp(p.y * (0.72f + 0.28f * k.w), q.z, f), a = TAU * (k.u + p.w * f * (0.8f + 0.4f * k.x));
    float lift = saturate((f - q.w) / (1.0f - q.w));
    return float3(r * cos(a), lerp(q.x * (0.25f + 0.75f * k.v), p.z + (k.v - 0.5f) * 0.4f, lift * lift), r * sin(a));
}

void seed(inout KilnSprite s, KilnContext c)
{
    s.aux = kiln_random(s);
    s.life /= quick(c);
}

void travel(inout KilnSprite s, KilnContext c)
{
    Part k = read(s, c);
    float size = c.scale * c.play.size;
    float3 here = spot(k, 0.0f), way = k.mode == TETHER ? 2.0f * (spot(k, 1.0f) - here) : (spot(k, 0.01f) - here) * 100.0f;
    s.position = c.origin + kiln_rotate(c.rotation, here) * size;
    s.velocity = kiln_rotate(c.rotation, way) * size;
}

void draw(inout KilnLook l, KilnSprite s, KilnContext c)
{
    Part k = read(s, c);
    if (k.dust || k.pale) {
        float3 tint = max(c.play.tint, 0.02f);
        l.color *= lerp(1.0f, tint, k.dust ? 0.2f : 0.5f) / tint;
    }
    if (k.mode == ROLL) {
        float b = round_(k), top = 0.5f + 0.5f * sin(b), side = abs(2.0f * k.u - 1.0f);
        l.scale *= 0.7f + 0.6f * k.x;
        l.color *= (0.42f + 0.75f * top * top + 0.12f * saturate(cos(b))) * (0.85f + 0.3f * k.w);      // light from above, its foot in its own shade
        l.alpha *= 1.0f - 0.75f * soft((side - 0.7f) / 0.3f);
        l.roll -= k.q.x * k.age * 0.35f * (k.u > 0.5f ? 1.0f : -1.0f);
    } else if (k.mode == TETHER) {
        l.alpha *= saturate(k.age * 40.0f) * saturate((k.life - k.age) * 5.0f);
    } else if (k.mode == DRAW) {
        l.scale *= (0.6f + 0.8f * k.x) * lerp(1.15f, 0.55f, k.t);
        l.color *= 0.7f + 0.6f * k.w;
    } else if (k.mode == BRAKE) {
        l.scale *= 0.6f + 0.8f * k.x;
        l.alpha *= saturate(k.age * 8.0f);
    } else {
        l.scale *= (0.6f + 0.8f * k.x) * lerp(1.0f, 0.35f, k.t * k.t);
        l.color *= 0.75f + 0.5f * k.w;
    }
}

#define KILN_SPAWN seed
#define KILN_UPDATE travel
#define KILN_DRAW draw
#include "kiln_hooks_main.hlsl"
