#!/usr/bin/env python3
"""Converts downloaded CC0 PBR texture sets (Poly Haven: diff / nor_gl / arm, ambientCG: Color / NormalGL / Roughness / AO)
into the project's URP maps: T_<Key>_BaseColor.jpg, T_<Key>_Normal.png, T_<Key>_MetalSmooth.png
(R metallic, G ambient occlusion, B 0, A smoothness - also valid as a URP terrain-layer mask map).
  python3 env_textures.py <downloads_env_dir> <out_dir>"""
import os, sys, glob
import numpy as np
from PIL import Image
SRC, OUT = sys.argv[1], sys.argv[2]
SETS = {  # key -> (source folder, kind)
    "Wall_PlasterBrick": ("tex/plaster_brick_01", "ph"), "Wall_PlasterDamaged": ("tex/damaged_plaster", "ph"),
    "Wall_ConcreteBlock": ("tex/concrete_block_wall", "ph"), "Wall_Stone": ("tex/castle_brick_07", "ph"),
    "Concrete": ("tex/chipped_concrete", "ph"), "Wood": ("tex/brown_planks_05", "ph"), "Metal": ("tex/rusty_corrugated_iron", "ph"),
    "Roof": ("tex/grey_roof_tiles", "ph"), "Paving": ("tex/brick_pavement", "ph"),
    "Ground_Grass": ("tex/leafy_grass", "ph"), "Ground_Forest": ("tex/forrest_ground_01", "ph"), "Ground_Dirt": ("tex/dirt", "ph"),
    "Ground_Mud": ("tex/brown_mud_02", "ph"), "Ground_Gravel": ("tex/gravel", "ph"), "Ground_Dry": ("tex/dry_ground_01", "ph"),
    "Rock": ("tex/rock_face", "ph"), "Sandbag": ("acg/Fabric045", "acg"),
}
def first(d, pats):
    for p in pats:
        m = sorted(glob.glob(os.path.join(d, p)))
        if m: return m[0]
    return None
for key, (folder, kind) in SETS.items():
    d = os.path.join(SRC, folder)
    if kind == "ph":
        diff, nrm, arm = first(d, ["*_Diffuse_*", "*_diff_*"]), first(d, ["*_nor_gl_*"]), first(d, ["*_arm_*"])
        rough = ao = None
    else:
        diff, nrm = first(d, ["*_Color.jpg"]), first(d, ["*_NormalGL.jpg"])
        rough, ao, arm = first(d, ["*_Roughness.jpg"]), first(d, ["*_AmbientOcclusion.jpg"]), None
    if diff is None: print("missing", key); continue
    o = os.path.join(OUT, key); os.makedirs(o, exist_ok=True)
    im = Image.open(diff).convert("RGB"); size = im.size
    im.save(os.path.join(o, f"T_{key}_BaseColor.jpg"), quality=90)
    if nrm: Image.open(nrm).convert("RGB").resize(size).save(os.path.join(o, f"T_{key}_Normal.png"), optimize=True)
    ms = np.zeros((size[1], size[0], 4), np.uint8); ms[..., 1] = 255; ms[..., 3] = 60
    if arm:
        a = np.asarray(Image.open(arm).convert("RGB").resize(size)); ms[..., 0] = a[..., 2]; ms[..., 1] = a[..., 0]; ms[..., 3] = 255 - a[..., 1]
    else:
        if rough: ms[..., 3] = 255 - np.asarray(Image.open(rough).convert("L").resize(size))
        if ao: ms[..., 1] = np.asarray(Image.open(ao).convert("L").resize(size))
    Image.fromarray(ms, "RGBA").save(os.path.join(o, f"T_{key}_MetalSmooth.png"), optimize=True)
    print("tex", key)
