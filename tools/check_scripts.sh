#!/bin/bash
# Parses every GDScript in the project and reports errors (with file:line).
GODOT=${GODOT:-/home/user/tools/godot}
PROJ=$(cd "$(dirname "$0")/.." && pwd)
cd "$PROJ"
FAIL=0
for f in $(find scripts tests -name '*.gd' | sort); do
  out=$(timeout 60 "$GODOT" --headless --path "$PROJ" --check-only -s "res://$f" 2>&1 | grep -A1 -E "SCRIPT ERROR|Parse Error|Compile Error" | grep -oE "(Parse Error: .*|Compile Error: .*|res://[^)]*)" | paste - - | sort -u)
  if [ -n "$out" ]; then echo "== $f"; echo "$out" | head -12; FAIL=1; fi
done
[ $FAIL = 0 ] && echo "all scripts OK"
exit $FAIL
