"""Writes a tileable water normal map: xy = slope, b = height. usage: water.py out.jpg [size]"""
import sys
import numpy as np
from PIL import Image
out = sys.argv[1]; n = int(sys.argv[2]) if len(sys.argv) > 2 else 512
rng = np.random.default_rng(7); k = np.fft.fftfreq(n, 1 / n); kx, ky = np.meshgrid(k, k); m = np.hypot(kx, ky); m[0, 0] = 1
# wind sea: energy falls off with wave number, waves run mostly along +x
wind = np.clip((kx / m) ** 2 * 0.75 + 0.25, 0, 1); amp = np.where((m > 2.5) & (m < 90), m ** -1.55, 0) * wind
f = np.fft.ifft2(amp * np.exp(2j * np.pi * rng.random((n, n))) * n * n).real; f /= f.std()
f = -np.abs(f * 0.6 + 0.5) ** 0.85 * 0.8 + f * 0.35  # pointed crests
gx = np.roll(f, -1, 1) - np.roll(f, 1, 1); gy = np.roll(f, -1, 0) - np.roll(f, 1, 0); s = 2.2 / max(gx.std(), gy.std()) * 0.12
h = (f - f.min()) / (f.max() - f.min()); nrm = np.dstack([-gx * s, gy * s, np.ones_like(f)]); nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True)
Image.fromarray((np.dstack([nrm[..., 0] * .5 + .5, nrm[..., 1] * .5 + .5, h]) * 255 + .5).astype(np.uint8)).save(out, quality=93, subsampling=0)
print('height mean', h.mean(), 'slope std', (gx * s).std())
