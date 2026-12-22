// SPDX-License-Identifier: MIT
// Orbital Strike before the impact: the light that leaves the ground, the black star, the lance and the rings it falls through.
// Metres and seconds from the effect's own place. Each particle keeps one random number (aux) for life and its place is a function
// of that number and its age, so nothing drifts and nothing has to be sent.
#include "kiln_hooks.hlsl"

static const float TAU = 6.28318531f;

// The same curve as OrbitalStrike.PulseAt: how much of the way down is left, 1 at the top.
float fall(float f) { f = saturate(f); return 1.0f - f * f * (0.55f + 0.45f * f); }
float soft(float f) { f = saturate(f); return f * f * (3.0f - 2.0f * f); }

void seed(inout KilnSprite s, KilnContext c) { s.aux = kiln_random(s); }

// A mote on its way up: slow to leave the ground, then drawn into the star.
float3 mote(float4 p, float4 q, float a, float v, float w, float f)
{
    float g = f * f * f;
    float r = p.y * sqrt(0.02f + 0.98f * v) * (1.0f - 0.96f * g * (1.6f - 0.6f * f));
    a += p.w * f * f * (0.5f + w);
    return float3(r * cos(a), p.z * (0.11f * f + 0.89f * g) + q.x * sin(9.0f * f + 40.0f * w) * f * (1.0f - f), r * sin(a));
}

void travel(inout KilnSprite s, KilnContext c)
{
    float4 p = c.user0, q = c.user1;
    float u = s.aux, v = frac(u * 127.63f), w = frac(u * 2309.43f);
    float a = TAU * u, age = s.age, r, y;
    float3 at, tangent;
    if (p.x < 0.5f) {
        // MOTES: radius on the ground, height of the star, swirl | wander
        at = mote(p, q, a, v, w, c.t);
        tangent = (mote(p, q, a, v, w, c.t + 0.012f) - at) / (0.012f * s.life);
    } else if (p.x < 1.5f) {
        // LANCE: radius, height, turns | jitter, turning, strands, flow downward
        float f = frac(v - age * q.w);
        a = floor(u * q.z) * TAU / q.z + f * p.w + q.y * age;
        r = p.y * (1.0f + 0.25f * sin(23.0f * f + 11.0f * age)) + q.x * (w - 0.5f);
        at = float3(r * cos(a), p.z * f, r * sin(a));
        tangent = normalize(float3(-sin(a) * p.w * r, p.z, cos(a) * p.w * r));
    } else if (p.x < 2.5f) {
        // RING: radius, height, strokes around | turning, age at which the star breaks it, time to draw it, share of short marks
        a = (floor(u * p.w) + 0.5f) * TAU / p.w;
        bool mark = w < q.w;
        if (mark) a = floor(u * 36.0f) * TAU / 36.0f;
        a += q.x * age;
        float k = max(age - q.y, 0.0f), out_ = 1.0f - exp(-3.2f * k);
        float grow = 1.0f + 0.16f * exp(-7.0f * age) - 0.05f * soft((age - q.y + 0.4f) / 0.4f);
        r = p.y * grow * (mark ? 1.09f : (v < 0.24f ? 0.9f : 1.0f)) + out_ * (2.0f + 7.0f * v);
        at = float3(r * cos(a), p.z + out_ * 5.0f * (w - 0.5f), r * sin(a));
        tangent = mark ? float3(cos(a), 0.0f, sin(a)) : float3(-sin(a), 0.0f, cos(a));
    } else if (p.x < 3.5f) {
        // CHORDS of a star polygon: radius, height, points | turning, step, time to draw it
        float e = floor(u * p.w), g = v;
        float a0 = e * TAU / p.w + q.x * age, a1 = (e + q.y) * TAU / p.w + q.x * age;
        float3 b0 = float3(cos(a0), 0, sin(a0)) * p.y, b1 = float3(cos(a1), 0, sin(a1)) * p.y;
        at = lerp(b0, b1, g) + float3(0, p.z, 0);
        tangent = normalize(b1 - b0);
    } else if (p.x < 4.5f) {
        // FALL: radius, height, seconds to the ground | turning, 0 wake 1 bow wave, length, widening
        float f = age / p.w, top = p.z * fall(f), rush = saturate(f * 1.6f);
        a += q.x * age;
        if (q.y < 0.5f) {
            // it streams past the star's edge, so the face stays black from behind
            float g = frac(w + age * 2.3f);
            r = p.y * (1.02f + 0.5f * v * v) * (1.0f + q.w * g);
            at = float3(r * cos(a), 1.0f + q.z * g * rush, r * sin(a));
            tangent = float3(0.06f * cos(a), 1.0f, 0.06f * sin(a));
        } else {
            float g = frac(w + age * 3.1f);
            r = p.y * (0.4f + q.w * sqrt(g));
            at = float3(r * cos(a), -p.y * 1.1f + q.z * g, r * sin(a));
            tangent = normalize(float3(cos(a) * q.w * 0.5f / sqrt(max(g, 0.05f)), q.z / p.y, sin(a) * q.w * 0.5f / sqrt(max(g, 0.05f))));
        }
        at.y = max(at.y + top, 0.4f);
    } else if (p.x < 5.5f) {
        // STAR: height, seconds to open, age at which it draws itself in | turning, fall seconds (0: it stays), what is left of it
        at = float3(0, q.y > 0.0f ? p.y * fall(age / q.y) : p.y, 0);
        s.roll = s.roll + q.x * c.dt;
        tangent = float3(0, 1, 0);
    } else if (p.x < 6.5f) {
        // DISC of matter around the star: inner and outer radius, tilt | speed, thickness, age at which it falls in, height
        float g = v * sqrt(v), k = saturate((age - q.z) / 0.42f);
        r = lerp(p.y, p.z, g);
        a += q.x * age * pow(p.y / r, 1.5f) + 5.0f * k * k;
        r *= soft(age / 0.9f + 0.15f) * (1.0f - 0.97f * k * k);
        y = (w - 0.5f) * q.y * (0.3f + g);
        float3 flat_ = float3(r * cos(a), y, r * sin(a)), run = float3(-sin(a), 0, cos(a)) - float3(cos(a), 0, sin(a)) * k * 3.0f;
        float ct = cos(p.w), st = sin(p.w);
        at = float3(flat_.x, flat_.y * ct - flat_.z * st + q.w, flat_.y * st + flat_.z * ct);
        tangent = float3(run.x, -run.z * st, run.z * ct);
    } else if (p.x < 7.5f) {
        // CLOUD wound into arms around the star (nearly a logarithmic spiral): inner and outer radius, height | speed, thickness, arms, how far they wind
        r = lerp(p.y, p.z, v) * (0.55f + 0.45f * soft(age / 1.4f));
        a = (floor(u * q.z) + 0.95f * (w - 0.5f) + 0.12f * sin(37.0f * u)) * TAU / q.z - q.w * 2.0f * (r - p.y) / (r + p.y) + q.x * (0.3f + age) * (0.4f + 0.6f * p.y / r);
        at = float3(r * cos(a), p.w + (w - 0.5f) * q.y + (r - p.y) * 0.12f, r * sin(a));
        tangent = float3(-sin(a), 0, cos(a));
    } else if (p.x > 8.5f) {
        // SHARDS of a broken ring: radius, height, throw | how hard the star drags them after it, spread
        float k = 1.0f - exp(-2.8f * age), far = 2.0f + p.w * v * v, up = q.y * (w - 0.42f), late = 2.8f * exp(-2.8f * age);
        a += 0.35f * k * (frac(u * 77.7f) - 0.3f);
        r = p.y + far * k;
        at = float3(r * cos(a), max(p.z + up * k - q.x * (0.35f + w) * age * age, 0.3f), r * sin(a));
        tangent = float3(far * late * cos(a), up * late - 2.0f * q.x * (0.35f + w) * age, far * late * sin(a));
    } else {
        // INRUSH: radius, height | flatness. Everything near the star is drawn into it at once.
        float z = 2.0f * v - 1.0f, k = 1.0f - c.t * c.t;
        r = p.y * (0.45f + 0.55f * w) * k;
        float3 d = float3(sqrt(1.0f - z * z) * cos(a), z * q.x, sqrt(1.0f - z * z) * sin(a));
        at = d * r + float3(0, p.z, 0);
        tangent = -d;
    }
    s.position = c.origin + kiln_rotate(c.rotation, at * c.scale);
    s.velocity = kiln_rotate(c.rotation, tangent * c.scale);
}

void draw(inout KilnLook l, KilnSprite s, KilnContext c)
{
    float4 p = c.user0, q = c.user1;
    float u = s.aux, v = frac(u * 127.63f), w = frac(u * 2309.43f), age = s.age;
    if (p.x < 0.5f) {
        l.scale.x *= 0.5f + 0.9f * w;
        l.scale.y = l.scale.x * (1.0f + 5.5f * c.t * c.t);
    } else if (p.x < 1.5f) {
        // the leading edge comes down in a tenth of a second
        float h = (s.position.y - c.origin.y) / (p.z * c.scale);
        l.alpha *= saturate(12.0f * (h - 1.0f + age * 10.0f));
        l.color *= 0.75f + 0.25f * sin(31.0f * age + 18.0f * h);
    } else if (p.x < 2.5f) {
        bool mark = w < q.w;
        float k = max(age - q.y, 0.0f), at = frac(floor(u * p.w) / p.w * 3.0f);
        l.scale.y = mark ? l.scale.x * 5.0f : TAU * p.y / p.w * 1.32f;
        l.scale.x *= v < 0.24f && !mark ? 0.45f : 1.0f;
        l.scale *= exp(-7.0f * k);
        // white-hot as it is drawn and as it breaks, its own colour in between
        l.color *= 1.0f + 5.0f * exp(-6.0f * max(age - q.z * at, 0.0f)) + 3.0f * step(0.0001f, k);
        l.alpha *= step(q.z * at, age) * exp(-12.0f * k);
    } else if (p.x < 3.5f) {
        l.scale.y = 2.0f * p.y / 26.0f;
        l.color *= 1.0f + 5.0f * exp(-6.0f * max(age - q.z * v, 0.0f));
        l.alpha *= step(q.z * v, age);
    } else if (p.x < 4.5f) {
        float f = saturate(age / p.w), rush = f * (0.4f + 0.6f * f);
        float g = frac(w + age * (q.y < 0.5f ? 2.3f : 3.1f));
        l.scale.y = l.scale.x * (1.0f + 34.0f * rush);
        l.alpha *= saturate(g * 9.0f) * (1.0f - g) * saturate(rush * 5.0f);
        if (age > p.w + 0.05f) l.visible = false;
    } else if (p.x < 5.5f) {
        // It opens past its size and settles, breathes, then draws itself in.
        float o = saturate(age / p.z), grow = 1.0f - pow(1.0f - o, 3.0f) * cos(o * 7.5f);
        if (p.z <= 0.0f) grow = 1.0f;
        float k = soft((age - p.w) / 0.34f);
        l.scale *= grow * (1.0f + 0.012f * sin(age * 13.0f + q.x * 9.0f)) * lerp(1.0f, q.z, k);
        l.color *= 1.0f + 2.2f * k;
        if (q.y > 0.0f && age > q.y + 0.03f) l.visible = false;
    } else if (p.x < 6.5f) {
        float g = v * sqrt(v);
        l.scale.x *= 0.45f + 0.8f * w;
        l.scale.y = l.scale.x * (4.0f + 9.0f * w) * (1.0f + 0.8f * g);
        l.alpha *= saturate(age * 3.0f) * (1.0f - 0.72f * g);
        l.color *= 1.0f + 2.4f * exp(-9.0f * g);
    } else if (p.x < 7.5f) {
        // lit by the star from the inside
        float g = v;
        l.scale *= 0.6f + 0.9f * frac(u * 41.0f);
        l.scale.y *= 1.9f;
        l.color *= 0.55f + 3.2f * exp(-6.0f * g);
        l.alpha *= 1.0f - 0.55f * g;
    } else if (p.x > 8.5f) {
        l.scale.x *= 0.45f + 1.1f * frac(u * 41.0f);
        l.scale.y = l.scale.x + 0.055f * length(s.velocity);
    } else {
        l.scale.y = l.scale.x * (4.0f + 26.0f * c.t);
    }
}

#define KILN_SPAWN seed
#define KILN_UPDATE travel
#define KILN_DRAW draw
#include "kiln_hooks_main.hlsl"
