#!/usr/bin/env bash
# Builds the C++ reference harness from the ORIGINAL upstream sources and regenerates the golden
# data used by tests/Core.Tests.
#
#   tools/reference/build.sh            # fetch upstream (pinned commits), build, write tests/golden/*
#
# Requirements: git, g++ (C++11), Boost headers (Ubuntu: apt-get install libboost-dev).
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$HERE/../.." && pwd)"
UP="$HERE/.upstream"
OUT="$HERE/build"
GOLDEN="$REPO/tests/golden"

GPF_URL=https://github.com/BazkieBumpercar/GameplayFootball
GPF_COMMIT=2387eae9ccef1ad1f2144e1acce01893d273aeb6
BLUNTED_URL=https://github.com/BazkieBumpercar/Blunted2
BLUNTED_COMMIT=9b77fd5015f8eb4a65061ec130d597e7d0a7ef42
# The original data package (properlydecent.com) is offline; google-research/football ships the same
# public-domain animation data. Used only as test fixtures until the League Soccer assets are imported.
GRF_URL=https://github.com/google-research/football
GRF_COMMIT=3d9e754720a95621bba6475c4d3b0d56fe919014
GRF_DATA=third_party/gfootball_engine/data/media/animations
FIXTURES="$REPO/tests/fixtures/animations"

fetch() {
  local name="$1" url="$2" commit="$3"
  if [ ! -d "$UP/$name/.git" ]; then
    git clone --quiet "$url" "$UP/$name"
  fi
  git -C "$UP/$name" checkout --quiet "$commit"
}

fetch_sparse() {
  local name="$1" url="$2" commit="$3" path="$4"
  if [ ! -d "$UP/$name/.git" ]; then
    git clone --quiet --filter=blob:none --no-checkout "$url" "$UP/$name"
    git -C "$UP/$name" sparse-checkout set "$path"
  fi
  git -C "$UP/$name" checkout --quiet "$commit"
}

# Extract one function definition (2-space indented, inside a namespace) verbatim.
extract_ns() {
  local file="$1" signature="$2"
  awk -v sig="  $signature" 'index($0, sig) == 1 { p = 1 } p { print } p && /^  }$/ { exit }' "$file"
}

# Extract one top-level function definition verbatim: from the line starting with $2 up to and
# including the first line that is exactly "}" (the original uses 2-space indentation, so the
# closing brace of a top-level function is the only unindented "}").
extract() {
  local file="$1" signature="$2"
  awk -v sig="$signature" 'index($0, sig) == 1 { p = 1 } p { print } p && /^}/ { exit }' "$file"
}

mkdir -p "$UP" "$OUT" "$GOLDEN"
fetch GameplayFootball "$GPF_URL" "$GPF_COMMIT"
fetch Blunted2 "$BLUNTED_URL" "$BLUNTED_COMMIT"
fetch_sparse football "$GRF_URL" "$GRF_COMMIT" "$GRF_DATA"

B="$UP/Blunted2/src"
G="$UP/GameplayFootball/src"

# -ffp-contract=off: no fused multiply-add, so results are plain IEEE single/double arithmetic.
CXX="${CXX:-g++}"
CXXFLAGS=(-std=c++11 -O2 -ffp-contract=off -w
          -I "$HERE/stubs" -I "$B" -I "$OUT"
          -include "$HERE/stubs/libc_semantics.hpp")
MATH_SRCS=("$B/base/math/vector3.cpp" "$B/base/math/quaternion.cpp" "$B/base/math/matrix3.cpp"
           "$B/base/math/matrix4.cpp" "$B/base/math/bluntmath.cpp" "$HERE/stubs/log_stub.cpp")

{
  extract "$G/onthepitch/ball.cpp" "void Ball::SetRotation(radian x, radian y, radian z, float bias) {"
  echo
  extract "$G/onthepitch/ball.cpp" "BallSpatialInfo Ball::CalculatePrediction() {"
} > "$OUT/ball_extracted.inc"
grep -q "Ball::CalculatePrediction" "$OUT/ball_extracted.inc" || { echo "extraction failed" >&2; exit 1; }

"$CXX" "${CXXFLAGS[@]}" "$HERE/math_ref.cpp" "${MATH_SRCS[@]}" -o "$OUT/math_ref" -lpthread
"$CXX" "${CXXFLAGS[@]}" "$HERE/ball_ref.cpp" "${MATH_SRCS[@]}" -o "$OUT/ball_ref" -lpthread

# ---- animation loader: original animation.cpp with only Animation::Apply removed (needs the scene graph)
mkdir -p "$OUT/anim/animationextensions"
awk 'index($0, "  void Animation::Apply(") == 1 { skip = 1 } !skip { print } skip && /^  }$/ { skip = 0 }' \
  "$B/utils/animation.cpp" > "$OUT/anim/animation.cpp"
grep -v 'scene/scene3d/node.hpp' "$B/utils/animation.hpp" | grep -v 'void Apply(' \
  | sed 's|#include "defines.hpp"|#include "defines.hpp"\n#include <cstring>\n#include "base/log.hpp"\n#include "base/math/vector3.hpp"|' > "$OUT/anim/animation.hpp"
cp "$B/utils/animationextensions/"*.hpp "$B/utils/animationextensions/"*.cpp "$OUT/anim/animationextensions/"
{
  echo '#include "base/utils.hpp"'
  echo '#include "base/log.hpp"'
  echo '#include "base/math/vector3.hpp"'
  echo 'namespace blunted {'
  for sig in "void tokenize(" "std::string file_to_string(" "void file_to_vector(" "std::string int_to_str(" \
             "std::string real_to_str(" "std::string GetStringFromVector(" "Vector3 GetVectorFromString("; do
    extract_ns "$B/base/utils.cpp" "$sig"
  done
  echo '}'
} > "$OUT/utils_extracted.cpp"

"$CXX" "${CXXFLAGS[@]}" -I "$OUT/anim" "$HERE/anim_ref.cpp" "$OUT/anim/animation.cpp" \
  "$OUT/anim/animationextensions/footballanimationextension.cpp" "$B/utils/xmlloader.cpp" \
  "$OUT/utils_extracted.cpp" "${MATH_SRCS[@]}" -o "$OUT/anim_ref" -lpthread

# fixtures: every animation file of the original data set
rm -rf "$FIXTURES"
mkdir -p "$FIXTURES"
cp -r "$UP/football/$GRF_DATA/." "$FIXTURES/"
cat > "$FIXTURES/README.md" <<'EOT'
Test fixtures only: the original Gameplay Football animation data (public domain), as redistributed in
google-research/football (third_party/gfootball_engine/data/media/animations, Apache License 2.0).
Regenerated by tools/reference/build.sh. The game itself will import the League Soccer assets.
EOT
ANIMS=$(cd "$FIXTURES" && find . -type f \( -name '*.anim' -o -name '*.anim.util' \) | sed 's|^\./||' | LC_ALL=C sort)

"$OUT/math_ref" > "$GOLDEN/math.txt"
"$OUT/ball_ref" > "$GOLDEN/ball.txt"
# shellcheck disable=SC2086
"$OUT/anim_ref" "$FIXTURES" $ANIMS | gzip -9n > "$GOLDEN/anim.txt.gz"

echo "golden data written:"
wc -l "$GOLDEN"/*.txt
ls -l "$GOLDEN"/*.gz
