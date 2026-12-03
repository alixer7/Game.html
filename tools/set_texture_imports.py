#!/usr/bin/env python3
"""Sets Godot import parameters for the project's textures (VRAM compression, mipmaps,
normal maps, no alpha-border fixing for data masks). Run, then `godot --headless --import`."""
import os, re, sys

PROJ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
RULES = [
    # (regex on file name, params)
    (r'body_mask_[ab]\.png$', {'compress/mode': 2, 'compress/high_quality': 'true', 'mipmaps/generate': 'true', 'process/fix_alpha_border': 'false', 'detect_3d/compress_to': 0}),
    (r'_normal\.png$', {'compress/mode': 2, 'compress/high_quality': 'true', 'compress/normal_map': 1, 'mipmaps/generate': 'true', 'detect_3d/compress_to': 0}),
    (r'digits\.png$', {'compress/mode': 0, 'mipmaps/generate': 'true', 'process/fix_alpha_border': 'false', 'detect_3d/compress_to': 0}),
    (r'hair_.*\.png$', {'compress/mode': 2, 'mipmaps/generate': 'true', 'process/fix_alpha_border': 'true', 'detect_3d/compress_to': 0}),
    (r'(body_skin|head_.*_color|crowd.*|stand.*|board.*)\.png$', {'compress/mode': 2, 'mipmaps/generate': 'true', 'detect_3d/compress_to': 0}),
]


def apply(path, params):
    txt = open(path).read()
    for k, v in params.items():
        pat = re.compile(r'^%s=.*$' % re.escape(k), re.M)
        if pat.search(txt):
            txt = pat.sub('%s=%s' % (k, v), txt)
        else:
            txt = txt.replace('[params]\n', '[params]\n\n%s=%s\n' % (k, v), 1)
    open(path, 'w').write(txt)


n = 0
for root, dirs, files in os.walk(os.path.join(PROJ, 'assets')):
    for f in files:
        if not f.endswith('.png.import'):
            continue
        name = f[:-7]
        for rx, params in RULES:
            if re.search(rx, name):
                apply(os.path.join(root, f), params)
                n += 1
                break
print('updated', n, 'import files')
