// SPDX-License-Identifier: MIT
// Six motions for fire, water, wind and what flies, beside shaders/kit.hlsl and with its habits: the block's "shader".constants are user0 = (motion + flags, a, b, c) and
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
    k.head = k.mode == 1.0f ? (k.q.y > 0.0f ? floor(4.0f * k.w) * k.q.y : floor(16.0f * k.w) * PICTURE + 0.5f) : (k.loop ? HEAD * k.w : 0.0f);
    k.age = max((s.age - k.head) * quick(c), 0.0f);
    k.life = max((s.life - k.head) * quick(c), 0.001f);
    k.t = saturate(k.age / k.life);
    return k;
}

// TRACK: how much of its size it has now
float full(Part k) { return lerp(0.35f, 1.0f, saturate(k.age / max(k.q.x, 0.01f))) * lerp(1.0f, k.q.y, k.t * k.t); }

// STREAM: where one of many streaks is that run ahead side by side: reach, half its width at the start and at the end | height of its middle over the
// effect's place, half its height, how far they all sway together. They end at different distances
float3 stream(Part k, float t)
{
    float f = 1.0f - (1.0f - t) * (1.0f - t), z = 0.6f + 1.8f * k.x + k.p.y * (0.42f + 0.58f * k.w) * f;
    float x = (2.0f * k.u - 1.0f) * lerp(k.p.z, k.p.w, saturate(z / max(k.p.y, 0.1f))) + k.q.z * sin(0.55f * z);
    return float3(x, max(k.q.x + (2.0f * k.v - 1.0f) * k.q.y + 0.4f * k.q.z * sin(0.4f * z + 2.0f * k.u), -0.8f), z);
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
    // TRACK: radius, height of its middle over the effect's place, rise (m/s) | how long until it stands, what is left of its size at the end, its size if its foot is to stay
    // on the ground (0: it shrinks about its middle). It stays where
    // the thing that dropped it was
    if (k.mode == 0.0f) s.position = c.origin + float3(cos(a) * k.p.y * sqrt(k.v), k.p.z, sin(a) * k.p.y * sqrt(k.v)) * size, s.spin = 0.0f;
    if (k.mode == 2.0f) { s.position = c.origin; s.spin = 0.0f; }
    s.velocity = 0.0f;
    if (k.mode == 3.0f) { s.velocity = kiln_rotate(c.rotation, float3(0, 0, -1)); s.position = c.origin + s.velocity * k.p.y * size; s.spin = 0.10f; }
    if (k.mode == 4.0f) { s.position = c.origin; s.velocity = kiln_rotate(c.rotation, float3(0, 0, -1)); s.spin = 0.10f; }
}

void travel(inout KilnSprite s, KilnContext c)
{
    Part k = read(s, c);
    float size = c.scale * c.play.size;
    if (k.mode == 0.0f) {
        // what shrinks keeps its foot on the ground: spin holds how far its middle has sunk
        float sunk = 0.42f * k.q.z * (0.65f + 0.7f * k.x) * (1.0f - full(k));
        s.position.y += (k.p.w * quick(c) * c.dt - (sunk - s.spin)) * size;
        s.spin = sunk; s.velocity = 0.0f;
        return;
    }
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
    if (k.mode == 3.0f) {
        // DROP, one picture that always lies along the flight, its head (the picture's foot) in front: metres its middle lies behind, 1 goes out when the
        // flight ends, seconds to open | how short it is when it leads straight away from the eye. Not seen before the flight has moved it once
        // The sprite's own step (Kiln moves it by its velocity) is no flight: without taking it off, the drop never stands still and hangs at the target
        float3 dir = -normalize(s.velocity), went = c.origin - (s.position + dir * k.p.y * size);
        float far = length(went), moved = length(went + s.velocity * c.dt);
        if (far > 0.01f) dir = s.spin > 0.05f ? went / far : normalize(lerp(dir, went / far, 0.5f));
        s.spin = moved > 0.01f || c.dt <= 0.0f ? 0.0f : s.spin + c.dt;
        if (k.p.z > 0.5f && s.spin > 1.0f) s.alive = false;
        s.position = c.origin - dir * k.p.y * size; s.velocity = -dir;
        return;
    }
    if (k.mode == 4.0f) {
        // THREAD, a stretch of the way the flight took, left where it was: metres it is long, metres behind, how fast it sags (m/s2). Pieces join when
        // a flight at so many m/s leaves speed / length of them a second
        if (s.spin > 0.05f) {
            float3 went = c.origin - s.position;
            float far = length(went);
            if (far < 0.01f || c.dt <= 0.0f) return;
            s.velocity = -went / far; s.position = c.origin + s.velocity * (k.p.z * size + k.p.y * 0.5f); s.spin = 0.0f;
            return;
        }
        s.position.y -= k.p.w * k.age * quick(c) * c.dt;
        return;
    }
    if (k.mode == 5.0f) {
        float3 at = stream(k, k.t);
        s.position = c.origin + kiln_rotate(c.rotation, at) * size;
        s.velocity = normalize(kiln_rotate(c.rotation, at - stream(k, k.t - 0.03f)));   // from where it was: ahead of its end lies nothing
        return;
    }
    // PLATE, one of sixteen pictures that lies on a body: its radius, foot, height | how white it gets, or 0 and the seconds one of four films lasts
    // A film's plate lies flat on the body, which is wider at the shoulders: its velocity is where it faces
    float a = TAU * k.u, film = step(0.0001f, k.q.y), wide = k.p.y * lerp(1.0f, 0.90f + 0.14f * sin(2.9f * k.v), film);
    s.position = c.origin + float3(cos(a) * wide, k.p.z + k.p.w * k.v, sin(a) * wide) * size;
    s.velocity = float3(cos(a), 0.0f, sin(a)) * film;
}

static const float2 LEVEL = float2(0.990f, 0.139f);
// shaders/kit.hlsl's: how much of a line is left on the screen for an eye that isn't endlessly far away, and how the sprite has to lie
float seen(KilnSprite s, KilnContext c, float2 tilt, inout float roll, out float2 right)
{
    right = 0.0f;
    float3 way = s.velocity / max(length(s.velocity), 0.0001f);
    float cr = cos(roll), sr = sin(roll), b = way.y * tilt.x, level = 1.0f - way.y * way.y;
    float a = tilt.y * tilt.y * sr * sr + cr * cr;
    float part = (cr * b + sqrt(max(cr * cr * b * b - a * (b * b - level * tilt.y * tilt.y), 0.0f))) / a;
    if (level < 0.02f || part < 0.0001f) return saturate(part);
    float2 look = float2(-sr, cr) * part;                                                    // the line on the screen, from endlessly far
    float on = (look.y - b) / tilt.y;                                                        // how much of it leads away along the ground
    right = float2(look.x * way.x + on * way.z, look.x * way.z - on * way.x) / level;
    float3 at = s.position - c.origin;
    float f = dot(at.xz, float2(-right.y, right.x)), far = max(6.0f + 1.2f * length(at) + f * tilt.x - at.y * tilt.y, 1.0f);
    look -= float2(dot(at.xz, right), f * tilt.y + at.y * tilt.x) / far * (on * tilt.x - way.y * tilt.y);
    roll = atan2(-look.x, look.y);
    return min(length(look), 1.0f);
}

void draw(inout KilnLook l, KilnSprite s, KilnContext c)
{
    Part k = read(s, c);
    if (k.dust || k.pale) { float3 tint = max(c.play.tint, 0.02f); l.color *= lerp(1.0f, tint, k.dust ? 0.2f : 0.5f) / tint; }
    if (k.real) l.color *= pow(max(c.play.tint, 0.002f) / FIRE, 0.6f) / max(c.play.tint, 0.002f);
    if (k.mode == 0.0f) {
        float open = saturate(k.age / max(k.q.x, 0.01f));
        l.scale *= (0.65f + 0.7f * k.x) * full(k);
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
    if (k.mode == 5.0f) {                            // user1.w: metres a streak is long
        float2 right;
        float part = seen(s, c, LEVEL, l.roll, right);
        l.scale.x *= 0.7f + 0.6f * k.x;
        l.scale.y = max(k.q.w * c.scale * c.play.size * (0.7f + 0.6f * k.v) * saturate(0.35f + 3.0f * k.t) * part, l.scale.x * 0.4f);
        return;
    }
    if (k.mode == 3.0f || k.mode == 4.0f) {
        float2 right;
        float part = seen(s, c, LEVEL, l.roll, right);
        l.visible = l.visible && s.spin < 0.08f;
        if (k.mode == 3.0f) {
            l.scale.y = l.scale.x * lerp(k.q.x, 1.0f, part) * (1.0f + 0.12f * sin(19.0f * k.age));
            l.scale *= lerp(0.4f, 1.0f, k.p.w > 0.0f ? saturate(k.age / k.p.w) : 1.0f);
            l.alpha *= saturate((k.life - k.age) * 8.0f);
        } else l.scale.y = max(k.p.y * 1.04f * part, l.scale.x * 0.2f);
        return;
    }
    if (k.q.y > 0.0f) {                              // a film of its own: it only comes and goes
        float2 right;
        l.scale = l.scale.x * (0.75f + 0.5f * k.x);
        float part = seen(s, c, LEVEL, l.roll, right);          // at the body's sides one looks along it
        l.scale.y *= lerp(1.0f, 0.14f, part * part);
        l.alpha *= saturate(k.t * 4.0f) * saturate((1.0f - k.t) * 4.0f);
        l.color *= 0.85f + 0.3f * k.v;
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
