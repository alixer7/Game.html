#!/usr/bin/env bash
# Builds the C++ reference harness from the ORIGINAL upstream sources and regenerates the golden
# data used by tests/Core.Tests.
#
#   tools/reference/build.sh            # fetch upstream (pinned commits), build, write tests/golden/*
#
# Requirements: git, g++ and clang++ (C++11), Boost (Ubuntu: apt-get install clang libboost-dev libboost-filesystem-dev
# libboost-thread-dev).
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
GRF_MEDIA=third_party/gfootball_engine/data/media
FIXTURE_DATA="$REPO/tests/fixtures/data"          # mirrors the game's data directory (media/...)
FIXTURES="$FIXTURE_DATA/media/animations"

fetch() {
  local name="$1" url="$2" commit="$3"
  if [ ! -d "$UP/$name/.git" ]; then
    git clone --quiet "$url" "$UP/$name"
  fi
  git -C "$UP/$name" checkout --quiet "$commit"
}

fetch_sparse() {
  local name="$1" url="$2" commit="$3"; shift 3
  if [ ! -d "$UP/$name/.git" ]; then
    git clone --quiet --filter=blob:none --no-checkout "$url" "$UP/$name"
  fi
  git -C "$UP/$name" sparse-checkout set --no-cone "$@"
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
fetch_sparse football "$GRF_URL" "$GRF_COMMIT" \
  "/$GRF_MEDIA/animations/" \
  "/$GRF_MEDIA/objects/players/*.object" "/$GRF_MEDIA/objects/players/models/" "/$GRF_MEDIA/objects/players/hairstyles/" \
  "/$GRF_MEDIA/objects/balls/*.object" "/$GRF_MEDIA/objects/balls/*.ase"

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

# fixtures: the original animation data + player/ball models (no textures), same layout as the game data
rm -rf "$REPO/tests/fixtures/animations" "$FIXTURE_DATA"
mkdir -p "$FIXTURE_DATA/media/objects"
cp -r "$UP/football/$GRF_MEDIA/animations" "$FIXTURE_DATA/media/"
cp -r "$UP/football/$GRF_MEDIA/objects/players" "$UP/football/$GRF_MEDIA/objects/balls" "$FIXTURE_DATA/media/objects/"
cat > "$FIXTURE_DATA/README.md" <<'EOT'
Test fixtures only: original Gameplay Football data (public domain) as redistributed in google-research/football
(third_party/gfootball_engine/data/media, Apache License 2.0): all animations and the player/ball models (.object/.ase),
no textures; plus databases/default/database.sqlite, a small database with fictional teams generated by
tools/data/make_default_db.py. Regenerated by tools/reference/build.sh. The game itself will import the League
Soccer assets.
EOT
python3 "$REPO/tools/data/make_default_db.py" "$FIXTURE_DATA/databases/default/database.sqlite"
ANIMS=$(cd "$FIXTURES" && find . -type f \( -name '*.anim' -o -name '*.anim.util' \) | sed 's|^\./||' | LC_ALL=C sort)

"$OUT/math_ref" > "$GOLDEN/math.txt"
"$OUT/ball_ref" > "$GOLDEN/ball.txt"
# shellcheck disable=SC2086
"$OUT/anim_ref" "$FIXTURES" $ANIMS | gzip -9n > "$GOLDEN/anim.txt.gz"

# ---- phase 2: engine mirror = ORIGINAL sources for scene graph, loaders, Animation (incl. Apply) and
#      AnimCollection + small stubs for the renderer/system plumbing (tools/reference/engine_stubs)
ENG="$OUT/eng"
rm -rf "$ENG"
mkdir -p "$ENG"
copy_b() { for f in "$@"; do mkdir -p "$ENG/$(dirname "$f")"; cp "$B/$f" "$ENG/$f"; done; }
copy_b base/math/bluntmath.hpp base/math/bluntmath.cpp base/math/vector3.hpp base/math/vector3.cpp \
       base/math/quaternion.hpp base/math/quaternion.cpp base/math/matrix3.hpp base/math/matrix3.cpp \
       base/math/matrix4.hpp base/math/matrix4.cpp libs/fastapprox.h \
       base/geometry/aabb.hpp base/geometry/aabb.cpp base/geometry/line.hpp base/geometry/line.cpp \
       base/geometry/plane.hpp base/geometry/plane.cpp base/geometry/triangle.hpp base/geometry/triangle.cpp \
       base/geometry/trianglemeshutils.hpp base/geometry/trianglemeshutils.cpp \
       base/properties.hpp base/properties.cpp base/utils.hpp \
       types/spatial.hpp types/spatial.cpp types/refcounted.hpp types/refcounted.cpp types/lockable.hpp \
       types/observer.hpp types/observer.cpp types/command.hpp types/interpreter.hpp types/subject.hpp \
       types/resource.hpp types/material.hpp types/loader.hpp types/singleton.hpp \
       scene/object.hpp scene/object.cpp scene/scene3d/node.hpp scene/scene3d/node.cpp \
       scene/objects/geometry.hpp scene/objects/geometry.cpp \
       scene/resources/geometrydata.hpp scene/resources/geometrydata.cpp \
       utils/objectloader.hpp utils/objectloader.cpp utils/xmlloader.hpp utils/xmlloader.cpp \
       loaders/aseloader.hpp loaders/aseloader.cpp utils/animation.hpp utils/animation.cpp \
       utils/animationextensions/animationextension.hpp \
       utils/animationextensions/footballanimationextension.hpp utils/animationextensions/footballanimationextension.cpp
mkdir -p "$ENG/onthepitch/player/humanoid"
cp "$G/onthepitch/player/humanoid/animcollection.hpp" "$G/onthepitch/player/humanoid/animcollection.cpp" "$ENG/onthepitch/player/humanoid/"
cp -r "$HERE/engine_stubs/." "$ENG/"
cp "$HERE/stubs/base/log.hpp" "$ENG/base/log.hpp"
{
  for sig in "s_treeentry::~s_treeentry() {" "s_tree *tree_load(const std::string asefile) {" "s_tree *tree_readblock(std::ifstream &datafile) {" \
             "const s_treeentry *treeentry_find(const s_tree *tree, const std::string needle) {" \
             "const s_tree *tree_find(const s_tree *tree, const std::string needle) {" "std::string stringchomp(std::string input, char chomp) {" \
             "void tokenize(" "std::string file_to_string(" "void file_to_vector(" "std::string int_to_str(" "std::string real_to_str(" \
             "std::string GetStringFromVector(" "Vector3 GetVectorFromString(" "Quaternion GetQuaternionFromString(const std::string &quatString) {"; do
    extract_ns "$B/base/utils.cpp" "$sig"
  done
} > "$ENG/utils_extracted.inc"
extract "$G/utils.cpp" "int GetVelocityID(e_Velocity velo, bool treatDribbleAsWalk) {" > "$ENG/gpf_utils_extracted.inc"
extract "$G/gamedefines.cpp" "void GetVertexColors(std::map<Vector3, Vector3> &colorCoords) {" > "$ENG/gpf_gamedefines_extracted.inc"
{
  echo '// generated by build.sh from the original src/gamedefines.hpp (constants and enums, verbatim)'
  echo '#ifndef _HPP_GAMEDEFINES'
  echo '#define _HPP_GAMEDEFINES'
  echo '#include "defines.hpp"'
  echo '#include "base/math/vector3.hpp"'
  echo '#include "base/properties.hpp"'
  echo 'using namespace blunted;'
  grep -E '^const (float|int|unsigned int|bool) ' "$G/gamedefines.hpp"
  echo 'typedef std::deque<int> DataSet;'
  for e in e_Side e_Velocity e_FunctionType e_TouchType; do
    awk -v e="enum $e {" 'index($0, e) == 1 { p = 1 } p { print } p && /^};/ { exit }' "$G/gamedefines.hpp"
  done
  echo 'void GetVertexColors(std::map<Vector3, Vector3> &colorCoords);'
  echo '#endif'
} > "$ENG/gamedefines.hpp"

ENG_SRCS=()
while IFS= read -r f; do ENG_SRCS+=("$f"); done < <(cd "$ENG" && find . -name '*.cpp' | LC_ALL=C sort)
(cd "$ENG" && "$CXX" -std=c++11 -O2 -ffp-contract=off -w -I . -include "$HERE/stubs/libc_semantics.hpp" \
   "${ENG_SRCS[@]}" "$HERE/stubs/log_stub.cpp" "$HERE/harness_support.cpp" "$HERE/scene_ref.cpp" \
   -o "$OUT/scene_ref" -lboost_filesystem -lboost_thread -lpthread)
(cd "$FIXTURE_DATA" && "$OUT/scene_ref") | gzip -9n > "$GOLDEN/scene.txt.gz"

# ---- skinned fullbody model: PrepareFullbodyModel/UpdateFullbodyModel verbatim from humanoidbase.cpp
H="$G/onthepitch/player/humanoid/humanoidbase.hpp"
{
  for st in "struct Joint {" "struct WeightedBone {" "struct WeightedVertex {" "struct FloatArray {" "struct AnimApplyBuffer {"; do
    awk -v sig="$st" 'index($0, sig) == 1 { p = 1 } p { print } p && /^};/ { exit }' "$H"
  done
} > "$ENG/humanoidbase_structs.inc"
{
  extract "$G/onthepitch/player/humanoid/humanoidbase.cpp" "void HumanoidBase::PrepareFullbodyModel(std::map<Vector3, Vector3> &colorCoords) {"
  extract "$G/onthepitch/player/humanoid/humanoidbase.cpp" "void HumanoidBase::UpdateFullbodyModel(bool updateSrc) {"
} > "$ENG/humanoidbase_fullbody.inc"
ENG_LIB_SRCS=()
for f in "${ENG_SRCS[@]}"; do ENG_LIB_SRCS+=("$f"); done
(cd "$ENG" && "$CXX" -std=c++11 -O2 -ffp-contract=off -w -I . -include "$HERE/stubs/libc_semantics.hpp" \
   "${ENG_LIB_SRCS[@]}" "$HERE/stubs/log_stub.cpp" "$HERE/harness_support.cpp" "$HERE/fullbody_ref.cpp" \
   -o "$OUT/fullbody_ref" -lboost_filesystem -lboost_thread -lpthread)
(cd "$FIXTURE_DATA" && "$OUT/fullbody_ref") | gzip -9n > "$GOLDEN/fullbody.txt.gz"

# ---- phase 3: the humanoid = ORIGINAL humanoidbase.cpp, humanoid.cpp, humanoid_utils.cpp, mentalimage.cpp (+ the
#      engine mirror above); match/team/player/ball surroundings are stubs (tools/reference/humanoid_stubs) driven by
#      scripted scenarios (humanoid_ref.cpp). Built with clang++ (the Android NDK compiler): C++ leaves the evaluation
#      order of function arguments unspecified, GCC evaluates right-to-left, clang (and C#) left-to-right, which
#      matters for e.g. Vector3(random(), random(), random()) in GetShotVector.
HUM="$OUT/hum"
HS="$G/onthepitch/player/humanoid"
rm -rf "$HUM"
cp -r "$ENG" "$HUM"
cp "$HS/humanoidbase.hpp" "$HS/humanoidbase.cpp" "$HS/humanoid.hpp" "$HS/humanoid.cpp" \
   "$HS/humanoid_utils.hpp" "$HS/humanoid_utils.cpp" "$HUM/onthepitch/player/humanoid/"
mkdir -p "$HUM/onthepitch/AIsupport"
cp "$G/onthepitch/AIsupport/mentalimage.hpp" "$G/onthepitch/AIsupport/mentalimage.cpp" "$HUM/onthepitch/AIsupport/"
cp "$G/utils.hpp" "$HUM/utils.hpp"
grep -v 'SDL' "$G/gamedefines.hpp" > "$HUM/gamedefines.hpp"   # full original minus the SDL key table
cp -r "$HERE/humanoid_stubs/." "$HUM/"
cp "$OUT/ball_extracted.inc" "$HUM/"
extract "$G/onthepitch/player/playerbase.cpp" "float PlayerBase::GetLastTouchBias(int decay_ms, unsigned long time_ms) {" > "$HUM/playerbase_extracted.inc"
{
  extract "$G/onthepitch/match.cpp" "const MentalImage *Match::GetMentalImage(int history_ms) {"
  extract "$G/onthepitch/match.cpp" "void Match::UpdateLatestMentalImageBallPredictions() {"
} > "$HUM/match_extracted.inc"
{
  awk 'index($0, "template <> TemporalValue<Quaternion>::TemporalValue() {") == 1 { p = 1 } p { print } p && index($0, "template class TemporalSmoother<int>;") == 1 { exit }' "$G/utils.cpp"
  extract "$G/gamedefines.cpp" "e_FunctionType StringToFunctionType(const std::string &fun) {"
} > "$HUM/gpf_humanoid_extracted.inc"
for inc in playerbase_extracted.inc match_extracted.inc gpf_humanoid_extracted.inc; do
  [ -s "$HUM/$inc" ] || { echo "extraction failed: $inc" >&2; exit 1; }
done
grep -q "TemporalSmoother<int>" "$HUM/gpf_humanoid_extracted.inc" || { echo "extraction failed: TemporalSmoother" >&2; exit 1; }
HUM_SRCS=()
while IFS= read -r f; do HUM_SRCS+=("$f"); done < <(cd "$HUM" && find . -name '*.cpp' | LC_ALL=C sort)
(cd "$HUM" && "${CLANGXX:-clang++}" -std=c++11 -O2 -ffp-contract=off -w -Wno-c++11-narrowing -I . -include "$HERE/stubs/libc_semantics.hpp" \
   "${HUM_SRCS[@]}" "$HERE/stubs/log_stub.cpp" "$HERE/harness_support.cpp" "$HERE/humanoid_ref.cpp" \
   -o "$OUT/humanoid_ref" -lboost_filesystem -lboost_thread -lpthread)
(cd "$FIXTURE_DATA" && "$OUT/humanoid_ref") | gzip -9n > "$GOLDEN/humanoid.txt.gz"

# ---- phases 4 + 5: a full match = the ORIGINAL ball, team, teamAIcontroller, referee, officials, humangamer, player,
#      playerbase, playerofficial, controllers + strategies, AIfunctions, mentalimage, humanoid, data classes, the
#      Blunted2 database wrapper over the bundled SQLite 3.7.3 and libhungarian. Match functions are extracted verbatim
#      from match.cpp; the constructor and the put cycle (graphics/GUI/sound/scheduler) are written in match_ref.cpp.
#      Graphics, GUI and sound headers are stand-ins (tools/reference/match_stubs). The test database is
#      tests/fixtures/data/databases/default/database.sqlite (tools/data/make_default_db.py).
MAT="$OUT/mat"
MATOBJ="$OUT/matobj"
rm -rf "$MAT" "$MATOBJ"
mkdir -p "$MATOBJ"
cp -r "$HUM" "$MAT"
rm -f "$MAT/onthepitch/match.hpp" "$MAT/onthepitch/team.hpp" "$MAT/onthepitch/ball.hpp" \
      "$MAT/onthepitch/player/player.hpp" "$MAT/onthepitch/player/playerbase.hpp" \
      "$MAT/onthepitch/player/controller/icontroller.hpp" "$MAT/onthepitch/AIsupport/AIfunctions.hpp" \
      "$MAT/ball_extracted.inc" "$MAT/playerbase_extracted.inc" "$MAT/match_extracted.inc" "$MAT/main.hpp"
cp "$G/onthepitch/match.hpp" "$G/onthepitch/ball.hpp" "$G/onthepitch/ball.cpp" "$G/onthepitch/team.hpp" "$G/onthepitch/team.cpp" \
   "$G/onthepitch/teamAIcontroller.hpp" "$G/onthepitch/teamAIcontroller.cpp" "$G/onthepitch/referee.hpp" "$G/onthepitch/referee.cpp" \
   "$G/onthepitch/officials.hpp" "$G/onthepitch/officials.cpp" "$G/onthepitch/humangamer.hpp" "$G/onthepitch/humangamer.cpp" "$MAT/onthepitch/"
cp "$G/onthepitch/player/player.hpp" "$G/onthepitch/player/player.cpp" "$G/onthepitch/player/playerbase.hpp" "$G/onthepitch/player/playerbase.cpp" \
   "$G/onthepitch/player/playerofficial.hpp" "$G/onthepitch/player/playerofficial.cpp" "$MAT/onthepitch/player/"
mkdir -p "$MAT/onthepitch/player/controller" "$MAT/data" "$MAT/misc" "$MAT/hid" "$MAT/libs/sqlite3"
cp -r "$G/onthepitch/player/controller/." "$MAT/onthepitch/player/controller/"
cp "$G/onthepitch/AIsupport/AIfunctions.hpp" "$G/onthepitch/AIsupport/AIfunctions.cpp" "$MAT/onthepitch/AIsupport/"
cp "$G/data/"*.hpp "$G/data/"*.cpp "$MAT/data/"
cp "$G/misc/hungarian.h" "$G/misc/hungarian.c" "$MAT/misc/"
cp "$G/misc/sqlite3.h" "$MAT/libs/sqlite3/"
cp "$G/hid/ihidevice.hpp" "$MAT/hid/"
cp "$B/utils/database.hpp" "$B/utils/database.cpp" "$MAT/utils/"
cp -r "$HERE/match_stubs/." "$MAT/"
{
  for sig in "void Match::SetRandomSunParams() {" "void Match::UpdateControllerSetup() {" "void Match::SpamMessage(const std::string &msg, int time_ms) {" \
             "Player *Match::GetPlayer(int playerID) {" "void Match::GetAllTeamPlayers(" "void Match::GetActiveTeamPlayers(" "void Match::GetOfficialPlayers(" \
             "const MentalImage *Match::GetMentalImage(" "void Match::UpdateLatestMentalImageBallPredictions() {" "void Match::ResetSituation(" \
             "void Match::SetMatchPhase(" "signed int Match::GetBestPossessionTeamID() {" "void Match::GameOver() {" "void Match::UpdateIngameCamera() {" \
             "void Match::Process() {" "bool Match::CheckForGoal(" "void Match::CalculateBestPossessionTeamID() {" "void Match::CheckHumanoidCollisions() {" \
             "void Match::CheckHumanoidCollision(" "void Match::CheckBallCollisions() {" "void Match::FollowCamera(" "boost::intrusive_ptr<Node> Match::GetDynamicNode() {"; do
    out=$(extract "$G/onthepitch/match.cpp" "$sig")
    [ -n "$out" ] || { echo "extraction failed: $sig" >&2; exit 1; }
    printf '%s\n\n' "$out"
  done
} > "$MAT/match_extracted.inc"
{
  for sig in "float GetQuantizedDirectionBias() {" "void QuantizeDirection(Vector3 &inputDirection, float bias) {" \
             "float CalculateStat(float baseStat, float profileStat, float age, e_DevelopmentCurveType developmentCurveType) {"; do
    out=$(extract "$G/utils.cpp" "$sig"); [ -n "$out" ] || { echo "extraction failed: $sig" >&2; exit 1; }; printf '%s\n\n' "$out"
  done
  for sig in "std::string GetRoleName(e_PlayerRole playerRole) {" "e_PlayerRole GetRoleFromString(const std::string &roleString) {"; do
    out=$(extract "$G/gamedefines.cpp" "$sig"); [ -n "$out" ] || { echo "extraction failed: $sig" >&2; exit 1; }; printf '%s\n\n' "$out"
  done
} > "$MAT/gpf_match_extracted.inc"
"${CLANG:-clang}" -O1 -w -c "$G/misc/sqlite3.c" -o "$MATOBJ/sqlite3.o" -DSQLITE_THREADSAFE=0 -DSQLITE_OMIT_LOAD_EXTENSION
"${CLANG:-clang}" -O2 -w -c "$MAT/misc/hungarian.c" -o "$MATOBJ/hungarian.o"
(cd "$MAT" && { find . -name '*.cpp' | LC_ALL=C sort; printf '%s\n' "$HERE/stubs/log_stub.cpp" "$HERE/harness_support.cpp" "$HERE/match_extracted.cpp" "$HERE/match_ref.cpp"; } |
   xargs -P "$(nproc)" -I{} sh -c 'o="$0/$(echo "$1" | tr "/." "__").o"; '"${CLANGXX:-clang++}"' -std=c++11 -O2 -ffp-contract=off -w -Wno-c++11-narrowing -DHARNESS_HAS_SOUND -I . -include "$2/stubs/libc_semantics.hpp" -c "$1" -o "$o"' "$MATOBJ" {} "$HERE")
"${CLANGXX:-clang++}" "$MATOBJ"/*.o -o "$OUT/match_ref" -lboost_filesystem -lboost_thread -lpthread -ldl
# (the harness opens the database read-write, as the game does; it only reads)
# AI vs AI (goal kicks, free kick); human (scripted gamepad) vs AI twice (goal, corners, free kick, throw-ins)
(cd "$FIXTURE_DATA" && "$OUT/match_ref" 1 2 2024 18000 200) | gzip -9n > "$GOLDEN/match_1_2_2024.txt.gz"
(cd "$FIXTURE_DATA" && "$OUT/match_ref" 2 1 7 18000 200 -1) | gzip -9n > "$GOLDEN/match_2_1_7_human.txt.gz"
(cd "$FIXTURE_DATA" && "$OUT/match_ref" 2 1 99 18000 200 -1) | gzip -9n > "$GOLDEN/match_2_1_99_human.txt.gz"

echo "golden data written:"
wc -l "$GOLDEN"/*.txt
ls -l "$GOLDEN"/*.gz
