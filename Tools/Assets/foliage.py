"""Packs plant photographs (made with 'lab impostor') and a drawn palm frond into the foliage atlas.

usage: foliage.py photodir out.png      The rectangles must match Overcrest.Core.Plants.
"""
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
src, out = sys.argv[1:3]
at = Image.new('RGBA', (2048, 1024), (60, 80, 40, 0))

def tone(im, gain, gamma=1.0, sat=1.0):
    a = np.asarray(im, np.float32) / 255; c = a[..., :3] ** gamma * gain; l = (c @ np.array([.3, .59, .11], np.float32))[..., None]; c = np.clip(l + (c - l) * sat, 0, 1)
    return Image.fromarray((np.dstack([c, a[..., 3]]) * 255 + .5).astype(np.uint8), 'RGBA')

def put(name, x, y, gain=1.0, gamma=1.0, sat=1.0):
    im = tone(Image.open(f'{src}/{name}.png').convert('RGBA'), gain, gamma, sat); at.paste(im, (x, y))

put('a_fir', 0, 0, 1.55, 0.85, 1.1)
put('a_pinetop', 512, 0, 2.3, 0.85, 1.15)
put('a_pineside', 512, 512, 2.0, 0.85, 1.15)
put('a_grass', 832, 512, 1.35, 0.9, 1.1)
put('a_bushbig', 1024, 0, 1.35, 0.9, 1.1)
put('a_bushmid', 1024, 512, 1.35, 0.9, 1.1)
put('a_dry', 1536, 0, 2.6, 0.8, 0.9)
put('a_leaf', 1792, 0, 1.2, 0.9, 1.15)
put('a_grasswide', 1536, 768, 1.35, 0.9, 1.1)

# Palm frond, stem on the left: two rows of leaflets that shorten towards the tip and droop a little.
K = 4; W, H = 512 * K, 256 * K; im = Image.new('RGBA', (W, H), (74, 104, 38, 0)); d = ImageDraw.Draw(im); rng = np.random.default_rng(3); cy = H / 2
for side in (-1, 1):
    for i in range(64):
        t = i / 63; x = W * (0.07 + 0.86 * t); L = H * 0.47 * np.sin(np.pi * min(1, 0.16 + t * 0.86)) ** 0.6 * (1 - 0.35 * t) * rng.uniform(.92, 1.05); a = np.radians(64 - 34 * t + rng.uniform(-4, 4)); w = W * 0.0052 * (1.25 - 0.5 * t)
        n = 9; pts = []; back = []; px, py, ang = x, cy, a
        for k in range(n + 1):
            u = k / n; ww = w * (np.sin(np.pi * min(1, u * 0.86 + 0.14)) ** 0.7 if u < 1 else 0.05); nx, ny = -np.sin(ang), np.cos(ang); pts.append((px + nx * ww, py + side * ny * ww)); back.append((px - nx * ww, py - side * ny * ww))
            px += np.cos(ang) * L / n; py += side * np.sin(ang) * L / n; ang -= 0.035
        s = rng.uniform(.8, 1.12) * (0.82 + 0.3 * t); base = np.array([86, 122, 44]) * s; d.polygon(pts + back[::-1], fill=tuple(int(v) for v in np.clip(base, 0, 255)) + (255,))
        mid = [((p[0] + b[0]) / 2, (p[1] + b[1]) / 2) for p, b in zip(pts, back)]; d.line(mid, fill=tuple(int(v) for v in np.clip(base * 1.35, 0, 255)) + (255,), width=K)
d.polygon([(0, cy - 9 * K), (W * .97, cy - K), (W * .97, cy + K), (0, cy + 9 * K)], fill=(150, 146, 84, 255))
at.paste(im.resize((512, 256), Image.LANCZOS), (1536, 512))

# Grow colours into transparent areas so mip maps keep their hue.
a = np.asarray(at, np.float32); rgb = a[..., :3] * (a[..., 3:] / 255); w = a[..., 3] / 255; acc = np.where(a[..., 3:] > 20, a[..., :3], 0); have = a[..., 3] > 20
for r in (2, 4, 8, 16, 32, 64):
    f = lambda c: np.asarray(Image.fromarray(np.clip(c, 0, 255).astype(np.uint8)).filter(ImageFilter.BoxBlur(r)), np.float32)
    ww = f((have * 255).astype(np.float32)); blur = np.dstack([f(np.where(have, acc[..., k], 0)) for k in range(3)]); new = (~have) & (ww > 1.5); acc[new] = (blur[new] / ww[new][:, None] * 255); have = have | new
acc[~have] = (80, 100, 50); Image.fromarray(np.dstack([np.clip(acc, 0, 255), a[..., 3]]).astype(np.uint8), 'RGBA').save(out)
Image.alpha_composite(Image.new('RGBA', at.size, (150, 170, 190, 255)), Image.open(out)).convert('RGB').resize((1600, 800)).save('/tmp/claude-0/s/441931620057/scratchpad/out/foliage.png') if len(sys.argv) > 3 else None
