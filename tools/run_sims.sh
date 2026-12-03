#!/bin/bash
# Runs several headless AI-vs-AI matches in parallel and prints a summary.
# usage: tools/run_sims.sh [half_minutes] [seeds...]
cd "$(dirname "$0")/.."
HALF=${1:-2}
shift
SEEDS=${@:-"11 7 3 21"}
OUT=${SIM_OUT:-/tmp/sims}
mkdir -p "$OUT"
GODOT=${GODOT:-/home/user/tools/godot}
i=0
for s in $SEEDS; do
  home=$(( (s * 7) % 8 )); away=$(( (s * 3 + 1) % 8 )); [ $home -eq $away ] && away=$(( (away + 1) % 8 ))
  timeout 1200 $GODOT --headless --path . -s res://tests/sim_test.gd -- $HALF $home $away $s n "$OUT/dump_$s.json" > "$OUT/sim_$s.txt" 2>&1 &
  i=$((i+1))
done
wait
for s in $SEEDS; do
  echo "== seed $s"
  grep -E "RESULT|poss |gain .*(pass|lob) |SANITY|!" "$OUT/sim_$s.txt"
done
