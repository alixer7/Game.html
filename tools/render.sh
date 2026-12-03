#!/bin/bash
# Runs Godot with a real (software Vulkan, lavapipe) renderer under a virtual X display.
#   tools/render.sh <SceneTree script> [script args...]
# Used for screenshot tests on machines without a GPU.
GODOT=${GODOT:-/home/user/tools/godot}
PROJ=$(cd "$(dirname "$0")/.." && pwd)
export VK_ICD_FILENAMES=${VK_ICD_FILENAMES:-/opt/lavapipe/lvp_icd.json}
unset VK_DRIVER_FILES
export LP_NUM_THREADS=${LP_NUM_THREADS:-4}
SCRIPT=$1; shift
DISP=:$((90 + RANDOM % 9))
Xvfb $DISP -screen 0 1920x1080x24 >/dev/null 2>&1 &
XPID=$!
sleep 1
DISPLAY=$DISP timeout ${TIMEOUT:-600} "$GODOT" --path "$PROJ" --rendering-driver vulkan --rendering-method ${METHOD:-mobile} --resolution ${RES:-1600x720} -s "$SCRIPT" -- "$@"
RC=$?
kill $XPID 2>/dev/null
exit $RC
