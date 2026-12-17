class_name HumanoidAnims
extends RefCounted
## The shared humanoid animation library: IK-baked locomotion cycles, sword
## combat moves (IK hands driven by blade paths, planted IK feet, root motion),
## reactions and civilian actions. Built once (or loaded from a baked file).

const B = preload("res://src/characters/anim/anim_bake.gd")
const LIB_PATH := "res://generated/anims/humanoid.res"

## Locomotion gaits. Every cycle is baked with length 1.0 s; playback rate =
## speed / stride where stride = v * T (reference rig, scaled by leg length).
const GAITS := {
	"walk": {"v": 1.35, "T": 0.92, "duty": 0.6},
	"walk_f": {"v": 1.2, "T": 0.85, "duty": 0.6, "width": -0.02, "sway": 0.026, "roll": 6.0, "yaw": 5.0, "arm_swing": 14.0, "arm_out": 9.0},
	"walk_elder": {"v": 0.85, "T": 1.1, "duty": 0.66, "swing_h": 0.05, "lean": 14.0, "drop": 0.05, "arm_swing": 9.0, "elbow": 25.0, "heel_pitch": 6.0, "toe_pitch": -15.0, "head_bob": 1.0, "knee_out": 0.2},
	"jog": {"v": 3.0, "T": 0.64, "duty": 0.38, "swing_h": 0.13, "bob": 0.028, "bob_sign": -1.0, "drop": 0.035, "lean": 7.0, "yaw": 9.0, "roll": 3.0, "sway": 0.008, "arm_swing": 32.0, "arm_out": 9.0, "elbow": 62.0, "elbow_var": 15.0, "heel_pitch": 10.0, "toe_pitch": -35.0, "heel_off": 0.4, "head_bob": 1.5},
	"run": {"v": 4.6, "T": 0.54, "duty": 0.3, "swing_h": 0.21, "bob": 0.035, "bob_sign": -1.0, "drop": 0.055, "lean": 12.0, "yaw": 11.0, "roll": 3.0, "sway": 0.005, "arm_swing": 44.0, "arm_out": 11.0, "elbow": 80.0, "elbow_var": 15.0, "heel_pitch": 4.0, "toe_pitch": -40.0, "heel_off": 0.3, "head_bob": 1.5},
	"sprint": {"v": 6.4, "T": 0.46, "duty": 0.27, "swing_h": 0.28, "bob": 0.04, "bob_sign": -1.0, "drop": 0.075, "lean": 17.0, "yaw": 12.0, "roll": 3.0, "sway": 0.004, "arm_swing": 58.0, "arm_out": 12.0, "elbow": 88.0, "elbow_var": 10.0, "heel_pitch": 0.0, "toe_pitch": -45.0, "heel_off": 0.2, "head_bob": 1.0},
}
## Combat footwork (sword guard upper body).
const COMBAT_GAITS := {
	"guard_fwd": {"v": 1.3, "T": 0.72, "duty": 0.58, "swing_h": 0.06, "drop": 0.07, "lean": 4.0, "yaw": 3.0, "roll": 2.0, "sway": 0.01, "heel_pitch": 8.0, "toe_pitch": -18.0, "stagger": 0.14, "foot_yaw_r": -30.0, "foot_yaw_l": 10.0, "hips_yaw0": -12.0, "width": 0.03},
	"guard_back": {"v": 1.2, "T": 0.72, "duty": 0.6, "dir": Vector2(0, 1), "swing_h": 0.06, "drop": 0.07, "lean": 2.0, "yaw": 3.0, "roll": 2.0, "sway": 0.01, "heel_pitch": 4.0, "toe_pitch": -10.0, "stagger": 0.14, "foot_yaw_r": -30.0, "foot_yaw_l": 10.0, "hips_yaw0": -12.0, "width": 0.03},
	"strafe_l": {"v": 1.2, "T": 0.6, "duty": 0.56, "dir": Vector2(-1, 0), "swing_h": 0.06, "drop": 0.075, "lean": 3.0, "yaw": 0.0, "roll": 2.0, "sway": 0.0, "heel_pitch": 3.0, "toe_pitch": -10.0, "stagger": 0.14, "foot_yaw_r": -30.0, "foot_yaw_l": 10.0, "hips_yaw0": -12.0, "width": 0.07, "phase_off": 0.45},
	"strafe_r": {"v": 1.2, "T": 0.6, "duty": 0.56, "dir": Vector2(1, 0), "swing_h": 0.06, "drop": 0.075, "lean": 3.0, "yaw": 0.0, "roll": 2.0, "sway": 0.0, "heel_pitch": 3.0, "toe_pitch": -10.0, "stagger": 0.14, "foot_yaw_r": -30.0, "foot_yaw_l": 10.0, "hips_yaw0": -12.0, "width": 0.07, "phase_off": 0.55},
}

## Frame data for actions (seconds): hit = active window of the blade, combo =
## earliest time the next attack may start, end = when control returns.
const META := {
	"atk_l1": {"hit": [0.17, 0.31], "combo": 0.3, "end": 0.56, "reach": 1.55, "dir": "r2l"},
	"atk_l2": {"hit": [0.13, 0.27], "combo": 0.28, "end": 0.54, "reach": 1.55, "dir": "l2r"},
	"atk_l3": {"hit": [0.26, 0.4], "combo": 0.5, "end": 0.78, "reach": 1.75, "dir": "down"},
	"atk_lt": {"hit": [0.14, 0.26], "combo": 0.3, "end": 0.52, "reach": 1.85, "dir": "thrust"},
	"atk_h1": {"hit": [0.42, 0.58], "combo": 0.75, "end": 1.0, "reach": 1.8, "dir": "r2l"},
	"atk_h2": {"hit": [0.4, 0.55], "combo": 0.72, "end": 0.95, "reach": 2.3, "dir": "thrust"},
	"atk_h3": {"hit": [0.48, 0.62], "combo": 0.85, "end": 1.1, "reach": 1.9, "dir": "down"},
	"kick": {"hit": [0.2, 0.32], "combo": 0.45, "end": 0.6, "reach": 1.3, "dir": "kick"},
	"parry": {"active": [0.0, 0.2], "end": 0.38},
	"riposte": {"hit": [0.09, 0.2], "end": 0.45, "reach": 2.0, "dir": "thrust"},
	"block_hit": {"end": 0.3},
	"parried": {"end": 0.85},
	"guard_break": {"end": 1.0},
	"dodge_b": {"iframes": [0.02, 0.26], "end": 0.42},
	"dodge_l": {"iframes": [0.02, 0.26], "end": 0.42},
	"dodge_r": {"iframes": [0.02, 0.26], "end": 0.42},
	"dodge_f": {"iframes": [0.05, 0.45], "end": 0.68},
	"hit_f": {"end": 0.42}, "hit_b": {"end": 0.42}, "hit_l": {"end": 0.42}, "hit_r": {"end": 0.42},
	"stagger": {"end": 0.9}, "knockdown": {"end": 1.1}, "getup": {"end": 1.05},
	"death": {"end": 1.4}, "surrender": {"end": 1.0}, "arrested": {"end": 1.2},
	"draw": {"event": 0.24, "end": 0.5}, "sheath": {"event": 0.32, "end": 0.55},
	"ride_slash_l": {"hit": [0.22, 0.38], "end": 0.7, "reach": 1.9},
	"ride_slash_r": {"hit": [0.22, 0.38], "end": 0.7, "reach": 1.9},
	"wave": {"end": 1.6}, "cheer": {"end": 1.6}, "point": {"end": 1.3},
}

static var _lib: AnimationLibrary

static func library() -> AnimationLibrary:
	if _lib:
		return _lib
	if ResourceLoader.exists(LIB_PATH):
		_lib = load(LIB_PATH)
		if _lib and _lib.has_animation("atk_l1") and _lib.has_animation("ride_idle"):
			return _lib
	_lib = build()
	return _lib

static func gait_stride(gait_name: String) -> float:
	var gp: Dictionary = GAITS.get(gait_name, COMBAT_GAITS.get(gait_name, {}))
	return float(gp.get("v", 1.35)) * float(gp.get("T", 1.0))

# -----------------------------------------------------------------------------
# Stance & sword poses (reference rig, root space, -Z forward)
# -----------------------------------------------------------------------------
const STANCE := {
	"_fl": Vector3(-0.17, 0, -0.16), "_flr": Vector3(0, 10, 0),
	"_fr": Vector3(0.2, 0, 0.15), "_frr": Vector3(0, -34, 0),
	"_hips": Vector3(0, -0.075, 0.01), "hips": Vector3(-4, -14, 0),
	"spine": Vector3(-3, 7, 0), "chest": Vector3(-3, 8, 0), "neck": Vector3(2, -1, 0), "head": Vector3(3, -1, 0),
	"clavicle_R": Vector3(0, 0, 2), "clavicle_L": Vector3(0, 0, -2),
}
const GUARD_HANDS := {
	"_hr": Vector3(0.21, 1.03, -0.33), "_hrb": Vector3(-0.12, 0.62, -0.77), "_hre": Vector3(0, -0.78, -0.62), "_hrp": Vector3(0.6, -0.7, 0.4),
	"_hl": Vector3(-0.13, 1.06, -0.25), "_hlb": Vector3(0.35, 0.75, -0.55), "_hle": Vector3(0.6, -0.2, -0.75), "_hlp": Vector3(-0.6, -0.7, 0.3),
}

static func guard_spec() -> Dictionary:
	return B.merge(STANCE, GUARD_HANDS)

static func g(over: Dictionary) -> Dictionary:
	## Guard pose with overrides.
	return B.merge(guard_spec(), over)

static func feet(dz_l: float, dz_r: float, lift_l := 0.0, lift_r := 0.0, dx_l := 0.0, dx_r := 0.0) -> Dictionary:
	var st := STANCE
	return {"_fl": (st._fl as Vector3) + Vector3(dx_l, 0, dz_l), "_flr": (st._flr as Vector3) + Vector3(0, 0, lift_l),
		"_fr": (st._fr as Vector3) + Vector3(dx_r, 0, dz_r), "_frr": (st._frr as Vector3) + Vector3(0, 0, lift_r)}

static func hands_l(pos: Vector3, thumb := Vector3(0.35, 0.75, -0.55)) -> Dictionary:
	return {"_hl": pos, "_hlb": thumb}

# -----------------------------------------------------------------------------
static func build() -> AnimationLibrary:
	var lib := AnimationLibrary.new()
	var t0 := Time.get_ticks_msec()
	var guard_q := B.pose_once(guard_spec())
	var upper_guard := {}
	for k in B.UPPER_BONES:
		if guard_q.has(k):
			upper_guard[k] = guard_q[k]
	# --- locomotion ------------------------------------------------------------
	for gname in GAITS:
		lib.add_animation(gname, B.bake_gait(GAITS[gname]))
	for gname in COMBAT_GAITS:
		var gp: Dictionary = (COMBAT_GAITS[gname] as Dictionary).duplicate()
		gp["upper"] = upper_guard
		lib.add_animation(gname, B.bake_gait(gp))
	# sword-carry run: arms swing less, sword arm bent
	var rs: Dictionary = (GAITS.run as Dictionary).duplicate()
	rs["arm_swing"] = 30.0
	lib.add_animation("run_sword", B.bake_gait(rs))
	_civilian(lib)
	_combat(lib)
	_reactions(lib)
	_riding(lib)
	print("[anims] built %d animations in %d ms" % [lib.get_animation_list().size(), Time.get_ticks_msec() - t0])
	return lib

static func save_library(lib: AnimationLibrary) -> void:
	DirAccess.make_dir_recursive_absolute(LIB_PATH.get_base_dir())
	ResourceSaver.save(lib, LIB_PATH, ResourceSaver.FLAG_COMPRESS)

# -----------------------------------------------------------------------------
static func _civilian(lib: AnimationLibrary) -> void:
	var legs := {"thigh_L": Vector3(4, 0, -1), "shin_L": Vector3(-8, 0, 0), "foot_L": Vector3(4, 0, 0),
		"thigh_R": Vector3(4, 0, 1), "shin_R": Vector3(-8, 0, 0), "foot_R": Vector3(4, 0, 0), "_hips": Vector3(0, -0.006, 0)}
	var rest := B.merge(legs, {"upperarm_L": Vector3(3, 0, -8), "upperarm_R": Vector3(3, 0, 8), "forearm_L": Vector3(14, 0, 0), "forearm_R": Vector3(14, 0, 0),
		"hand_L": Vector3(6, 0, -4), "hand_R": Vector3(6, 0, 4), "clavicle_L": Vector3(0, 0, 0), "clavicle_R": Vector3(0, 0, 0)})
	var breathe := B.add(rest, {"chest": Vector3(-1.8, 0, 0), "spine": Vector3(-0.6, 0, 0), "upperarm_L": Vector3(0, 0, -1.5), "upperarm_R": Vector3(0, 0, 1.5), "_hips": Vector3(0, -0.003, 0), "head": Vector3(1.5, 4, 0), "clavicle_L": Vector3(0, 0, -1.2), "clavicle_R": Vector3(0, 0, 1.2)})
	var look := B.add(rest, {"head": Vector3(-2, -14, 2), "neck": Vector3(0, -5, 0), "chest": Vector3(-0.5, -3, 0)})
	lib.add_animation("idle", B.bake([[0.0, rest], [1.6, breathe], [3.2, rest], [4.4, look], [5.6, look], [6.4, rest]], 6.4, true))
	# hands clasped behind the back (guards on patrol, scholars)
	var behind := {"upperarm_L": Vector3(-28, 10, -12), "upperarm_R": Vector3(-28, -10, 12), "forearm_L": Vector3(60, 0, 0), "forearm_R": Vector3(60, 0, 0),
		"hand_L": Vector3(0, -40, 0), "hand_R": Vector3(0, 40, 0), "chest": Vector3(2, 0, 0)}
	lib.add_animation("hands_behind", B.bake([[0.0, behind], [1.0, B.add(behind, {"chest": Vector3(-1.5, 0, 0)})], [2.0, behind]], 2.0, true))
	# carrying a load on the shoulder / in both arms
	var carry := {"upperarm_L": Vector3(30, 0, -18), "upperarm_R": Vector3(30, 0, 18), "forearm_L": Vector3(75, 0, 0), "forearm_R": Vector3(75, 0, 0), "chest": Vector3(3, 0, 0)}
	lib.add_animation("carry", B.bake([[0.0, carry], [1.0, carry]], 1.0, true))
	# elder with a cane in the right hand
	var cane := {"upperarm_R": Vector3(22, 0, 12), "forearm_R": Vector3(40, 0, 0), "hand_R": Vector3(-30, 0, 0), "upperarm_L": Vector3(-8, 0, -10), "forearm_L": Vector3(30, 0, 0), "chest": Vector3(-10, 0, 0), "spine": Vector3(-6, 0, 0), "neck": Vector3(10, 0, 0), "head": Vector3(6, 0, 0)}
	lib.add_animation("cane", B.bake([[0.0, cane], [1.0, cane]], 1.0, true))
	# talking: hand gestures
	var t1 := B.merge(rest, {"upperarm_R": Vector3(25, 20, 14), "forearm_R": Vector3(70, 0, 0), "hand_R": Vector3(-10, 0, 20), "head": Vector3(0, 6, 0)})
	var t2 := B.merge(rest, {"upperarm_R": Vector3(18, 10, 10), "forearm_R": Vector3(55, 0, 0), "upperarm_L": Vector3(25, -20, -14), "forearm_L": Vector3(70, 0, 0), "hand_L": Vector3(-10, 0, -20), "head": Vector3(3, -5, 2), "chest": Vector3(0, 4, 0)})
	var t3 := B.merge(rest, {"upperarm_R": Vector3(32, 30, 20), "forearm_R": Vector3(80, 0, 0), "hand_R": Vector3(-20, 0, 25), "head": Vector3(-2, 8, -2), "chest": Vector3(-2, -4, 0)})
	lib.add_animation("talk", B.bake([[0.0, rest], [0.6, t1], [1.4, t2], [2.2, t3], [3.0, t2], [3.8, rest]], 3.8, true))
	# wave
	var w1 := B.merge(rest, {"upperarm_R": Vector3(10, 0, 140), "forearm_R": Vector3(20, 0, 0), "hand_R": Vector3(0, 0, 0), "head": Vector3(2, 0, 0)})
	var w2 := B.merge(rest, {"upperarm_R": Vector3(10, 0, 140), "forearm_R": Vector3(20, 0, 35), "head": Vector3(2, 0, 0)})
	lib.add_animation("wave", B.bake([[0.0, rest], [0.3, w1], [0.55, w2], [0.8, w1], [1.05, w2], [1.3, w1], [1.6, rest]], 1.6))
	# cheer (both arms up)
	var c1 := B.merge(rest, {"upperarm_L": Vector3(20, 0, -150), "upperarm_R": Vector3(20, 0, 150), "forearm_L": Vector3(20, 0, 0), "forearm_R": Vector3(20, 0, 0), "head": Vector3(10, 0, 0), "_hips": Vector3(0, 0.03, 0)})
	var c2 := B.merge(c1, {"_hips": Vector3(0, -0.02, 0), "upperarm_L": Vector3(10, 0, -135), "upperarm_R": Vector3(10, 0, 135)})
	lib.add_animation("cheer", B.bake([[0.0, rest], [0.3, c1], [0.6, c2], [0.9, c1], [1.2, c2], [1.6, rest]], 1.6))
	# point forward
	var p1 := B.merge(rest, {"upperarm_R": Vector3(85, 0, 8), "forearm_R": Vector3(5, 0, 0), "hand_R": Vector3(0, 0, 0), "chest": Vector3(0, 8, 0), "head": Vector3(0, -4, 0)})
	lib.add_animation("point", B.bake([[0.0, rest], [0.35, p1], [1.0, p1], [1.3, rest]], 1.3))
	# cower: crouch with arms over the head
	var cw := {"_hips": Vector3(0, -0.32, 0.06), "thigh_L": Vector3(70, 0, -8), "shin_L": Vector3(-120, 0, 0), "foot_L": Vector3(50, 0, 0),
		"thigh_R": Vector3(70, 0, 8), "shin_R": Vector3(-120, 0, 0), "foot_R": Vector3(50, 0, 0), "spine": Vector3(-25, 0, 0), "chest": Vector3(-20, 0, 0),
		"head": Vector3(-20, 0, 0), "upperarm_L": Vector3(120, -20, -30), "upperarm_R": Vector3(120, 20, 30), "forearm_L": Vector3(110, 0, 0), "forearm_R": Vector3(110, 0, 0)}
	lib.add_animation("cower", B.bake([[0.0, cw], [0.6, B.add(cw, {"chest": Vector3(-3, 0, 2)})], [1.2, cw]], 1.2, true))
	# sitting on a ledge/bench (hips at ~0.46 m on the reference rig)
	var sit := {"_hips": Vector3(0, -0.36, 0.05), "thigh_L": Vector3(85, 0, -6), "shin_L": Vector3(-85, 0, 0), "foot_L": Vector3(0, 0, 0),
		"thigh_R": Vector3(85, 0, 6), "shin_R": Vector3(-85, 0, 0), "foot_R": Vector3(0, 0, 0), "spine": Vector3(-6, 0, 0), "chest": Vector3(-4, 0, 0),
		"upperarm_L": Vector3(20, 0, -10), "upperarm_R": Vector3(20, 0, 10), "forearm_L": Vector3(45, 0, 0), "forearm_R": Vector3(45, 0, 0)}
	lib.add_animation("sit", B.bake([[0.0, sit], [2.0, B.add(sit, {"chest": Vector3(-1.5, 0, 0), "head": Vector3(2, 6, 0)})], [4.0, sit]], 4.0, true))
	# sweeping / working motion (generic two-handed tool swing, e.g. broom or hoe)
	var wk1 := B.merge(legs, {"spine": Vector3(-18, 10, 0), "chest": Vector3(-10, 10, 0), "upperarm_L": Vector3(50, -10, -10), "upperarm_R": Vector3(40, 10, 15), "forearm_L": Vector3(40, 0, 0), "forearm_R": Vector3(50, 0, 0)})
	var wk2 := B.merge(legs, {"spine": Vector3(-22, -12, 0), "chest": Vector3(-12, -12, 0), "upperarm_L": Vector3(35, -15, -18), "upperarm_R": Vector3(55, 15, 8), "forearm_L": Vector3(55, 0, 0), "forearm_R": Vector3(35, 0, 0)})
	lib.add_animation("work", B.bake([[0.0, wk1], [0.7, wk2], [1.4, wk1]], 1.4, true))

# -----------------------------------------------------------------------------
static func _combat(lib: AnimationLibrary) -> void:
	var G := guard_spec()
	lib.add_animation("guard_idle", B.bake_action([[0.0, G], [1.2, g({"chest": Vector3(-4.5, 8, 0), "_hips": Vector3(0, -0.08, 0.01), "_hr": Vector3(0.21, 1.02, -0.34)})], [2.4, G]], 2.4, true))
	# block hold (upper body layer): blade across, left hand braced behind the flat
	var blk := g({"_hr": Vector3(0.25, 1.2, -0.3), "_hrb": Vector3(-0.72, 0.62, -0.3), "_hre": Vector3(-0.3, -0.2, -0.9), "_hrp": Vector3(0.7, -0.6, 0.3),
		"_hl": Vector3(-0.12, 1.26, -0.3), "_hlb": Vector3(0.3, 0.8, -0.5), "chest": Vector3(-2, 4, 0), "head": Vector3(-2, -1, 0)})
	lib.add_animation("block", B.bake_action([[0.0, blk], [0.8, g(B.merge(blk, {"_hr": Vector3(0.25, 1.21, -0.31)}))], [1.6, blk]], 1.6, true))
	# --- light attacks ---------------------------------------------------------------
	# L1: forehand diagonal (upper right -> lower left) with a short step
	var l1_wind := g(B.merge(feet(0, 0), {"_hr": Vector3(0.36, 1.42, -0.02), "_hrb": Vector3(0.3, 0.75, 0.6), "_hre": Vector3(0.6, 0.3, -0.7),
		"chest": Vector3(-2, -24, 0), "spine": Vector3(-2, -8, 0), "hips": Vector3(-4, -22, 0), "_hl": Vector3(-0.15, 1.12, -0.3)}))
	var l1_hit := g(B.merge(feet(-0.32, -0.05, 0.0, 0.0), {"_root": Vector3(0, 0, -0.22), "_hr": Vector3(-0.1, 0.98, -0.52), "_hrb": Vector3(-0.6, -0.2, -0.77),
		"chest": Vector3(-8, 26, 0), "spine": Vector3(-6, 12, 0), "hips": Vector3(-6, 6, 0), "_hl": Vector3(-0.25, 1.0, 0.0), "_hlb": Vector3(-0.3, 0.6, 0.7)}))
	var l1_fol := g(B.merge(feet(-0.32, -0.18), {"_root": Vector3(0, 0, -0.27), "_hr": Vector3(-0.32, 0.86, -0.22), "_hrb": Vector3(-0.75, -0.45, 0.25),
		"chest": Vector3(-8, 36, 0), "spine": Vector3(-6, 14, 0), "hips": Vector3(-6, 10, 0), "_hl": Vector3(-0.28, 1.0, 0.05), "_hlb": Vector3(-0.3, 0.6, 0.7)}))
	var l1_end := g(B.merge(feet(-0.3, -0.3), {"_root": Vector3(0, 0, -0.3)}))
	var l1_step := B.merge(feet(-0.16, 0, 0.07, 0), {})
	lib.add_animation("atk_l1", B.bake_action([[0.0, g(feet(0, 0))], [0.13, B.merge(l1_wind, l1_step), "out"], [0.25, l1_hit, "in"], [0.36, l1_fol, "out"], [0.62, l1_end]], 0.62, false, true))
	# L2: backhand horizontal (left -> right)
	var l2_wind := g(B.merge(feet(0, 0), {"_hr": Vector3(-0.3, 1.12, -0.1), "_hrb": Vector3(-0.82, 0.2, -0.5), "_hre": Vector3(0.5, 0.0, -0.85),
		"chest": Vector3(-4, 34, 0), "spine": Vector3(-3, 12, 0), "hips": Vector3(-4, 4, 0), "_hl": Vector3(-0.3, 1.0, 0.06)}))
	var l2_hit := g(B.merge(feet(-0.1, -0.22, 0, 0.0), {"_root": Vector3(0, 0, -0.18), "_hr": Vector3(0.16, 1.07, -0.56), "_hrb": Vector3(0.55, 0.05, -0.83),
		"chest": Vector3(-5, -6, 0), "spine": Vector3(-4, -4, 0), "hips": Vector3(-4, -14, 0), "_hl": Vector3(-0.2, 1.05, -0.2)}))
	var l2_fol := g(B.merge(feet(-0.2, -0.22), {"_root": Vector3(0, 0, -0.22), "_hr": Vector3(0.4, 1.02, -0.16), "_hrb": Vector3(0.86, 0.0, 0.45),
		"chest": Vector3(-5, -30, 0), "spine": Vector3(-4, -10, 0), "hips": Vector3(-4, -20, 0), "_hl": Vector3(-0.15, 1.1, -0.28)}))
	var l2_end := g(B.merge(feet(-0.22, -0.22), {"_root": Vector3(0, 0, -0.22)}))
	lib.add_animation("atk_l2", B.bake_action([[0.0, g(feet(0, 0))], [0.1, l2_wind, "out"], [0.2, B.merge(l2_hit, feet(-0.1, -0.12, 0, 0.06)), "in"], [0.32, l2_fol, "out"], [0.58, l2_end]], 0.58, false, true))
	# L3: overhead vertical cut, two hands, lunge
	var l3_wind := g(B.merge(feet(0, 0), {"_hr": Vector3(0.12, 1.72, 0.04), "_hrb": Vector3(0.05, 0.55, 0.83), "_hre": Vector3(0, 0.8, -0.55), "_hrp": Vector3(0.8, -0.2, 0.4),
		"chest": Vector3(8, 4, 0), "spine": Vector3(4, 2, 0), "hips": Vector3(0, -10, 0), "_hips": Vector3(0, -0.04, 0.02), "_h2": Vector3(1, 0, 0)}))
	var l3_hit := g(B.merge(feet(-0.42, -0.1), {"_root": Vector3(0, 0, -0.38), "_hr": Vector3(0.04, 1.08, -0.56), "_hrb": Vector3(0.0, -0.35, -0.94), "_hrp": Vector3(0.8, -0.4, 0.3),
		"chest": Vector3(-16, 2, 0), "spine": Vector3(-10, 2, 0), "hips": Vector3(-8, -8, 0), "_hips": Vector3(0, -0.12, -0.04), "_h2": Vector3(1, 0, 0)}))
	var l3_fol := g(B.merge(feet(-0.42, -0.25), {"_root": Vector3(0, 0, -0.42), "_hr": Vector3(0.06, 0.8, -0.46), "_hrb": Vector3(0.05, -0.8, -0.6), "_hrp": Vector3(0.8, -0.4, 0.3),
		"chest": Vector3(-20, 2, 0), "spine": Vector3(-12, 2, 0), "hips": Vector3(-10, -8, 0), "_hips": Vector3(0, -0.14, -0.04), "_h2": Vector3(1, 0, 0)}))
	var l3_end := g(B.merge(feet(-0.42, -0.42), {"_root": Vector3(0, 0, -0.42), "_h2": Vector3(0, 0, 0)}))
	lib.add_animation("atk_l3", B.bake_action([[0.0, g(B.merge(feet(0, 0), {"_h2": Vector3(0, 0, 0)}))], [0.18, B.merge(l3_wind, feet(-0.18, 0, 0.1, 0)), "out"], [0.32, l3_hit, "in3"], [0.44, l3_fol, "out"], [0.82, l3_end]], 0.82, false, true))
	# LT: quick thrust
	var lt_wind := g(B.merge(feet(0, 0), {"_hr": Vector3(0.24, 1.04, 0.06), "_hrb": Vector3(-0.05, 0.08, -1.0), "_hre": Vector3(0, -1, 0), "chest": Vector3(-2, -12, 0), "hips": Vector3(-4, -20, 0)}))
	var lt_hit := g(B.merge(feet(-0.38, -0.12), {"_root": Vector3(0, 0, -0.32), "_hr": Vector3(0.06, 1.1, -0.72), "_hrb": Vector3(-0.03, 0.04, -1.0), "_hre": Vector3(0, -1, 0),
		"chest": Vector3(-8, 14, 0), "spine": Vector3(-6, 6, 0), "hips": Vector3(-6, 0, 0), "_hips": Vector3(0, -0.11, -0.05), "_hl": Vector3(-0.3, 0.95, 0.08)}))
	var lt_end := g(B.merge(feet(-0.34, -0.34), {"_root": Vector3(0, 0, -0.34)}))
	lib.add_animation("atk_lt", B.bake_action([[0.0, g(feet(0, 0))], [0.1, B.merge(lt_wind, feet(-0.12, 0, 0.06, 0)), "out"], [0.2, lt_hit, "snap"], [0.32, lt_hit], [0.56, lt_end]], 0.56, false, true))
	# --- heavy attacks -------------------------------------------------------------------
	# H1: wide two-handed sweep with a deep step (clear windup tell)
	var h1_wind := g(B.merge(feet(0.02, 0.04), {"_hr": Vector3(0.42, 1.3, 0.18), "_hrb": Vector3(0.55, 0.45, 0.7), "_hre": Vector3(0.6, 0.2, -0.75), "_hrp": Vector3(0.5, -0.8, 0.3),
		"chest": Vector3(-2, -42, 0), "spine": Vector3(-2, -14, 0), "hips": Vector3(-4, -30, 0), "_hips": Vector3(0, -0.1, 0.03), "_h2": Vector3(1, 0, 0)}))
	var h1_hit := g(B.merge(feet(-0.5, -0.1), {"_root": Vector3(0, 0, -0.42), "_hr": Vector3(-0.05, 1.04, -0.6), "_hrb": Vector3(-0.75, -0.1, -0.66), "_hrp": Vector3(0.5, -0.8, 0.3),
		"chest": Vector3(-8, 30, 0), "spine": Vector3(-6, 12, 0), "hips": Vector3(-6, 8, 0), "_hips": Vector3(0, -0.14, -0.04), "_h2": Vector3(1, 0, 0)}))
	var h1_fol := g(B.merge(feet(-0.5, -0.3), {"_root": Vector3(0, 0, -0.5), "_hr": Vector3(-0.4, 0.95, -0.15), "_hrb": Vector3(-0.8, -0.3, 0.5), "_hrp": Vector3(0.5, -0.8, 0.3),
		"chest": Vector3(-8, 48, 0), "spine": Vector3(-6, 16, 0), "hips": Vector3(-6, 14, 0), "_hips": Vector3(0, -0.13, -0.04), "_h2": Vector3(1, 0, 0)}))
	var h1_end := g(B.merge(feet(-0.5, -0.5), {"_root": Vector3(0, 0, -0.5), "_h2": Vector3(0, 0, 0)}))
	lib.add_animation("atk_h1", B.bake_action([[0.0, g(B.merge(feet(0, 0), {"_h2": Vector3(0, 0, 0)}))], [0.34, h1_wind, "out"], [0.42, B.merge(h1_wind, feet(-0.25, 0.04, 0.08, 0))], [0.52, h1_hit, "in3"], [0.66, h1_fol, "out"], [1.04, h1_end]], 1.04, false, true))
	# H2: lunging thrust
	var h2_wind := g(B.merge(feet(0.05, 0.05), {"_hr": Vector3(0.3, 1.0, 0.22), "_hrb": Vector3(-0.1, 0.1, -1.0), "_hre": Vector3(0, -1, 0), "chest": Vector3(-2, -30, 0), "spine": Vector3(-2, -10, 0), "hips": Vector3(-4, -28, 0), "_hips": Vector3(0, -0.11, 0.06), "_hl": Vector3(-0.1, 1.1, -0.35)}))
	var h2_hit := g(B.merge(feet(-0.85, -0.25), {"_root": Vector3(0, 0, -0.7), "_hr": Vector3(0.05, 1.08, -0.82), "_hrb": Vector3(-0.04, 0.02, -1.0), "_hre": Vector3(0, -1, 0),
		"chest": Vector3(-10, 18, 0), "spine": Vector3(-8, 8, 0), "hips": Vector3(-8, 2, 0), "_hips": Vector3(0, -0.17, -0.06), "_hl": Vector3(-0.32, 0.9, 0.2), "_hlb": Vector3(-0.3, 0.3, 0.9)}))
	var h2_end := g(B.merge(feet(-0.72, -0.72), {"_root": Vector3(0, 0, -0.72)}))
	lib.add_animation("atk_h2", B.bake_action([[0.0, g(feet(0, 0))], [0.34, h2_wind, "out"], [0.48, B.merge(h2_hit, feet(-0.85, -0.05, 0.0, 0.0)), "snap"], [0.6, h2_hit], [0.98, h2_end]], 0.98, false, true))
	# H3: overhead smash, jumping in
	var h3_wind := g(B.merge(feet(0.03, 0.03), {"_hr": Vector3(0.02, 1.85, 0.1), "_hrb": Vector3(0.0, 0.3, 0.95), "_hre": Vector3(0, 0.95, -0.3), "_hrp": Vector3(0.8, -0.1, 0.4), "_h2": Vector3(1, 0, 0),
		"chest": Vector3(10, 0, 0), "spine": Vector3(6, 0, 0), "hips": Vector3(2, -12, 0), "_hips": Vector3(0, -0.06, 0.03)}))
	var h3_hit := g(B.merge(feet(-0.6, -0.3), {"_root": Vector3(0, 0, -0.55), "_hr": Vector3(0.0, 0.92, -0.62), "_hrb": Vector3(0.0, -0.55, -0.83), "_hrp": Vector3(0.8, -0.3, 0.3), "_h2": Vector3(1, 0, 0),
		"chest": Vector3(-22, 0, 0), "spine": Vector3(-14, 0, 0), "hips": Vector3(-10, -8, 0), "_hips": Vector3(0, -0.2, -0.06)}))
	var h3_end := g(B.merge(feet(-0.6, -0.6), {"_root": Vector3(0, 0, -0.6), "_h2": Vector3(0, 0, 0)}))
	lib.add_animation("atk_h3", B.bake_action([[0.0, g(B.merge(feet(0, 0), {"_h2": Vector3(0, 0, 0)}))], [0.38, h3_wind, "out"], [0.46, B.merge(h3_wind, feet(-0.3, 0.03, 0.12, 0))], [0.56, h3_hit, "in3"], [0.7, h3_hit], [1.12, h3_end]], 1.12, false, true))
	# Kick (guard break): weight on the left, right foot drives forward
	var k_ch := g(B.merge(feet(0, 0, 0, 0.32), {"_fr": Vector3(0.12, 0, -0.05), "_frr": Vector3(10, -10, 0.38), "_hr": Vector3(0.35, 1.05, -0.05), "_hrb": Vector3(0.3, 0.5, -0.8),
		"chest": Vector3(6, 4, 0), "hips": Vector3(6, -4, 0), "_hips": Vector3(0, -0.05, 0.05)}))
	var k_hit := g(B.merge(feet(0, 0), {"_fr": Vector3(0.1, 0, -0.62), "_frr": Vector3(-25, 0, 0.42), "_root": Vector3(0, 0, -0.08), "_hr": Vector3(0.38, 1.05, 0.0), "_hrb": Vector3(0.3, 0.5, -0.8),
		"chest": Vector3(12, 4, 0), "spine": Vector3(6, 0, 0), "hips": Vector3(10, 0, 0), "_hips": Vector3(0, -0.02, 0.08)}))
	lib.add_animation("kick", B.bake_action([[0.0, g(feet(0, 0))], [0.16, k_ch, "out"], [0.26, k_hit, "snap"], [0.36, k_hit], [0.48, B.merge(k_ch, {"_root": Vector3(0, 0, -0.08)})], [0.64, g(B.merge(feet(-0.08, -0.08), {"_root": Vector3(0, 0, -0.08)}))]], 0.64, false, true))
	# Parry: fast outward deflection from the block position
	var pr1 := g({"_hr": Vector3(0.18, 1.18, -0.38), "_hrb": Vector3(-0.55, 0.78, -0.3), "_hre": Vector3(-0.6, -0.3, -0.7), "chest": Vector3(-3, 8, 0)})
	var pr2 := g({"_hr": Vector3(0.42, 1.28, -0.3), "_hrb": Vector3(0.4, 0.85, -0.35), "_hre": Vector3(0.85, -0.2, -0.4), "chest": Vector3(-3, -14, 0), "hips": Vector3(-4, -20, 0)})
	lib.add_animation("parry", B.bake_action([[0.0, G], [0.07, pr1, "snap"], [0.17, pr2, "snap"], [0.4, G]], 0.4))
	# Riposte: immediate thrust after a parry
	lib.add_animation("riposte", B.bake_action([[0.0, g(feet(0, 0))], [0.05, B.merge(lt_wind, feet(-0.12, 0, 0.06, 0)), "out"], [0.14, B.merge(lt_hit, {"_root": Vector3(0, 0, -0.35)}), "snap"], [0.24, B.merge(lt_hit, {"_root": Vector3(0, 0, -0.35)})], [0.46, B.merge(lt_end, {"_root": Vector3(0, 0, -0.36)})]], 0.46, false, true))
	# Block impact: recoil with a little slide back
	var bh := g(B.merge(blk, B.merge(feet(0.12, 0.12), {"_root": Vector3(0, 0, 0.14), "_hr": Vector3(0.27, 1.24, -0.22), "chest": Vector3(4, 4, 0), "head": Vector3(-6, 0, 0)})))
	lib.add_animation("block_hit", B.bake_action([[0.0, blk], [0.08, bh, "snap"], [0.3, g(B.merge(blk, B.merge(feet(0.14, 0.14), {"_root": Vector3(0, 0, 0.14)})))]], 0.3, false, true))
	# Draw / sheath (sword at the left hip)
	var reach := {"_hr": Vector3(-0.18, 0.88, -0.12), "_hrb": Vector3(-0.3, -0.2, 0.93), "_hre": Vector3(0, -1, 0), "_hrp": Vector3(0.6, -0.2, 0.7), "chest": Vector3(-6, 22, 0), "spine": Vector3(-4, 8, 0), "head": Vector3(-6, -10, 0)}
	var drawn := {"_hr": Vector3(0.38, 1.3, -0.2), "_hrb": Vector3(0.6, 0.6, -0.5), "_hre": Vector3(0.5, -0.6, -0.6), "chest": Vector3(-2, -10, 0)}
	lib.add_animation("draw", B.bake_action([[0.0, g(reach)], [0.22, g(reach)], [0.36, g(drawn), "out"], [0.52, G]], 0.52))
	lib.add_animation("sheath", B.bake_action([[0.0, G], [0.18, g(drawn)], [0.32, g(reach), "out"], [0.42, g(reach)], [0.56, g(B.merge(reach, {"_hr": Vector3(-0.1, 0.92, -0.2)}))]], 0.56))
	# Dodges (root motion, invulnerability frames in META)
	var low := {"_hips": Vector3(0, -0.15, 0)}
	lib.add_animation("dodge_b", B.bake_action([
		[0.0, G], [0.08, g(B.merge(feet(0, 0), low)), "out"],
		[0.2, g(B.merge(feet(0.55, 0.62, 0.12, 0.05), {"_root": Vector3(0, 0, 0.72), "_hips": Vector3(0, -0.02, 0), "chest": Vector3(8, 6, 0)}))],
		[0.3, g(B.merge(feet(1.02, 1.02), {"_root": Vector3(0, 0, 1.0), "_hips": Vector3(0, -0.13, 0.02)})), "out"],
		[0.46, g(B.merge(feet(1.05, 1.05), {"_root": Vector3(0, 0, 1.05)}))]], 0.46, false, true))
	for side in [-1, 1]:
		var dx: float = 1.15 * side
		var nm := "dodge_r" if side > 0 else "dodge_l"
		lib.add_animation(nm, B.bake_action([
			[0.0, G], [0.08, g(B.merge(feet(0, 0), B.merge(low, {"chest": Vector3(-4, 8, -6.0 * side)}))), "out"],
			[0.2, g(B.merge(feet(0, 0, 0.08 if side < 0 else 0.0, 0.08 if side > 0 else 0.0, dx * 0.7, dx * 0.55), {"_root": Vector3(dx * 0.7, 0, 0), "_hips": Vector3(0, -0.06, 0), "chest": Vector3(-4, 8, -12.0 * side), "spine": Vector3(0, 0, -6.0 * side)}))],
			[0.3, g(B.merge(feet(0, 0, 0, 0, dx, dx), {"_root": Vector3(dx, 0, 0), "_hips": Vector3(0, -0.12, 0), "chest": Vector3(-4, 8, -4.0 * side)})), "out"],
			[0.46, g(B.merge(feet(0, 0, 0, 0, dx, dx), {"_root": Vector3(dx, 0, 0)}))]], 0.46, false, true))
	# forward roll (no foot IK: the body leaves the ground)
	var tuck := {"thigh_L": Vector3(110, 0, -10), "shin_L": Vector3(-130, 0, 0), "thigh_R": Vector3(110, 0, 10), "shin_R": Vector3(-130, 0, 0),
		"spine": Vector3(-40, 0, 0), "chest": Vector3(-35, 0, 0), "head": Vector3(-30, 0, 0), "upperarm_L": Vector3(80, 0, -20), "upperarm_R": Vector3(80, 0, 20), "forearm_L": Vector3(90, 0, 0), "forearm_R": Vector3(90, 0, 0)}
	lib.add_animation("dodge_f", B.bake([
		[0.0, B.merge(tuck, {"thigh_L": Vector3(20, 0, 0), "shin_L": Vector3(-30, 0, 0), "thigh_R": Vector3(10, 0, 0), "shin_R": Vector3(-30, 0, 0), "spine": Vector3(-10, 0, 0), "chest": Vector3(-5, 0, 0), "head": Vector3(0, 0, 0), "_hips": Vector3(0, -0.1, 0)})],
		[0.12, B.merge(tuck, {"hips": Vector3(-60, 0, 0), "_hips": Vector3(0, -0.38, -0.2), "_root": Vector3(0, 0, -0.5)})],
		[0.26, B.merge(tuck, {"hips": Vector3(-170, 0, 0), "_hips": Vector3(0, -0.5, -0.1), "_root": Vector3(0, 0, -1.2)})],
		[0.4, B.merge(tuck, {"hips": Vector3(-290, 0, 0), "_hips": Vector3(0, -0.42, 0.0), "_root": Vector3(0, 0, -1.9)})],
		[0.52, B.merge(tuck, {"hips": Vector3(-350, 0, 0), "spine": Vector3(-20, 0, 0), "_hips": Vector3(0, -0.25, 0), "_root": Vector3(0, 0, -2.2)})],
		[0.7, {"_root": Vector3(0, 0, -2.3), "thigh_L": Vector3(10, 0, 0), "shin_L": Vector3(-15, 0, 0), "thigh_R": Vector3(10, 0, 0), "shin_R": Vector3(-15, 0, 0), "hips": Vector3(-360, 0, 0), "_hips": Vector3(0, -0.04, 0)}]], 0.7, false, true))

# -----------------------------------------------------------------------------
static func _reactions(lib: AnimationLibrary) -> void:
	var G := guard_spec()
	# directional hit reactions (feet stay planted, body recoils)
	var hf := g(B.merge(feet(0.1, 0.12, 0.04, 0), {"_root": Vector3(0, 0, 0.12), "chest": Vector3(16, 6, 0), "spine": Vector3(8, 0, 0), "head": Vector3(14, 0, 0), "_hips": Vector3(0, -0.09, 0.04),
		"_hr": Vector3(0.34, 1.12, -0.12), "_hl": Vector3(-0.28, 1.12, -0.12)}))
	lib.add_animation("hit_f", B.bake_action([[0.0, G], [0.08, hf, "snap"], [0.42, g(B.merge(feet(0.12, 0.12), {"_root": Vector3(0, 0, 0.12)}))]], 0.42, false, true))
	var hb := g(B.merge(feet(-0.1, -0.08), {"_root": Vector3(0, 0, -0.1), "chest": Vector3(-16, 0, 0), "spine": Vector3(-8, 0, 0), "head": Vector3(-14, 0, 0), "_hips": Vector3(0, -0.1, -0.04)}))
	lib.add_animation("hit_b", B.bake_action([[0.0, G], [0.08, hb, "snap"], [0.42, g(B.merge(feet(-0.1, -0.1), {"_root": Vector3(0, 0, -0.1)}))]], 0.42, false, true))
	for side in [-1, 1]:
		var hs := g(B.merge(feet(0, 0, 0, 0, -0.08 * side, -0.08 * side), {"_root": Vector3(-0.08 * side, 0, 0), "chest": Vector3(4, 20.0 * side, 10.0 * side), "spine": Vector3(2, 8.0 * side, 4.0 * side), "head": Vector3(4, 16.0 * side, 8.0 * side), "_hips": Vector3(0, -0.09, 0)}))
		lib.add_animation("hit_l" if side < 0 else "hit_r", B.bake_action([[0.0, G], [0.08, hs, "snap"], [0.42, g(B.merge(feet(0, 0, 0, 0, -0.08 * side, -0.08 * side), {"_root": Vector3(-0.08 * side, 0, 0)}))]], 0.42, false, true))
	# heavy stagger: stumble back two steps, guard dropped
	var open := {"_hr": Vector3(0.42, 1.0, 0.05), "_hrb": Vector3(0.6, 0.6, 0.5), "_hl": Vector3(-0.42, 1.05, 0.0), "chest": Vector3(14, 0, 0), "head": Vector3(12, 0, 0)}
	lib.add_animation("stagger", B.bake_action([
		[0.0, G], [0.1, g(B.merge(B.merge(feet(0.1, 0.16, 0.0, 0.08), open), {"_root": Vector3(0, 0, 0.18)})), "snap"],
		[0.34, g(B.merge(B.merge(feet(0.5, 0.36, 0.08, 0), open), {"_root": Vector3(0, 0, 0.45)}))],
		[0.6, g(B.merge(B.merge(feet(0.6, 0.62), open), {"_root": Vector3(0, 0, 0.62), "chest": Vector3(6, 0, 0)}))],
		[0.92, g(B.merge(feet(0.62, 0.62), {"_root": Vector3(0, 0, 0.62)}))]], 0.92, false, true))
	lib.add_animation("guard_break", B.bake_action([
		[0.0, G], [0.12, g(B.merge(B.merge(feet(0.12, 0.2, 0.0, 0.06), open), {"_root": Vector3(0, 0, 0.25), "_hr": Vector3(0.5, 1.35, 0.15), "_hl": Vector3(-0.5, 1.3, 0.1), "chest": Vector3(18, 0, 0), "head": Vector3(16, 0, 0)})), "snap"],
		[0.5, g(B.merge(B.merge(feet(0.42, 0.45), open), {"_root": Vector3(0, 0, 0.45), "_hips": Vector3(0, -0.12, 0.05), "chest": Vector3(10, 0, 0)}))],
		[1.0, g(B.merge(feet(0.45, 0.45), {"_root": Vector3(0, 0, 0.45)}))]], 1.0, false, true))
	# parried: the attacker's blade is knocked away (punishable window)
	lib.add_animation("parried", B.bake_action([
		[0.0, G], [0.1, g(B.merge(feet(0.08, 0.12), {"_root": Vector3(0, 0, 0.12), "_hr": Vector3(0.48, 1.42, 0.12), "_hrb": Vector3(0.6, 0.7, 0.4), "_hre": Vector3(0.6, -0.3, -0.7), "chest": Vector3(12, -22, 0), "hips": Vector3(0, -24, 0), "head": Vector3(10, 0, 0)})), "snap"],
		[0.55, g(B.merge(feet(0.2, 0.22), {"_root": Vector3(0, 0, 0.22), "_hr": Vector3(0.42, 1.3, 0.08), "_hrb": Vector3(0.6, 0.6, 0.5), "chest": Vector3(8, -18, 0), "hips": Vector3(-2, -20, 0)}))],
		[0.86, g(B.merge(feet(0.22, 0.22), {"_root": Vector3(0, 0, 0.22)}))]], 0.86, false, true))
	# knockdown -> lying on the back; getup reverses through a sit
	var lie := {"_hips": Vector3(0, -0.72, 0.35), "hips": Vector3(80, 0, 0), "spine": Vector3(4, 0, 0), "chest": Vector3(4, 0, 0), "head": Vector3(-14, 10, 0),
		"thigh_L": Vector3(-60, 0, -10), "shin_L": Vector3(-30, 0, 0), "thigh_R": Vector3(-82, 0, 12), "shin_R": Vector3(-10, 0, 0), "foot_L": Vector3(30, 0, 0), "foot_R": Vector3(40, 0, 0),
		"upperarm_L": Vector3(-40, 0, -50), "upperarm_R": Vector3(-30, 0, 60), "forearm_L": Vector3(30, 0, 0), "forearm_R": Vector3(20, 0, 0)}
	var fall1 := {"_hips": Vector3(0, -0.3, 0.25), "hips": Vector3(30, 0, 0), "spine": Vector3(12, 0, 0), "chest": Vector3(10, 0, 0), "head": Vector3(10, 0, 0),
		"thigh_L": Vector3(40, 0, -8), "shin_L": Vector3(-70, 0, 0), "thigh_R": Vector3(10, 0, 8), "shin_R": Vector3(-40, 0, 0),
		"upperarm_L": Vector3(30, 0, -60), "upperarm_R": Vector3(30, 0, 60), "forearm_L": Vector3(30, 0, 0), "forearm_R": Vector3(30, 0, 0), "_root": Vector3(0, 0, 0.45)}
	lie["_root"] = Vector3(0, 0, 0.7)
	lib.add_animation("knockdown", B.bake([[0.0, {}], [0.22, fall1, "out"], [0.5, lie, "in"], [0.62, B.add(lie, {"_hips": Vector3(0, 0.03, 0)})], [0.75, lie], [1.1, lie]], 1.1, false, true))
	var situp := {"_hips": Vector3(0, -0.6, 0.1), "hips": Vector3(55, 0, 0), "spine": Vector3(-25, 0, 0), "chest": Vector3(-25, 0, 0), "head": Vector3(-10, 0, 0),
		"thigh_L": Vector3(30, 0, -10), "shin_L": Vector3(-110, 0, 0), "thigh_R": Vector3(-20, 0, 10), "shin_R": Vector3(-40, 0, 0), "foot_L": Vector3(20, 0, 0),
		"upperarm_L": Vector3(-30, 0, -25), "upperarm_R": Vector3(-30, 0, 25), "forearm_L": Vector3(10, 0, 0), "forearm_R": Vector3(10, 0, 0)}
	var kneel := {"_hips": Vector3(0, -0.36, 0.0), "hips": Vector3(10, 0, 0), "spine": Vector3(-15, 0, 0), "chest": Vector3(-10, 0, 0),
		"thigh_L": Vector3(85, 0, -6), "shin_L": Vector3(-90, 0, 0), "foot_L": Vector3(5, 0, 0), "thigh_R": Vector3(-5, 0, 6), "shin_R": Vector3(-95, 0, 0), "foot_R": Vector3(-40, 0, 0),
		"upperarm_L": Vector3(30, 0, -15), "upperarm_R": Vector3(10, 0, 20), "forearm_L": Vector3(40, 0, 0), "forearm_R": Vector3(30, 0, 0)}
	lib.add_animation("getup", B.bake([[0.0, B.merge(lie, {"_root": Vector3.ZERO})], [0.35, situp], [0.7, kneel], [1.05, {"_hips": Vector3(0, -0.02, 0)}]], 1.05))
	# death: fall to the side and lie still
	var dead := B.merge(lie, {"_root": Vector3(0, 0, 0.5), "head": Vector3(-6, 40, 0), "thigh_R": Vector3(-70, 0, 20), "shin_R": Vector3(-35, 0, 0), "upperarm_R": Vector3(-10, 0, 80)})
	lib.add_animation("death", B.bake([[0.0, {}], [0.18, B.merge(kneel, {"_root": Vector3(0, 0, 0.1), "chest": Vector3(10, 0, 0), "head": Vector3(15, 0, 0), "upperarm_L": Vector3(10, 0, -20), "upperarm_R": Vector3(10, 0, 20)}), "out"],
		[0.6, B.merge(fall1, {"_root": Vector3(0, 0, 0.35)}), "in"], [0.95, dead, "in"], [1.05, B.add(dead, {"_hips": Vector3(0, 0.02, 0)})], [1.4, dead]], 1.4, false, true))
	# surrender: drop to the knees, hands raised; arrested: hands behind the back
	var sur := B.merge(kneel, {"thigh_R": Vector3(85, 0, 6), "shin_R": Vector3(-90, 0, 0), "foot_R": Vector3(5, 0, 0), "_hips": Vector3(0, -0.4, 0.05), "spine": Vector3(-5, 0, 0), "chest": Vector3(-5, 0, 0), "head": Vector3(-8, 0, 0),
		"upperarm_L": Vector3(20, 0, -150), "upperarm_R": Vector3(20, 0, 150), "forearm_L": Vector3(40, 0, 0), "forearm_R": Vector3(40, 0, 0), "hand_L": Vector3(0, 0, -10), "hand_R": Vector3(0, 0, 10)})
	lib.add_animation("surrender", B.bake([[0.0, {}], [0.35, B.merge(kneel, {"upperarm_L": Vector3(60, 0, -60), "upperarm_R": Vector3(60, 0, 60)})], [0.7, sur], [1.0, sur]], 1.0))
	lib.add_animation("surrender_loop", B.bake([[0.0, sur], [0.9, B.add(sur, {"chest": Vector3(-2, 0, 0), "head": Vector3(-4, 6, 0)})], [1.8, sur]], 1.8, true))
	var arr := B.merge(sur, {"upperarm_L": Vector3(-35, 10, -15), "upperarm_R": Vector3(-35, -10, 15), "forearm_L": Vector3(70, 0, 0), "forearm_R": Vector3(70, 0, 0), "hand_L": Vector3(0, -40, 0), "hand_R": Vector3(0, 40, 0), "head": Vector3(-15, 0, 0), "chest": Vector3(-10, 0, 0)})
	lib.add_animation("arrested", B.bake([[0.0, sur], [0.5, B.merge(sur, {"upperarm_L": Vector3(0, 0, -40), "upperarm_R": Vector3(0, 0, 40)})], [1.2, arr]], 1.2))
	lib.add_animation("arrested_loop", B.bake([[0.0, arr], [1.0, B.add(arr, {"chest": Vector3(-2, 0, 0)})], [2.0, arr]], 2.0, true))

# -----------------------------------------------------------------------------
static func _riding(lib: AnimationLibrary) -> void:
	## The rider's root is the saddle point; hips sit ~0.08 m above it.
	var rig := HumanoidRig.ref_rig()
	var seat := Vector3(0, -rig.hips_height + 0.1, 0.02)
	var ride := {"_hips": seat, "thigh_L": Vector3(62, 18, -32), "shin_L": Vector3(-70, 0, 0), "foot_L": Vector3(20, 0, 0),
		"thigh_R": Vector3(62, -18, 32), "shin_R": Vector3(-70, 0, 0), "foot_R": Vector3(20, 0, 0), "spine": Vector3(-4, 0, 0),
		"upperarm_L": Vector3(35, 0, -10), "upperarm_R": Vector3(35, 0, 10), "forearm_L": Vector3(60, 0, 0), "forearm_R": Vector3(60, 0, 0),
		"hand_L": Vector3(-10, 0, 0), "hand_R": Vector3(-10, 0, 0)}
	lib.add_animation("ride_idle", B.bake([[0.0, ride], [1.5, B.add(ride, {"chest": Vector3(-1.5, 0, 0), "head": Vector3(0, 5, 0)})], [3.0, ride]], 3.0, true))
	# trot/gallop: normalised 1 s cycles, the mount drives the playback rate
	var up := B.add(ride, {"_hips": Vector3(0, 0.05, 0), "spine": Vector3(-3, 0, 0), "thigh_L": Vector3(-6, 0, 0), "thigh_R": Vector3(-6, 0, 0), "shin_L": Vector3(10, 0, 0), "shin_R": Vector3(10, 0, 0)})
	var dn := B.add(ride, {"_hips": Vector3(0, -0.01, 0), "spine": Vector3(2, 0, 0), "chest": Vector3(2, 0, 0), "head": Vector3(-3, 0, 0)})
	lib.add_animation("ride_trot", B.bake([[0.0, dn], [0.25, up], [0.5, dn], [0.75, up], [1.0, dn]], 1.0, true))
	var lean := B.add(ride, {"spine": Vector3(-14, 0, 0), "chest": Vector3(-10, 0, 0), "head": Vector3(14, 0, 0), "_hips": Vector3(0, 0.04, -0.06), "thigh_L": Vector3(-10, 0, 0), "thigh_R": Vector3(-10, 0, 0), "shin_L": Vector3(15, 0, 0), "shin_R": Vector3(15, 0, 0)})
	var lean2 := B.add(lean, {"_hips": Vector3(0, -0.05, 0.04), "spine": Vector3(6, 0, 0), "chest": Vector3(4, 0, 0)})
	lib.add_animation("ride_gallop", B.bake([[0.0, lean], [0.5, lean2], [1.0, lean]], 1.0, true))
	# mounted sword strikes to either side: a high windup, then a long downward
	# diagonal cut that reaches people standing beside the horse (hand IK)
	for side in [-1, 1]:
		var sd := float(side)
		var wind: Dictionary
		var hit: Dictionary
		var fol: Dictionary
		if side > 0:
			wind = B.merge(ride, {"chest": Vector3(4, -34, -4), "spine": Vector3(0, -12, -2), "head": Vector3(0, 20, 0),
				"_hr": Vector3(0.36, 0.88, 0.14), "_hrb": Vector3(0.25, 0.55, 0.8), "_hre": Vector3(0.3, 0.8, -0.5), "_hrp": Vector3(0.8, -0.2, 0.4)})
			hit = B.merge(ride, {"chest": Vector3(-12, 18, -18), "spine": Vector3(-8, 8, -10), "head": Vector3(0, -14, 8),
				"_hr": Vector3(0.74, 0.2, -0.26), "_hrb": Vector3(0.55, -0.55, -0.62), "_hre": Vector3(0.4, -0.7, -0.55), "_hrp": Vector3(0.6, -0.6, 0.5)})
			fol = B.merge(ride, {"chest": Vector3(-6, 30, -12), "spine": Vector3(-4, 10, -6), "head": Vector3(0, -10, 4),
				"_hr": Vector3(0.6, 0.12, 0.3), "_hrb": Vector3(0.35, -0.85, 0.4), "_hre": Vector3(0.2, -0.3, 0.9), "_hrp": Vector3(0.6, -0.5, 0.6)})
		else:
			wind = B.merge(ride, {"chest": Vector3(4, 30, 4), "spine": Vector3(0, 12, 2), "head": Vector3(0, -16, 0),
				"_hr": Vector3(-0.04, 0.86, 0.12), "_hrb": Vector3(-0.3, 0.6, 0.75), "_hre": Vector3(-0.3, 0.8, -0.5), "_hrp": Vector3(0.6, -0.3, 0.6)})
			hit = B.merge(ride, {"chest": Vector3(-12, 22, 18), "spine": Vector3(-8, 10, 10), "head": Vector3(0, 10, -8),
				"_hr": Vector3(-0.42, 0.26, -0.3), "_hrb": Vector3(-0.6, -0.5, -0.6), "_hre": Vector3(-0.4, -0.7, -0.5), "_hrp": Vector3(0.4, -0.7, 0.4)})
			fol = B.merge(ride, {"chest": Vector3(-6, 30, 12), "spine": Vector3(-4, 12, 6), "head": Vector3(0, 8, -4),
				"_hr": Vector3(-0.34, 0.14, 0.18), "_hrb": Vector3(-0.4, -0.8, 0.45), "_hre": Vector3(-0.2, -0.3, 0.9), "_hrp": Vector3(0.4, -0.6, 0.6)})
		var start := B.merge(ride, {"_hr": Vector3(0.3 * sd + 0.02, 0.34, -0.32), "_hrb": Vector3(0.1 * sd, 0.7, -0.7), "_hre": Vector3(0, 0, -1), "_hrp": Vector3(0.6, -0.6, 0.4)})
		lib.add_animation("ride_slash_l" if side < 0 else "ride_slash_r", B.bake_action([[0.0, start], [0.2, wind, "out"], [0.3, hit, "in3"], [0.42, fol, "out"], [0.72, start]], 0.72))
