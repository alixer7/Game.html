#!/usr/bin/env bash
# Rebuilds every soldier animation clip (Unity Humanoid FBX) from the mocap sources.
#   ROCKETBOX=<microsoft-rocketbox checkout>  CMU=<cmu-mocap BVH data dir>  OUT=<dir>  bash build_anims.sh
# Frame ranges for CMU are SOURCE frames (120 fps). --loop MIN MAX searches the best seamless cycle (30 fps frames).
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
RB="${ROCKETBOX:?}/Assets/Animations/all_animations_max_motextr_static"
RBM="${ROCKETBOX:?}/Assets/Animations/all_animations_max_motextr_xy"   # locomotion, motion extracted (in place)
CMU="${CMU:?}"
OUT="${OUT:?}"
mkdir -p "$OUT"
run() { blender -b -noaudio --python "$HERE/anim_blender.py" -- "$@" 2>&1 | grep -E "^(LOOP|CLIP)|Error" | tr '\n' ' '; echo; }
jobs=(
# name               source                                 options
"A_Idle              $RB/m_idle_neutral_01.max.fbx           --start 1 --end 240"
"A_IdleLook          $RB/m_idle_look_around_01.max.fbx"
"A_Walk              $RBM/m_walk_neutral.max.fbx              --loop 26 44"
"A_WalkFast          $RBM/m_walk_fast_01.max.fbx              --loop 24 40"
"A_Jog               $RBM/m_run_slow_01.max.fbx               --loop 16 30"
"A_Run               $RBM/m_run_neutral.max.fbx               --loop 16 28"
"A_Sprint            $RBM/m_run_fast_01.max.fbx               --loop 14 26"
"A_WalkInjured       $RBM/m_walk_bruised.max.fbx              --loop 28 60"
"A_RunInjured        $RBM/m_run_injured.max.fbx               --loop 18 40"
"A_CrouchIdle        $RB/m_crouch_idle.max.fbx"
"A_WalkBack          $CMU/136/136_25.bvh  --start 400 --end 1100 --loop 26 44"
"A_StrafeLeft        $CMU/141/141_33.bvh  --start 150 --end 500  --loop 24 48"
"A_CrouchWalk        $CMU/136/136_09.bvh  --start 433 --end 1080 --loop 26 52"
"A_CrouchWalkBack    $CMU/136/136_11.bvh  --start 300 --end 1200 --loop 26 52"
"A_CrouchStrafeRight $CMU/139/139_14.bvh  --start 217 --end 505  --loop 24 48"
"A_Jump              $CMU/016/16_05.bvh   --start 100 --end 300"
"A_JumpInPlace       $CMU/013/13_39.bvh   --start 140 --end 300"
"A_Vault             $CMU/127/127_25.bvh  --start 30  --end 230"
"A_Climb             $CMU/141/141_07.bvh  --start 60  --end 300"
"A_Ladder            $CMU/013/13_33.bvh   --start 300 --end 760  --loop 28 64"
"A_DeathForward      $CMU/090/90_16.bvh   --start 440 --end 640"
"A_DeathBackward     $CMU/090/90_18.bvh   --start 60  --end 300"
"A_ProneIdle         $CMU/140/140_01.bvh  --start 20  --end 200"
"A_ProneToStand      $CMU/140/140_01.bvh  --start 250 --end 560"
)
ONLY="${ONLY:-}"
printf '%s\n' "${jobs[@]}" | while read -r name src rest; do
  if [ -n "$ONLY" ] && ! echo " $ONLY " | grep -q " $name "; then continue; fi
  echo -n "$name: "; run "$src" "$OUT/$name.fbx" "$name" $rest
done
