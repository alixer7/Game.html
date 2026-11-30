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

fetch() {
  local name="$1" url="$2" commit="$3"
  if [ ! -d "$UP/$name/.git" ]; then
    git clone --quiet "$url" "$UP/$name"
  fi
  git -C "$UP/$name" checkout --quiet "$commit"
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

"$OUT/math_ref" > "$GOLDEN/math.txt"
"$OUT/ball_ref" > "$GOLDEN/ball.txt"

echo "golden data written:"
wc -l "$GOLDEN"/*.txt
