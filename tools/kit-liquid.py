"""kit-liquid.py OUT [name...] : the pictures of the pieces in blocks/kit-fire.json for what is liquid, wet or glowing, in their own colours unless it says grey.
kit-wave.png   8 x 8, loops: a body of water that wobbles, choppy, with foam on its crests
kit-gob.png    8 x 8, loops: a heavy drop of venom, round head down, drawn out upwards; the way of its flight is -y
kit-string.png 4 x 4: a thin thread of venom along y that thins, beads and tears
kit-crown.png  8 x 8: a crown of water opens, its sheets tear, drops fall in arcs (1.15 s; its foot is 0.36 of the picture under the middle), grey
kit-wet.png    damp ground with the sky in its puddles, seen from above
kit-seam.png   four plates of metal, sixteen pictures each (2 s at 8 a second): heat creeps along their edges"""
import sys, numpy as np
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path
from PIL import Image
OUT, N, TAU = Path(sys.argv[1]), 256, 2 * np.pi
r = np.random.default_rng(7)
SAT = [(r.uniform(.30, .52), r.uniform(0, TAU), r.uniform(-1, 1), r.integers(1, 3) * r.choice([-1, 1]), r.uniform(.10, .20), r.uniform(0, TAU)) for _ in range(9)]
WAV = [(r.normal(size=3) * f, r.integers(-2, 3), r.uniform(0, TAU), a) for f, a in [(4, .034), (4.5, .034), (6, .028), (7, .024), (10, .016), (12, .014), (16, .009), (19, .008), (24, .005)]]

CHOP = [(r.normal(size=3) * f, r.integers(-3, 4), r.uniform(0, TAU), a) for f, a in [(5, .05), (7, .042), (9, .034), (11, .028), (14, .022), (17, .018), (22, .013), (28, .010), (34, .007)]]
WATER = False

def crest(p, ph): return sum(a * np.sin(p @ k + TAU * n * ph + o) for k, n, o, a in CHOP) / .11

def dist(p, ph):
    q = p + 0
    for k, n, o, a in WAV + ([(k, n, o, .42 * a) for k, n, o, a in CHOP] if WATER else []): q = q + a * np.sin(p @ k + TAU * n * ph + o)[..., None] * np.array([.6, .7, .4])
    d = np.linalg.norm(q * np.array([1, 1.04 + .10 * np.sin(TAU * ph), 1]), axis=-1) - (.42 + .02 * np.sin(2 * TAU * ph))
    for rad, a, y, n, s, o in SAT:
        reach = rad * (.80 + .45 * np.sin(TAU * ph * abs(n) + o)) * (.66 if WATER else 1); t = a + .8 * np.sin(TAU * ph + o)
        c = np.array([np.cos(t) * reach, y * .42 + .10 * np.sin(TAU * ph + o), np.sin(t) * reach * .8])
        e = np.linalg.norm(q - c, axis=-1) - s * (.85 + .25 * np.sin(TAU * ph + 2 * o))
        h = np.clip(.5 + .5 * (e - d) / .11, 0, 1); d = e * (1 - h) + d * h - .11 * h * (1 - h)
    return d

def shade(n, thick, edge, foam=None):
    """n: normals towards the eye (z). What a clear thick liquid shows: the sky above, dark ground below, the sun twice, light gathered on the far side."""
    up, face = n[..., 1], np.clip(n[..., 2], 0, 1); fres = (1 - face) ** 3
    refl = 2 * face[..., None] * n - np.array([0, 0, 1]); sky = np.clip(.5 + .6 * refl[..., 1], 0, 1) ** 2
    def sun(v, w, g): v = np.array(v, float); v /= np.linalg.norm(v); return w * np.clip(refl @ v, 0, 1) ** g
    glow = np.clip(-(n @ np.array([-.45, .75, .10])), 0, 1) ** 2                                   # light that came through and gathers below
    lum = .20 + .16 * up + .55 * fres * (.35 + sky) + .34 * sky * (.35 + .65 * fres) + .34 * glow + sun([-.5, .8, .45], 1.3, 70) + sun([-.35, .9, .2], .45, 14) + sun([.6, .5, .5], .35, 120)
    alpha = np.clip(.60 + .5 * fres + .25 * glow + (lum > .8) * .3 + .22 * np.clip(thick, 0, 1), 0, 1) * edge
    if foam is not None: lum = lum * .95 + .45 * foam; alpha = np.clip(alpha * (.86 + .3 * fres) + .4 * foam * edge, 0, 1)
    return np.clip(lum, .04, 1), alpha

def body(i):
    ph = i / 64; g = (np.arange(N) + .5) / N * 2 - 1; x, y = np.meshgrid(g, -g); p = np.stack([x, y, np.full_like(x, 1.0)], -1) * np.array([.84, .84, 1])
    z = np.full((N, N), .95); live = np.ones((N, N), bool); near = np.full((N, N), 9.)
    for _ in range(34):
        q = p[live].copy(); q[:, 2] = z[live]; d = dist(q, ph); near[live] = np.minimum(near[live], d); z[live] -= np.maximum(d * .72, .002)
        live &= (z > -.95) & (near > .004)
        if not live.any(): break
    hit = near <= .0045; edge = np.clip(1 - (near - .0045) / .012, 0, 1); q = p.copy(); q[..., 2] = z; m = edge > 0
    n = np.zeros((N, N, 3)); n[..., 2] = 1; Q = q[m]
    e = .006; G = np.stack([dist(Q + np.eye(3)[k] * e, ph) - dist(Q - np.eye(3)[k] * e, ph) for k in range(3)], -1); G /= np.linalg.norm(G, axis=-1, keepdims=True) + 1e-9; n[m] = G
    foam = None
    if WATER:
        foam = np.zeros((N, N)); c = crest(Q, ph); foam[m] = np.clip((c - .95) * 1.6, 0, 1) ** 1.5 * (.55 + .45 * np.clip(.5 + .5 * np.sin(Q @ np.array([41., 37., 29.]) + 9 * c), 0, 1))
    lum, a = shade(n, np.clip(z * 1.6, 0, 1), edge * m, foam)
    return i, lum, a

def wave(i):
    global WATER; WATER = True
    return body(i)


def ramp(x, stops): return np.stack([np.interp(x, [q[0] for q in stops], [q[1][k] / 255 for q in stops]) for k in range(3)], -1)
def venom(lum): return ramp(lum, [(0, (14, 24, 4)), (.22, (44, 68, 8)), (.45, (98, 134, 20)), (.75, (190, 214, 92)), (1, (250, 255, 226))])

def march(sdf, reach):
    """Straight through the picture: how near each ray came, where it struck, the normal there."""
    g = (np.arange(N) + .5) / N * 2 - 1; x, y = np.meshgrid(g, -g); p = np.stack([x, y, np.full_like(x, reach)], -1)
    z = np.full((N, N), reach); live = np.ones((N, N), bool); near = np.full((N, N), 9.)
    for _ in range(40):
        q = p[live].copy(); q[:, 2] = z[live]; d = sdf(q); near[live] = np.minimum(near[live], d); z[live] -= np.maximum(d * .7, .002)
        live &= (z > -reach) & (near > .004)
        if not live.any(): break
    edge = np.clip(1 - (near - .0045) / .012, 0, 1); q = p.copy(); q[..., 2] = z; m = edge > 0; Q = q[m]; e = .006
    G = np.stack([sdf(Q + np.eye(3)[k] * e) - sdf(Q - np.eye(3)[k] * e) for k in range(3)], -1); G /= np.linalg.norm(G, axis=-1, keepdims=True) + 1e-9
    n = np.zeros((N, N, 3)); n[..., 2] = 1; n[m] = G
    return q, z, n, edge * m

def gob(i):
    ph = i / 64
    def sdf(q):
        y = q[..., 1]; up = np.clip((y + .52) / 1.42, 0, 1); sway = .05 * np.sin(3.2 * y - TAU * ph + 1) * up + .02 * np.sin(6 * y - 2 * TAU * ph) * up
        R = np.where(y < -.52, .30 * np.sqrt(np.clip(1 - ((y + .52) / .35) ** 2, 0, 1)), .30 * (1 - up ** 1.7) ** 2.6 + .018 * up) * (1 + .07 * np.sin(5.5 * y - TAU * ph) + .035 * np.sin(9 * y - 2 * TAU * ph + 2))
        flat = 1 + .10 * np.sin(TAU * ph); side = np.hypot((q[..., 0] - sway) * flat, q[..., 2] / flat)
        return np.maximum(side - R, -(y + .52 + .35)) * .72
    q, z, n, edge = march(sdf, .9)
    lum, a = shade(n, np.clip(z * 2.2, 0, 1), edge); return i, venom(np.clip(lum * .92, 0, 1)), np.clip(a * 1.15, 0, 1) * (edge > 0) * np.clip((1 - q[..., 1]) * 5, 0, 1)

def string(i):
    t = i / 15; g = (np.arange(N) + .5) / N * 2 - 1; x, y = np.meshgrid(g, -g); rr = np.random.default_rng(5)
    mid = (.07 * np.sin(3.1 * y + .4) + .03 * np.sin(7.3 * y + 2)) * (1 - y * y) * (.4 + t)
    neck = .5 + .5 * np.sin(8.2 * y + 1.1) * np.sin(13.7 * y + .3); w = .042 * (1 - .4 * t) * (1 + 1.5 * t * (neck - .55)) - .075 * np.clip(t - .30, 0, 1) * (1.15 - neck)
    d = np.abs(x - mid) - w; H = np.sqrt(np.clip(w, 0, 1) ** 2 - np.minimum(np.abs(x - mid), np.clip(w, 0, 1)) ** 2)
    for _ in range(8):
        c, s_ = rr.uniform(-.95, .95), rr.uniform(.03, .085) * np.clip(1.8 * t - .45, 0, 1) * (1 - .3 * t); cx = (.07 * np.sin(3.1 * c + .4) + .03 * np.sin(7.3 * c + 2)) * (1 - c * c) * (.4 + t)
        q = np.hypot(x - cx, (y - c) * .8); d = np.minimum(d, q - s_); H = np.maximum(H, np.sqrt(np.clip(s_ * s_ - q * q, 0, 1)))
    k = np.exp(-.5 * (np.arange(-4, 5) / 1.4) ** 2); k /= k.sum()
    for ax in (0, 1): H = np.apply_along_axis(np.convolve, ax, H, k, 'same')
    gy, gx = np.gradient(H, 2 / N); n = np.stack([-gx, gy, np.full_like(gx, .75)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
    lum, a = shade(n, np.clip(H * 5, 0, 1), np.clip(.5 - d / .014, 0, 1)); return i, venom(lum), a

# ---- the crown: a sheet of water thrown up from a ring, each bit of it on its own arc. Its points are summed up, so what lies behind shows through
def waves(th, s, ks, rows, seed):
    q = np.random.default_rng(seed); o = 0
    for _ in range(26): o = o + q.normal() * np.sin(q.integers(*ks) * th + q.uniform(*rows) * s + q.uniform(0, TAU))
    return o
def crown(i):
    T, NT, NS, SS = 1.15, 2800, 230, 512; t = i / 63 * T; th = (np.arange(NT) + .5) / NT * TAU; s = (np.arange(NS) + .5) / NS; G, V, U, R0 = 14.5, 8.0, 2.5, .30; HALF, FOOT, e = 2.3, .72, np.radians(13)
    TH, S = np.meshgrid(th, s, indexing='ij'); L = waves(th, 0, (4, 19), (0, 1), 1); L = (np.tanh(2.2 * L / np.abs(L).max()) / np.tanh(2.2))[:, None]; tips = np.flatnonzero((L[:, 0] > np.roll(L[:, 0], 1)) & (L[:, 0] >= np.roll(L[:, 0], -1)) & (L[:, 0] > -.2)); L2 = waves(th, 0, (2, 9), (0, 1), 2); L2 = (L2 / np.abs(L2).max())[:, None]
    def arc(a_, s_, l1, l2): v = V * (1 - .74 * s_) * (1 + .24 * l1 * (1 - s_) ** 1.5 + .10 * l2); u = U * (1 - .84 * s_ ** .7) * (1 + .13 * l1 + .16 * l2); return R0 + u * a_ * (1 - .12 * a_), v * a_ - G * a_ * a_ / 2
    A = t - .20 * S; r_, y = arc(np.maximum(A, 0), S, L, L2); live = (A > 0) & (y > -.03)
    n2 = waves(TH, S, (6, 46), (2, 15), 3); rank = np.interp(n2, np.quantile(n2[::9, ::3], np.linspace(0, 1, 101)), np.linspace(0, 1, 101)); thr = np.clip((t - .24) / .62, 0, 1) ** .9 * (.86 + .2 * (1 - S)) * 1.03
    live &= rank > thr; rim = np.exp(-((rank - thr) / .055) ** 2) * (thr > .01) + 1.1 * np.exp(-(S / .035) ** 2)
    P = np.stack([r_ * np.cos(TH), y, r_ * np.sin(TH)], -1); a_, b_ = np.gradient(P, TAU / NT, axis=0), np.gradient(P, 1 / NS, axis=1)
    rip = waves(TH, S, (9, 60), (6, 34), 4) * .035; n = np.cross(a_, b_); n /= np.linalg.norm(n, axis=-1, keepdims=True) + 1e-9; n += rip[..., None] * np.stack([-np.sin(TH), np.ones_like(TH) * .6, np.cos(TH)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True) + 1e-9
    eye = np.array([0, np.sin(e), np.cos(e)]); f = n @ eye; n = n * np.sign(f)[..., None]; f = np.abs(f); fres = (1 - f) ** 2.5; X, Y = P[..., 0], P[..., 1] * np.cos(e) - P[..., 2] * np.sin(e)
    refl = 2 * f[..., None] * n - eye; sun = np.array([-.5, .8, .35]); sun /= np.linalg.norm(sun); spec = np.clip(refl @ sun, 0, 1) ** 28; lum = .26 + .26 * np.clip(refl[..., 1], 0, 1) + .40 * fres + .26 * np.clip(rim, 0, 1) + 1.2 * spec
    kap = (.34 + .80 * fres + 1.5 * np.clip(rim, 0, 1.2) + 1.2 * spec) * np.clip((S - 0) * 60 + .3, 0, 1); area = np.abs(np.linalg.norm(np.cross(a_, b_), axis=-1)) * f * (TAU / NT) * (1 / NS); px = (2 * HALF / SS) ** 2
    pts = [(X[live], Y[live], (kap / np.maximum(f, .22) * area / px)[live], lum[live])]
    q = np.random.default_rng(11); M = 330; dt, ds = q.uniform(0, TAU, M), q.uniform(0, .6, M) ** 1.3; l1, l2 = np.interp(dt, th, L[:, 0]), np.interp(dt, th, L2[:, 0]); born = q.uniform(.22, .85, M); a0 = t - .20 * ds
    rd, yd = arc(np.maximum(a0, 0), ds, l1, l2); rd = rd * q.uniform(.92, 1.16, M); yd = yd * q.uniform(.88, 1.12, M); size = .010 + .040 * q.random(M) ** 3; ok = (t > born) & (yd > 0)
    da, dr = np.arange(150) * 2.39996, np.sqrt((np.arange(150) + .5) / 150); disc = np.stack([np.cos(da) * dr, np.sin(da) * dr], -1); vy = V * (1 - .74 * ds) - G * np.maximum(a0, 0); long_ = 1 + np.abs(vy) * .22
    dx = (rd * np.cos(dt))[ok, None] + disc[None, :, 0] * size[ok, None]; dy = (yd * np.cos(e) - rd * np.sin(dt) * np.sin(e))[ok, None] + disc[None, :, 1] * (size * long_)[ok, None]
    pts.append((dx.ravel(), dy.ravel(), np.repeat(np.pi * size[ok] ** 2 * long_[ok] / px / 150 * 1.5, 150), np.tile(np.clip(.36 + .9 * np.exp(-((disc[:, 0] + .3) ** 2 + (disc[:, 1] - .4) ** 2) / .10) + .35 * dr ** 4, 0, 1.2), ok.sum())))
    # every jet of the crown ends in a round drop that lets go of it
    k_ = tips.size; rb = .052 + .045 * q.random(k_); vb = 1 + .10 * np.clip((t - .30) / .5, 0, 1); rt, yt = arc(np.full(k_, t), np.zeros(k_), L[tips, 0], L2[tips, 0]); grow = np.clip(t / .16, 0, 1) * (1 - np.clip((t - .75) / .4, 0, .6)); up = (yt > 0) & (t > .03)
    bx = (rt * vb * np.cos(th[tips]))[up, None] + disc[None, :, 0] * (rb * grow)[up, None]; by = (yt * np.cos(e) - rt * vb * np.sin(th[tips]) * np.sin(e))[up, None] + disc[None, :, 1] * (rb * grow * 1.15)[up, None]
    pts.append((bx.ravel(), by.ravel(), np.repeat(np.pi * (rb * grow)[up] ** 2 / px / 150 * 1.3, 150), np.tile(np.clip(.34 + 1.0 * np.exp(-((disc[:, 0] + .3) ** 2 + (disc[:, 1] - .4) ** 2) / .08) + .45 * dr ** 4, 0, 1.3), up.sum())))
    D, C = np.zeros(SS * SS), np.zeros(SS * SS)
    for x_, y_, w, l in pts:
        ix, iy = ((x_ / HALF + 1) / 2 * SS).astype(int), ((1 - (y_ / HALF - FOOT + 1) / 2) * SS).astype(int); m = (ix >= 0) & (ix < SS) & (iy >= 0) & (iy < SS); j = iy[m] * SS + ix[m]
        D += np.bincount(j, w[m], SS * SS); C += np.bincount(j, w[m] * l[m], SS * SS)
    D, C = D.reshape(SS, SS), C.reshape(SS, SS); k = np.exp(-.5 * (np.arange(-3, 4) / .95) ** 2); k /= k.sum()
    for ax in (0, 1): D, C = np.apply_along_axis(np.convolve, ax, D, k, 'same'), np.apply_along_axis(np.convolve, ax, C, k, 'same')
    al = 1 - np.exp(-D); col = np.clip(C / np.maximum(D, 1e-5), 0, 1.1); al2 = al.reshape(N, 2, N, 2).mean((1, 3)); col = (col * al).reshape(N, 2, N, 2).mean((1, 3)) / np.maximum(al2, 1e-4)
    g = (np.arange(N) + .5) / N * 2 - 1; al2 = al2 * np.clip((1 - np.maximum(np.abs(g)[None], np.abs(g)[:, None])) * 14, 0, 1) * np.clip((T - t) * 7, 0, 1)
    return i, np.repeat(np.clip(col, 0, 1)[..., None], 3, -1), np.clip(al2, 0, 1)

def cloud(M, seed, f0, f1, k=40):
    q = np.random.default_rng(seed); g = np.arange(M) / M * TAU; x, y = np.meshgrid(g, g); o = 0
    for _ in range(k): a, f = q.uniform(0, TAU), np.exp(q.uniform(np.log(f0), np.log(f1))); o = o + f ** -.8 * np.sin(f * (np.cos(a) * x + np.sin(a) * y) + q.uniform(0, TAU))
    return o / o.std()
def wet():
    M = 512; g = (np.arange(M) + .5) / M * 2 - 1; x, y = np.meshgrid(g, g); r_, ph = np.hypot(x, y), np.arctan2(y, x); q = np.random.default_rng(9)
    R = .74 + sum(q.normal() * .045 * np.sin(k * ph + q.uniform(0, TAU)) for k in (2, 3, 4, 5, 7, 9, 12, 16)); damp = np.clip((R - r_ + .035 * cloud(M, 1, 5, 40)) / .16, 0, 1); damp = damp * damp * (3 - 2 * damp)
    h = cloud(M, 2, 1.5, 11) * .5 + (R - .30 - r_) * 2.4; pool = np.clip(h / .30, 0, 1); pool = pool * pool * (3 - 2 * pool); bank = np.exp(-((h - .06) / .07) ** 2) * damp; light = np.clip(.5 + .28 * cloud(M, 3, 1, 5) - .35 * y, 0, 1)
    sky = ramp(light, [(0, (92, 112, 128)), (.5, (150, 172, 188)), (1, (214, 226, 234))]); soil = np.array([50, 43, 36]) / 255; c = soil * (1 - pool[..., None]) + sky * pool[..., None]; c = c + bank[..., None] * .16
    return np.clip(c, 0, 1), np.clip(damp * .46 + pool * .30 * damp + .18 * bank, 0, .82)

def seam(i):
    j, t = i // 16, (i % 16) / 16; q = np.random.default_rng(40 + j); g = (np.arange(N) + .5) / N * 2 - 1; x, y = np.meshgrid(g, -g); k = [5, 6, 5, 4][j]; an = np.sort((np.arange(k) + q.uniform(-.24, .24, k)) / k * TAU + q.uniform(0, 1)); far = q.uniform(.48, .66, k); sq = [1.25, .8, 1.0, 1.35][j]
    e = np.stack([x * np.cos(a) * sq + y * np.sin(a) / sq - f for a, f in zip(an, far)]); d = .055 * np.log(np.exp(np.clip(e / .055, -40, 40)).sum(0)); d = d + .012 * np.sin(11 * x + 7 * y + j) + .008 * np.sin(23 * y - 9 * x); ph = np.arctan2(y, x)
    heat = 0; c1 = q.uniform(0, TAU)
    for c0, sp, w, a in ((c1, 1.5, .75, 1.0), (c1 + 2.4, -1.0, .45, .9)):
        dd = np.angle(np.exp(1j * (ph - c0 - sp * t))); heat = heat + a * np.exp(-(dd / w) ** 2)
    heat = np.clip(heat * (.78 + .30 * np.sin(5 * ph + 9 * t * TAU / 9 + j) + .16 * np.sin(13 * ph - TAU * t)), 0, 1.15); line = np.exp(-(d / .045) ** 2); soak = np.where(d < 0, np.exp(d / .24), np.exp(-d / .05)); glow = np.clip(heat * (1.0 * line + .52 * soak), 0, 1); glow = np.maximum(glow, .10 * line + .05 * soak * (d < 0))
    soft = np.exp(-(np.angle(np.exp(1j * (ph - c1 - 1.5 * t))) / 1.1) ** 2) * np.clip(np.hypot(x, y) / .3, 0, 1)
    c = ramp(glow, [(0, (20, 17, 16)), (.12, (64, 14, 7)), (.32, (188, 40, 6)), (.55, (255, 112, 16)), (.8, (255, 196, 88)), (1, (255, 246, 212))]); inside = np.clip(-d / .03, 0, 1) * np.clip(1 + d / .75, .35, 1)
    return i, c, np.clip(np.maximum(.5 * inside * np.clip(.25 + soft, 0, 1), glow * 2), 0, 1) * np.clip((1 - np.hypot(x, y)) * 6, 0, 1)

def water(lum): return ramp(lum, [(0, (14, 36, 52)), (.22, (40, 78, 102)), (.45, (92, 138, 166)), (.75, (190, 222, 236)), (1, (255, 255, 255))])

def sheet(f, n, name, small=1):
    im = np.zeros((n * N, n * N, 4), np.uint8)
    with ProcessPoolExecutor(6) as ex:
        for i, c, a in ex.map(f, range(n * n)):
            if c.ndim == 2: c = water(c)
            im[(i // n) * N:(i // n + 1) * N, (i % n) * N:(i % n + 1) * N] = np.round(np.concatenate([c, a[..., None]], -1) * 255).astype(np.uint8)
    pic = Image.fromarray(im)
    if small > 1: pic = pic.resize((n * N // small,) * 2, Image.BOX)
    pic.save(OUT / name)
def ground(): c, a = wet(); Image.fromarray(np.round(np.concatenate([c, a[..., None]], -1) * 255).astype(np.uint8)).save(OUT / 'kit-wet.png')

ALL = dict(wave=lambda: sheet(wave, 8, 'kit-wave.png'), gob=lambda: sheet(gob, 8, 'kit-gob.png', 2), string=lambda: sheet(string, 4, 'kit-string.png'), crown=lambda: sheet(crown, 8, 'kit-crown.png'), seam=lambda: sheet(seam, 8, 'kit-seam.png', 2), wet=ground)
if __name__ == '__main__':
    for n in sys.argv[2:] or ALL: ALL[n]()
