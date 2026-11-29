#!/usr/bin/env python3
"""Downloads CC0 assets from Poly Haven (https://polyhaven.com, licence CC0) through its public API.
  polyhaven_fetch.py model   <asset_id> <res: 1k|2k|4k> <out_dir>      -> glTF + textures
  polyhaven_fetch.py texture <asset_id> <res> <out_dir> [maps...]      -> jpg/png maps (Diffuse nor_gl Rough AO arm Displacement)
  polyhaven_fetch.py hdri    <asset_id> <res> <out_dir>                -> .hdr
Writes <out_dir>/<asset_id>.source.json with author/licence metadata (used for ASSET_LICENSES.md)."""
import json, os, sys, urllib.request

API = "https://api.polyhaven.com"
def get(url):
    with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "asset-pipeline"}), timeout=120) as r:
        return r.read()
def save(url, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    if not os.path.exists(path):
        open(path, "wb").write(get(url))
    return path

kind, aid, res, out = sys.argv[1:5]
maps = sys.argv[5:]
files = json.loads(get(f"{API}/files/{aid}"))
info = json.loads(get(f"{API}/info/{aid}"))
meta = {"id": aid, "name": info.get("name"), "authors": info.get("authors"), "licence": "CC0 1.0",
        "source": f"https://polyhaven.com/a/{aid}", "resolution": res}
if kind == "model":
    g = files["gltf"][res]["gltf"]
    save(g["url"], os.path.join(out, os.path.basename(g["url"])))
    for rel, f in g.get("include", {}).items(): save(f["url"], os.path.join(out, rel))
elif kind == "texture":
    for m in (maps or ["Diffuse", "nor_gl", "Rough", "AO", "Displacement"]):
        if m not in files: continue
        fmts = files[m][res]
        f = fmts.get("jpg") or fmts.get("png")
        ext = "jpg" if "jpg" in fmts else "png"
        save(f["url"], os.path.join(out, f"{aid}_{m}_{res}.{ext}"))
elif kind == "hdri":
    f = files["hdri"][res]["hdr"]; save(f["url"], os.path.join(out, f"{aid}_{res}.hdr"))
json.dump(meta, open(os.path.join(out, f"{aid}.source.json"), "w"), indent=1)
print("OK", kind, aid, res, out)
