"""Tileable noise used by every shader: R broad patches, G finer patches, B vertical streaks, A grain. usage: noise.py out.png"""
import sys
import numpy as np
from PIL import Image
N = 512; rng = np.random.default_rng(11)
fx = np.fft.fftfreq(N)[None, :] * N; fy = np.fft.fftfreq(N)[:, None] * N
def field(p, lo, hi, ax=1.0, ay=1.0):
    k = np.sqrt((fx * ax) ** 2 + (fy * ay) ** 2); a = np.where((k >= lo) & (k <= hi), np.maximum(k, 1e-6) ** -p, 0)
    f = np.real(np.fft.ifft2(np.fft.fft2(rng.standard_normal((N, N))) * a)); r = f.argsort(axis=None).argsort().reshape(N, N) / (N * N - 1); return r  # rank transform: flat histogram
def soft(r): return r * 0.75 + 0.25 * (0.5 - 0.5 * np.cos(np.pi * r))
im = np.dstack([soft(field(1.7, 1, 60)), soft(field(1.35, 4, 160)), soft(field(1.2, 2, 200, 1.0, 9.0)), field(0.15, 60, 256)])
Image.fromarray((im * 255 + 0.5).astype(np.uint8), 'RGBA').save(sys.argv[1])
