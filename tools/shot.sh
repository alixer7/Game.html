#!/bin/bash
# Usage: tools/shot.sh <scene> [extra user args...]
# Runs a scene with the Vulkan Mobile renderer on a virtual display (software GPU).
# Aborts early when a script error is printed (instead of hanging until the timeout).
SCENE="$1"; shift
cd "$(dirname "$0")/.." || exit 1
TAG="shot_$$_$RANDOM"
timeout ${SHOT_TIMEOUT:-240} xvfb-run -a -s "-screen 0 1600x900x24" godot ${GODOT_ARGS} --path . --resolution ${RES:-1280x720} "$SCENE" -- "--tag=$TAG" "$@" 2>&1 \
	| grep --line-buffered -vE "ALSA|alsa|audio_driver|All audio drivers|at: init_output_device|at: initialize \(servers/audio|^\s*$" \
	| while IFS= read -r line; do
		echo "$line"
		case "$line" in
			*"SCRIPT ERROR"*|*"Parse Error"*|*"Compile Error"*)
				if [ -z "$KEEP_ON_ERROR" ]; then
					sleep 0.5
					pkill -f -- "--tag=$TAG" >/dev/null 2>&1
				fi
				;;
		esac
	done
