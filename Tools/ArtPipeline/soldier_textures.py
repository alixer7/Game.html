#!/usr/bin/env python3
"""
Builds per-soldier texture atlases from the Microsoft Rocketbox military avatars (MIT licence).

For every avatar the separate body / head / helmet / equipment / accessory textures (2048 px TGA) are packed
into ONE 2048x2048 atlas so the in-game soldier is a single skinned mesh with a single material (1 draw call):

    +-----------------+-----------------+
    | body   1024     | head   1024     |   (image space, origin top-left)
    +--------+--------+-----------------+
    | helmet | access.| equipment 1024  |
    |  512   |  512   |                 |
    +--------+--------+                 |
    |   (free)        |                 |
    +-----------------+-----------------+

Outputs (per avatar, per team where relevant):
  *_BaseColor_{Blue,Red}.jpg  sRGB albedo. Blue = original ACU camo, Red = desert recolour (skin/eyes/hair kept).
  *_Normal.png                tangent-space normal map (re-normalised after resampling).
  *_MetalSmooth.png           URP Lit metallic workflow mask: R = metallic, A = smoothness (from Rocketbox spec).
The real-world national flag patch on the sleeve is replaced by a neutral team patch.
The cell layout is mirrored in soldier_blender.py (UV remapping) - keep them in sync.
"""
import json, os, sys
import numpy as np
from PIL import Image

ATLAS = 2048
# part -> (x0, y0, size) in image space
CELLS = {
    "body": (0, 0, 1024),
    "head": (1024, 0, 1024),
    "helmet": (0, 1024, 512),
    "accessory": (512, 1024, 512),
    "equipment": (1024, 1024, 1024),
}

def classify(name):
    n = name.lower()
    for key in ("body", "head", "helmet", "equipment"):
        if f"_{key}_" in n: return key
    if "knife" in n or "pistol" in n: return "accessory"
    return None

def rgb_to_hsv(a):
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    mx = a.max(-1); mn = a.min(-1); d = mx - mn
    h = np.zeros_like(mx)
    m = d > 1e-6
    rr = (mx == r) & m; gg = (mx == g) & m & ~rr; bb = m & ~rr & ~gg
    h[rr] = ((g - b)[rr] / d[rr]) % 6
    h[gg] = (b - r)[gg] / d[gg] + 2
    h[bb] = (r - g)[bb] / d[bb] + 4
    h = h * 60.0
    s = np.where(mx > 1e-6, d / np.maximum(mx, 1e-6), 0)
    return h, s, mx

def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)

def desert_recolour(rgb, part):
    """ACU grey-green camo -> desert tan/brown, by luminance palette; skin, eyes, hair, boots protected."""
    h, s, v = rgb_to_hsv(rgb)
    lum = rgb @ np.array([0.299, 0.587, 0.114])
    camo = ((h >= 45) & (h <= 225)) | (s < 0.10)          # grey-green, blue-grey or neutral grey
    camo_w = camo.astype(np.float32) * smoothstep(0.06, 0.16, lum) * (1 - smoothstep(0.30, 0.45, s))
    if part == "head":
        # only the cap: skin/hair are warm (hue < 50) and are excluded by the hue test; also keep very bright eye whites
        camo_w *= 1 - smoothstep(0.80, 0.92, lum)
    pal_l = np.array([0.0, 0.18, 0.38, 0.58, 0.80, 1.0])
    pal = np.array([[0.10, 0.08, 0.06], [0.30, 0.24, 0.17], [0.50, 0.41, 0.29], [0.66, 0.56, 0.41],
                    [0.80, 0.72, 0.57], [0.92, 0.86, 0.74]])
    # stretch ACU's compressed luminance range a little so the desert pattern keeps contrast
    l2 = np.clip((lum - 0.12) / 0.62, 0, 1)
    out = np.stack([np.interp(l2, pal_l, pal[:, c]) for c in range(3)], -1)
    return rgb * (1 - camo_w[..., None]) + out * camo_w[..., None]

def replace_flag(rgb, team):
    """Finds the saturated red/blue flag patch and paints a neutral team patch over its bounding box."""
    h, s, v = rgb_to_hsv(rgb)
    red = ((h < 12) | (h > 340)) & (s > 0.45) & (v > 0.25)
    blue = (h > 195) & (h < 250) & (s > 0.30) & (v > 0.15)
    mask = red | blue
    if mask.sum() < 30: return rgb
    ys, xs = np.nonzero(mask)
    # the flag is the densest cluster: take pixels near the median
    cy, cx = np.median(ys), np.median(xs)
    sel = (np.abs(ys - cy) < 90) & (np.abs(xs - cx) < 120)
    if sel.sum() < 30: return rgb
    y0, y1, x0, x1 = ys[sel].min() - 3, ys[sel].max() + 4, xs[sel].min() - 3, xs[sel].max() + 4
    y0, x0 = max(y0, 0), max(x0, 0)
    patch = rgb[y0:y1, x0:x1]
    lum = patch @ np.array([0.299, 0.587, 0.114])
    base = np.array([0.20, 0.24, 0.17]) if team == "Blue" else np.array([0.36, 0.27, 0.18])
    detail = (lum - lum.mean())[..., None] * 0.25
    new = np.clip(base + detail, 0, 1)
    # darker stitched border
    bw = 3
    new[:bw] *= 0.6; new[-bw:] *= 0.6; new[:, :bw] *= 0.6; new[:, -bw:] *= 0.6
    rgb[y0:y1, x0:x1] = new
    return rgb

def load(path, size, mode):
    im = Image.open(path)
    im = im.convert("RGB")
    im = im.resize((size, size), Image.LANCZOS)
    return np.asarray(im).astype(np.float32) / 255.0

def build(avatar_dir, out_dir, prefix):
    tex_dir = os.path.join(avatar_dir, "Textures")
    files = sorted(os.listdir(tex_dir))
    os.makedirs(out_dir, exist_ok=True)
    color = {t: np.zeros((ATLAS, ATLAS, 3), np.float32) for t in ("Blue", "Red")}
    normal = np.zeros((ATLAS, ATLAS, 3), np.float32); normal[..., :] = (0.5, 0.5, 1.0)
    ms = np.zeros((ATLAS, ATLAS, 4), np.float32); ms[..., 3] = 0.3
    used = {}
    for f in files:
        part = classify(f)
        if part is None: continue
        x0, y0, size = CELLS[part]
        p = os.path.join(tex_dir, f)
        if "_color" in f:
            rgb = load(p, size, "RGB")
            for team in ("Blue", "Red"):
                c = rgb.copy()
                if part == "body": c = replace_flag(c, team)
                if team == "Red" and part in ("body", "head", "helmet", "equipment"): c = desert_recolour(c, part)
                color[team][y0:y0 + size, x0:x0 + size] = c
            used[part] = True
        elif "_normal" in f:
            n = load(p, size, "RGB") * 2 - 1
            n /= np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-5)
            normal[y0:y0 + size, x0:x0 + size] = n * 0.5 + 0.5
        elif "_specular" in f:
            sp = load(p, size, "RGB") @ np.array([0.299, 0.587, 0.114])
            col = load(os.path.join(tex_dir, f.replace("_specular", "_color_acu") if os.path.exists(os.path.join(tex_dir, f.replace("_specular", "_color_acu"))) else f.replace("_specular", "_color")), size, "RGB")
            _, sat, _ = rgb_to_hsv(col)
            smooth = 0.12 + 0.55 * np.power(np.clip(sp, 0, 1), 0.8)
            metal = np.zeros_like(sp)
            if part in ("equipment", "helmet", "accessory"):
                metal = smoothstep(0.55, 0.80, sp) * (1 - smoothstep(0.15, 0.35, sat))
            if part == "head": smooth = 0.28 + 0.35 * np.clip(sp, 0, 1)   # skin: soft sheen
            ms[y0:y0 + size, x0:x0 + size, 0] = metal
            ms[y0:y0 + size, x0:x0 + size, 3] = smooth
    for team in ("Blue", "Red"):
        Image.fromarray((np.clip(color[team], 0, 1) * 255 + 0.5).astype(np.uint8)).save(
            os.path.join(out_dir, f"{prefix}_BaseColor_{team}.jpg"), quality=92, subsampling=0)
    Image.fromarray((np.clip(normal, 0, 1) * 255 + 0.5).astype(np.uint8)).save(os.path.join(out_dir, f"{prefix}_Normal.png"), optimize=True)
    Image.fromarray((np.clip(ms, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(out_dir, f"{prefix}_MetalSmooth.png"), optimize=True)
    return sorted(used)

if __name__ == "__main__":
    src_root, dst_root = sys.argv[1], sys.argv[2]
    avatars = sys.argv[3:]
    report = {}
    for a in avatars:
        parts = build(os.path.join(src_root, a), os.path.join(dst_root, a, "Textures"), "T_" + a)
        report[a] = parts
        print(a, parts, flush=True)
    with open(os.path.join(dst_root, "atlas_parts.json"), "w") as f: json.dump({"cells": CELLS, "avatars": report}, f, indent=1)
