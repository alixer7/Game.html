"""Draws the tileable picture of a full stand. usage: python3 crowd.py out.png
Covers 25.6 m by 16 rows. Alpha marks clothes that take the colour of the stand (fans of the home team)."""
import math, random, sys
from PIL import Image, ImageDraw

W = H = 1024; Q = 3; ROWS = 16; SEATS = 40; RH = H * Q / ROWS; SW = W * Q / SEATS
rng = random.Random(20260); im = Image.new("RGB", (W * Q, H * Q), (24, 26, 31)); mask = Image.new("L", im.size, 0); d = ImageDraw.Draw(im); m = ImageDraw.Draw(mask)
AISLES = {0, 1, 20, 21}
SKIN = [(236, 196, 164), (222, 176, 142), (196, 146, 108), (150, 104, 74), (104, 72, 52), (240, 206, 180)]
HAIR = [(28, 22, 20), (52, 36, 26), (92, 62, 38), (168, 128, 76), (120, 116, 112), (18, 18, 20)]
CLOTH = [(232, 233, 236)] * 7 + [(196, 200, 208)] * 3 + [(34, 38, 50)] * 5 + [(20, 22, 27)] * 3 + [(66, 74, 94)] * 2 + [(178, 44, 44), (206, 150, 42), (44, 84, 158), (58, 120, 92), (150, 92, 58), (108, 70, 130)]

def shade(c, k): return tuple(max(0, min(255, int(v * k))) for v in c)
def wrap(draw, kind, box, fill, **kw):
    for o in (-W * Q, 0, W * Q): getattr(draw, kind)([box[0] + o, box[1], box[2] + o, box[3]], fill=fill, **kw)
def line(draw, pts, fill, width):
    for o in (-W * Q, 0, W * Q): draw.line([(x + o, y) for x, y in pts], fill=fill, width=int(width), joint="curve")

# back rows first, so that the heads in front cover the legs behind; one extra row makes the tile meet itself
for r in list(range(ROWS)) + [ROWS]:
    foot = (r + 1) * RH; k = r % ROWS; rr = random.Random(771 + k)
    # riser, tread and the shadow under the row
    d.rectangle([0, foot - RH * 0.34, W * Q, foot], fill=(43, 46, 53)); d.rectangle([0, foot - RH * 0.05, W * Q, foot], fill=(17, 18, 22)); d.rectangle([0, foot - RH * 0.36, W * Q, foot - RH * 0.33], fill=(96, 100, 110))
    for s in range(SEATS):
        x = (s + 0.5) * SW
        if s in AISLES:
            if s in (0, 20):
                for q in range(2):
                    y = foot - RH * (0.5 * q); d.rectangle([s * SW + SW * 0.12, y - RH * 0.5, (s + 2) * SW - SW * 0.12, y], fill=(104, 107, 114)); d.rectangle([s * SW + SW * 0.12, y - RH * 0.09, (s + 2) * SW - SW * 0.12, y], fill=(58, 60, 66)); d.rectangle([s * SW + SW * 0.12, y - RH * 0.5, (s + 2) * SW - SW * 0.12, y - RH * 0.44], fill=(206, 186, 92))
            continue
        d.rounded_rectangle([x - SW * 0.40, foot - RH * 0.62, x + SW * 0.40, foot - RH * 0.20], radius=int(SW * 0.12), fill=(58, 62, 72)); d.rectangle([x - SW * 0.40, foot - RH * 0.24, x + SW * 0.40, foot - RH * 0.18], fill=(30, 32, 38))
        if rr.random() < 0.07: continue
        up = rr.random() < 0.42; x += rr.uniform(-0.10, 0.10) * SW; tall = (1.18 if up else 0.92) * rr.uniform(0.92, 1.08); hip = foot - RH * (0.42 if up else 0.24); top = hip - RH * 0.52 * tall; w = SW * rr.uniform(0.36, 0.44)
        home = rr.random() < 0.34; c = (226, 226, 226) if home else rr.choice(CLOTH); c = shade(c, rr.uniform(0.82, 1.05)); skin = rr.choice(SKIN); hair = rr.choice(HAIR); trousers = rr.choice([(30, 33, 44), (44, 50, 68), (22, 22, 26), (74, 70, 64)])
        wrap(d, "rectangle", [x - w * 0.8, hip - RH * 0.04, x + w * 0.8, foot - RH * 0.05], trousers); wrap(m, "rectangle", [x - w * 0.8, hip - RH * 0.04, x + w * 0.8, foot - RH * 0.05], 0)
        def cloth(kind, box, k0=1.0, **kw): wrap(d, kind, box, shade(c, k0), **kw); wrap(m, kind, box, 255 if home else 0, **kw)
        cloth("rounded_rectangle", [x - w, top, x + w, hip + RH * 0.02], radius=int(w * 0.55)); cloth("rectangle", [x + w * 0.35, top + RH * 0.10, x + w * 0.92, hip], 0.78)
        pose = rr.random(); hs = SW * 0.215; hy = top - hs * 1.0
        if pose < 0.24 and up or pose < 0.10:
            for g in (-1, 1): # both arms up
                line(d, [(x + g * w * 0.85, top + RH * 0.10), (x + g * w * 1.25, top - RH * 0.18), (x + g * w * 1.05, top - RH * 0.40)], shade(c, 0.92), SW * 0.17); line(m, [(x + g * w * 0.85, top + RH * 0.10), (x + g * w * 1.25, top - RH * 0.18), (x + g * w * 1.05, top - RH * 0.40)], 255 if home else 0, SW * 0.17)
                wrap(d, "ellipse", [x + g * w * 1.05 - SW * 0.09, top - RH * 0.48, x + g * w * 1.05 + SW * 0.09, top - RH * 0.36], skin); wrap(m, "ellipse", [x + g * w * 1.05 - SW * 0.09, top - RH * 0.48, x + g * w * 1.05 + SW * 0.09, top - RH * 0.36], 0)
            if rr.random() < 0.45: # a scarf held up between the hands
                box = [x - w * 1.15, top - RH * 0.52, x + w * 1.15, top - RH * 0.38]; wrap(d, "rectangle", box, (232, 232, 232)); wrap(m, "rectangle", box, 255)
        else:
            for g in (-1, 1): line(d, [(x + g * w * 0.86, top + RH * 0.12), (x + g * w * 0.98, top + RH * 0.34), (x + g * w * 0.30, top + RH * 0.42)], shade(c, 0.74), SW * 0.14)
        wrap(d, "rectangle", [x - hs * 0.4, hy, x + hs * 0.4, top + RH * 0.06], shade(skin, 0.8)); wrap(m, "rectangle", [x - hs * 0.4, hy, x + hs * 0.4, top + RH * 0.06], 0)
        wrap(d, "ellipse", [x - hs, hy - hs * 1.15, x + hs, hy + hs * 1.15], skin); wrap(m, "ellipse", [x - hs, hy - hs * 1.15, x + hs, hy + hs * 1.15], 0)
        cap = rr.random() < 0.22; wrap(d, "pieslice", [x - hs * 1.08, hy - hs * 1.32, x + hs * 1.08, hy + hs * 0.80], (230, 230, 230) if cap else hair, start=180, end=360)
        if cap: wrap(m, "pieslice", [x - hs * 1.08, hy - hs * 1.32, x + hs * 1.08, hy + hs * 0.80], 255 if home else 0, start=180, end=360)
im = im.resize((W, H), Image.LANCZOS); mask = mask.resize((W, H), Image.LANCZOS); im.putalpha(mask); im.save(sys.argv[1], optimize=True)
