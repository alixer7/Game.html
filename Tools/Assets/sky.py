"""Turns a Poly Haven HDRI into what the game loads:

  <out>/Sky/<name>.jpg         panorama from just below the horizon to the zenith, square root encoded, sun removed
  <out>/Sky/<name>.bytes       prefiltered reflection cube, RGBA half floats, all mips
  prints the ambient colours to paste into Theme.cs

usage: sky.py in.hdr name outdir [sun_azimuth_deg] [target_irradiance] [clamp] [saturation] [glow]
glow = r,g,b: the glare around the brightest spot becomes haze of this colour, for skies whose moon the game draws itself
The panorama is rotated so that its sun sits at the requested azimuth (0 = +Z, 90 = +X).
"""
import struct, sys
import numpy as np
from PIL import Image

def read(path):
    b = open(path, 'rb').read(); i = b.index(b'\n\n') + 2; j = b.index(b'\n', i); dims = b[i:j].split(); h, w = int(dims[1]), int(dims[3]); p = j + 1
    out = np.empty((h, w, 4), np.uint8)
    for y in range(h):
        assert b[p] == 2 and b[p + 1] == 2; p += 4
        for c in range(4):
            x = 0; row = out[y, :, c]
            while x < w:
                n = b[p]; p += 1
                if n > 128: n -= 128; row[x:x + n] = b[p]; p += 1
                else: row[x:x + n] = np.frombuffer(b, np.uint8, n, p); p += n
                x += n
    e = out[:, :, 3].astype(np.int32); f = np.where(e == 0, 0.0, np.ldexp(1.0, e - 136)).astype(np.float32)
    return out[:, :, :3].astype(np.float32) * f[:, :, None]

def lum(a): return a @ np.array([.2126, .7152, .0722], np.float32)

def sample(img, d):
    """Bilinear lookup with u = atan2(x, z) / 2pi, v from the top."""
    h, w, _ = img.shape
    u = (np.arctan2(d[..., 0], d[..., 2]) / (2 * np.pi)) % 1.0 * w - 0.5; v = np.arccos(np.clip(d[..., 1], -1, 1)) / np.pi * h - 0.5
    x0 = np.floor(u).astype(int); y0 = np.floor(v).astype(int); fx = (u - x0)[..., None]; fy = (v - y0)[..., None]
    y1 = np.clip(y0 + 1, 0, h - 1); y0 = np.clip(y0, 0, h - 1); x1 = (x0 + 1) % w; x0 %= w
    return ((img[y0, x0] * (1 - fx) + img[y0, x1] * fx) * (1 - fy) + (img[y1, x0] * (1 - fx) + img[y1, x1] * fx) * fy)

def face_dirs(f, n):
    t = (np.arange(n) + 0.5) / n * 2 - 1; sc, tc = np.meshgrid(t, t); o = np.ones_like(sc)
    x, y, z = {0: (o, -tc, -sc), 1: (-o, -tc, sc), 2: (sc, o, tc), 3: (sc, -o, -tc), 4: (sc, -tc, o), 5: (-sc, -tc, -o)}[f]
    d = np.stack([x, y, z], -1); return d / np.linalg.norm(d, axis=-1, keepdims=True)

def half_size(a):
    h, w, _ = a.shape; return a.reshape(h // 2, 2, w // 2, 2, 3).mean((1, 3))

def main():
    src, name, out = sys.argv[1:4]
    az = float(sys.argv[4]) if len(sys.argv) > 4 else 0.0; target = float(sys.argv[5]) if len(sys.argv) > 5 else 0.42; cl = float(sys.argv[6]) if len(sys.argv) > 6 else 9.0
    a = read(src); h, w, _ = a.shape
    if len(sys.argv) > 7: g = lum(a)[..., None]; a = np.clip(g + (a - g) * float(sys.argv[7]), 0, None).astype(np.float32)
    # sun position
    small = half_size(half_size(a)); L = lum(small); y, x = np.unravel_index(np.argmax(L), L.shape); sh, sw = L.shape
    el = 90 - (y + 0.5) * 180 / sh; sx = (x + 0.5) / sw
    # Poly Haven's centre column looks along one axis; we only need the sun at 'az'
    shift = int(round((az / 360.0 - sx) * w)); a = np.roll(a, shift, axis=1)
    # cos weighted irradiance / pi on a floor
    th = (np.arange(h) + 0.5) * np.pi / h; dw = np.sin(th) * (np.pi / h) * (2 * np.pi / w)
    up = np.clip(np.cos(th), 0, None)
    med = np.median(lum(a[:h // 2])); lim = med * cl
    if len(sys.argv) > 8:
        g = np.array([float(v) for v in sys.argv[8].split(',')], np.float32); g /= lum(g); La = np.maximum(lum(a), 1e-6)[..., None]; t = np.clip(La / lim * 1.2 - 0.15, 0, 1)
        b = lim * (1 - np.exp(-La / lim)) * (a / La * (1 - t) + g * t)
    else: b = a * np.minimum(1, lim / np.maximum(lum(a), 1e-6))[..., None]
    E = (b * (dw * up)[:, None, None]).sum((0, 1)) / np.pi; k = target / lum(E); b *= k; E *= k
    side = [];
    for d in ((1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1)):
        phi = (np.arange(w) + 0.5) / w * 2 * np.pi; dx = np.sin(th)[:, None] * np.sin(phi)[None]; dz = np.sin(th)[:, None] * np.cos(phi)[None]
        c = np.clip(dx * d[0] + dz * d[2], 0, None) * (np.cos(th) > 0)[:, None]; side.append((b * (c * dw[:, None])[..., None]).sum((0, 1)) / np.pi)
    # the lower half repeats the horizon so reflections and filtering stay continuous
    hz = b[h // 2 - h // 60:h // 2].mean(0); hz = (np.cumsum(np.concatenate([hz[-w // 24:], hz, hz[:w // 24]]), 0)); n = w // 24; hz = (hz[2 * n:] - hz[:-2 * n]) / (2 * n); hz = hz[:w] if len(hz) >= w else np.pad(hz, ((0, w - len(hz)), (0, 0)), 'edge')
    for yy in range(h // 2, h):
        t = min(1.0, (yy - h // 2) / (h * 0.03)); b[yy] = b[yy] * (1 - t) + hz * t * 0.82
    # panorama: v 0 at the bottom
    lo, hi = 0.47, 1.0; y0 = int(round((1 - hi) * h)); y1 = int(round((1 - lo) * h)); pan = b[y0:y1]
    top = float(np.quantile(lum(pan), 0.9995)); rng = np.random.default_rng(1)
    pan = pan / top; pan = pan / np.maximum(1, pan.max(-1, keepdims=True))  # what is too bright keeps its hue
    enc = np.sqrt(np.clip(pan, 0, 1)) * 255 + rng.random(pan.shape[:2] + (1,)) - 0.5 + 0.0
    H = 1024; im = Image.fromarray(np.clip(enc + 0.5, 0, 255).astype(np.uint8)).resize((4096, H), Image.LANCZOS); im.save(f'{out}/Sky/{name}.jpg', quality=93, subsampling=0)
    # cube
    levels = [b]
    while levels[-1].shape[0] > 8: levels.append(half_size(levels[-1]))
    N = 128; mips = 7; blob = [struct.pack('<4sii', b'OCUB', N, mips)]; rngs = np.random.default_rng(3)
    base = levels[max(0, int(np.log2(h / (N * 2))))]
    for m in range(mips):
        s = N >> m; q = m / (mips - 1); r = (1.7 - np.sqrt(max(0, 1.7 ** 2 - 4 * 0.7 * q))) / 1.4; al = max(r * r, 1e-3)
        for f in range(6):
            d = face_dirs(f, s)
            if m == 0: c = sample(base, d)
            else:
                cnt = 192; u1 = (np.arange(cnt) + 0.5) / cnt; u2 = (np.arange(cnt) * 0.6180339887) % 1
                ct = np.sqrt((1 - u1) / (1 + (al * al - 1) * u1)); st = np.sqrt(1 - ct * ct); ph = 2 * np.pi * u2; H3 = np.stack([st * np.cos(ph), st * np.sin(ph), ct], -1)
                upv = np.where(np.abs(d[..., 1:2]) < 0.99, np.array([0, 1.0, 0]), np.array([1.0, 0, 0])); tx = np.cross(upv, d); tx /= np.linalg.norm(tx, axis=-1, keepdims=True); ty = np.cross(d, tx)
                acc = np.zeros(d.shape); wt = np.zeros(d.shape[:2] + (1,))
                lev = levels[min(len(levels) - 1, int(np.log2(h / 64)) - (1 if m < 3 else 0))] if m > 1 else levels[min(len(levels) - 1, int(np.log2(h / 256)))]
                for H1 in H3:
                    hh = tx * H1[0] + ty * H1[1] + d * H1[2]; l = 2 * (d * hh).sum(-1, keepdims=True) * hh - d; nl = np.clip((l * d).sum(-1, keepdims=True), 0, None); acc += sample(lev, l) * nl; wt += nl
                c = acc / np.maximum(wt, 1e-6)
            rgba = np.concatenate([c, np.ones(c.shape[:2] + (1,))], -1).astype('<f2'); blob.append(rgba.tobytes())
    open(f'{out}/Sky/{name}.bytes', 'wb').write(b''.join(blob))
    fm = lambda v: ', '.join(f'{q:.3f}f' for q in v)
    print(f'{name}: sun elevation {el:.1f}, panorama scale {top:.3f}, sky irradiance ({fm(E)}), +x ({fm(side[0])}) -x ({fm(side[1])}) +z ({fm(side[2])}) -z ({fm(side[3])}), horizon ({fm(hz.mean(0))})')
main()
