#!/bin/bash
# Parse/compile-checks GDScript files (errors about autoload identifiers are ignored).
cd "$(dirname "$0")/.." || exit 1
FILES=${@:-$(find src tests -name "*.gd")}
fail=0
for f in $FILES; do
	out=$(timeout 60 godot --headless --check-only --script "$f" 2>&1 | grep -E "Parse Error|Compile Error" | grep -vE "Identifier not found: (Assets|Game|Settings|Events|WorldClock|Audio)$|Failed to compile depended scripts")
	if [ -n "$out" ]; then
		echo "== $f"; echo "$out"; fail=1
	fi
done
[ $fail = 0 ] && echo "all scripts OK"
exit $fail
