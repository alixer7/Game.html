# Development Checklist — Guardian of Al-Qamar

Persistent progress log so work can resume accurately after interruptions.
Legend: `[x]` done & tested · `[~]` implemented, needs more testing/polish · `[ ]` not started

## Environment / toolchain (container)
- Godot 4.7.2-stable (official, SHA512 verified) at `/opt/godot`, symlinked as `godot`.
  Downloaded from the official SourceForge mirror (GitHub releases blocked by network policy).
- Android export templates 4.7.2 in `~/.local/share/godot/export_templates/4.7.2.stable/`.
- Minimal Android SDK layout at `/opt/android-sdk` (Ubuntu `apksigner`, `adb`, `zipalign`).
- Keystores in `/opt/keys` (debug + release; release password only passed through env vars, never committed).
- Rendering tests: `tools/shot.sh <scene> --args` (Xvfb + Mesa lavapipe Vulkan, Mobile renderer).
- Class reference XML for 4.7.2 dumped at `/opt/godot/docs/doc/classes` (`godot --doctool`).

## Stage 1 — Foundations
- [x] Project skeleton, autoloads (Events, Settings, WorldClock, Assets, Audio, Game), input map in code
- [x] ClayMesh procedural builder (rounded boxes, ellipsoids, capsules, lathes, tubes, extrusions, leaves; wobble; baked AO)
- [x] Clay shader (derivative bump from 3D noise, rest-space for skinned meshes, gloss/glow/sway per vertex)
- [x] Realistic sky shader (single-scattering atmosphere, clouds, stars, Milky Way, phased moon, sun)
- [x] SkyRig: physical sun colour + art-directed ambient/fog gradients, moonlight, golden-hour slowdown
- [x] Android APK export pipeline validated (signed v2/v3, arm64)

## Stage 2 — Characters, animation, player, camera, touch
- [ ] Humanoid skeleton definition + body archetypes
- [ ] Skinned clay body + outfits generator
- [ ] Animation library (pose DSL, IK-solved gait baking, combat moves)
- [ ] AnimationTree setup (locomotion blend, action one-shot, upper-body layer)
- [ ] Foot IK modifier
- [ ] Player controller + third-person camera
- [ ] Touch controls (joystick, camera drag, buttons) + keyboard/gamepad

## Stage 3 — Combat & AI
- [ ] Combatant component (HP / stamina / posture, states)
- [ ] Attack data, combos, directional attacks, heavy/charged, feints, kick
- [ ] Block / parry / counter / dodge
- [ ] Swept blade hit detection, hit reactions, lock-on
- [ ] Juice: hitstop, shake, sparks, sounds
- [ ] Enemy archetypes + utility AI + combat director (attack tokens)
- [ ] AI-vs-AI automated duel test

## Stage 4/5 — Art kit & open world
- [ ] Architecture kit, props, vegetation
- [ ] World layout (districts, roads, landmarks), terrain, water
- [ ] Chunk streaming (MultiMesh, collisions, navigation), far LOD

## Stage 6 — Population & mounts
- [ ] Crowd manager, schedules, reactions
- [ ] Horse & camel

## Stage 7 — Missions
- [ ] Mission system, story, dynamic events, arrests, city defense

## Stage 8 — UI & audio
- [ ] HUD, menus, settings, layout editor, map, save/load
- [ ] SFX, ambience, music

## Stage 9 — Release
- [ ] Tests, optimisation, APK, ZIP, docs, report

## Notes / decisions
- Forward axis for all characters/animals is -Z, right is +X, up is +Y. North = -Z.
- All skeleton rest rotations are identity; animations are rotation tracks (+ hips position)
  so one library drives every body archetype (Skeleton3D.motion_scale scales hips motion).
- Ambient/fog are art-directed gradients (pure single scattering made the zenith too dark).
