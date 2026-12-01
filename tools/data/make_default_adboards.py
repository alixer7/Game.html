#!/usr/bin/env python3
"""Generates the built-in pitch-side advertising boards: generic football slogans, no brands, no web addresses.

The original data's boards (media/textures/adboards/ad_*.bmp) show real studios, companies, a city slogan and web
addresses. They were fine in the free original, but a published game must not show other people's logos or suggest
sponsorship, so the game uses these boards instead (Runtime/Match/DefaultGameData.AdboardPaths).

Same format as the originals: 1024 x 64, the text repeated along the board.

usage: make_default_adboards.py <out dir> [font.ttf]
"""

import os
import sys

from PIL import Image, ImageDraw, ImageFont

# (text, background, text colour, accent)
BOARDS = [
    ("LEAGUE SOCCER", (12, 46, 110), (255, 255, 255), (255, 200, 40)),
    ("FAIR PLAY", (20, 120, 60), (255, 255, 255), (240, 240, 240)),
    ("RESPECT THE GAME", (25, 25, 30), (255, 255, 255), (220, 40, 40)),
    ("MATCH DAY", (200, 30, 40), (255, 255, 255), (255, 255, 255)),
    ("EVERYONE WELCOME", (245, 245, 245), (20, 40, 90), (20, 150, 80)),
    ("GRASSROOTS FOOTBALL", (240, 190, 20), (25, 25, 25), (25, 25, 25)),
    ("KEEP THE PITCH GREEN", (30, 90, 40), (230, 255, 230), (160, 230, 120)),
    ("YOUR AD HERE", (60, 60, 70), (255, 255, 255), (255, 170, 0)),
]

W, H = 1024, 64


def find_font(explicit):
    candidates = [explicit] if explicit else []
    candidates += ["/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", "DejaVuSans-Bold.ttf"]
    for c in candidates:
        try:
            return ImageFont.truetype(c, 40)
        except (OSError, TypeError):
            continue
    return ImageFont.load_default()


def ball(draw, cx, cy, r, color, bg):
    draw.ellipse([cx - r, cy - r, cx + r, cy + r], fill=color)
    s = r * 0.42
    draw.regular_polygon((cx, cy, s), 5, rotation=0, fill=bg)


def make(text, bg, fg, accent, font):
    im = Image.new("RGB", (W, H), bg)
    d = ImageDraw.Draw(im)
    d.rectangle([0, 0, W, 3], fill=accent)
    d.rectangle([0, H - 4, W, H], fill=accent)
    tw = d.textlength(text, font=font)
    unit = tw + 70
    count = max(1, int(W // unit))
    gap = (W - count * tw) / count
    x = gap / 2
    for _ in range(count):
        ball(d, x - 26, H / 2, 13, accent, bg)
        d.text((x, H / 2 + 1), text, font=font, fill=fg, anchor="lm")
        x += tw + gap
    return im


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(1)
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    font = find_font(sys.argv[2] if len(sys.argv) > 2 else None)
    for i, (text, bg, fg, accent) in enumerate(BOARDS, 1):
        path = os.path.join(out, "generic_adboard_%02d.png" % i)
        make(text, bg, fg, accent, font).save(path)
        print("wrote", path)


if __name__ == "__main__":
    main()
