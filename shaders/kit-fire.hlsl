// SPDX-License-Identifier: MIT
// Four motions for fire, water and what flies, beside shaders/kit.hlsl and with its habits: the block's "shader".constants are user0 = (motion + flags, a, b, c) and
// user1 = (d, e, f, g). Metres and seconds, +y up. The play's "size" scales a piece, its "speed" the whole of its time.
//
// Flags, added to the motion's number: 0.125 the flipbook starts anywhere, 0.0625 real: a picture with the colours of real fire in it, which lives only
// where the tint is warm, 0.03125 cold: its twin in grey for all other tints, 0.25 dust: a fifth of the play's tint, 0.5 pale: half of it. With any flag "size", "alpha" and
// "color" are plain numbers and the fade comes from here.
#include "kiln_hooks.hlsl"

static const float TAU = 6.28318531f, HEAD = 8.0f, PICTURE = 100.0f;
static const float3 FIRE = float3(1.0f, 0.195f, 0.027f);       // the tint "fire" (#ff7a2e): a real picture stays as it is under it

struct Part { float mode, u, v, w, x, head, age, life, t; float4 p, q; bool loop, real, cold, dust, pale; };

float quick(KilnContext c) { return max(c.play.speed, 0.05f); }
bool warm(KilnContext c) { return c.play.tint.r > c.play.tint.g && c.play.tint.g > c.play.tint.b && c.play.tint.r > 2.5f * c.play.tint.b; }

Part read(KilnSprite s, KilnContext c)
{
    Part k;
    k.p = c.user0; k.q = c.user1;
    k.mode = floor(k.p.x);
    uint bits = (uint)((k.p.x - k.mode) * 32.0f + 0.1f);
    k.pale = (bits & 16u) != 0u; k.dust = (bits & 8u) != 0u; k.loop = (bits & 4u) != 0u; k.real = (bits & 2u) != 0u; k.cold = (bits & 1u) != 0u;
    k.u = s.aux; k.v = frac(k.u * 127.63f); k.w = frac(k.u * 2309.43f); k.x = frac(k.u * 41.17f + k.v * 3.1f);
    k.head = k.mode == 1.0f ? floor(16.0f * k.w) * PICTURE + 0.5f : (k.loop ? HEAD * k.w : 0.0f);
    k.age = max((s.age - k.head) * quick(c), 0.0f);
    k.life = max((s.life - k.head) * quick(c), 0.001f);
    k.t = saturate(k.age / k.life);
    return k;
}

void seed(inout KilnSprite s, KilnContext c)
{
    s.aux = kiln_random(s);
    s.life /= quick(c);
    Part k = read(s, c);
    if (k.real && !warm(c) || k.cold && warm(c)) { s.alive = false; return; }
    s.age = k.head;
    s.life += k.head;
    float size = c.scale * c.play.size, a = TAU * k.u;
    // TRACK: radius, height of its middle over the effect's place, rise (m/s) | how long until it stands, what is left of its size at the end. It stays where
    // the thing that dropped it was
    if (k.mode == 0.0f) s.position = c.origin + float3(cos(a) * k.p.y * sqrt(k.v), k.p.z, sin(a) * k.p.y * sqrt(k.v)) * size;
    if (k.mode == 2.0f) { s.position = c.origin; s.spin = 0.0f; }
    s.velocity = 0.0f;
}

void travel(inout KilnSprite s, KilnContext c)
{
    Part k = read(s, c);
    float size = c.scale * c.play.size;
    if (k.mode == 0.0f) { s.position.y += k.p.w * size * quick(c) * c.dt; s.velocity = 0.0f; return; }
    if (k.mode == 2.0f) {
        // BODY, what a flight carries: height, 1 goes out when the flight ends, seconds to open | turning (rad/s), how far it tumbles about its middle.
        // spin counts how long it has stood still
        float b = TAU * k.u + 5.0f * k.age;
        float3 at = c.origin + float3(cos(b) * k.q.y, k.p.y + 0.01f * k.u, sin(b) * k.q.y) * size;
        if (k.p.z > 0.5f && c.dt > 0.0f) {
            s.spin = length(at - s.position) < 0.004f + 6.0f * k.q.y * size * c.dt ? s.spin + c.dt : 0.0f;
            if (s.spin > 1.0f) s.alive = false;
        }
        s.position = at; s.velocity = 0.0f;
        return;
    }
    // PLATE, one of sixteen pictures that lies on a body: its radius, foot, height | how white it gets
    float a = TAU * k.u;
    s.position = c.origin + float3(cos(a) * k.p.y, k.p.z + k.p.w * k.v, sin(a) * k.p.y) * size;
    s.velocity = 0.0f;
}

void draw(inout KilnLook l, KilnSprite s, KilnContext c)
{
    Part k = read(s, c);
    if (k.dust || k.pale) { float3 tint = max(c.play.tint, 0.02f); l.color *= lerp(1.0f, tint, k.dust ? 0.2f : 0.5f) / tint; }
    if (k.real) l.color *= pow(max(c.play.tint, 0.002f) / FIRE, 0.6f) / max(c.play.tint, 0.002f);
    if (k.mode == 0.0f) {
        float open = saturate(k.age / max(k.q.x, 0.01f));
        l.scale *= (0.65f + 0.7f * k.x) * lerp(0.35f, 1.0f, open) * lerp(1.0f, k.q.y, k.t * k.t);
        if (k.loop || k.real || k.cold || k.dust) l.alpha *= saturate(open * 2.0f) * saturate((1.0f - k.t) * 3.0f);
        l.color *= 0.8f + 0.4f * k.v;
        return;
    }
    if (k.mode == 2.0f) {
        l.visible = l.visible && !(k.p.z > 0.5f && s.spin > 0.08f);
        l.alpha *= saturate(k.age * 25.0f) * saturate((k.life - k.age) * 8.0f);
        l.scale *= lerp(0.4f, 1.0f, k.p.w > 0.0f ? saturate(k.age / k.p.w) : 1.0f);
        l.roll += k.q.x * k.age;
        return;
    }
    // metal takes a while to glow: dull red, orange, nearly white, and back
    float heat = sin(3.14159f * k.t); heat *= heat;
    l.scale *= 0.7f + 0.6f * k.x;
    l.alpha *= saturate(heat * 2.2f);
    l.color *= lerp(float3(0.35f, 0.10f, 0.05f), float3(1.0f, 1.0f, 1.0f), heat) + k.q.x * heat * heat * float3(0.2f, 0.6f, 0.9f);
    l.roll += (k.x - 0.5f) * 1.2f;
}

#define KILN_SPAWN seed
#define KILN_UPDATE travel
#define KILN_DRAW draw
#include "kiln_hooks_main.hlsl"
