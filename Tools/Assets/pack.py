"""Packs a downloaded material into the two maps the shaders read.

  <name>_c.jpg  colour (sRGB), levels optionally normalised to a mean so tints in Theme.cs behave predictably
  <name>_n.jpg  normal x, normal y, roughness (linear)

usage: pack.py outdir size name colour normal roughness [mean_luminance] [normal_gain]
"""
import sys
import numpy as np
from PIL import Image
out, size, name, cf, nf, rf = sys.argv[1:7]; size = int(size)
mean = float(sys.argv[7]) if len(sys.argv) > 7 else 0; gain = float(sys.argv[8]) if len(sys.argv) > 8 else 1
lin = lambda c: np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4); srgb = lambda c: np.where(c <= 0.0031308, c * 12.92, 1.055 * np.clip(c, 0, None) ** (1 / 2.4) - 0.055)
load = lambda f, m: np.asarray(Image.open(f).convert(m).resize((size, size), Image.LANCZOS), np.float32) / 255
if cf != '-':
    c = load(cf, 'RGB')
    if mean > 0: l = lin(c); c = np.clip(srgb(l * (mean / (l @ np.array([.2126, .7152, .0722])).mean())), 0, 1)
    Image.fromarray((c * 255 + 0.5).astype(np.uint8)).save(f'{out}/{name}_c.jpg', quality=90, subsampling=0)
if nf != '-':
    n = load(nf, 'RGB')[..., :2] * 2 - 1; n = np.clip(n * gain, -1, 1); r = load(rf, 'L')
    o = np.dstack([n[..., 0] * 0.5 + 0.5, n[..., 1] * 0.5 + 0.5, r]); Image.fromarray((o * 255 + 0.5).astype(np.uint8)).save(f'{out}/{name}_n.jpg', quality=93, subsampling=0)
