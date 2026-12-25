# Draws the effect sprites (Fx.png, 4 x 4 tiles) and the tyre mark strip (Skid.png). usage: python3 fx.py outDir
import sys, numpy as np
from PIL import Image, ImageFilter
out = sys.argv[1]; N = 256; rng = np.random.default_rng(5)
yy, xx = np.mgrid[0:N, 0:N].astype(np.float64); u = (xx + 0.5) / N * 2 - 1; v = 1 - (yy + 0.5) / N * 2; r = np.hypot(u, v)
smooth = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))
def noise(n, seed):
    g = np.random.default_rng(seed).random((n + 3, n + 3)); X = xx / N * n; Y = yy / N * n; i = X.astype(int); j = Y.astype(int); f = X - i; h = Y - j; f = f * f * (3 - 2 * f); h = h * h * (3 - 2 * h)
    return (g[j, i] * (1 - f) + g[j, i + 1] * f) * (1 - h) + (g[j + 1, i] * (1 - f) + g[j + 1, i + 1] * f) * h
def fbm(n, seed, o=5): return sum(noise(n * 2 ** k, seed + k) * 0.5 ** k for k in range(o)) / sum(0.5 ** k for k in range(o))
tiles = []
def add(rgb, a):
    if np.ndim(rgb) < 3: rgb = np.repeat(np.broadcast_to(np.asarray(rgb, float), (N, N))[..., None], 3, 2)
    e = smooth(1.0, 0.93, np.maximum(abs(u), abs(v))); tiles.append(np.dstack([np.clip(rgb, 0, 1), np.clip(a * e, 0, 1)]))
# 0-3 smoke: a heap of soft balls, each lit from above
for k in range(4):
    g = np.random.default_rng(40 + k); d = np.zeros((N, N)); lit = np.zeros((N, N)); w = np.zeros((N, N))
    for b in range(26):
        a = g.random() * 6.283; q = g.random() ** 0.6 * 0.52; cx, cy, cr = np.cos(a) * q, np.sin(a) * q, 0.18 + g.random() * 0.26; s = np.hypot(u - cx, v - cy) / cr; h = np.clip(1 - s * s, 0, 1); d = np.maximum(d, h ** 0.8 * (0.75 + 0.25 * g.random())); lit += h * (0.5 + 0.5 * (v - cy) / cr); w += h
    n = fbm(5, 100 + k * 10); d = np.clip(d * (0.55 + 0.9 * n) - 0.10, 0, 1) * smooth(1.0, 0.55, r); add(0.70 + 0.30 * np.clip(lit / np.maximum(w, 1e-3), 0, 1), d)
# 4-5 clods, 6 flakes: scattered bits
for k, (cnt, lo, hi, sharp) in enumerate([(26, 0.03, 0.10, 6), (44, 0.02, 0.07, 6), (60, 0.012, 0.035, 3)]):
    g = np.random.default_rng(70 + k); a = np.zeros((N, N)); c = np.zeros((N, N))
    for b in range(cnt):
        t = g.random() * 6.283; q = g.random() ** 0.7 * 0.82; cx, cy = np.cos(t) * q, np.sin(t) * q; s = lo + g.random() ** 2 * (hi - lo); th = g.random() * 3.14; du = (u - cx) * np.cos(th) + (v - cy) * np.sin(th); dv = -(u - cx) * np.sin(th) + (v - cy) * np.cos(th); e = np.clip((1 - np.hypot(du / s, dv / (s * (0.5 + 0.5 * g.random())))) * sharp, 0, 1); c = np.where(e > a, 0.55 + 0.45 * g.random(), c); a = np.maximum(a, e)
    add(np.maximum(c, 0.5), a)
# 7 spray: mist and drops
g = np.random.default_rng(90); a = 0.30 * smooth(1.0, 0.1, r) * fbm(7, 300)
for b in range(70): t = g.random() * 6.283; q = g.random() ** 0.7 * 0.85; s = 0.010 + g.random() ** 3 * 0.035; a = np.maximum(a, np.clip((1 - np.hypot(u - np.cos(t) * q, v - np.sin(t) * q) / s) * 3, 0, 1) * (0.4 + 0.6 * g.random()))
add(1.0, a)
# 8 spark: a streak that fades to the left
t = (u + 1) / 2; core = np.exp(-(v / (0.06 + 0.10 * t)) ** 2 * 3) * smooth(0, 0.85, t) * smooth(1.0, 0.94, t); add(1.0, core)
# 9 flame: nozzle on the right, tail to the left
wob = (fbm(6, 500) - 0.5) * 0.5; w = 0.62 * np.sqrt(np.clip(t, 0, 1)) * smooth(1.02, 0.80, t) + 0.02; f = np.exp(-((v + wob * (1 - t)) / w) ** 2 * 2.6) * smooth(0.0, 0.75, t) * smooth(1.0, 0.93, t); add(np.dstack([np.ones_like(f), 0.45 + 0.55 * f, 0.25 + 0.75 * f ** 2]), f)
# 10 glow, 11 ring
add(1.0, np.exp(-r * r * 4.5) * smooth(1.0, 0.7, r)); add(1.0, np.exp(-((r - 0.80) / 0.06) ** 2) + 0.35 * smooth(0.4, 0.8, r) * smooth(0.9, 0.8, r))
# 12 shadow of the car seen from above (u across, v along)
q = np.hypot(np.maximum(abs(u) - 0.46, 0), np.maximum(abs(v) - 0.60, 0)) - 0.02; add(0.0, smooth(0.36, -0.10, q) ** 1.4)
# 13 headlights on the road: v = 1 far, two lobes
fw = (v + 1) / 2; lobes = sum(np.exp(-((u - s * (0.30 + 0.16 * fw)) / (0.16 + 0.34 * fw)) ** 2 * 1.6) for s in (-1, 1)); add(1.0, np.clip(lobes, 0, 1.2) / 1.2 * smooth(0.0, 0.16, fw) * smooth(1.0, 0.25, fw))
# 14 chip of paper or leaf, 15 star
add(1.0, smooth(0.02, -0.02, np.maximum(abs(u) - 0.55, abs(v) - 0.34))); add(1.0, np.clip(np.exp(-abs(v) * 34) * np.exp(-abs(u) * 3.2) + np.exp(-abs(u) * 34) * np.exp(-abs(v) * 3.2) + np.exp(-r * r * 30), 0, 1) * smooth(1, 0.8, r))
im = np.vstack([np.hstack(tiles[i * 4:i * 4 + 4]) for i in range(4)]); Image.fromarray((im * 255 + 0.5).astype(np.uint8), 'RGBA').save(out + '/Fx.png', optimize=True)
# tyre marks: left half rubber on hard roads, right half a rut in loose ground; tiles along v
M = 256; y, x = np.mgrid[0:M, 0:M // 2]; a = (x + 0.5) / (M // 2) * 2 - 1; g = np.random.default_rng(8)
tile = lambda n, s: (lambda q: np.roll(q, M // 2, 0) * abs(y / M * 2 - 1) + q * (1 - abs(y / M * 2 - 1)))(np.array(Image.fromarray((np.random.default_rng(s).random((n * 2, n)) * 255).astype(np.uint8)).resize((M // 2, M), Image.BICUBIC)) / 255.0)
lines = np.interp((a + 1) * 24, np.arange(49), g.random(49)); streak = 0.35 + 0.65 * lines; rib = 1 - 0.55 * np.exp(-((abs(a) - 0.36) / 0.05) ** 2); rubber = smooth(1.0, 0.78, abs(a)) * streak * rib * (0.6 + 0.6 * tile(16, 1)) * (0.75 + 0.5 * tile(5, 2))
rut = smooth(1.0, 0.55, abs(a)) * (0.55 + 0.5 * tile(20, 3)) * (0.7 + 0.3 * (np.sin(y / M * 6.2832 * 14) > -0.2)); al = np.hstack([rubber, rut]); Image.fromarray(np.dstack([np.full((M, M, 3), 255, np.uint8), (np.clip(al, 0, 1) * 255).astype(np.uint8)]), 'RGBA').save(out + '/Skid.png', optimize=True)
