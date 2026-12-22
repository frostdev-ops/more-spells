// SPDX-License-Identifier: MIT
// The motions of the library of looks (docs/VFX-LIBRARY.md). One module; the block's "shader".constants pick a motion and its measures:
// user0 = (motion + flags, a, b, c), user1 = (d, e, f, g). Metres and seconds from the effect's own place, +y up, +z ahead.
//
// A particle keeps one random number (aux) for life. Its place is a function of that number and its age, so nothing drifts and
// nothing has to be sent. The play's "size" scales the whole piece and its "speed" the whole of its time. Along a line (beam, bolt,
// stream) the effect's scale is the length, 10 m at 1, and "size" only the thickness.
//
// "align": "velocity" with "stretch" draws a particle along its way. Where something moves, the way is metres a second. Where a line
// is drawn (beam, bolt, grow, stroke, slash) it is metres per whole strand, so "stretch" is 1.3 / particles in a strand. A tail's way
// is 1 m long. Kiln turns and stretches such a sprite as if the eye were endlessly far away; seen() puts that right.
//
// Flags, added to the motion's number: 0.125 the flipbook starts anywhere (then "size", "alpha" and "color" are plain numbers and the
// fade comes from here), 0.25 dust: takes a third of the play's tint, 0.5 pale: takes half of it.
#include "kiln_hooks.hlsl"

static const float TAU = 6.28318531f;
static const float HEAD = 8.0f;        // seconds of head start a looping flipbook may have
static const float AHEAD = 10.0f;      // metres along a line at scale 1
// cos and sin of how far the camera looks down, which a hook can't ask: 22 degrees on what lies on the ground ahead, 8 on a ring round a
// body, which hangs near the height of the eye
static const float2 DOWN = float2(0.927f, 0.375f), LEVEL = float2(0.990f, 0.139f);

struct Part
{
    float  mode, u, v, w, x;           // four random numbers out of one
    float  age, life, t;               // the piece's own time
    float  length;                     // metres
    float4 p, q;
    bool   loop, dust, pale;
};

float soft(float f) { f = saturate(f); return f * f * (3.0f - 2.0f * f); }
float hash2(float2 id) { return frac(id.x * 0.7549f + id.y * 0.5698f + frac(id.x * id.y * 0.618f)); }
// how far something thrown at speed 1 against a drag k has come
float thrown(float age, float k) { return (1.0f - exp(-k * age)) / k; }

float quick(KilnContext c) { return max(c.play.speed, 0.05f); }

Part read(KilnSprite s, KilnContext c)
{
    Part k;
    k.p = c.user0;
    k.q = c.user1;
    k.mode = floor(k.p.x);
    float bits = floor((k.p.x - k.mode) * 8.0f + 0.1f);
    k.pale = bits > 3.5f;
    bits -= k.pale ? 4.0f : 0.0f;
    k.dust = bits > 1.5f;
    bits -= k.dust ? 2.0f : 0.0f;
    k.loop = bits > 0.5f;
    k.u = s.aux;
    k.v = frac(k.u * 127.63f);
    k.w = frac(k.u * 2309.43f);
    k.x = frac(k.u * 41.17f + k.v * 3.1f);
    float head = k.loop ? HEAD * k.w : 0.0f;
    k.age = max((s.age - head) * quick(c), 0.0f);
    k.life = max((s.life - head) * quick(c), 0.001f);
    k.t = saturate(k.age / k.life);
    k.length = AHEAD * c.scale / max(c.scale * c.play.size, 0.001f);
    return k;
}

// Straight lines between random points, which is what lightning looks like.
float2 zigzag(float x, float seed)
{
    float i = floor(x);
    float4 h = frac(float4(i, i, i + 1.0f, i + 1.0f) * float4(0.7549f, 0.5698f, 0.7549f, 0.5698f) + seed * float4(0.3247f, 0.8191f, 0.3247f, 0.8191f));
    h = frac(h * (h + 19.19f) * 7.13f) * 2.0f - 1.0f;
    return lerp(h.xy, h.zw, x - i);
}
// Forked lightning: how far off the straight line it is at g, in shares of its length.
float2 jag(float g, float2 id)
{
    float seed = id.x * 1.7f + id.y;
    return (zigzag(g * 6.0f, seed) + 0.45f * zigzag(g * 17.0f, seed + 3.3f) + 0.12f * zigzag(g * 37.0f, seed + 7.7f)) * sqrt(saturate(4.0f * g * (1.0f - g)));
}

// GROW: which part of its vein a particle belongs to. Two of five are in the vein's fork, which leaves it at x; y: how far out
float2 along(Part k, float g)
{
    float from = 0.18f + 0.34f * frac(floor(k.u * k.p.z) * 0.414f);
    return float2(from, k.w < 0.4f ? from + g * 0.8f * (1.0f - from) : g);
}
// ... and how far beside the straight way it is there, in shares of the radius
float torn(float g, float seed) { return (0.62f * zigzag(g * 5.0f, seed).x + 0.26f * zigzag(g * 13.0f, seed + 3.3f).x) * saturate(g * 4.0f); }

// Where a particle is. later: seconds on; further: a share of its strand on.
float3 spot(Part k, float later, float further)
{
    float4 p = k.p, q = k.q;
    float age = k.age + later, t = saturate(age / k.life), a = TAU * k.u, r, y;
    float mode = k.mode;
    if (mode < 0.5f) {
        // GATHER: radius, turns, how much of it starts above | flatness. Drawn in from all round.
        float z = 2.0f * k.v - 1.0f, f = t * t;
        r = p.y * (0.45f + 0.55f * k.w) * (1.0f - f);
        a += TAU * p.z * f;
        float ring = sqrt(1.0f - z * z);
        return float3(ring * cos(a), z * (1.0f - q.x) + p.w * (1.0f - f), ring * sin(a)) * r;
    }
    if (mode < 1.5f) {
        // BURST: speed, lowest direction (1 up, 0 level, -1 all round), gravity | drag, start radius, height share, how far below the floor is
        y = lerp(p.z, 1.0f, k.v);
        r = sqrt(saturate(1.0f - y * y));
        float d = q.y + p.y * (0.25f + 0.75f * k.x) * thrown(age, q.x);
        float3 at = float3(r * cos(a), y * q.z, r * sin(a)) * d;
        at.y -= p.w * (age - thrown(age, q.x)) / q.x;
        if (q.w > 0.0f) at.y = max(at.y, 0.04f - q.w);
        return at;
    }
    if (mode < 3.5f) {
        // ORBIT: radius, height, turning (rad/s) | span, strands (0: a crowd), wave, climb (m/s)
        float strand = floor(k.u * q.y);
        if (q.y > 0.5f) {
            float tail = (k.v - further) * 2.6f;
            a = (strand + 0.3f * strand) * TAU / q.y + p.w * age - tail * sign(p.w);
            y = p.z + q.x * ((strand + 0.5f) / q.y - 0.5f) + q.z * sin(a * 2.0f + strand * 1.9f);
            r = p.y * (1.0f + 0.07f * sin(3.0f * a + strand));
        } else {
            a += p.w * age * (0.6f + 0.8f * k.x);
            y = p.z + q.x * (frac(k.w + age * q.w / max(q.x, 0.01f)) - 0.5f) + q.z * sin(a * 2.0f);
            r = p.y * (0.75f + 0.5f * k.x);
        }
        return float3(r * cos(a), y, r * sin(a));
    }
    if (mode < 4.5f) {
        // BEAM: radius, turns, strands | flow (lengths a second), scatter, narrowing, age at which it lets go and falls
        float g = frac(k.v + q.x * age) + further;
        a = floor(k.u * max(p.w, 1.0f)) * TAU / max(p.w, 1.0f) + g * p.z * TAU + 2.0f * age * p.z;
        r = p.y * (1.0f - q.z * g);
        float2 off = float2(cos(a), sin(a)) * r + q.y * float2(k.w - 0.5f, k.x - 0.5f) * 2.0f;
        y = off.y - (q.w > 0.0f ? 4.9f * max(age - q.w * (0.7f + 0.6f * k.x), 0.0f) * max(age - q.w * (0.7f + 0.6f * k.x), 0.0f) : 0.0f);
        return float3(off.x, y, g * k.length);
    }
    if (mode < 5.5f) {
        // BOLT: how far it strays (share of its length), share of the particles in forks, strikes a second | forks, their length (share)
        float2 id = float2(floor(age * p.w), 3.0f);
        float g = k.v + further;
        if (k.x > p.z) return float3(jag(g, id) * p.y, g) * k.length;
        float f = floor(k.u * q.x), from = 0.12f + 0.70f * hash2(float2(f + 1.0f, id.x + 2.0f)), lie = TAU * hash2(float2(f + 5.0f, id.x + 9.0f));
        float2 root = jag(from, id) * p.y, side = float2(cos(lie), sin(lie));
        float2 wild = jag(0.5f * g, float2(id.x + f, f + 6.0f)) * p.y * 0.6f;
        return float3(root + side * g * q.y * 0.62f + wild, from + g * q.y * 0.8f) * k.length;
    }
    if (mode < 6.5f) {
        // CONE: reach, half its angle, curl | lift, start, height share, floor below the hand
        float f = 1.0f - (1.0f - t) * (1.0f - t), yaw = p.z * (2.0f * k.u - 1.0f), pitch = p.z * q.z * (2.0f * k.v - 1.0f);
        yaw += p.w * f * sin(5.0f * k.x + 4.0f * f);
        r = q.y * k.w + p.y * f * (0.62f + 0.38f * k.w);
        y = r * sin(pitch) + q.x * f * f * k.x;
        if (q.w > 0.0f) y = max(y, 0.12f - q.w);
        return float3(r * sin(yaw) * cos(pitch), y, r * cos(yaw) * cos(pitch));
    }
    if (mode < 7.5f) {
        // FRONT: speed, reach, height | start, depth (share), roll (rad/s), 1 lies along the ring, 0 points out
        float lag = k.w * k.w;
        r = q.x + p.z * (1.0f - exp(-age * p.y / p.z)) * (1.0f - q.y * lag) + (q.w > 0.5f ? 0.015f : 0.04f) * p.z * sin(7.0f * a) * t;
        float lift = soft(age * 3.0f) * (0.35f + 0.65f * lag), b = TAU * k.v + q.z * age;
        y = p.w * lift * (0.55f + 0.45f * sin(b)) + 0.10f * p.w;
        r += cos(b) * p.w * 0.40f * lift;
        a += further * 0.35f;
        return float3(r * cos(a), y, r * sin(a));
    }
    if (mode < 8.5f) {
        // GROW: radius, veins, how far forks open | wander, seconds to spread, height
        float vein = floor(k.u * p.z), name = vein * 3.1f;
        float2 g = along(k, k.v + further);
        r = p.y * (0.72f + 0.28f * frac(vein * 0.414f));
        y = q.x * torn(g.y, name);
        if (k.w < 0.4f) y = q.x * (torn(g.x, name) + torn(g.y, name + 40.0f) - torn(g.x, name + 40.0f)) + (frac(vein * 0.382f) < 0.5f ? 1.0f : -1.0f) * p.w * (g.y - g.x);
        a = (vein + 0.6f * frac(vein * 0.618f)) * TAU / p.z;
        float2 to = float2(0.04f + 0.96f * g.y, y) * r;
        return float3(to.x * cos(a) - to.y * sin(a), q.z * (0.6f + 0.8f * k.x), to.x * sin(a) + to.y * cos(a));
    }
    if (mode < 9.5f) {
        // PATCH: radius, speed of the front that wakes it, height | lean, depth if it is a wall along x (0: round), hollow (below 0: a disc
        // of sprites pressed flat by that much), sway
        float tall = p.w * (0.40f + 0.60f * k.x), open;
        float3 at;
        if (q.y > 0.0f) {
            at = float3((2.0f * k.u - 1.0f) * p.y, 0.0f, (k.v - 0.5f) * q.y);
            open = age - abs(at.x) / p.z;
        } else {
            r = p.y * lerp(sqrt(k.v), 1.0f, max(q.z, 0.0f));
            at = float3(r * cos(a), 0.0f, r * sin(a));
            open = age - r / p.z;
            tall *= 1.0f - 0.45f * k.v * (1.0f - max(q.z, 0.0f));
        }
        float o = saturate(open * 7.0f), grow = 1.0f - (1.0f - o) * (1.0f - o) * cos(o * 5.0f);
        float2 lean = q.x * float2(cos(a), sin(a)) * (0.4f + 0.9f * k.w) + q.w * float2(sin(age * 2.1f + 9.0f * k.u), cos(age * 1.7f + 5.0f * k.v));
        return at + float3(lean.x, 1.0f, lean.y) * tall * grow * (0.46f + further);
    }
    if (mode < 10.5f) {
        // FALL: radius, height, speed | slant, sway, foot
        float f = frac(k.w + age * p.w / p.z);
        r = p.y * sqrt(k.v);
        y = p.z * (1.0f - f);
        return float3(r * cos(a) - q.x * y + q.y * sin(age * 1.7f + 30.0f * k.u), y + q.z, r * sin(a) + q.y * cos(age * 1.3f + 50.0f * k.v));
    }
    if (mode < 11.5f) {
        // RISE: radius, height, turns | drawing together, foot, 1 a ring 0 a disc, slow start
        float f = lerp(t, t * t, q.w);
        r = p.y * lerp(sqrt(k.v), 0.85f + 0.3f * k.v, q.z) * (1.0f - q.x * f);
        a += TAU * p.w * f;
        return float3(r * cos(a), q.y + p.z * (0.30f + 0.70f * k.w) * f, r * sin(a));
    }
    if (mode < 12.5f) {
        // STROKE: radius, seconds to draw, strokes | turning, 0 a ring or how many points on each chord goes (strokes: the points), height, 1 upright
        float3 at;
        if (q.y < 0.5f) {
            a = (floor(k.u * p.w) + 0.5f + further * p.w) * TAU / p.w + q.x * age;
            at = float3(cos(a), 0.0f, sin(a)) * p.y;
        } else {
            float e = floor(k.u * p.w), a0 = e * TAU / p.w + q.x * age + 1.5708f, a1 = a0 + q.y * TAU / p.w;
            at = lerp(float3(cos(a0), 0.0f, sin(a0)), float3(cos(a1), 0.0f, sin(a1)), 0.08f + 0.84f * k.v + further) * p.y;
        }
        return q.w > 0.5f ? float3(at.x, at.z + q.z, 0.0f) : at + float3(0.0f, q.z, 0.0f);
    }
    if (mode < 13.5f) {
        // BILLOW: radius, height, turning | rise, seconds to swell, hollow, foot
        float swell = soft(age / max(q.y, 0.01f) + 0.15f);
        r = p.y * lerp(sqrt(k.v), 1.0f, q.z) * (0.35f + 0.65f * swell);
        a += p.w * age * (1.3f - r / p.y);
        return float3(r * cos(a), q.w + p.z * (k.w * swell + 0.10f * sin(age * 1.1f + 20.0f * k.u)) + q.x * age * (0.5f + k.x), r * sin(a));
    }
    if (mode < 14.5f) {
        // ARMS: inner and outer radius, height | speed, thickness, arms, how far they wind
        r = lerp(p.y, p.z, k.v) * (0.55f + 0.45f * soft(age / 0.9f));
        a = (floor(k.u * q.z) + 0.95f * (k.w - 0.5f) + 0.12f * sin(37.0f * k.u)) * TAU / q.z - q.w * 2.0f * (r - p.y) / (r + p.y) + q.x * (0.3f + age) * (0.4f + 0.6f * p.y / r);
        return float3(r * cos(a), p.w + (k.w - 0.5f) * q.y + (r - p.y) * 0.10f, r * sin(a));
    }
    if (mode < 15.5f) {
        // STREAM from here to there: how far it bows out, strands, wobble | how far apart they leave (share of life)
        float f = saturate((t - q.x * k.v) / max(1.0f - q.x, 0.05f)), g = f * f * (3.0f - 2.0f * f);
        a = floor(k.u * p.z) * TAU / p.z + 0.7f + 2.2f * g;
        r = p.y * (0.6f + 0.6f * k.w) * sin(3.14159f * g) + p.w * (k.x - 0.5f);
        return float3(r * cos(a), abs(r * sin(a)), g * k.length);
    }
    if (mode < 16.5f) {
        // SLASH: radius, sweep (rad), seconds it takes | tilt (rad), width
        float g = k.v + further;
        a = (g - 0.5f) * p.z;
        r = p.y - q.y * k.w * k.w * sin(3.14159f * saturate(g));
        return float3(r * sin(a) * cos(q.x), r * sin(a) * sin(q.x), r * cos(a) - 0.35f * p.y);
    }
    if (mode < 17.5f) {
        // HOLD: height, 1 goes out when what carries it stops | turning (rad/s). Stays with what carries it. Nothing says which of two sprites
        // on the same spot is drawn last, so each sits a hair higher than the other; a black disc sits higher than its corona for the same reason
        return float3(0.0f, p.y + 0.01f * k.u, 0.0f);
    }
    // RAYS: length, lowest direction, seconds to shoot out | start, height share, seconds until they pull in
    y = lerp(p.z, 1.0f, k.v);
    r = sqrt(saturate(1.0f - y * y));
    float o = saturate(age / p.w), grow = (1.0f - (1.0f - o) * (1.0f - o) * (1.0f - o)) * (0.45f + 0.55f * k.x) * p.y;
    float from = q.x + (q.z > 0.0f ? soft((age - q.z) * 4.0f) * grow : 0.0f);
    return float3(r * cos(a), y * q.y, r * sin(a)) * lerp(from, q.x + grow, 0.5f + further);
}

// TAIL: a chain that hangs behind a flight. length, radius at its end, turns | where a thread begins (turns), 1 a crowd 0 a thread,
// radius at the head, how far its end rises
float3 behind(Part k, float3 dir, float age)
{
    float4 p = k.p, q = k.q;
    float t = saturate(age / k.life), a = TAU * (q.x + p.w * t + (q.y > 0.5f ? k.u : 0.0f));
    float r = lerp(q.z, p.z, t) * (q.y > 0.5f ? sqrt(k.v) : 1.0f);
    float3 side = normalize(abs(dir.y) > 0.95f ? float3(dir.y, -dir.x, 0.0f) : float3(dir.z, 0.0f, -dir.x));
    return (side * cos(a) + cross(side, dir) * sin(a)) * r - dir * p.y * t + float3(0.0f, q.w * t * t, 0.0f);
}

// Turns a stretched sprite the way the eye sees its line, and returns how much of the line's length the eye gets. Kiln's roll and the line's own
// direction, with the camera's tilt, leave one answer for where the camera looks. That gives the sprite's place in the picture, and there a line
// that leads away from the eye leans towards the middle. How far off the eye is can only be guessed: 6 m, and more for what is large.
float seen(KilnSprite s, KilnContext c, float2 tilt, inout float roll)
{
    float3 way = s.velocity / max(length(s.velocity), 0.0001f);
    float cr = cos(roll), sr = sin(roll), b = way.y * tilt.x, level = 1.0f - way.y * way.y;
    float a = tilt.y * tilt.y * sr * sr + cr * cr;
    float part = (cr * b + sqrt(max(cr * cr * b * b - a * (b * b - level * tilt.y * tilt.y), 0.0f))) / a;
    if (level < 0.02f || part < 0.0001f) return saturate(part);
    float2 look = float2(-sr, cr) * part;                                                    // the line on the screen, from endlessly far
    float on = (look.y - b) / tilt.y;                                                        // how much of it leads away along the ground
    float2 right = float2(look.x * way.x + on * way.z, look.x * way.z - on * way.x) / level;
    float3 at = s.position - c.origin;
    float f = dot(at.xz, float2(-right.y, right.x)), far = max(6.0f + 1.2f * length(at) + f * tilt.x - at.y * tilt.y, 1.0f);
    look -= float2(dot(at.xz, right), f * tilt.y + at.y * tilt.x) / far * (on * tilt.x - way.y * tilt.y);
    roll = atan2(-look.x, look.y);
    return min(length(look), 1.0f);
}

void seed(inout KilnSprite s, KilnContext c)
{
    s.aux = kiln_random(s);
    s.life /= quick(c);
    Part k = read(s, c);
    if (k.mode == 17.0f || k.mode == 19.0f) s.spin = 0.0f;
    if (k.mode == 19.0f) {
        s.velocity = kiln_rotate(c.rotation, float3(0, 0, -1));
        s.position = c.origin + behind(k, -s.velocity, 0.0f) * c.scale * c.play.size;
        s.spin = 0.10f;                              // not seen before the flight has moved it once
    }
    if (k.loop) {
        s.age = HEAD * k.w;
        s.life += s.age;
    }
    if (k.mode == 2.0f) {
        // TRAIL: the flight's speed, radius, braid (turns a metre) | strands, wander, how fast it is left behind, metres behind
        float size = c.scale * c.play.size, back = k.v * k.p.y / 60.0f;
        float3 ahead = kiln_rotate(c.rotation, float3(0, 0, 1));
        float a = TAU * (floor(k.u * k.q.x) / max(k.q.x, 1.0f) + (dot(c.origin, ahead) - back) * k.p.w) + (k.q.x < 0.5f ? TAU * k.u : 0.0f);
        float r = k.p.z * (k.q.x < 0.5f ? sqrt(k.w) : 1.0f) * size;
        s.position = c.origin + kiln_rotate(c.rotation, float3(r * cos(a), r * sin(a), -back - k.q.w * size));
        s.velocity = kiln_random_direction(s) * k.q.y * size - ahead * k.q.z;
    }
}

void travel(inout KilnSprite s, KilnContext c)
{
    Part k = read(s, c);
    if (k.mode == 2.0f) return;                      // stays where it was left; the block's drag and gravity move it
    float size = c.scale * c.play.size;
    if (k.mode == 19.0f) {
        // where the flight was a tick ago follows from where this particle was, so its direction needs nothing but the flight itself
        float3 dir = -normalize(s.velocity), moved = c.origin - (s.position - s.velocity * c.dt - behind(k, dir, max(k.age - c.dt * quick(c), 0.0f)) * size);
        float step_ = length(moved);
        if (step_ > 0.01f) dir = moved / step_;
        s.spin = step_ > 0.01f || c.dt <= 0.0f ? 0.0f : s.spin + c.dt;
        s.position = c.origin + behind(k, dir, k.age) * size;
        s.velocity = -dir;
        return;
    }
    float3 here = spot(k, 0.0f, 0.0f), way;
    bool drawn = k.mode == 4.0f || k.mode == 5.0f || k.mode == 8.0f || k.mode == 9.0f || k.mode == 12.0f || k.mode == 16.0f || k.mode == 18.0f || k.mode == 3.0f && k.q.y > 0.5f || k.mode == 7.0f && k.q.w > 0.5f;
    float step_ = drawn ? 0.01f : 0.008f;
    way = (spot(k, drawn ? 0.0f : step_, drawn ? step_ : 0.0f) - here) / step_;
    if (k.mode == 5.0f && k.x <= k.p.z) way *= 2.5f;     // a fork has far fewer particles than the trunk, so each draws more of it
    // a body carried by a flight goes out when the flight ends: spin counts how long it has stood still. It only hides at first, so a
    // hitch or a flight that is late doesn't cost it the rest of its way
    float3 at = c.origin + (k.mode == 3.0f || k.mode == 17.0f ? here : kiln_rotate(c.rotation, here)) * size;
    if (k.mode == 17.0f && k.p.z > 0.5f && c.dt > 0.0f) {
        s.spin = length(at - s.position) < 0.002f ? s.spin + c.dt : 0.0f;
        if (s.spin > 1.0f) s.alive = false;
    }
    s.position = at;
    s.velocity = (k.mode == 3.0f ? way : kiln_rotate(c.rotation, way)) * size;
}

void draw(inout KilnLook l, KilnSprite s, KilnContext c)
{
    Part k = read(s, c);
    float4 p = k.p, q = k.q;
    float mode = k.mode, age = k.age;
    if (mode == 19.0f || mode == 17.0f && p.z > 0.5f) l.visible = l.visible && s.spin < 0.10f;
    if (l.scale.y > l.scale.x * 1.001f) {
        float part = seen(s, c, (mode == 3.0f || mode == 12.0f) && p.y < 1.0f ? LEVEL : DOWN, l.roll);
        l.scale.y = l.scale.x + (l.scale.y - l.scale.x) * part;
        if (mode == 3.0f && q.y > 0.5f) l.scale *= lerp(0.45f, 1.0f, part);      // a thread turns its edge to the eye where it goes round
        if (mode == 8.0f) l.scale.x *= clamp(DOWN.y / max(part, 0.01f), 0.5f, 1.0f);   // a crack lies flat
    }
    if (k.loop) l.alpha *= saturate(k.t * 7.0f) * saturate((1.0f - k.t) * 3.5f);
    if (k.dust || k.pale) {
        float3 tint = max(c.play.tint, 0.02f);
        l.color *= lerp(1.0f, tint, k.dust ? 0.33f : 0.5f) / tint;
    }
    if (mode < 1.5f) {
        l.scale *= 0.55f + 0.9f * k.x * k.x;
        l.color *= 0.8f + 0.4f * k.w;
    } else if (mode == 2.0f || mode == 19.0f) {
        l.scale *= mode == 2.0f || q.y > 0.5f ? 0.7f + 0.6f * k.w : 1.0f;
    } else if (mode == 3.0f) {
        if (q.y > 0.5f) { l.alpha *= (1.0f - k.v) * saturate(k.v * 14.0f + 0.3f); l.scale.x *= 1.0f - 0.6f * k.v; }
        else { float f = frac(k.w + age * q.w / max(q.x, 0.01f)); l.alpha *= saturate(6.0f * min(f, 1.0f - f)) * (0.65f + 0.35f * sin(age * 5.0f + 40.0f * k.u)); l.scale *= 0.6f + 0.8f * k.x; }
    } else if (mode == 4.0f || mode == 5.0f || mode == 15.0f) {
        l.scale /= max(c.scale, 0.001f);
        if (mode == 4.0f) {
            float g = frac(k.v + q.x * age);
            l.alpha *= saturate((age * 14.0f - g) * 8.0f + 0.5f) * saturate(12.0f * min(g + 0.02f, 1.02f - g));
            l.color *= 0.8f + 0.35f * sin(43.0f * g - 26.0f * age);
        } else if (mode == 5.0f) {
            float since = frac(age * p.w) / max(p.w, 0.01f);
            bool fork = k.x <= p.z;
            l.alpha *= saturate((age * 28.0f - k.v) * 6.0f + 0.4f) * (0.55f + 0.45f * sin(since * 110.0f + 1.5f)) * exp(-3.0f * since) * (fork ? 0.7f * (1.0f - 0.8f * k.v) : 1.0f);
            l.scale.x *= fork ? 0.55f * (1.0f - 0.6f * k.v) : 1.0f;
        } else {
            float f = (k.t - q.x * k.v) / max(1.0f - q.x, 0.05f);
            l.visible = f > 0.0f && f < 1.0f;
            l.alpha *= saturate(9.0f * min(f, 1.0f - f));
            l.scale *= 0.5f + 0.9f * k.x;
        }
    } else if (mode == 6.0f) {
        l.scale *= 0.6f + 0.8f * k.x;
        l.color *= 0.75f + 0.5f * k.v;
    } else if (mode == 7.0f) {
        l.scale *= 0.7f + 0.6f * k.v;
        l.color *= 0.8f + 0.4f * k.x;
    } else if (mode == 8.0f) {
        float g = along(k, k.v).y, since = age - g * q.y;
        l.alpha *= saturate(since * 9.0f);
        l.color *= (0.7f + 0.3f * sin(age * 2.3f + 9.0f * g + 20.0f * k.x)) * (1.0f + 3.0f * exp(-5.0f * max(since, 0.0f)));
        l.scale.x *= (1.25f - g) * (k.w < 0.4f ? 0.7f : 1.15f);
    } else if (mode == 9.0f) {
        l.scale.x *= 0.6f + 0.8f * k.w;
        l.color *= 0.7f + 0.6f * k.v;
        l.scale.y *= 1.0f + min(q.z, 0.0f);
        l.visible = l.visible && dot(s.velocity, s.velocity) > 1.0e-6f;
    } else if (mode == 10.0f) {
        float f = frac(k.w + age * p.w / p.z);
        l.alpha *= saturate(8.0f * f) * saturate(20.0f * (1.0f - f));
        l.scale *= 0.7f + 0.6f * k.x;
    } else if (mode == 11.0f) {
        l.scale *= 0.55f + 0.9f * k.x;
    } else if (mode == 12.0f) {
        float g = q.y < 0.5f ? frac(floor(k.u * p.w) / p.w * 3.0f) : k.v, since = age - p.z * g;
        l.alpha *= step(0.0f, since);
        l.color *= 1.0f + 4.0f * exp(-7.0f * max(since, 0.0f));
    } else if (mode == 13.0f) {
        l.scale *= 0.65f + 0.7f * k.x;
        l.color *= 0.65f + 0.5f * k.w + 0.2f * k.x;
        l.roll += (k.u - 0.5f) * age * 0.5f;
    } else if (mode == 14.0f) {
        l.scale *= 0.6f + 0.9f * k.x;
        l.scale.y *= 1.5f;
        l.color *= 0.55f + 1.4f * exp(-5.0f * k.v);
        l.alpha *= 1.0f - 0.45f * k.v;
    } else if (mode == 16.0f) {
        float since = age - (0.5f + 0.5f * (2.0f * k.v - 1.0f)) * p.w;
        l.alpha *= step(0.0f, since) * exp(-4.5f * max(since, 0.0f)) * saturate(7.0f * min(k.v + 0.02f, 1.02f - k.v)) * (1.0f - 0.7f * k.w);
        l.color *= 1.0f + 3.0f * exp(-14.0f * max(since, 0.0f));
        l.scale.x *= 0.25f + 0.75f * sin(3.14159f * k.v);
    } else if (mode == 17.0f) {
        l.roll += q.x * age;
    } else if (mode == 18.0f) {
        l.scale.x *= 0.6f + 0.8f * k.w;
        l.alpha *= q.z > 0.0f ? 1.0f - 0.9f * soft((age - q.z) * 4.0f) : 1.0f;     // what is left of a ray that pulls in dies with it
    }
}

#define KILN_SPAWN seed
#define KILN_UPDATE travel
#define KILN_DRAW draw
#include "kiln_hooks_main.hlsl"
