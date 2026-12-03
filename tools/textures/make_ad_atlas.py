"""Renders the sponsor names for the LED boards into a texture atlas
(one row per sponsor, white text on transparent) -> assets/textures/ad_atlas.png"""
import sys
from PIL import Image, ImageDraw, ImageFont

SPONSORS = ["KORA PRO", "SAHARA AIR", "NOVA MOBILE", "FALCON BANK", "ZAYTUN", "ORBIT SPORTS"]
W, H = 1024, 96
out = sys.argv[1] if len(sys.argv) > 1 else "assets/textures/ad_atlas.png"
font = ImageFont.truetype("assets/fonts/Anton.ttf", 66)
img = Image.new("RGBA", (W, H * len(SPONSORS)), (255, 255, 255, 0))
d = ImageDraw.Draw(img)
for i, name in enumerate(SPONSORS):
    bbox = d.textbbox((0, 0), name, font=font)
    tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
    d.text(((W - tw) / 2 - bbox[0], i * H + (H - th) / 2 - bbox[1]), name, font=font, fill=(255, 255, 255, 255))
img.save(out)
print("wrote", out, img.size)
