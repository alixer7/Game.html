# Builds the team-kit texture set from the Rocketbox footballer body texture.
#
#   python tools/textures/make_kit_textures.py <uvfaces.json> <rocketbox Professions dir> <out dir>
#
# Outputs (all in UV space of the footballer Body mesh):
#   body_skin.png    original texture (skin, boots) - used for skin areas, tinted per player
#   body_mask_a.png  R shirt, G shorts, B socks, A boots
#   body_mask_b.png  R pattern (shirt stripes / shorts accent / sock hoops), G trim,
#                    B fabric detail (luminance / 2, normalised per colour class), A unused (1)
#   body_normal.png  original normal map
#   kit_regions.json number placement rectangles (UV) for the shader
import sys, json, os
import numpy as np
from PIL import Image, ImageDraw
import cv2

UVF, SRC, OUT = sys.argv[1], sys.argv[2], sys.argv[3]
os.makedirs(OUT, exist_ok=True)
N = 2048

col = np.asarray(Image.open(SRC + '/Sports_Male_02/Textures/m301_body_color.tga').convert('RGB')).astype(np.float32) / 255.0
nrm = Image.open(SRC + '/Sports_Male_02/Textures/m301_body_normal.tga').convert('RGB')
faces = json.load(open(UVF))['Body']

# ---------------------------------------------------------------------------
# 1) garment labels by 3D body region, rasterised in UV space
# ---------------------------------------------------------------------------
NONE, SKIN, SHIRT, SHORTS, SOCKS, BOOTS = 0, 1, 2, 3, 4, 5
lab = Image.new('L', (N, N), 0)
dr = ImageDraw.Draw(lab)


def region(f):
    b = f['b']
    z = f['c'][2]
    if 'Foot' in b or 'Toe' in b:
        return BOOTS if z < 0.115 else SOCKS
    if 'Calf' in b:
        return SOCKS
    if 'Thigh' in b:
        return SHORTS  # thigh skin is separated by colour below
    if b == 'Pelvis':
        return SHORTS
    if b.startswith('Spine') or 'Clavicle' in b or b == 'Neck':
        return SHIRT if z > 0.93 else SHORTS
    if 'UpperArm' in b:
        return SHIRT
    return SKIN  # forearms, hands, fingers


sleeve_img = Image.new('L', (N, N), 0)
sdr = ImageDraw.Draw(sleeve_img)
for f in faces:
    r = region(f)
    pts = [(u * N, (1.0 - v) * N) for u, v in f['uv']]
    dr.polygon(pts, fill=r)
    if 'UpperArm' in f['b'] or 'Clavicle' in f['b']:
        sdr.polygon(pts, fill=255)
lab = np.asarray(lab).copy()
sleeve_geo = cv2.dilate(np.asarray(sleeve_img), np.ones((9, 9), np.uint8)) > 0
# grow labels into the padding around UV islands (so mip-maps don't bleed)
grown = lab.copy()
for _ in range(12):
    m = grown == 0
    if not m.any():
        break
    dil = cv2.dilate(grown, np.ones((3, 3), np.uint8))
    grown[m] = dil[m]
lab = grown

# ---------------------------------------------------------------------------
# 2) colour classes
# ---------------------------------------------------------------------------
hsv = cv2.cvtColor((col * 255).astype(np.uint8), cv2.COLOR_RGB2HSV).astype(np.float32)
H = hsv[..., 0] * 2.0          # degrees
S = hsv[..., 1] / 255.0
V = hsv[..., 2] / 255.0
Y = col @ np.array([0.2126, 0.7152, 0.0722], np.float32)

orange = (H > 2) & (H < 32) & (S > 0.62) & (V > 0.45)
skinc = (H > 4) & (H < 40) & (S > 0.16) & (S < 0.62) & (V > 0.32) & ~orange
dark = (V < 0.33) & ~orange
light = (V > 0.55) & (S < 0.25)

# skin inside garments (thighs above the socks, neck opening, arms below the sleeves)
lab2 = lab.copy()
garment = (lab == SHIRT) | (lab == SHORTS) | (lab == SOCKS)
k = np.ones((5, 5), np.uint8)
skin_clean = cv2.morphologyEx(skinc.astype(np.uint8), cv2.MORPH_OPEN, k)
skin_clean = cv2.morphologyEx(skin_clean, cv2.MORPH_CLOSE, np.ones((9, 9), np.uint8)).astype(bool)
lab2[garment & skin_clean] = SKIN
lab = lab2

# ---------------------------------------------------------------------------
# 3) logos / text / numbers: small "minority" components inside garments
# ---------------------------------------------------------------------------
cls = np.zeros((N, N), np.uint8)  # 1 dark, 2 light, 3 trim, 4 other
cls[dark] = 1
cls[light] = 2
cls[orange] = 3
cls[(cls == 0)] = 4
logo = np.zeros((N, N), bool)
# printed numbers (known positions in the source texture, 2048 px): back (upside down) + shorts
NUM_RECTS = {'back': (905, 425, 1150, 752), 'shorts': (314, 294, 392, 392)}
for (x0, y0, x1, y1) in NUM_RECTS.values():
    sub = np.zeros((N, N), bool)
    sub[y0:y1, x0:x1] = True
    logo |= sub & light
for g in (SHIRT, SHORTS):
    gm = lab == g
    # class 3 (orange-red) is included: sponsor lettering shares the trim hue, while the
    # real trim (collar, cuffs, waistband) consists of long / large components
    for c in (1, 2, 3, 4):
        m = (gm & (cls == c)).astype(np.uint8)
        n, cc, stats, _ = cv2.connectedComponentsWithStats(m, connectivity=8)
        for i in range(1, n):
            x, y, w, h, area = stats[i]
            # stripes / hoops / panels are long or large; text, digits and badges are small
            if area < 9000 and max(w, h) < 260 and not (h > 3.2 * w and h > 120) and not (w > 3.2 * h and w > 120):
                logo |= (cc == i)
# 'other' coloured pixels (sponsor red, crest) are always logo
logo |= ((cls == 4) & ((lab == SHIRT) | (lab == SHORTS)))
logo = cv2.dilate(logo.astype(np.uint8), np.ones((7, 7), np.uint8)).astype(bool) & ((lab == SHIRT) | (lab == SHORTS) | (lab == SOCKS))

# pattern channel: shirt dark stripes, shorts light accent, sock dark hoops
pattern = np.zeros((N, N), np.float32)
pattern[(lab == SHIRT) & dark] = 1.0
pattern[(lab == SHORTS) & light] = 1.0
pattern[(lab == SOCKS) & dark] = 1.0
trim = ((lab != SKIN) & (lab != BOOTS) & orange).astype(np.float32)

# fill logos in pattern / trim with the surrounding values
def inpaint(chan, mask, radius=9):
    u8 = np.clip(chan * 255.0, 0, 255).astype(np.uint8)
    out = cv2.inpaint(u8, mask.astype(np.uint8), radius, cv2.INPAINT_TELEA)
    return out.astype(np.float32) / 255.0

pattern = inpaint(pattern, logo)
trim = inpaint(trim, logo)
pattern = (pattern > 0.5).astype(np.float32)
trim = (trim > 0.5).astype(np.float32)

# ---------------------------------------------------------------------------
# 4) fabric detail: luminance normalised by the local mean of its colour class
# ---------------------------------------------------------------------------
detail = np.ones((N, N), np.float32)
classes = [dark, light, orange]
for g in (SHIRT, SHORTS, SOCKS, BOOTS):
    gm = lab == g
    for cm in classes + [~(dark | light | orange)]:
        m = (gm & cm & ~logo).astype(np.float32)
        if m.sum() < 50:
            continue
        num = cv2.GaussianBlur(Y * m, (0, 0), 24)
        den = cv2.GaussianBlur(m, (0, 0), 24) + 1e-5
        mean = num / den
        sel = gm & cm & ~logo
        detail[sel] = (Y[sel] / np.maximum(mean[sel], 0.03))
detail = np.clip(detail, 0.45, 1.45)
# smooth the class boundaries a little and fill logos
detail = cv2.medianBlur((detail / 2.0 * 255).astype(np.uint8), 3).astype(np.float32) / 255.0 * 2.0
detail = inpaint(detail / 2.0, logo, 11) * 2.0
detail[(lab == SKIN) | (lab == NONE)] = 1.0
# gentle contrast reduction (the normal map carries the folds as well)
detail = 1.0 + (detail - 1.0) * 0.85

# ---------------------------------------------------------------------------
# 5) soft masks + write
# ---------------------------------------------------------------------------
def soft(m):
    return cv2.GaussianBlur(m.astype(np.float32), (0, 0), 1.2)

sleeves = (lab == SHIRT) & sleeve_geo & (pattern > 0.5)
stripes = (pattern > 0.5) & ~sleeves
ma = np.stack([soft(lab == SHIRT), soft(lab == SHORTS), soft(lab == SOCKS), soft(lab == BOOTS)], -1)
mb = np.stack([soft(stripes), soft(trim > 0.5), np.clip(detail / 2.0, 0, 1), soft(sleeves)], -1)

def save(arr, name):
    Image.fromarray(np.clip(arr * 255.0 + 0.5, 0, 255).astype(np.uint8)).save(os.path.join(OUT, name), optimize=True)

save(ma, 'body_mask_a.png')
save(mb, 'body_mask_b.png')
# skin/base texture: logos removed from garments too (only skin/boots are used from it)
base = col.copy()
save(base, 'body_skin.png')
nrm.save(os.path.join(OUT, 'body_normal.png'), optimize=True)

# debug views
dbg = np.zeros((N, N, 3), np.float32)
pal = {SKIN: (0.9, 0.7, 0.55), SHIRT: (0.2, 0.4, 0.9), SHORTS: (0.9, 0.9, 0.2), SOCKS: (0.2, 0.9, 0.3), BOOTS: (0.9, 0.2, 0.2)}
for k_, c_ in pal.items():
    dbg[lab == k_] = c_
dbg[logo] = (1, 0, 1)
dbg[trim > 0.5] = (1, 0.5, 0)
save(cv2.resize(dbg, (1024, 1024)), 'debug_labels.png')
save(cv2.resize(np.dstack([pattern] * 3), (1024, 1024)), 'debug_pattern.png')
save(cv2.resize(np.dstack([detail / 2.0] * 3), (1024, 1024)), 'debug_detail.png')
regions = {
    # rectangles in Godot UV space (x right, y down), 'flip' = drawn rotated 180 degrees
    'back_number': {'rect': [905 / N, 425 / N, 245 / N, 327 / N], 'flip': True},
    'shorts_number': {'rect': [314 / N, 294 / N, 78 / N, 98 / N], 'flip': False},
}
json.dump(regions, open(os.path.join(OUT, 'kit_regions.json'), 'w'), indent=1)
print('kit textures written to', OUT)
