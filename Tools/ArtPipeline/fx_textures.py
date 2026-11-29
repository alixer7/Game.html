#!/usr/bin/env python3
"""Procedural effect textures (RGBA PNG): muzzle flash, smoke, dust, sparks, blood spray / splats / pool,
bullet-hole decals for concrete / wood / metal, water droplet. Original work of this project (CC0).
  python3 fx_textures.py <out_dir>"""
import os, sys
import numpy as np
from PIL import Image, ImageFilter
rng = np.random.default_rng(7)
out = sys.argv[1]; os.makedirs(out, exist_ok=True)

def grid(n):
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    c = (n - 1) / 2
    return (x - c) / c, (y - c) / c

def fbm(n, octaves=5, seed=0):
    r = np.random.default_rng(seed)
    acc = np.zeros((n, n), np.float32); amp = 1.0; tot = 0
    for o in range(octaves):
        k = 2 ** (o + 2)
        small = r.random((k, k)).astype(np.float32)
        im = Image.fromarray((small * 255).astype(np.uint8)).resize((n, n), Image.BICUBIC)
        acc += np.asarray(im, np.float32) / 255 * amp; tot += amp; amp *= 0.5
    return acc / tot

def save(name, rgb, a):
    img = np.dstack([np.clip(rgb, 0, 1), np.clip(a, 0, 1)])
    Image.fromarray((img * 255).astype(np.uint8), "RGBA").save(os.path.join(out, name + ".png"), optimize=True)

n = 256
x, y = grid(n); r = np.sqrt(x * x + y * y); th = np.arctan2(y, x)
# muzzle flash: hot core + 4-6 petals, additive
petals = np.abs(np.cos(th * 2.5 + 0.3)) ** 6 * np.clip(1 - r, 0, 1) ** 1.5
core = np.exp(-(r / 0.22) ** 2)
fl = np.clip(core * 1.2 + petals * 0.9 * (0.6 + 0.4 * fbm(n, 4, 1)), 0, 1)
save("FX_MuzzleFlash", np.dstack([np.ones_like(fl), 0.62 + 0.35 * core, 0.25 + 0.6 * core]), fl)
# side flash (elongated)
xe, ye = x * 0.6, y * 2.2; re = np.sqrt(xe * xe + ye * ye)
sf = np.clip(np.exp(-(re / 0.5) ** 2) * (0.7 + 0.3 * fbm(n, 4, 2)), 0, 1)
save("FX_MuzzleFlashSide", np.dstack([np.ones_like(sf), 0.6 + 0.3 * sf, 0.25 + 0.3 * sf]), sf)
# smoke puff (soft, noisy)
sm = np.clip((1 - r) * 1.3, 0, 1) ** 1.6 * (0.45 + 0.55 * fbm(n, 6, 3))
save("FX_Smoke", np.dstack([np.full_like(sm, 0.78), np.full_like(sm, 0.77), np.full_like(sm, 0.74)]), sm * 0.9)
# dust puff (earth tone)
du = np.clip((1 - r) * 1.2, 0, 1) ** 1.8 * (0.35 + 0.65 * fbm(n, 6, 4))
save("FX_Dust", np.dstack([np.full_like(du, 0.55), np.full_like(du, 0.48), np.full_like(du, 0.38)]), du)
# spark (streak)
sp = np.exp(-(x / 0.9) ** 2 - (y / 0.06) ** 2)
save("FX_Spark", np.dstack([np.ones_like(sp), 0.75 + 0.25 * sp, 0.4 * sp]), sp)
# blood spray droplets (particle sheet cell)
bl = np.zeros((n, n), np.float32)
for i in range(60):
    cx, cy = rng.normal(0, 0.35, 2); rr = abs(rng.normal(0.05, 0.04)) + 0.01
    bl = np.maximum(bl, np.clip(1 - np.sqrt((x - cx) ** 2 + (y - cy) ** 2) / rr, 0, 1) ** 0.6)
bl = np.maximum(bl, np.clip(1 - r / 0.35, 0, 1) ** 0.8 * (0.5 + 0.5 * fbm(n, 5, 5)))
save("FX_BloodSpray", np.dstack([0.32 + 0.1 * bl, 0.01 + 0 * bl, 0.01 + 0 * bl]), np.clip(bl * 1.3, 0, 1))
# blood decals (splat variants) and pool
def splat(seed, elong=1.0):
    g = np.random.default_rng(seed)
    m = np.zeros((n, n), np.float32)
    for i in range(14):
        cx, cy = g.normal(0, 0.18, 2); rr = abs(g.normal(0.18, 0.08)) + 0.04
        m = np.maximum(m, np.clip(1 - np.sqrt(((x - cx) / elong) ** 2 + (y - cy) ** 2) / rr, 0, 1))
    for i in range(40):
        ang = g.uniform(0, 2 * np.pi); d = g.uniform(0.35, 0.85); rr = g.uniform(0.01, 0.04)
        cx, cy = np.cos(ang) * d, np.sin(ang) * d
        m = np.maximum(m, np.clip(1 - np.sqrt((x - cx) ** 2 + (y - cy) ** 2) / rr, 0, 1))
    edge = np.clip(m * 3, 0, 1)
    tone = 0.18 + 0.12 * fbm(n, 5, seed + 10)
    return np.dstack([tone + 0.05, tone * 0.08, tone * 0.06]), edge * (0.75 + 0.25 * fbm(n, 4, seed + 20))
for i in range(3):
    c, a = splat(30 + i, 1.0 + i * 0.4); save(f"Decal_Blood{i}", c, a)
pool = np.clip((1 - r * (1 + 0.25 * (fbm(n, 4, 40) - 0.5))) * 3, 0, 1)
save("Decal_BloodPool", np.dstack([0.14 + 0.05 * pool, 0.01 + 0 * pool, 0.01 + 0 * pool]), pool * 0.95)
# bullet holes
def hole(base, crack_k, seed):
    g = fbm(n, 6, seed)
    hole = np.clip(1 - r / 0.08, 0, 1)
    crater = np.clip(1 - r / (0.32 + 0.1 * g), 0, 1)
    cracks = (np.abs(np.sin(th * 7 + g * 6)) ** 18) * np.clip(1 - r / 0.75, 0, 1) * crack_k
    a = np.clip(crater * 1.6 + cracks + hole, 0, 1)
    shade = 1 - 0.85 * hole - 0.35 * crater
    rgb = np.dstack([base[0] * shade, base[1] * shade, base[2] * shade])
    return rgb, a
c, a = hole((0.42, 0.41, 0.39), 0.8, 50); save("Decal_HoleConcrete", c, a)
c, a = hole((0.25, 0.17, 0.10), 0.5, 51); save("Decal_HoleWood", c, a)
c, a = hole((0.30, 0.31, 0.33), 0.1, 52); save("Decal_HoleMetal", c, a)
c, a = hole((0.26, 0.21, 0.15), 0.0, 53); save("Decal_HoleEarth", c, a * 0.8)
# water droplet / splash
wd = np.clip(1 - r, 0, 1) ** 2
save("FX_Water", np.dstack([0.75 + 0 * wd, 0.82 + 0 * wd, 0.88 + 0 * wd]), wd * 0.8)
print("fx textures ->", out)
