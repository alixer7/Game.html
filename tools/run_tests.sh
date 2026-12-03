#!/bin/bash
# Runs the whole headless test suite and prints a pass / fail summary.
#   tools/run_tests.sh            (quick: 1-minute halves)
#   HALF=4 tools/run_tests.sh     (longer matches)
cd "$(dirname "$0")/.."
GODOT=${GODOT:-/home/user/tools/godot}
HALF=${HALF:-1}
OUT=${OUT:-/tmp/kora_tests}
mkdir -p "$OUT"
fail=0

run() {  # name, expected marker, command...
  local name=$1 marker=$2; shift 2
  "$@" > "$OUT/$name.log" 2>&1
  if grep -q "$marker" "$OUT/$name.log" && ! grep -q "SCRIPT ERROR" "$OUT/$name.log"; then
    echo "PASS  $name"
  else
    echo "FAIL  $name   (see $OUT/$name.log)"
    grep -E "SCRIPT ERROR|  ! |PROBLEMS" "$OUT/$name.log" | head -5
    fail=1
  fi
}

run scripts   "all scripts OK" bash tools/check_scripts.sh
run physics   "PHYSICS OK"     timeout 300 $GODOT --headless --path . -s res://tests/physics_test.gd
run dribble   "DRIBBLE OK"     timeout 300 $GODOT --headless --path . -s res://tests/dribble_test.gd
run passing   "PASSING OK"     timeout 300 $GODOT --headless --path . -s res://tests/pass_test.gd
run keeper    "KEEPER OK"      timeout 300 $GODOT --headless --path . -s res://tests/keeper_test.gd
run touch     "TOUCH OK"       timeout 300 $GODOT --headless --path . -s res://tests/touch_test.gd
run controls  "CONTROLS OK"    timeout 600 $GODOT --headless --path . -s res://tests/controls_test.gd
run setpieces "SET PIECES OK"  timeout 900 $GODOT --headless --path . -s res://tests/setpiece_test.gd -- 6 3
run ui_flow   "UI FLOW OK"     timeout 600 $GODOT --headless --fixed-fps 60 --path . -s res://tests/ui_flow_test.gd
run human     "HUMAN TEST OK"  timeout 900 $GODOT --headless --fixed-fps 60 --path . -s res://tests/human_test.gd -- $HALF 4
for s in 11 7; do
  run "sim_$s" "SANITY OK" timeout 900 $GODOT --headless --path . -s res://tests/sim_test.gd -- $HALF $((s % 12)) $(((s + 5) % 12)) $s
done
grep -h "RESULT" "$OUT"/sim_*.log
exit $fail
