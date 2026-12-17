#!/bin/bash
# Usage: tools/shot.sh <scene> [extra user args...]
# Runs a scene with the Vulkan Mobile renderer on a virtual display (software GPU).
SCENE="$1"; shift
cd "$(dirname "$0")/.." || exit 1
timeout ${SHOT_TIMEOUT:-300} xvfb-run -a -s "-screen 0 1600x900x24" godot --path . --resolution ${RES:-1280x720} "$SCENE" -- "$@" 2>&1 | grep -vE "ALSA|alsa|audio_driver|All audio drivers|at: init_output_device|at: initialize \(servers/audio|^\s*$"
