// SPDX-License-Identifier: MIT
// The motions of the library of looks (docs/VFX-LIBRARY.md). One module; the block's "shader".constants pick a motion and its measures:
// user0 = (motion + flags, a, b, c), user1 = (d, e, f, g). Metres and seconds from the effect's own place, +y up, +z ahead.
//
// A particle keeps one random number (aux) for life. Its place is a function of that number and its age, so nothing drifts and
// nothing has to be sent. The play's "size" scales the whole piece and its "speed" the whole of its time. Along a line (beam, sheet,
// stream) the effect's scale is the length, 10 m at 1, and "size" only the thickness.
//
// "align": "velocity" with "stretch" draws a particle along its way. Where something moves, the way is metres a second. Where a line
// is drawn (beam, stroke, slash) it is metres per whole strand, so "stretch" is 1.3 / particles in a strand. A tail's way
// is 1 m long. Kiln turns and stretches such a sprite as if the eye were endlessly far away; seen() puts that right.
//
// Flags, added to the motion's number: 0.125 the flipbook starts anywhere (then "size", "alpha" and "color" are plain numbers and the
// fade comes from here), 0.25 dust: takes a fifth of the play's tint (a storm's arms a third), 0.5 pale: takes half of it. 0.0625 real: a picture with the colours of
// real fire in it; it lives only where the tint is warm, and there the tint only shifts it. 0.03125 cold: its twin in grey for all other
// tints. A block has both, and a play wakes one.
#include "kiln_hooks.hlsl"

static const float TAU = 6.28318531f;
static const float HEAD = 8.0f;        // seconds of head start a looping flipbook may have
static const float AHEAD = 10.0f;      // metres along a line at scale 1
// cos and sin of how far the camera looks down, which a hook can't ask: 22 degrees on what lies on the ground ahead, 8 on a ring round a
// body, which hangs near the height of the eye
static const float3 FIRE = float3(1.0f, 0.195f, 0.027f);       // the tint "fire" (#ff7a2e): a real picture stays as it is under it
static const float2 DOWN = float2(0.927f, 0.375f), LEVEL = float2(0.990f, 0.139f);

struct Part
{
    float  mode, u, v, w, x;           // four random numbers out of one
    float  age, life, t;               // the piece's own time
    float  length;                     // metres
    float  head;                       // the head start its flipbook has, seconds
    float4 p, q;
    bool   loop, dust, pale, real, cold;
};

float soft(float f) { f = saturate(f); return f * f * (3.0f - 2.0f * f); }
float hash2(float2 id) { return frac(id.x * 0.7549f + id.y * 0.5698f + frac(id.x * id.y * 0.618f)); }
// LOW: how high the picture is now
float tall(Part k) { return abs(k.p.w) * (0.65f + 0.7f * k.x) * lerp(k.q.z, 1.0f, sqrt(k.t)); }
// how far something thrown at speed 1 against a drag k has come
float thrown(float age, float k) { return (1.0f - exp(-k * age)) / k; }

// red over green over blue, and much less blue than red: what a flame can have
bool warm(KilnContext c) { return c.play.tint.r > c.play.tint.g && c.play.tint.g > c.play.tint.b && c.play.tint.r > 2.5f * c.play.tint.b; }

float quick(KilnContext c) { return max(c.play.speed, 0.05f); }

Part read(KilnSprite s, KilnContext c)
{
    Part k;
    k.p = c.user0;
    k.q = c.user1;
    k.mode = floor(k.p.x);
    uint bits = (uint)((k.p.x - k.mode) * 32.0f + 0.1f);
    k.pale = (bits & 16u) != 0u;
    k.dust = (bits & 8u) != 0u;
    k.loop = (bits & 4u) != 0u;
    k.real = (bits & 2u) != 0u;
    k.cold = (bits & 1u) != 0u;
    k.u = s.aux;
    k.v = frac(k.u * 127.63f);
    k.w = frac(k.u * 2309.43f);
    k.x = frac(k.u * 41.17f + k.v * 3.1f);
    k.head = k.loop ? HEAD * k.w : 0.0f;
    if (k.loop && k.mode == 9.0f && k.p.z < 0.0f) k.head = 40.0f * floor(4.0f * frac(k.w * 57.0f));     // one of four pictures for all its life, at 0.025 a second
    if (k.mode == 5.0f && k.p.z > 0.0f) k.head = floor(k.head * k.p.z) / k.p.z;     // whole pictures: a strike begins with a new one
    k.age = max((s.age - k.head) * quick(c), 0.0f);
    k.life = max((s.life - k.head) * quick(c), 0.001f);
    k.t = saturate(k.age / k.life);
    k.length = AHEAD * c.scale / max(c.scale * c.play.size, 0.001f);
    return k;
}

// SHEET: how many strikes came before this moment (whole), and how far into the next it is
float strike(Part k, KilnSprite s) { return max(s.age - k.head, 0.0f) * k.p.z + 0.001f; }
// ... and how much of the line it has run out along
float run(Part k) { return k.p.w > 0.0f ? saturate(k.age / k.p.w) : 1.0f; }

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
            y = p.z + q.x * (frac(k.w + k.age * q.w / max(q.x, 0.01f)) + later * q.w / max(q.x, 0.01f) - 0.5f) + q.z * sin(a * 2.0f);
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
        // SHEET, on a "quad-xz" mesh: a picture that lies along the whole line. turned about it (turns), strikes a second (the block's fps), seconds
        // to run out | turning (turns/s), height, seconds until only its glow is left, how much that is. Three of them a third of a turn apart
        // have a body from wherever one looks
        return float3(0.0f, q.y, 0.5f * run(k) * k.length);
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
        // FRONT: speed, reach, height | start, depth (share), roll (rad/s), above 0: flames that stand on it and run with it, and how far they lean
        // back (share of their height; with "align": "velocity", the size is their width and "stretch" 0.5 their height)
        float lag = k.w * k.w;
        r = q.x + p.z * (1.0f - exp(-age * p.y / p.z)) * (1.0f - q.y * lag) + 0.04f * p.z * sin(7.0f * a) * t;
        if (q.w > 0.0f) {
            float up = p.w * (0.40f + 0.60f * k.x) * soft(age * 8.0f + 0.2f) * (1.0f - 0.5f * t * t) * (0.46f + further);
            return float3((r - q.w * up) * cos(a), up, (r - q.w * up) * sin(a));
        }
        float lift = soft(age * 3.0f) * (0.35f + 0.65f * lag), b = TAU * k.v + q.z * age;
        y = p.w * lift * (0.55f + 0.45f * sin(b)) + 0.10f * p.w;
        r += cos(b) * p.w * 0.40f * lift;
        return float3(r * cos(a), y, r * sin(a));
    }
    if (mode < 9.5f) {
        // PATCH: radius, speed of the front that wakes it, height | lean, depth if it is a wall along x (0: round), hollow (below 0: a disc
        // of sprites pressed flat by that much; in a wall, how wide a sprite is as a share of its height), sway. A speed below 0: veils of light
        // instead, which come down from above in that many seconds and turn past each other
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
        if (p.z < 0.0f) {
            float d = 1.0f - saturate(age / -p.z - 0.6f * k.v);
            a += (k.x < 0.5f ? -0.45f : 0.45f) * (0.6f + 0.8f * k.v) * age;
            return float3(r * cos(a), p.w * (0.88f + 0.12f * k.x) * (0.5f + 0.9f * d * d + further), r * sin(a));
        }
        float o = saturate(open * 7.0f), grow = 1.0f - (1.0f - o) * (1.0f - o) * cos(o * 5.0f);
        float2 lean = q.x * float2(cos(a), sin(a)) * (0.4f + 0.9f * k.w) + q.w * float2(sin(age * 2.1f + 9.0f * k.u), cos(age * 1.7f + 5.0f * k.v));
        return at + float3(lean.x, 1.0f, lean.y) * tall * grow * (0.46f + further);
    }
    if (mode < 10.5f) {
        // FALL: radius, height, speed | slant, sway, foot
        float f = frac(k.w + k.age * p.w / p.z) + later * p.w / p.z;                  // a drop that starts again at the top hasn't flown up there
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
        a = floor(k.u * p.z) * TAU / p.z + 0.7f + (p.z < 1.5f ? 0.0f : 2.2f * g);        // one strand lies in a plane: wound up, its far end is a hook
        r = p.y * (p.z < 1.5f ? 1.0f : 0.6f + 0.6f * k.w) * sin(3.14159f * g) + p.w * (k.x - 0.5f);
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
        // HOLD: height, 1 goes out when what carries it stops, seconds to open to its full size | turning (rad/s). Stays with what carries it.
        // Nothing says which of two sprites on the same spot is drawn last, so each sits a hair higher than the other. A black disc sits higher
        // than its corona for the same reason
        return float3(0.0f, p.y + 0.01f * k.u, 0.0f);
    }
    if (mode > 20.5f) {
        // CROWN, flames that stand up behind a round body: radius, height of their middle, lean outwards (rad) | climb (m/s). Their "way", with
        // "align": "velocity" and any "stretch", only points outwards: it tells draw() which of them are behind the body, and only those show
        r = p.y * (0.75f + 0.35f * k.v) + further;
        return float3(cos(a) * r, p.z + q.x * age, sin(a) * r);
    }
    if (mode > 18.5f) {
        // LOW, a picture that stands on the ground, twice as wide as high: speed, reach, height at the end | start, depth (share), height at birth
        // (share), drift (m/s). The block's "size" is 1. The picture runs to the right, or to the left if the height is below 0: a block has
        // both, and draw() shows the one that goes the way the dust goes on the screen
        float lag = k.w * k.w;
        r = q.x + p.z * (1.0f - exp(-age * p.y / p.z)) * (1.0f - q.y * lag) + q.w * age;
        a = TAU * (k.u + 0.02f * sin(41.0f * k.v));
        return float3(r * cos(a), 0.45f * tall(k), r * sin(a));
    }
    // RAYS: length, lowest direction, seconds to shoot out | start, height share, seconds until they pull in
    y = lerp(p.z, 1.0f, k.v);
    r = sqrt(saturate(1.0f - y * y));
    float o = saturate(age / p.w), grow = (1.0f - (1.0f - o) * (1.0f - o) * (1.0f - o)) * (0.45f + 0.55f * k.x) * p.y;
    float from = q.x + (q.z > 0.0f ? soft((age - q.z) * 4.0f) * grow : 0.0f);
    return float3(r * cos(a), y * q.y, r * sin(a)) * lerp(from, q.x + grow, 0.5f + further);
}

// TAIL: a chain towed by a flight. length, radius at its end, turns | where a thread begins (turns), 1 a crowd 0 a thread,
// radius at the head, how far its end rises. 2 instead of 1: a stiff body, there at once, which goes out when the flight ends: a burst of round sprites that
// stand close behind each other and make a splinter with a point at both ends; then the last two are how bright a gleam runs along it, and turns a second
// round its own axis. Its outline is right from everywhere, which one long sprite's isn't. Every link hangs on its own line to the head, as a towed rope does, so the chain bends with the
// way the flight took. aside() is the link's place beside that line, behind() the whole way from the head
bool stiff(Part k) { return k.q.y > 1.5f; }
float along(Part k, float age) { return stiff(k) ? k.v : saturate(age / k.life); }
float taper(float t) { return t < 0.36f ? lerp(0.05f, 1.0f, t / 0.36f) : lerp(1.0f, 0.10f, (t - 0.36f) / 0.64f); }

float3 aside(Part k, float3 dir, float age)
{
    float4 p = k.p, q = k.q;
    float t = along(k, age), a = TAU * (q.x + p.w * t + (stiff(k) ? q.w * age : q.y > 0.5f ? k.u : 0.0f));
    float r = stiff(k) ? p.z * taper(t) : lerp(q.z, p.z, t) * (q.y > 0.5f ? sqrt(k.v) : 1.0f);
    float3 side = normalize(abs(dir.y) > 0.95f ? float3(dir.y, -dir.x, 0.0f) : float3(dir.z, 0.0f, -dir.x));
    return (side * cos(a) + cross(side, dir) * sin(a)) * r + float3(0.0f, stiff(k) ? 0.0f : q.w * t * t, 0.0f);
}
float3 behind(Part k, float3 dir, float age) { return aside(k, dir, age) - dir * k.p.y * along(k, age); }

// Turns a stretched sprite the way the eye sees its line, and returns how much of the line's length the eye gets. Kiln's roll and the line's own
// direction, with the camera's tilt, leave one answer for where the camera looks. That gives the sprite's place in the picture, and there a line
// that leads away from the eye leans towards the middle. How far off the eye is can only be guessed: 6 m, and more for what is large.
// right: the screen's right in the world's x and z, so a hook can tell what stands behind something else.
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

void seed(inout KilnSprite s, KilnContext c)
{
    s.aux = kiln_random(s);
    s.life /= quick(c);
    Part k = read(s, c);
    if (k.real && !warm(c) || k.cold && warm(c)) { s.alive = false; return; }
    if (k.mode == 17.0f || k.mode == 8.0f) s.spin = 0.0f;
    if (k.mode == 8.0f) {
        s.velocity = kiln_rotate(c.rotation, float3(0, 0, -1));
        s.position = c.origin + behind(k, -s.velocity, 0.0f) * c.scale * c.play.size;
        s.spin = 0.10f;                              // not seen before the flight has moved it once
    }
    if (k.mode == 20.0f) {
        // SHED, on the way a flight really took: how much of the flight's speed it keeps (the block's "drag" takes it away), how far it is
        // scattered, how hard the air tears at it (m/s) | how small the eddies are (1/m), rise (m/s), metres behind. It waits a tick to see where
        // the flight goes and takes a place on that stretch. Not to be aligned with its way: whether a way leads off or is seen from the side
        // can't be told here, and the wrong guess throws a tongue out of the tail. Many round, ragged flames shorten by themselves
        s.position = c.origin;
        s.velocity = 0.0f;
        s.spin = 0.10f;
    }
    if (k.loop) {
        s.age = k.head;
        s.life += s.age;
    }
    if (k.mode == 2.0f) {
        // TRAIL: the flight's speed, radius, braid (turns a metre) | strands, wander, how fast it is left behind, metres behind. Without strands the
        // braid is how much higher it is left, metres: below 0 a mark lies on the ground under what flies
        float size = c.scale * c.play.size, back = k.v * k.p.y / 60.0f;
        float3 ahead = kiln_rotate(c.rotation, float3(0, 0, 1));
        float a = TAU * (floor(k.u * k.q.x) / max(k.q.x, 1.0f) + (dot(c.origin, ahead) - back) * k.p.w) + (k.q.x < 0.5f ? TAU * k.u : 0.0f);
        float r = k.p.z * (k.q.x < 0.5f ? sqrt(k.w) : 1.0f) * size;
        s.position = c.origin + kiln_rotate(c.rotation, float3(r * cos(a), r * sin(a), -back - k.q.w * size));
        if (k.q.x < 0.5f) s.position.y += k.p.w * size;
        s.velocity = kiln_random_direction(s) * k.q.y * size - ahead * k.q.z;
    }
}

void travel(inout KilnSprite s, KilnContext c)
{
    Part k = read(s, c);
    if (k.mode == 2.0f) return;                      // stays where it was left; the block's drag and gravity move it
    float size = c.scale * c.play.size;
    if (k.mode == 20.0f) {
        if (s.spin > 0.05f) {
            float3 went = c.origin - s.position;
            float far = length(went), a = TAU * k.x;
            if (far < 0.01f || c.dt <= 0.0f) { s.velocity = 0.0f; return; }
            float3 dir = went / far, side = normalize(abs(dir.y) > 0.95f ? float3(dir.y, -dir.x, 0.0f) : float3(dir.z, 0.0f, -dir.x));
            s.position += went * k.v + ((side * cos(a) + cross(side, dir) * sin(a)) * k.p.z * sqrt(k.w) - dir * k.q.z) * size;
            s.velocity = went / c.dt * k.p.y * (0.75f + 0.5f * k.w);
            s.spin = 0.0f;
            return;
        }
        float3 eddy = kiln_curl(s.position / size * k.q.x, k.age * 6.0f);
        s.position += (eddy * k.p.w * soft(k.t * 2.5f) + float3(0.0f, k.q.y, 0.0f) * soft(k.t * 1.5f)) * size * quick(c) * c.dt;
        return;
    }
    if (k.mode == 8.0f) {
        // where the flight was a tick ago follows from where this particle was, so its direction needs nothing but the flight itself: at first
        // the head's own step, then the line from here to the head
        float3 dir = -normalize(s.velocity), link = s.position - s.velocity * c.dt - aside(k, dir, max(k.age - c.dt * quick(c), 0.0f)) * size;
        float3 moved = c.origin - link - dir * k.p.y * along(k, max(k.age - c.dt * quick(c), 0.0f)) * size;
        float step_ = length(moved);
        if (step_ > 0.01f) dir = normalize(s.spin > 0.05f ? moved : stiff(k) ? lerp(dir, moved / step_, 0.5f) : c.origin - link);
        if (stiff(k) && s.spin > 0.5f) s.alive = false;
        s.spin = step_ > 0.01f || c.dt <= 0.0f ? 0.0f : s.spin + c.dt;
        s.position = c.origin + behind(k, dir, k.age) * size;
        s.velocity = -dir;
        return;
    }
    float3 here = spot(k, 0.0f, 0.0f), way;
    bool drawn = k.mode == 4.0f || k.mode == 9.0f || k.mode == 12.0f || k.mode == 16.0f || k.mode == 18.0f || k.mode == 21.0f || k.mode == 3.0f && k.q.y > 0.5f || k.mode == 7.0f && k.q.w > 0.0f;
    float step_ = drawn ? 0.01f : 0.008f;
    way = (spot(k, drawn ? 0.0f : step_, drawn ? step_ : 0.0f) - here) / step_;
    // a body carried by a flight goes out when the flight ends: spin counts how long it has stood still. It only hides at first, so a
    // hitch or a flight that is late doesn't cost it the rest of its way
    float3 at = c.origin + (k.mode == 3.0f || k.mode == 17.0f || k.mode == 21.0f ? here : kiln_rotate(c.rotation, here)) * size;
    if (k.mode == 17.0f && k.p.z > 0.5f && c.dt > 0.0f) {
        s.spin = length(at - s.position) < 0.002f ? s.spin + c.dt : 0.0f;
        if (s.spin > 1.0f) s.alive = false;
    }
    s.position = at;
    s.velocity = (k.mode == 3.0f || k.mode == 21.0f ? way : kiln_rotate(c.rotation, way)) * size;
}

void draw(inout KilnLook l, KilnSprite s, KilnContext c)
{
    Part k = read(s, c);
    float4 p = k.p, q = k.q;
    float mode = k.mode, age = k.age;
    if (mode == 8.0f || mode == 20.0f || mode == 17.0f && p.z > 0.5f) l.visible = l.visible && s.spin < 0.10f;
    if (l.scale.y > l.scale.x * 1.001f) {
        // what flies is looked at from behind, along its way: a camera taken for higher than it is draws it long, and it swings round
        bool level = (mode == 3.0f || mode == 12.0f) && p.y < 1.0f || mode == 2.0f || mode == 8.0f || mode == 21.0f;
        float2 right;
        float part = seen(s, c, level ? LEVEL : DOWN, l.roll, right);
        l.scale.y = l.scale.x + (l.scale.y - l.scale.x) * part;
        if (mode == 3.0f && q.y > 0.5f) l.scale *= lerp(0.45f, 1.0f, part);      // a thread turns its edge to the eye where it goes round
        if (mode == 6.0f && k.loop) l.scale.y *= lerp(0.5f, 1.0f, part);         // short where it points at the eye, or its foot hangs down
        if (mode == 21.0f) {
            float2 out_ = normalize(s.velocity.xz);
            l.alpha *= soft(dot(out_, float2(-right.y, right.x)) * 3.0f);       // behind the ball or not at all, for an eye that looks down
            l.roll = -p.w * dot(out_, right) + 0.3f * (k.v - 0.5f);
            l.scale.y = l.scale.x;
        }
    }
    if (k.loop) l.alpha *= (mode == 5.0f ? 1.0f : saturate(max(k.t * (mode == 20.0f ? 30.0f : 7.0f), k.life > 8.0f ? 6.0f * age : 0.0f))) * saturate((1.0f - k.t) * (mode == 20.0f ? 1.3f : 3.5f));
    if (k.dust || k.pale) {
        float3 tint = max(c.play.tint, 0.02f);
        l.color *= lerp(1.0f, tint, k.dust ? (mode == 14.0f ? 0.33f : 0.2f) : 0.5f) / tint;
    }
    if (k.loop && (k.real || k.cold) && (mode == 1.0f || mode == 6.0f)) l.scale *= lerp(0.4f, 1.0f, sqrt(k.t));      // a thrown flame opens on its way
    if (k.real) l.color *= pow(max(c.play.tint, 0.002f) / FIRE, 0.6f) / max(c.play.tint, 0.002f);
    if (mode < 1.5f) {
        l.scale *= 0.55f + 0.9f * k.x * k.x;
        l.color *= 0.8f + 0.4f * k.w;
    } else if (mode == 2.0f || mode == 8.0f) {
        if (mode == 8.0f && stiff(k)) {
            float g = (k.v - 1.3f * frac(age * 1.4f) + 0.1f) * 9.0f;
            l.scale *= taper(k.v);
            l.color *= 1.0f + q.z * exp(-g * g);
        } else l.scale *= mode == 2.0f || q.y > 0.5f ? 0.7f + 0.6f * k.w : 1.0f;
    } else if (mode == 3.0f) {
        if (q.y > 0.5f) { l.alpha *= (1.0f - k.v) * saturate(k.v * 14.0f + 0.3f); l.scale.x *= 1.0f - 0.6f * k.v; }
        else { float f = frac(k.w + age * q.w / max(q.x, 0.01f)); l.alpha *= saturate(6.0f * min(f, 1.0f - f)) * (0.65f + 0.35f * sin(age * 5.0f + 40.0f * k.u)); l.scale *= 0.6f + 0.8f * k.x; }
    } else if (mode == 4.0f || mode == 15.0f) {
        l.scale /= max(c.scale, 0.001f);
        if (mode == 4.0f) {
            float g = frac(k.v + q.x * age);
            l.alpha *= saturate((age * 14.0f - g) * 8.0f + 0.5f) * saturate(12.0f * min(g + 0.02f, 1.02f - g));
            l.color *= 0.8f + 0.35f * sin(43.0f * g - 26.0f * age);
        } else {
            float f = (k.t - q.x * k.v) / max(1.0f - q.x, 0.05f);
            l.visible = f > 0.0f && f < 1.0f;
            l.alpha *= saturate(9.0f * min(f, 1.0f - f));
            l.scale *= 0.5f + 0.9f * k.x;
        }
    } else if (mode == 5.0f) {
        float n = strike(k, s), since = frac(n) / max(p.z, 0.01f);
        l.scale.x /= max(c.scale, 0.001f);
        l.scale.z = AHEAD * c.scale * run(k);
        // every strike comes at another angle, the same for all sheets of a bolt
        l.roll = TAU * (p.y + q.x * age + (p.z > 0.0f ? hash2(float2(floor(n) + 1.0f, 3.0f)) : 0.0f));
        if (q.z > 0.0f && age > q.z) l.alpha *= q.w * exp(-2.0f * (age - q.z) / max(k.life - q.z, 0.01f));
        if (p.z > 2.0f) l.alpha *= (0.55f + 0.45f * sin(since * 110.0f + 1.5f)) * exp(-3.0f * since);
    } else if (mode == 6.0f) {
        l.scale *= 0.6f + 0.8f * k.x;
        l.color *= 0.75f + 0.5f * k.v;
    } else if (mode == 7.0f) {
        l.scale *= 0.7f + 0.6f * k.v;
        l.color *= 0.8f + 0.4f * k.x;
    } else if (mode == 9.0f) {
        if (q.y > 0.0f && q.z > 0.0f) l.scale.x = q.z * l.scale.y;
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
        float shut = 1.0f - (p.w > 0.0f ? saturate((age + 0.02f) / p.w) : 1.0f);
        l.scale *= 1.0f - shut * shut * shut;
        l.roll += q.x * age;
    } else if (mode == 19.0f) {
        float side = -sin(l.roll);                                   // with "align": "velocity" the roll says where it goes on the screen
        l.visible = l.visible && (side >= 0.0f) == (p.w > 0.0f);
        l.roll = 0.55f * cos(l.roll) * side;                          // it lies along its way over the ground, as far as that runs across
        l.scale = tall(k) * l.scale.x;
        l.scale.x *= (2.0f + 0.8f * k.v) * (0.55f + 0.45f * abs(side));     // shorter where it comes towards the eye
        l.color *= 0.85f + 0.3f * k.x;
    } else if (mode == 20.0f) {
        l.scale *= (0.65f + 0.7f * k.w * k.w) * (1.0f - 0.5f * k.t);
        l.color *= (0.8f + 0.4f * k.x) * (k.real ? lerp(1.0f, float3(0.75f, 0.42f, 0.28f), k.t) : 1.0f - 0.5f * k.t);      // cools down as it burns out
    } else if (mode == 21.0f) {
        l.scale *= 0.7f + 0.6f * k.x;
        l.color *= 0.8f + 0.4f * k.w;
    } else if (mode == 18.0f) {
        l.scale.x *= 0.6f + 0.8f * k.w;
        l.alpha *= q.z > 0.0f ? 1.0f - 0.9f * soft((age - q.z) * 4.0f) : 1.0f;     // what is left of a ray that pulls in dies with it
    }
}

#define KILN_SPAWN seed
#define KILN_UPDATE travel
#define KILN_DRAW draw
#include "kiln_hooks_main.hlsl"
