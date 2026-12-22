"""liquid-sheets.py OUT : flipbooks for things made of liquid. kit-gob.png (8 x 8, loops): a body of liquid that wobbles, tears and closes. kit-string.png (4 x 4): a strand that
thins and breaks into beads. Both grey, with the light of the sky, a dark inside and a transparent middle, so a tint colours them.
kit-wave.png (8 x 8, loops): the same body as water, choppier, with foam on its crests and in its own colours."""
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

def gob(i):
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
    return gob(i)

def string(i):
    """A strand along y; time runs down the sheet: thick, thin, beads."""
    M = N; t = i / 15; g = (np.arange(M) + .5) / M * 2 - 1; x, y = np.meshgrid(g, -g); rr = np.random.default_rng(3)
    mid = .10 * np.sin(2.3 * y + .7) + .05 * np.sin(5.1 * y + 2 + t); env = np.clip(1 - np.abs(y) ** 4, 0, 1)
    d = np.full((M, M), 9.); w = (.115 * (1 - t) ** 1.2 + .004) * env * (1 + .35 * np.sin(6 * y + 1) + .2 * np.sin(11 * y + 4)) - (.02 * t); d = np.minimum(d, np.abs(x - mid) - w)
    H = np.sqrt(np.clip(w, 0, 1) ** 2 - np.minimum(np.abs(x - mid), np.clip(w, 0, 1)) ** 2); 
    for k in range(9):
        c = -.86 + 1.72 * (k + rr.uniform(-.3, .3)) / 8; s = rr.uniform(.05, .125) * np.clip(.25 + 1.3 * t, 0, 1) * (1 - .35 * t); off = rr.uniform(-.10, .10) * t
        cx = .10 * np.sin(2.3 * c + .7) + .05 * np.sin(5.1 * c + 2 + t) + off; q = np.hypot(x - cx, (y - c) * .72); d = np.minimum(d, q - s); H = np.maximum(H, np.sqrt(np.clip(s * s - q * q, 0, 1)))
    k = np.exp(-.5 * (np.arange(-5, 6) / 1.6) ** 2); k /= k.sum()
    for ax in (0, 1): H = np.apply_along_axis(np.convolve, ax, H, k, 'same')
    gy, gx = np.gradient(H, 2 / M); n = np.stack([-gx, gy, np.full_like(gx, .75)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
    lum, a = shade(n, np.clip(H * 5, 0, 1), np.clip(.5 - d / .012, 0, 1)); return i, lum, a

def water(lum):
    "deep blue in the dark parts, blue-green in the middle, white where the sky and the foam are: water keeps its own colours"
    x = [0, .22, .45, .75, 1]; return np.stack([np.interp(lum, x, [a / 255 for a in c]) for c in ((14, 40, 92, 190, 255), (36, 78, 138, 222, 255), (52, 102, 166, 236, 255))], -1)

def sheet(f, n, name, small=1):
    im = np.zeros((n * N, n * N, 4), np.uint8)
    with ProcessPoolExecutor(6) as ex:
        for i, lum, a in ex.map(f, range(n * n)):
            c = water(lum) if f is wave else np.stack([lum] * 3, -1); im[(i // n) * N:(i // n + 1) * N, (i % n) * N:(i % n + 1) * N] = np.round(np.concatenate([c, a[..., None]], -1) * 255).astype(np.uint8)
    pic = Image.fromarray(im)
    if small > 1: pic = pic.resize((n * N // small,) * 2, Image.BOX)
    pic.save(OUT / name)
if __name__ == '__main__':
    if sys.argv[2:] == ['wave']: sheet(wave, 8, 'kit-wave.png'); sys.exit()
    if len(sys.argv) > 3:
        t = [wave(int(k)) for k in sys.argv[2].split(',')]; im = np.concatenate([water(l) * a[..., None] + .45 * (1 - a[..., None]) for _, l, a in t], 1); Image.fromarray((im * 255).astype(np.uint8)).save(OUT / 'water-trial.png')
    elif len(sys.argv) > 2:
        t = [gob(int(k)) for k in sys.argv[2].split(',')] + [string(k) for k in (0, 5, 10, 15)]
        im = np.concatenate([np.stack([l * a + .25 * (1 - a)] * 3, -1) for _, l, a in t], 1); Image.fromarray((im * 255).astype(np.uint8)).save(OUT / 'liquid-trial.png')
    else: sheet(string, 4, 'kit-string.png'); sheet(gob, 8, 'kit-gob.png', 2); sheet(wave, 8, 'kit-wave.png')
