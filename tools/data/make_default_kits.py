#!/usr/bin/env python3
"""Generates kit textures for the teams of the default database (tools/data/make_default_db.py).

The original data has no kits for these fictional teams, so each kit is the original referee kit
(media/objects/players/textures/referee_kit.*: the kit_template UV layout in two shades) recoloured:
the light shade (shirt) takes one team colour, the dark shade (collar trim, shorts, socks) the other.
Home kit = color1 shirt / color2 shorts, away kit = the other way round.

Writes <out dir>/<team id>_kit_01.png and _kit_02.png, i.e. what TeamData's kit_url ("images_teams/<id>")
resolves to under databases/default/.

usage: make_default_kits.py <referee_kit image> <database.sqlite> <out dir>
"""

import os
import sqlite3
import sys

from PIL import Image


def parse_color(text):
    return tuple(int(float(v)) for v in text.split(","))


def recolor(template, light, dark):
    out = Image.new("RGBA", template.size)
    src = template.load()
    dst = out.load()
    w, h = template.size
    for y in range(h):
        for x in range(w):
            r, g, b, a = src[x, y]
            if r == 0 and g == 0 and b == 0:
                dst[x, y] = (0, 0, 0, a)
                continue
            # referee kit: (41, 141, 25) shirt, (42, 90, 34) trim/shorts/socks; keep any shading relative to them
            if g > 115:
                base, shade = light, g / 141.0
            else:
                base, shade = dark, g / 90.0
            dst[x, y] = tuple(max(0, min(255, int(c * shade))) for c in base) + (a,)
    return out


def main():
    template_path, db_path, out_dir = sys.argv[1:4]
    os.makedirs(out_dir, exist_ok=True)
    template = Image.open(template_path).convert("RGBA")
    db = sqlite3.connect(db_path)
    for team_id, kit_url, color1, color2 in db.execute("select id, kit_url, color1, color2 from teams"):
        c1, c2 = parse_color(color1), parse_color(color2)
        name = os.path.basename(kit_url)
        recolor(template, c1, c2).convert("RGB").save(os.path.join(out_dir, name + "_kit_01.png"))
        recolor(template, c2, c1).convert("RGB").save(os.path.join(out_dir, name + "_kit_02.png"))


if __name__ == "__main__":
    main()
