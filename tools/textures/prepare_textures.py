# Copies / converts character textures into the Godot project and builds the
# shirt-number digit atlas.
#   python tools/textures/prepare_textures.py <kit dir> <rocketbox Professions dir> <fonts dir> <project dir>
import sys, os, json
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

KIT, SRC, FONTS, PROJ = sys.argv[1:5]
OUT = os.path.join(PROJ, 'assets/characters/textures')
os.makedirs(OUT, exist_ok=True)


def conv(src, dst, size=None, mode='RGB'):
    im = Image.open(src).convert(mode)
    if size and im.size[0] != size:
        # resize channels independently: Pillow premultiplies RGBA by alpha when
        # resampling, which would wipe data masks wherever alpha is 0
        chans = [c.resize((size, size), Image.LANCZOS) for c in im.split()]
        im = Image.merge(mode, chans)
    im.save(os.path.join(OUT, dst), optimize=True)


conv(os.path.join(KIT, 'body_skin.png'), 'body_skin.png')
conv(os.path.join(KIT, 'body_normal.png'), 'body_normal.png')
conv(os.path.join(KIT, 'body_mask_a.png'), 'body_mask_a.png', 1024, 'RGBA')
conv(os.path.join(KIT, 'body_mask_b.png'), 'body_mask_b.png', None, 'RGBA')
conv(SRC + '/Sports_Male_02/Textures/m301_head_color.tga', 'head_a_color.png')
conv(SRC + '/Sports_Male_02/Textures/m301_head_normal.tga', 'head_a_normal.png')
conv(SRC + '/Sports_Male_03/Textures/m300_head_color.tga', 'head_b_color.png')
conv(SRC + '/Sports_Male_03/Textures/m300_head_normal.tga', 'head_b_normal.png')
conv(SRC + '/Sports_Male_03/Textures/m300_opacity_color.tga', 'hair_b.png', None, 'RGBA')

# digit atlas: 10 cells (0-9) side by side, R = fill, G = outline
CW, CH = 128, 192
font = ImageFont.truetype(os.path.join(FONTS, 'anton_Anton-Regular.ttf'), 176)
fill = Image.new('L', (CW * 10, CH), 0)
d = ImageDraw.Draw(fill)
for i in range(10):
    s = str(i)
    bb = d.textbbox((0, 0), s, font=font)
    w, h = bb[2] - bb[0], bb[3] - bb[1]
    d.text((i * CW + (CW - w) / 2 - bb[0], (CH - h) / 2 - bb[1]), s, font=font, fill=255)
outline = fill.filter(ImageFilter.MaxFilter(9))
rgba = Image.merge('RGBA', (fill, outline, Image.new('L', fill.size, 0), Image.new('L', fill.size, 255)))
rgba.save(os.path.join(OUT, 'digits.png'), optimize=True)

regions = json.load(open(os.path.join(KIT, 'kit_regions.json')))
regions['digit_cell'] = [CW, CH]
regions['skin_tint'] = {'A': [1.0, 1.0, 1.0], 'B': [0.87, 0.82, 0.72]}
json.dump(regions, open(os.path.join(PROJ, 'assets/characters/kit_regions.json'), 'w'), indent=1)
print('textures prepared in', OUT)
