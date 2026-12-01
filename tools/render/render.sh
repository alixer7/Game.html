#!/usr/bin/env bash
# Renders screenshots of a match played by the ported C# Core, using the original data (stadium, players, ball,
# textures) and the original in-game camera. Not Unity: a three.js viewer (viewer/index.html) in headless Chromium.
#
#   tools/render/render.sh <out dir> <team1> <team2> <seed> <human side -1|0|1> <step>[,<step>...] [mobile]
#   mobile: phone preview (3120 x 1440, modern gameplay profile, touch controls and the control overlay drawn)
#
# Needs: the full public data (tools/reference/.upstream/gfdata, see below), dotnet 8, python3 + Pillow, node +
# playwright with Chromium.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$HERE/../.." && pwd)"
OUTDIR="$(mkdir -p "$1" && cd "$1" && pwd)"; shift
GFDATA="$REPO/tools/reference/.upstream/gfdata"
BUILD="$HERE/build"

# the original data as redistributed by google-research/football (public domain data, Apache-2.0 packaging)
if [ ! -d "$GFDATA/media" ]; then
  tmp="$REPO/tools/reference/.upstream/football-full"
  [ -d "$tmp/.git" ] || git clone --quiet --filter=blob:none --no-checkout https://github.com/google-research/football "$tmp"
  git -C "$tmp" sparse-checkout set --no-cone /third_party/gfootball_engine/data
  git -C "$tmp" checkout --quiet 3d9e754720a95621bba6475c4d3b0d56fe919014
  cp -r "$tmp/third_party/gfootball_engine/data" "$GFDATA"
fi

# data dir = original media + the default database and its generated kits
mkdir -p "$BUILD/data/databases/default/images_teams"
ln -sfn "$GFDATA/media" "$BUILD/data/media"
python3 "$REPO/tools/data/make_default_db.py" "$BUILD/data/databases/default/database.sqlite"
KIT_TEMPLATE=$(ls "$GFDATA/media/objects/players/textures/"referee_kit.* | head -1)
[ -f "$BUILD/data/databases/default/images_teams/1_kit_01.png" ] || \
  python3 "$REPO/tools/data/make_default_kits.py" "$KIT_TEMPLATE" "$BUILD/data/databases/default/database.sqlite" "$BUILD/data/databases/default/images_teams"

# the generic pitch-side boards (the original boards show real companies; the game uses these instead)
python3 "$REPO/tools/data/make_default_adboards.py" "$BUILD/data/databases/default/adboards" >/dev/null

# textures for the browser: every image as <file name without extension>.png (the original names resources by file name)
mkdir -p "$BUILD/tex"
if [ ! -f "$BUILD/tex/.done" ]; then
  python3 - "$GFDATA/media" "$BUILD/data/databases/default/images_teams" "$BUILD/tex" <<'PY'
import os, sys
from PIL import Image
out = sys.argv[-1]
for root in sys.argv[1:-1]:
    for d, _, files in os.walk(root):
        for f in files:
            base, ext = os.path.splitext(f)
            if ext.lower() not in ('.bmp', '.png', '.jpg', '.jpeg', '.tga'):
                continue
            target = os.path.join(out, base + '.png')
            if os.path.exists(target):
                continue
            im = Image.open(os.path.join(d, f))
            if im.mode not in ('RGB', 'RGBA'):
                im = im.convert('RGBA')
            if max(im.size) > 1024:
                im.thumbnail((1024, 1024))
            im.save(target)
PY
  touch "$BUILD/tex/.done"
fi

mkdir -p "$BUILD/tex" && cp "$BUILD/data/databases/default/adboards/"*.png "$BUILD/tex/"

# three.js
[ -f "$HERE/viewer/three.module.min.js" ] || (cd "$HERE/viewer" && npm pack three@0.160.0 --silent >/dev/null && \
  tar xzf three-0.160.0.tgz package/build/three.module.min.js && mv package/build/three.module.min.js . && rm -rf package three-0.160.0.tgz)

# play the match and export the frames
FRAMES="$BUILD/frames"
rm -rf "$FRAMES"; mkdir -p "$FRAMES"
dotnet run -c Release --project "$HERE/RenderExport/RenderExport.csproj" -- "$BUILD/data" "$FRAMES" "$@"
cp "$FRAMES"/pitch_0*.png "$BUILD/tex/"

# render
MOBILE_FLAG=""
for a in "$@"; do [ "$a" = "mobile" ] && MOBILE_FLAG="--mobile"; done
node "$HERE/shoot.js" "$HERE/viewer" "$BUILD" "$FRAMES" "$OUTDIR" $MOBILE_FLAG
