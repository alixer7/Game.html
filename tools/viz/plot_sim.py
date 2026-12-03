"""Top-down tactical snapshots from a sim_test dump.
usage: python plot_sim.py dump.json out_prefix [start_frame] [step] [count]"""
import json, sys
from PIL import Image, ImageDraw, ImageFont

frames = json.load(open(sys.argv[1]))
out = sys.argv[2]
start = int(sys.argv[3]) if len(sys.argv) > 3 else 0
step = int(sys.argv[4]) if len(sys.argv) > 4 else 4
count = int(sys.argv[5]) if len(sys.argv) > 5 else 12
S = 6.0  # px per metre
W, H = int(115 * S), int(78 * S)
COLS = 3
cols = [(220, 60, 50), (40, 110, 230)]
try:
    font = ImageFont.truetype("/home/user/Game.html/assets/fonts/Oswald.ttf", 11)
except Exception:
    font = ImageFont.load_default()

def tp(x, z):
    return (W / 2 + x * S, H / 2 + z * S)

def panel(fr):
    im = Image.new("RGB", (W, H), (34, 110, 45))
    d = ImageDraw.Draw(im)
    a, b = tp(-52.5, -34), tp(52.5, 34)
    d.rectangle([a, b], outline=(230, 230, 230), width=2)
    d.line([tp(0, -34), tp(0, 34)], fill=(230, 230, 230), width=1)
    r = 9.15 * S
    c = tp(0, 0)
    d.ellipse([c[0] - r, c[1] - r, c[0] + r, c[1] + r], outline=(230, 230, 230))
    for sx in (-1, 1):
        x0, x1 = sorted([sx * 52.5, sx * (52.5 - 16.5)])
        d.rectangle([tp(x0, -20.16), tp(x1, 20.16)], outline=(230, 230, 230))
        g0, g1 = sorted([sx * 52.5, sx * 54.7])
        d.rectangle([tp(g0, -3.66), tp(g1, 3.66)], outline=(255, 255, 255), width=2)
    for p in fr["p"]:
        team, slot, x, z, vx, vz, role, brole, st = p
        cx, cy = tp(x, z)
        col = cols[team]
        rr = 5
        d.ellipse([cx - rr, cy - rr, cx + rr, cy + rr], fill=col, outline=(255, 255, 255) if brole in ("CHASE", "PRESS", "CARRIER") else (0, 0, 0))
        d.line([cx, cy, cx + vx * S * 0.5, cy + vz * S * 0.5], fill=(255, 255, 0), width=1)
        lab = role + ("*" if brole in ("CHASE",) else "") + ("^" if brole == "PRESS" else "") + ("c" if brole == "COVER" else "") + ("r" if brole == "RUN" else "")
        d.text((cx + 6, cy - 6), lab, fill=(255, 255, 255), font=font)
    bx, by = tp(fr["b"][0], fr["b"][1])
    d.ellipse([bx - 3, by - 3, bx + 3, by + 3], fill=(255, 255, 255), outline=(0, 0, 0))
    d.text((6, 4), "%s  ph=%d  %d-%d  red->%+d" % (fr["t"], fr["ph"], fr["s"][0], fr["s"][1], fr["dir"][0]), fill=(255, 255, 255), font=font)
    return im

sel = [frames[i] for i in range(start, min(len(frames), start + step * count), step)]
rows = (len(sel) + COLS - 1) // COLS
sheet = Image.new("RGB", (W * COLS, H * rows), (0, 0, 0))
for i, fr in enumerate(sel):
    sheet.paste(panel(fr), ((i % COLS) * W, (i // COLS) * H))
sheet.save(out + ".png")
print("frames", len(frames), "saved", out + ".png")
