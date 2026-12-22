// SPDX-License-Identifier: MIT
// More motions for the library of looks (docs/VFX-LIBRARY.md, "More pieces"), beside shaders/kit.hlsl and with its habits: the block's
// "shader".constants are user0 = (motion + flags, a, b, c) and user1 = (d, e, f, g). Metres and seconds, +y up, +z ahead. The play's "size" scales a
// piece, its "speed" the whole of its time; along a line the effect's scale is the length, 10 m at 1, and "size" only the thickness.
//
// Flags, added to the motion's number: 0.25 dust (a fifth of the play's tint), 0.5 pale (half of it). 0.125 keeps the picture's own colours: no tint at all.
//
// A chain needs an order, and a particle has only a random number. So a chain has "slots" (places), several times as many sprites as places, and all
// numbers of a sprite come from its place: two in one place are one and the same picture. Five sprites a place leave one place in 150 empty.
//
// To hold one of the pictures of a flipbook, a block says "fps": 0.01 and the last constant (g) says how many there are: a sprite then starts that many
// hundred seconds old. g = -1, -2 ... holds the first, the second. Then "size", "alpha" and "color" have to be plain numbers, and it fades in and out here.
//
// What is worn or held must be able to end, and a sprite outlives its effect. So such a layer is born again and again, "every" seconds, lives a little longer, and
// two that follow each other are the same picture: even() makes them cover each other so that nothing is seen of it.
#include "kiln_hooks.hlsl"

static const float TAU = 6.28318531f;
static const float AHEAD = 10.0f;      // metres along a line at scale 1
static const float PICTURE = 100.0f;   // seconds a picture is held: 1 / fps
static const float G = 9.81f;
static const float2 DOWN = float2(0.927f, 0.375f), LEVEL = float2(0.990f, 0.139f);      // cos and sin of how far the camera looks down: at the ground, at a body

static const float LINE = 0.0f, RUN = 1.0f, GLINT = 2.0f, HAIL = 3.0f, PLUME = 4.0f, VINE = 5.0f, THORN = 6.0f, LEAF = 7.0f, WEB = 8.0f, GUY = 9.0f,
    CHAIN = 10.0f, HAND = 11.0f, FEATHER = 12.0f, BERRY = 13.0f, PLATE = 14.0f, GUARD = 15.0f, STRAND = 16.0f, VEIL = 17.0f, RIM = 18.0f, SWORD = 19.0f, SPRAY = 20.0f, STAND = 21.0f;

struct Part
{
    float  mode, u, v, w, x;           // four random numbers out of one
    float  age, life, t;               // the piece's own time
    float  head;                       // how old it was born, for its picture
    float  size, thick, length;        // metres a metre of the piece, of a line's thickness, of a line
    float4 p, q;
    bool   dust, pale, own;
};

float soft(float f) { f = saturate(f); return f * f * (3.0f - 2.0f * f); }
float thrown(float age, float k) { return (1.0f - exp(-k * age)) / k; }
float hash1(float n) { return frac(sin(n * 12.9898f + 4.1414f) * 43758.547f); }
// "speed" makes a sprite's life shorter but not the time until an emitter's next burst (Kiln). What hands over in a loop therefore keeps its life, and moves faster in it; and what goes
// round only takes speeds at which each comes to the place of another in that time: GUARD 1, 2, 3 ..., SWORD in thirds or halves, STAND 1, 2, 3 ...
float quick(KilnContext c)
{
    float v = max(c.play.speed, 0.05f), m = floor(c.user0.x);
    float steps = m == GUARD ? 3.0f * c.user1.z / c.user0.w : m == SWORD ? c.user0.y * c.user1.y / abs(c.user0.w) : m == STAND ? 1.0f : 0.0f;
    return steps > 0.0f ? max(floor(steps * v + 0.5f), 1.0f) / steps : v;
}
bool loops(KilnContext c) { float m = floor(c.user0.x); return m == GUARD || m == SWORD || m == CHAIN || m == STAND || (m == LINE && c.user1.x > 0.0f); }

// the pictures to choose from, 0 if the block plays its flipbook
float pictures(KilnContext c) { return c.user1.w; }
// the places of a chain, 0 if there are none. Plates lie in six rows of six
float places(KilnContext c) { float m = floor(c.user0.x); return m == PLATE ? 36.0f : m == VINE || m == CHAIN || m == BERRY || m == SWORD ? c.user0.y : 0.0f; }

// STAND: how far the sway has come (turns; at whole numbers it begins again), and which picture shows the sword as it is turned in the middle of this sprite's life: they
// are spread over the half turn from one side to the other, picture i at sin(half a turn * (i + 1/2 - half their number) / their number) of the sway
float swayed(Part k, float n, float age) { return n * k.q.x + age / k.q.y; }
float pose(Part k, float n) { return clamp(floor((1.0f - abs(2.0f * frac(swayed(k, n, n * k.p.w) + 0.25f) - 1.0f)) * k.q.w + 0.01f), 0.0f, k.q.w - 1.0f); }      // (0.01: at speed 2 it falls between two)

Part read(KilnSprite s, KilnContext c)
{
    Part k;
    k.p = c.user0;
    k.q = c.user1;
    k.mode = floor(k.p.x);
    uint bits = (uint)((k.p.x - k.mode) * 8.0f + 0.1f);
    k.pale = (bits & 4u) != 0u;
    k.dust = (bits & 2u) != 0u;
    k.own = (bits & 1u) != 0u;
    float n = places(c);
    k.u = n > 0.0f ? (floor(s.aux * n) + 0.5f) / n : s.aux;
    k.v = n > 0.0f ? hash1(k.u * n + 1.0f) : frac(s.aux * 127.63f);
    k.w = n > 0.0f ? hash1(k.u * n + 37.0f) : frac(s.aux * 2309.43f);
    k.x = n > 0.0f ? hash1(k.u * n + 71.0f) : frac(s.aux * 41.17f + k.v * 3.1f);
    float n2 = pictures(c), picture = n2 < 0.0f ? -1.0f - n2 : floor(k.w * n2);
    if (k.mode == PLATE) {
        float i = floor(k.u * n), row = floor((i + 0.5f) / 6.0f);
        k.u = frac((i - 6.0f * row + frac(0.5f * row) + 0.30f * (k.v - 0.5f)) / 6.0f + 0.75f);       // every other row has one right at the back, where the player looks
        k.v = (row + 0.5f + 0.5f * (k.x - 0.5f)) / 6.0f;
    }
    if (k.mode == CHAIN) picture = 2.0f * frac(0.5f * floor(k.u * n)) + 2.0f * step(0.5f, k.w);       // a link that shows its broad side, one that shows its edge
    if (k.mode == STAND && k.q.y > 0.0f) picture = pose(k, quick(c));
    k.head = n2 != 0.0f ? (picture + 0.02f) * PICTURE : 0.0f;
    k.age = max((s.age - k.head) * quick(c), 0.0f);
    k.life = max((s.life - k.head) * quick(c), 0.001f);
    k.t = saturate(k.age / k.life);
    k.size = c.scale * c.play.size;
    k.thick = c.play.size;
    k.length = AHEAD * c.scale;
    return k;
}

// ---- the vine: a chain of pieces along a line, by the share of the line g ---------------------------------------------------------------------
static const float REACH = 0.085f, CRACK = 0.20f, SLACK = 0.52f;       // seconds: the point is there, the wave cracks at the end, it lets go

float tip(float age) { return 1.0f - pow(1.0f - saturate(age / REACH), 1.6f); }
// when a place breaks loose
float breaks(Part k) { return SLACK + 0.10f + 0.34f * k.v; }

// where the vine is at the share g of its line, metres
float3 vine(Part k, float g, float age)
{
    float len = k.length, th = k.thick;
    float at = age / CRACK * 1.06f, wide = 0.20f + 0.05f * (1.0f - at);                    // the wave runs out with the point and on to the end
    float hump = exp(-(g - at) * (g - at) / (2.0f * wide * wide * 0.35f)), high = lerp(0.25f, 0.55f, saturate(at)) * (1.0f - soft((age - CRACK) / 0.06f));
    float ring = 0.10f * exp(-9.0f * max(age - CRACK, 0.0f)) * sin(age * 95.0f - g * 14.0f) * step(CRACK, age);      // it rings when it is taut
    float coil = 0.05f * exp(-age / 0.055f);                                                // still wound up at the hand
    float free = soft(g * 5.0f) * soft((1.0f - g) * 9.0f);
    float y = hump * high + ring * free + 0.05f * sin(g * 23.0f) * soft(g * 6.0f);
    float x = 0.35f * hump * high * sin(at * 5.0f) + 0.05f * cos(g * 17.0f) * soft(g * 6.0f);
    float turn = g * 26.0f - age * 60.0f;
    y += coil * cos(turn);
    x += coil * sin(turn);
    float sag = max(age - SLACK, 0.0f);
    y -= 0.55f * G * sag * sag * 0.55f * sin(3.14159f * g);
    return float3(x * th, y * th, g * len);
}

// How much one of two sprites that take turns must cover: born every "every" seconds, it lives longer than that. whole: how much both together cover
float even(Part k, float every, float whole)
{
    float both = max(k.life - every, 0.01f), w = saturate(min(k.age, k.life - k.age) / both);
    return 1.0f - pow(1.0f - whole, w);
}

// CHAIN: how wide the loop stands open. It overshoots and rings
float loop_(Part k, float age)
{
    float shut = k.p.w, f = saturate(age / max(shut, 0.001f)), since = max(age - shut, 0.0f);
    if (shut <= 0.0f) return k.p.z;
    return age < shut ? lerp(k.q.x, k.p.z * 0.90f, f * f) : k.p.z * (1.0f - 0.10f * exp(-since * 16.0f) * cos(since * 70.0f));
}

// SWORD: the ring doesn't come and go as a whole but sword by sword, each up to this share of "every" later than the first; so a sprite lives that much longer than "every".
// How much of its sword it is now, 0 to 1: it takes over from the one that flew here before it, and hands over to the one that takes this sword's place in the next burst
static const float ONE_BY_ONE = 0.5f;
float there(Part k, float every)
{
    float n = k.p.y, i = floor(k.u * n), next = i + sign(k.p.w) * floor(n * every / abs(k.p.w) + 0.5f);
    next -= n * floor(next / n);
    float from = ONE_BY_ONE * every * frac(0.618034f * i), to = every + ONE_BY_ONE * every * frac(0.618034f * next), both = max(k.life - every * (1.0f + ONE_BY_ONE), 0.01f);
    return saturate(min(k.age - from, to + both - k.age) / both);
}
// SWORD: how far behind the sword's middle a piece of the light is that its point leaves (turns)
float behind(Part k) { return k.q.z > 0.0f ? (floor(k.q.z) + 0.5f) * frac(k.q.z) * 0.85f - 0.11f / k.p.z : 0.0f; }

// HAND: how many ticks a clock has done, with the spring of the last one. Each comes later than the one before; the last only trembles
float tick(float age, float at, bool last, inout float since)
{
    float s = age - at;
    if (s < 0.0f) return 0.0f;
    since = s;
    if (last) return 0.22f * exp(-s * 7.0f) * sin(s * 48.0f);
    return s < 0.05f ? s / 0.05f * 1.16f : 1.0f + 0.16f * exp(-(s - 0.05f) * 26.0f) * cos((s - 0.05f) * 75.0f);
}
float ticks(float age, out float since)
{
    since = 9.0f;                                                // no loop: Kiln lets a loop go round four times
    float n = tick(age, 0.0f, false, since) + tick(age, 0.12f, false, since) + tick(age, 0.27f, false, since) + tick(age, 0.46f, false, since);
    return n + tick(age, 0.72f, false, since) + tick(age, 1.08f, false, since) + tick(age, 1.60f, false, since) + tick(age, 2.40f, true, since);
}

// STRAND: threads drawn from the far end of a line to its start: threads, how far they hang (m), radius of the bundle | seconds for the way, wander, how long a piece is (share of the line; 0 a drop), 0
float3 strand(Part k, float g)
{
    float n = floor(k.u * k.p.y), a = TAU * n / k.p.y + 0.7f * n, close = sin(3.14159f * saturate(g));
    float wave = 0.6f * sin(g * (5.0f + n) + 2.1f * n) + 0.4f * sin(g * (11.0f + 2.0f * n) + n);
    float2 off = float2(cos(a), 0.55f * sin(a)) * k.p.w * (0.15f + 0.85f * close) + k.q.y * wave * close * float2(sin(a + 1.0f), cos(a));
    return float3(off.x, off.y - k.p.z * (0.6f + 0.4f * cos(2.0f * n)) * 4.0f * g * (1.0f - g), g);
}

// HAIL: where a stone comes from and what it does at the ground
//   radius, height, speed | slant (metres aside a metre of height), bounce (m/s upwards), how long it lies, 0
float3 hail(Part k, float age, out float landed)
{
    float a = TAU * k.u, r = k.p.y * sqrt(k.v), fall = k.p.z / k.p.w;
    float3 foot = float3(r * cos(a), 0.03f, r * sin(a));
    float since = age - fall;
    landed = since;
    if (since < 0.0f) return foot + float3(k.q.x, 1.0f, 0.35f * k.q.x) * (-since * k.p.w);
    float up = k.q.y * (0.45f + 0.9f * k.x), hop = 2.0f * up / G, up2 = up * 0.34f, hop2 = 2.0f * up2 / G;
    float2 way = float2(-0.8f + 1.1f * (k.w - 0.5f), -0.3f + 1.5f * (frac(k.w * 7.3f) - 0.5f)) * up * 0.55f;
    float y = since < hop ? up * since - 0.5f * G * since * since : since < hop + hop2 ? up2 * (since - hop) - 0.5f * G * (since - hop) * (since - hop) : 0.0f;
    foot.xz += way * (min(since, hop) + 0.45f * clamp(since - hop, 0.0f, hop2 + 0.1f));
    return foot + float3(0.0f, max(y, 0.0f), 0.0f);
}

// PLUME: smoke that stands up from a patch: radius, height, seconds to get most of the way | lean (m), curl (m), spreading (share), start height, pictures
float3 plume(Part k, float age)
{
    float a = TAU * k.u, r = k.p.y * sqrt(k.v), f = 1.0f - exp(-age / k.p.w), high = k.p.z * (0.55f + 0.75f * k.w) * f;
    float3 at = float3(r * cos(a), k.q.w * 0.0f + 0.05f + high, r * sin(a)) * float3(1.0f + k.q.z * f, 1.0f, 1.0f + k.q.z * f);
    float s1 = high * 1.7f - age * 0.55f, s2 = high * 1.1f - age * 0.38f + 2.0f;              // everything at one height is carried aside together
    at.x += k.q.x * f * f + k.q.y * f * (sin(s1 * 2.1f + 0.9f * k.u) + 0.5f * sin(s1 * 4.7f + 5.0f * k.v));
    at.z += 0.4f * k.q.x * f * f + k.q.y * f * (cos(s2 * 2.3f + 0.9f * k.v) + 0.5f * sin(s2 * 5.1f + 4.0f * k.u));
    return at;
}

void seed(inout KilnSprite s, KilnContext c)
{
    s.aux = kiln_random(s);
    if (!loops(c)) s.life /= quick(c);
    Part k = read(s, c);
    s.age = k.head;
    s.life += k.head;
}

void place(inout KilnSprite s, KilnContext c, Part k, float3 at, float3 way)
{
    s.position = c.origin + kiln_rotate(c.rotation, at);
    s.velocity = kiln_rotate(c.rotation, way);
}

void travel(inout KilnSprite s, KilnContext c)
{
    Part k = read(s, c);
    float mode = k.mode;
    if (mode == LINE) {
        // LINE: a flat picture along the whole line: turned about it (turns), height, seconds to run out | 1 it overlaps with the next (fades in and out evenly)
        place(s, c, k, float3(0.0f, k.p.z * k.thick, 0.5f * k.length * (k.p.w > 0.0f ? saturate(k.age / k.p.w) : 1.0f)), float3(0, 0, 0));
    } else if (mode == RUN) {
        // RUN: a flat streak that runs along the line: speed (m/s), its length (m), how far off the middle | 0, 0, 0, pictures. It never sticks out at the ends
        float half_ = 0.5f * k.p.z * (0.55f + 0.9f * k.v), z = frac(k.u) * (k.length + half_) - half_ + k.p.y * (0.75f + 0.5f * k.x) * k.age;
        float a = max(z - half_, 0.0f), b = min(z + half_, k.length), turn = TAU * k.x;
        place(s, c, k, float3(k.p.w * k.thick * (k.w - 0.5f) * float2(cos(turn), sin(turn)), 0.5f * (a + b)), float3(0, 0, 0));
        s.spin = 0.0f;
        s.velocity.x = max(b - a, 0.0f);                     // draw() reads the length here
        s.alive = s.alive && b > a - 0.001f;
    } else if (mode == GLINT) {
        // GLINT: dust in a shaft of light: width at the start, width at the end, how fast it runs out (m/s) | how much nearer to the start, sinking (m/s), 0 it glitters, else it is steady and falls (m/s2), 0
        float g = pow(k.u, k.q.x), r = 0.5f * lerp(k.p.y, k.p.z, g) * sqrt(k.v), a = TAU * k.w;
        place(s, c, k, float3(r * k.thick * cos(a), r * k.thick * sin(a) - k.q.y * k.age - 0.5f * max(k.q.z, 0.0f) * k.age * k.age, min(g * k.length + k.p.w * k.age, k.length)), float3(0, 0, 0));
    } else if (mode == HAIL) {
        float landed, l2;
        float3 at = hail(k, k.age, landed), next = hail(k, k.age + 0.004f, l2);
        place(s, c, k, at * k.size, landed < 0.0f ? (next - at) / 0.004f * k.size : float3(0, 0, 0));
        s.spin = 0.0f;
    } else if (mode == PLUME) {
        place(s, c, k, plume(k, k.age) * k.size, float3(0, 0, 0));
    } else if (mode == WEB) {
        // WEB: a ring of it, flat: seconds until it is spun, height, turned over (turns) | seconds before the end at which it goes, how far it sinks then, 0, picture
        float since = k.age - k.p.y, end = saturate((k.age - k.life + k.q.x) / 0.45f);
        float3 at = float3(0.0f, k.p.z + 0.03f * exp(-8.0f * max(since, 0.0f)) * sin(since * 40.0f) - k.q.y * end * end, 0.0f);
        place(s, c, k, at * k.size, float3(0, 0, 0));
    } else if (mode == GUY) {
        // GUY: a taut thread from up there to a point on the ground: its upper end's distance from the middle and height, distance of its foot | seconds until it is shot, how uneven, 0, 0
        float a = TAU * k.u, b = a + (k.w - 0.5f) * 0.5f, grow = soft((k.age - k.q.x - 0.08f * k.v) / 0.14f), slack = soft((k.age - k.life + 0.55f) / 0.5f);
        float3 top = float3(k.p.y * cos(a), k.p.z * (1.0f + k.q.y * (k.v - 0.5f)), k.p.y * sin(a)), foot = float3(k.p.w * cos(b), 0.03f, k.p.w * sin(b)) * float3(1.0f - 0.18f * k.x, 1.0f, 1.0f - 0.18f * k.x);
        foot = lerp(top, foot, grow);
        top.y *= 1.0f - 0.6f * slack;
        place(s, c, k, 0.5f * (top + foot) * k.size, (foot - top) * k.size);
    } else if (mode == CHAIN) {
        // CHAIN: links, radius when it is shut, seconds until it is (0: it is) | radius before, "every", seconds of a glint's round, pictures
        float a = TAU * k.u, r = loop_(k, k.age), ring = 0.035f * exp(-7.0f * max(k.age - k.p.w, 0.0f)) * (k.p.w > 0.0f ? 1.0f : 0.0f);
        float3 at = float3(r * cos(a), ring * sin(k.age * 80.0f + 3.0f * a), r * sin(a) * 0.86f);
        place(s, c, k, at * k.size, normalize(float3(-sin(a), 0.0f, 0.86f * cos(a))));
    } else if (mode == HAND) {
        // HAND, on a "quad" that doesn't face the camera; the effect is pitched by -90, so that it lies on the ground. Its length, degrees a tick, height over the face |
        //   how far behind the hand its picture's middle is (degrees), 1 the light it leaves, brightness then, picture
        float since, a = 0.0174533f * (k.p.z * ticks(k.age, since) - k.q.x);
        place(s, c, k, float3(0.5f * k.p.y * sin(a), 0.5f * k.p.y * cos(a), -k.p.w) * k.size, float3(0, 0, 0));
        s.roll = -a;
        s.spin = 0.0f;
    } else if (mode == FEATHER) {
        // FEATHER: radius, height it starts at, speed | how far it rocks, seconds of a rock to and fro (16 pictures of it), 0, 0. It slides down the way it leans
        float a = TAU * k.u, r = k.p.y * lerp(0.45f, 1.0f, k.v), rock = TAU * (k.age / k.q.y), wide = k.q.x * (0.7f + 0.6f * k.x) * saturate(0.4f + k.age);
        float3 at = float3(r * cos(a) + wide * sin(rock) * cos(5.0f * k.w), k.p.z * (0.75f + 0.5f * k.w) - k.p.w * k.age - 0.22f * wide * cos(2.0f * rock), r * sin(a) + wide * sin(rock) * sin(5.0f * k.w));
        place(s, c, k, at * k.size, float3(0, 0, 0));
    } else if (mode == BERRY) {
        // BERRY: how many, radius of the bunch, when they let go | seconds between two, how far they fall, 0, pictures
        float i = floor(k.u * k.p.y), a = i * 2.4f, r = k.p.z * sqrt((i + 0.5f) / k.p.y), ripe = soft((k.age - 0.06f - i * k.q.x) / 0.22f), drop = max(k.age - k.p.w - 0.05f * k.v, 0.0f);
        float3 at = float3(r * cos(a), 0.05f + 0.6f * k.p.z * (1.0f - (i + 0.5f) / k.p.y) - 0.022f * ripe - min(0.5f * G * drop * drop, k.q.y), r * sin(a));
        place(s, c, k, at * k.size, float3(0, 0, 0));
    } else if (mode == PLATE) {
        // PLATE: radius of the body, its height, from how far they come | foot, seconds until all are there, seconds they stand, pictures
        float a = TAU * k.u, h = k.v, body = k.p.y * (0.62f + 0.55f * sin(3.0f * saturate(h * 0.92f + 0.06f)));
        float come = soft((k.age - 0.62f * k.q.y * h) / (0.38f * k.q.y)), r = body + k.p.w * (1.0f - come) * (1.0f - come);
        place(s, c, k, float3(r * cos(a), k.q.x + k.p.z * h, r * sin(a)) * k.size, float3(cos(a), 0.5f * (h - 0.45f), sin(a)));
    } else if (mode == GUARD) {
        // GUARD: one of three figures that go round somebody: radius, height, seconds of a round | where it starts (turns), 0 a figure, else how long the veil behind it is
        //   (turns), "every", 0. "every" has to be a third of a round: then the next one begins where this one has come to, and nobody sees it
        float trail = step(0.0001f, k.q.y), f = frac(k.v + k.age / 2.4f) * trail;
        float a = TAU * (k.q.x + trail * floor(k.u * 3.0f) / 3.0f + k.age / k.p.w - k.q.y * f), r = k.p.y + trail * 0.5f * f * sin(9.0f * k.w + 2.0f * k.age);
        float y = k.p.z + (1.0f - trail) * 0.06f * sin(k.age * TAU / k.q.z) + trail * (k.w - 0.62f) * 1.7f * (1.0f - 0.5f * f);
        place(s, c, k, float3(r * cos(a), y, r * sin(a)) * k.size, float3(0, 0, 0));
    } else if (mode == STRAND) {
        float g = 1.0f - saturate((k.age + frac(k.v * 17.0f) / 60.0f) / k.q.x), d = 0.01f;
        float3 at = strand(k, g), next = strand(k, g + d), one = float3(k.thick, k.thick, k.length);
        place(s, c, k, at * one, (next - at) * one / d);
    } else if (mode == VEIL) {
        // VEIL: an upright sheet of light in a shaft: radius of the round it goes, height of the shaft, turns a second | narrower at the top by (share), 0, 0, 0
        float a = TAU * (k.u + k.p.w * (0.6f + 0.8f * k.v) * k.age), rad = k.p.y * sqrt(0.06f + 0.94f * k.w);
        place(s, c, k, float3(rad * cos(a), 0.5f * k.p.z, rad * sin(a)) * k.size, normalize(float3(-k.q.x * rad / k.p.z * cos(a), 1.0f, -k.q.x * rad / k.p.z * sin(a))));
    } else if (mode == RIM) {
        // RIM: the seam of a zone: flat pieces along a circle, or what stands on it. On a "quad" that doesn't face the camera; the effect is pitched by -90, so that it lies on the
        //   ground: radius (grows with "size", its width doesn't), height, creeping (m/s) | how many pieces make a whole circle (0: something that faces the eye), unevenness (m), rising (m/s), pictures
        float big = max(k.p.y * k.size, 0.01f), a = TAU * k.u + k.p.w * (k.v < 0.5f ? 1.0f : -0.6f) * k.age / big;
        float rr = big + k.q.y * (k.w - 0.5f);
        place(s, c, k, float3(rr * cos(a), rr * sin(a), -(k.p.z * (0.6f + 0.8f * k.x) + k.q.z * k.age)), float3(0, 0, 0));
        if (k.q.x > 0.0f) { s.roll = a; s.spin = 0.0f; }
    } else if (mode == SWORD) {
        // SWORD: one of a ring of swords that fly round somebody, point first: how many, radius, seconds a round (less than 0: the other way) | height, "every", 0 the sword, else
        //   the light its point leaves: how long a piece is (turns), +1, +2 the next pieces behind it, picture. "every" has to bring each to the place of another: so many whole parts of a round
        float a = TAU * (k.u + k.age / k.p.w - sign(k.p.w) * behind(k)), r = k.p.z * (1.0f + 0.05f * sin(3.0f * a));
        float3 out_ = float3(cos(a), 0.0f, sin(a)), way = float3(-sin(a), 0.10f * cos(2.0f * a), cos(a)) * sign(k.p.w);
        place(s, c, k, (out_ * r + float3(0.0f, k.q.x + 0.05f * sin(2.0f * a), 0.0f)) * k.size, normalize(way + 0.10f * out_));
    } else if (mode == SPRAY) {
        // SPRAY: what is thrown off at one place of a line: speed (back to the start; less than 0: on to the end), how far to the sides (share of it), gravity | the place (share
        //   of the line), how fast the air stops it (1/s), how thick the place is (m), 0
        float a = TAU * k.u, slow = 0.35f + 0.9f * k.w, way = -k.p.y * slow, gone = thrown(k.age, k.q.y), side = abs(way) * k.p.z * (0.25f + 0.95f * sqrt(k.v));
        float3 dir = float3(side * cos(a), side * (sin(a) + 0.25f), way), from = float3(cos(a), sin(a), 0.0f) * k.q.z * k.v;
        float3 at = (from + dir * gone - float3(0.0f, 0.5f * k.p.w * k.age * k.age, 0.0f)) * k.thick + float3(0.0f, 0.0f, k.q.x * k.length);
        place(s, c, k, at, (dir * exp(-k.q.y * k.age) - float3(0.0f, k.p.w * k.age, 0.0f)) * k.thick);
    } else if (mode == STAND) {
        // STAND: what hovers there until it is stopped, in a relay, for nothing it is made of may live longer than about a second: height of its middle, its width (share of its
        //   height), "every" | when in the sway this one is born (share of a sway), seconds of a sway (0: it only stands, and is light that adds up), degrees of it, pictures.
        //   A sway needs as many layers as it is "every" long, each "delay"ed by one more; each lives twice "every", so that two always cover each other: the picture of the sword
        //   as it is turned now, and the next one. Both get the width it has at this moment, so nothing steps. All pictures are taken at the middle of a sprite's life
        float turns = k.q.y > 0.0f ? swayed(k, quick(c), k.age) : 0.0f, still = step(k.q.y, 0.0f);
        float odd = step(0.5f, frac(0.5f * floor(k.q.x * k.q.y / k.p.w) + 0.1f));                 // which of the two is in front must not be left to chance: one is a hair higher
        place(s, c, k, float3(0.0f, k.p.y + (1.0f - still) * (0.05f * sin(2.0f * TAU * turns + 0.9f) + 0.006f * (odd - 0.5f)), 0.0f) * k.size, float3(0, 0, 0));
        s.spin = 0.0f;
    } else {
        // VINE and what grows on it. places, thickness at the point (share), 0 | ... , pictures
        float g = k.u, off = breaks(k), age = min(k.age, off), more = max(k.age - off, 0.0f);
        float3 at = vine(k, g, age), next = vine(k, g + 0.004f, age), way = normalize(next - at);
        float3 out_ = normalize(cross(way, float3(0.05f, 1.0f, 0.0f)));
        out_ = cos(TAU * k.x) * out_ + sin(TAU * k.x) * cross(out_, way);
        if (mode == THORN || mode == LEAF) at += out_ * k.p.y * k.thick;
        at += (0.5f * float3(k.w - 0.5f, 0.6f, 0.6f * (k.x - 0.5f)) * 2.6f * more - float3(0, 0.5f * G * more * more, 0)) * k.thick;
        if (mode == VINE) way = normalize(way + 3.0f * more * float3(k.v - 0.5f, k.w - 0.9f, k.x - 0.5f));
        place(s, c, k, at, mode == THORN ? normalize(out_ + 0.7f * way) : way);
    }
}

// Turns a stretched sprite the way the eye sees its line, and returns how much of the line's length the eye gets: shaders/kit.hlsl explains it.
float seen(KilnSprite s, KilnContext c, float2 tilt, inout float roll)
{
    float3 way = s.velocity / max(length(s.velocity), 0.0001f);
    float cr = cos(roll), sr = sin(roll), b = way.y * tilt.x, level = 1.0f - way.y * way.y;
    float a = tilt.y * tilt.y * sr * sr + cr * cr;
    float part = (cr * b + sqrt(max(cr * cr * b * b - a * (b * b - level * tilt.y * tilt.y), 0.0f))) / a;
    if (level < 0.02f || part < 0.0001f) return saturate(part);
    float2 look = float2(-sr, cr) * part;
    float on = (look.y - b) / tilt.y;
    float2 right = float2(look.x * way.x + on * way.z, look.x * way.z - on * way.x) / level;
    float3 at = s.position - c.origin;
    float f = dot(at.xz, float2(-right.y, right.x)), far = max(6.0f + 1.2f * length(at) + f * tilt.x - at.y * tilt.y, 1.0f);
    look -= float2(dot(at.xz, right), f * tilt.y + at.y * tilt.x) / far * (on * tilt.x - way.y * tilt.y);
    roll = atan2(-look.x, look.y);
    return min(length(look), 1.0f);
}

void draw(inout KilnLook l, KilnSprite s, KilnContext c)
{
    Part k = read(s, c);
    float mode = k.mode, age = k.age;
    if (k.dust || k.pale || k.own) {
        float3 tint = max(c.play.tint, 0.02f);
        l.color *= k.own ? 1.0f / tint : lerp(1.0f, tint, k.dust ? 0.2f : 0.5f) / tint;
    }
    if (mode == LINE) {
        l.scale.x *= k.thick / max(k.size, 0.0001f);
        l.scale.z = k.length * (k.p.w > 0.0f ? saturate(age / k.p.w) : 1.0f);
        l.roll = TAU * k.p.y;
        if (k.q.x > 0.0f) l.alpha *= saturate(min(age, k.life - age) / max(k.life - k.q.x * quick(c), 0.01f));
    } else if (mode == RUN) {
        l.scale.x *= k.thick / max(k.size, 0.0001f) * (0.6f + 0.8f * k.v);
        l.scale.z = s.velocity.x;
        l.roll = TAU * k.x;
        l.alpha *= sin(3.14159f * k.t) * saturate(s.velocity.x / max(0.4f * k.p.z, 0.01f));
        l.color *= 0.6f + 0.8f * k.w;
    } else if (mode == GLINT) {
        l.scale *= k.thick / max(k.size, 0.0001f) * (0.45f + 1.1f * k.x * k.x);
        if (k.q.z == 0.0f) l.alpha *= 0.25f + 0.75f * pow(0.5f + 0.5f * sin(age * (7.0f + 9.0f * k.v) + 40.0f * k.w), 3.0f);
    } else if (mode == HAIL) {
        float fall = k.p.z / k.p.w, since = age - fall;
        float grow = 0.55f + 0.9f * k.x * k.x;
        l.scale.x *= grow;
        if (since < 0.0f) {
            l.scale.y = l.scale.x + (l.scale.y - l.scale.x / grow) * seen(s, c, DOWN, l.roll);
            l.alpha *= saturate(age * 12.0f) * 0.75f;
        } else {
            l.scale.y = l.scale.x;
            l.roll = TAU * k.v + (k.w - 0.5f) * 30.0f * thrown(since, 3.0f);
            float hit = exp(-since * 28.0f);
            l.color *= 1.0f + 1.6f * hit;
            l.scale *= 1.0f + 0.5f * hit;
            float gone = saturate((since - k.q.z * (0.5f + 0.8f * k.v)) / 0.45f);        // it melts where it lies
            l.scale *= 1.0f - 0.75f * gone;
            l.alpha *= 1.0f - gone;
        }
    } else if (mode == PLUME) {
        l.scale *= 0.7f + 0.6f * k.x;
        l.color *= 0.75f + 0.45f * k.v;
        l.roll += (k.u - 0.5f) * age * 0.7f;
    } else if (mode == WEB) {
        float since = age - k.p.y, open = soft(since / 0.10f), end = saturate((age - k.life + k.q.x) / 0.45f);
        l.scale *= (0.90f + 0.10f * open) * (1.0f - 0.05f * end);
        l.roll = TAU * k.p.w;
        l.alpha *= open * (1.0f - end) * (1.0f - end);
        l.color *= 1.0f + 2.0f * exp(-max(since, 0.0f) * 9.0f);
    } else if (mode == GUY) {
        float part = seen(s, c, DOWN, l.roll);
        l.scale.y = l.scale.x + (l.scale.y - l.scale.x) * part;
        l.alpha *= saturate((age - k.q.x) * 20.0f) * (1.0f - soft((age - k.life + 0.45f) / 0.4f)) * (0.6f + 0.4f * k.x);
    } else if (mode == CHAIN) {
        float r = loop_(k, age), part = seen(s, c, LEVEL, l.roll), arc = TAU * min(r, 2.8f * k.p.z) / k.p.y * 1.42f * k.size;
        l.scale.y = arc * lerp(0.62f, 1.0f, part);
        l.scale.x = 0.5f * arc;
        float first = k.p.w > 0.0f ? 1.0f : 0.0f, hot = first * exp(-5.0f * max(age - k.p.w, 0.0f)) * step(k.p.w, age), run_ = frac(k.u - age / max(k.q.z, 0.1f));
        l.color *= (0.9f + 0.2f * k.v) * (1.0f + 3.0f * hot) * (1.0f + 1.4f * exp(-run_ * run_ * 160.0f));
        // the first one shuts and hands over to those that stand
        l.alpha = first > 0.5f ? saturate(age * 22.0f) * (1.0f - pow(1.0f - 0.97f, saturate((k.life - age) / max(k.life - k.q.y * quick(c), 0.01f)))) : even(k, k.q.y * quick(c), 0.97f);
    } else if (mode == HAND) {
        float since, n = ticks(age, since);
        l.roll = s.roll;
        l.scale = float3(0.5f, 1.0f, 1.0f) * k.p.y * k.size;
        float all_ = saturate(age * 9.0f) * soft((k.life - age) / 0.5f);
        l.alpha *= all_ * (k.q.y > 0.5f ? exp(-since * 8.0f) * saturate(since * 40.0f) : 1.0f);
        l.color *= 1.0f + 1.6f * exp(-since * 14.0f) * (1.0f - saturate(k.q.y));
    } else if (mode == FEATHER) {
        l.scale *= 0.75f + 0.5f * k.x;
        l.roll = 0.5f * sin(TAU * k.age / k.q.y) + (k.v - 0.5f);
        l.alpha *= saturate(age * 3.0f) * soft((k.life - age) / 0.7f);
    } else if (mode == BERRY) {
        float i = floor(k.u * k.p.y), t = (age - 0.06f - i * k.q.x) / 0.22f, drop = max(age - k.p.w - 0.05f * k.v, 0.0f);
        l.scale *= (0.8f + 0.4f * k.x) * soft(t) * (1.0f + 0.18f * sin(3.14159f * saturate(t * 0.8f)));
        l.roll = 0.7f * (k.v - 0.5f) + drop * 3.0f * (k.w - 0.5f);
        l.alpha *= saturate(t * 6.0f) * (1.0f - soft((k.age - k.life + 0.16f) / 0.15f));
    } else if (mode == PLATE) {
        float h = k.v, come = soft((age - 0.62f * k.q.y * h) / (0.38f * k.q.y)), since = age - k.q.y * (0.62f * h + 0.38f);
        l.scale *= 0.7f + 0.7f * k.x;
        float part = seen(s, c, LEVEL, l.roll);                   // its way is where it faces: at the body's sides one looks along it
        l.scale.y *= lerp(1.0f, 0.16f, part * part);
        l.scale.x *= 1.0f + 0.25f * part;
        l.roll += 0.9f * (1.0f - come) * (k.w - 0.5f);
        float off = (h - (age - k.q.y) / 0.22f) * 5.0f, seam = exp(-off * off) * step(k.q.y * 0.9f, age);       // a line of light climbs along the seams
        l.color *= 0.55f + 1.6f * exp(-max(since, 0.0f) * 10.0f) * step(0.0f, since) + 2.6f * seam;
        l.alpha *= come * come * (1.0f - soft((age - k.q.y - k.q.z * (0.35f + 1.5f * k.w)) / 0.22f));
    } else if (mode == GUARD) {
        if (k.q.y > 0.0f) {
            float f = frac(k.v + age / 2.4f);
            l.alpha *= saturate(min(age, k.life - age) / max(k.life - k.q.z * quick(c), 0.01f)) * saturate(f * 7.0f) * (1.0f - f) * (1.0f - f);
            l.scale *= (0.55f + 0.9f * f) * (0.7f + 0.6f * k.x);
        } else {
            l.alpha = even(k, k.q.z * quick(c), l.alpha);
            l.scale.x *= 0.5f;
        }
    } else if (mode == SPRAY) {
        l.scale *= k.thick / max(k.size, 0.0001f) * (0.6f + 0.8f * k.x);
    } else if (mode == SWORD) {
        float part = seen(s, c, LEVEL, l.roll), gleam = frac(2.0f * (k.u + age / k.p.w)) - 0.5f;
        // whoever plays it is looked at from behind: a sword that passes there would cover them, so it is only a shadow of itself then
        float back = soft((-sin(TAU * (k.u + age / k.p.w - sign(k.p.w) * behind(k))) - 0.35f) / 0.5f);
        l.alpha = 1.0f - pow(1.0f - l.alpha * (1.0f - 0.8f * back), there(k, k.q.y * quick(c)));
        if (k.q.z > 0.0f) {
            l.scale.y = TAU * k.p.z * frac(k.q.z) * 1.35f * k.size * part;
        } else {
            l.scale.x *= 0.25f;
            l.scale.y *= max(part, 0.16f);
            l.color *= 1.0f + 2.2f * exp(-gleam * gleam * 90.0f);
        }
    } else if (mode == STAND) {
        float w = saturate(min(age, k.life - age) / max(k.life - k.p.w * quick(c), 0.01f));
        l.scale.x *= k.p.z;
        if (k.q.y > 0.0f) {
            float turns = swayed(k, quick(c), age), sway = 0.0174533f * k.q.z, shown = sin(3.14159f * ((pose(k, quick(c)) + 0.5f) / k.q.w - 0.5f));
            l.scale.x *= cos(sway * sin(TAU * turns)) / cos(sway * shown);
            l.roll = 0.030f * cos(TAU * turns);
            l.alpha *= pow(w, 0.48f) * soft(6.0f * w);                                             // two half covers are to be one whole; and the last of them goes softly
        } else {
            l.alpha *= w;
        }
    } else if (mode == VEIL) {
        float w = sin(3.14159f * k.t);
        l.alpha *= w * w * (0.55f + 0.9f * k.x);
        l.scale.x *= 0.65f + 0.7f * k.v;
        l.scale.y = k.p.z * k.size;
    } else if (mode == RIM) {
        float w = sin(3.14159f * k.t), one = l.scale.x / max(k.size, 0.0001f) * c.scale;             // its width doesn't grow with "size"
        l.scale = one * (0.6f + 0.8f * k.v);
        if (k.q.x > 0.0f) l.scale.y = TAU * k.p.y * k.size / k.q.x * (0.6f + 0.9f * k.x);
        l.alpha *= w * w * (0.35f + 0.65f * k.w);
    } else if (mode == STRAND) {
        float n = floor(k.u * k.p.y), g = 1.0f - saturate((age + frac(k.v * 17.0f) / 60.0f) / k.q.x);
        float wide = l.scale.x * k.thick / max(k.size, 0.0001f) * (0.55f + 0.65f * hash1(n + 3.0f)) * (0.55f + 0.9f * hash1(floor(k.v * 7.0f) + n)) * (0.5f + 0.5f * saturate(5.0f * g));
        l.scale = wide;
        if (k.q.z > 0.0f) {                                       // a piece of the thread, flat along the line; else a drop
            l.scale.z = k.q.z * k.length;
            l.roll = TAU * k.x;
        }
        l.alpha *= saturate(g * 9.0f) * saturate((1.0f - g) * 14.0f);
    } else {
        float g = k.u, off = breaks(k), more = max(age - off, 0.0f);
        float there = tip(age) - g, narrow = lerp(1.0f, 0.38f, g);
        l.visible = l.visible && there > 0.0f;
        float old = soft((age - SLACK + 0.12f) / 0.45f);
        l.alpha *= 1.0f - soft(more / 0.42f);
        if (mode == VINE) {
            // short flat pieces that lie along the line, each turned another way about it: a stretched sprite would break into sticks for the one who throws it
            // what has broken loose is a splinter of the stem, else one sees square pieces of its picture
            float torn = soft((age - off + 0.07f) / 0.13f);
            l.scale.x *= k.thick / max(k.size, 0.0001f) * narrow * lerp(1.0f, 0.26f + 0.16f * k.x, torn);
            l.alpha *= 1.0f - soft(more / 0.24f);
            l.scale.z = k.length / k.p.y * (1.5f + 1.3f * exp(-age / 0.05f)) * lerp(1.0f, 0.75f, saturate(more * 4.0f));
            l.roll = TAU * (frac(s.aux * k.p.y) + k.x) + more * 7.0f * (k.w - 0.5f);
            l.color = lerp(l.color, dot(l.color, float3(0.3f, 0.6f, 0.1f)) * float3(1.15f, 0.92f, 0.62f), old);
        } else if (mode == THORN) {
            float part = seen(s, c, LEVEL, l.roll);
            l.scale.x *= k.thick / max(k.size, 0.0001f) * lerp(1.0f, 0.6f, g);
            l.scale.y = l.scale.x * (1.0f + 1.6f * part) * soft(there * 14.0f + 0.2f);
        } else {
            l.scale *= k.thick / max(k.size, 0.0001f) * (0.6f + 0.8f * k.v) * soft((age - 0.05f - 0.25f * k.w) / 0.16f);
            l.roll += more * 6.0f * (k.w - 0.5f);
            l.color = lerp(l.color, dot(l.color, float3(0.3f, 0.6f, 0.1f)) * float3(1.25f, 0.85f, 0.4f), old * 0.8f);
        }
    }
}

#define KILN_SPAWN seed
#define KILN_UPDATE travel
#define KILN_DRAW draw
#include "kiln_hooks_main.hlsl"
