"""Compresses the game's textures for the phone player: ASTC with every level prepared, rows from the bottom up.

Usage: phone.py <Resources folder> <output folder>      needs: pip install astc-encoder-py pillow numpy
"""
import os, struct, sys
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from PIL import Image
from astc_encoder import ASTCConfig, ASTCContext, ASTCImage, ASTCProfile, ASTCSwizzle, ASTCType

MARK = 0x5854434F
ASTC = {4: 0x93B0, 5: 0x93B2, 6: 0x93B4, 8: 0x93B7}  # the sRGB formats follow 0x20 later
RGBA, RED, UBYTE, RGBA8, R8 = 0x1908, 0x1903, 0x1401, 0x8058, 0x8229
CLAMP_U, CLAMP_V = 1, 2


def rule(name, folder):
    """block size (0 = not compressed), sRGB, mip levels, clamping"""
    if folder == "Sky": return 5, False, False, CLAMP_V
    if name == "Font": return 0, False, False, CLAMP_U | CLAMP_V
    if name == "Noise": return 0, False, True, 0
    if name == "Water_n": return 4, False, True, 0
    if name.endswith("_n"): return 5, False, True, 0
    if name.endswith("_c"): return 6, True, True, 0
    if name == "Fx": return 4, True, True, CLAMP_U | CLAMP_V
    return 4, True, True, 0


def linear(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def gamma(c): return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.maximum(c, 1e-9) ** (1 / 2.4) - 0.055)


def levels(px, srgb, mips):
    f = px.astype(np.float32) / 255
    if srgb: f[..., :3] = linear(f[..., :3])
    yield px
    while mips and max(f.shape[:2]) > 1:
        h, w = f.shape[:2]
        if h > 1: f = (f[0::2] + f[1::2]) * 0.5
        if w > 1: f = (f[:, 0::2] + f[:, 1::2]) * 0.5
        g = f.copy()
        if srgb: g[..., :3] = gamma(g[..., :3])
        yield np.clip(np.rint(g * 255), 0, 255).astype(np.uint8)


def convert(job):
    path, out, name, folder = job
    block, srgb, mips, flags = rule(name, folder)
    im = Image.open(path)
    single = name == "Font"
    px = np.asarray(im.convert("L" if single else "RGBA"))[::-1]
    if single: px = px[..., None]
    h, w = px.shape[:2]
    chain, coder = [], None
    if block:
        config = ASTCConfig(ASTCProfile.LDR_SRGB if srgb else ASTCProfile.LDR, block, block, 1, 45)
        coder = ASTCContext(config)
    for level in levels(px, srgb, mips):
        data = np.ascontiguousarray(level).tobytes()
        if coder:
            image = ASTCImage(ASTCType.U8, level.shape[1], level.shape[0], data=data)
            data = coder.compress(image, ASTCSwizzle.from_str("RGBA"))
        chain.append(data)
    if block: internal, fmt = ASTC[block] + (0x20 if srgb else 0), 0
    else: internal, fmt = (R8, RED) if single else (RGBA8, RGBA)
    with open(os.path.join(out, name + ".tex"), "wb") as f:
        f.write(struct.pack("<8i", MARK, internal, fmt, UBYTE, w, h, len(chain), flags))
        for data in chain:
            f.write(struct.pack("<i", len(data)) + data + b"\0" * (-len(data) % 4))
    return name, sum(map(len, chain))


def main():
    source, out = sys.argv[1], sys.argv[2]
    os.makedirs(out, exist_ok=True)
    jobs = []
    for folder in ("Textures", "Sky", "UI"):
        for file in sorted(os.listdir(os.path.join(source, folder))):
            name, ext = os.path.splitext(file)
            path, target = os.path.join(source, folder, file), os.path.join(out, name + ".tex")
            if ext not in (".jpg", ".png"): continue
            newest = max(os.path.getmtime(path), os.path.getmtime(__file__))
            if not os.path.exists(target) or os.path.getmtime(target) < newest: jobs.append((path, out, name, folder))
    total = 0
    with ProcessPoolExecutor(max_workers=3) as pool:
        for name, size in pool.map(convert, jobs): total += size
    print(f"{len(jobs)} textures converted, {total / 1e6:.1f} MB")


if __name__ == "__main__": main()
