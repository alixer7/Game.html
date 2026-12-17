class_name HumanoidRig
extends RefCounted
## Humanoid skeleton definition shared by every character.
## Conventions: model faces -Z, right = +X, up = +Y. Left-side bones are at -X.
## Every bone rest rotation is IDENTITY, so a single animation library (rotation
## tracks) drives every body archetype; only rest positions differ.

const BONES := [
	["root", -1], ["hips", 0], ["spine", 1], ["chest", 2], ["neck", 3], ["head", 4],
	["clavicle_L", 3], ["upperarm_L", 6], ["forearm_L", 7], ["hand_L", 8],
	["clavicle_R", 3], ["upperarm_R", 10], ["forearm_R", 11], ["hand_R", 12],
	["thigh_L", 1], ["shin_L", 14], ["foot_L", 15], ["toe_L", 16],
	["thigh_R", 1], ["shin_R", 18], ["foot_R", 19], ["toe_R", 20],
]
const ROOT := 0
const HIPS := 1
const SPINE := 2
const CHEST := 3
const NECK := 4
const HEAD := 5
const CLAV_L := 6
const UARM_L := 7
const FARM_L := 8
const HAND_L := 9
const CLAV_R := 10
const UARM_R := 11
const FARM_R := 12
const HAND_R := 13
const THIGH_L := 14
const SHIN_L := 15
const FOOT_L := 16
const TOE_L := 17
const THIGH_R := 18
const SHIN_R := 19
const FOOT_R := 20
const TOE_R := 21

## Body archetypes (multipliers / ratios). All visually distinct silhouettes.
const ARCHETYPES := {
	"average": {"height": 1.74, "head": 1.4, "leg": 0.47, "arm": 0.33, "shoulder": 0.40, "hip": 0.30, "girth": 0.35, "muscle": 0.35},
	"slender": {"height": 1.90, "head": 1.3, "leg": 0.50, "arm": 0.35, "shoulder": 0.37, "hip": 0.27, "girth": 0.12, "muscle": 0.2},
	"stout": {"height": 1.56, "head": 1.45, "leg": 0.43, "arm": 0.32, "shoulder": 0.44, "hip": 0.38, "girth": 0.95, "muscle": 0.25},
	"brute": {"height": 2.05, "head": 1.22, "leg": 0.46, "arm": 0.36, "shoulder": 0.60, "hip": 0.36, "girth": 0.55, "muscle": 1.0},
	"dwarf": {"height": 1.22, "head": 1.45, "leg": 0.34, "arm": 0.27, "shoulder": 0.42, "hip": 0.32, "girth": 0.55, "muscle": 0.45},
	"child": {"height": 1.18, "head": 1.7, "leg": 0.43, "arm": 0.31, "shoulder": 0.30, "hip": 0.24, "girth": 0.25, "muscle": 0.1},
	"elder": {"height": 1.66, "head": 1.4, "leg": 0.46, "arm": 0.33, "shoulder": 0.37, "hip": 0.29, "girth": 0.3, "muscle": 0.15},
	"woman": {"height": 1.64, "head": 1.42, "leg": 0.48, "arm": 0.32, "shoulder": 0.35, "hip": 0.34, "girth": 0.3, "muscle": 0.15},
	"hero": {"height": 1.80, "head": 1.32, "leg": 0.48, "arm": 0.34, "shoulder": 0.46, "hip": 0.30, "girth": 0.3, "muscle": 0.65},
}

var p := {}            # body params
var pos := []          # model-space joint positions (Array[Vector3]) indexed by bone
var lengths := {}      # derived lengths
var leg_length := 1.0  # hip joint -> ground
var hips_height := 1.0

static func make(params: Dictionary) -> HumanoidRig:
	var r := HumanoidRig.new()
	r.p = params.duplicate()
	r._compute()
	return r

static func archetype(archetype_name: String, overrides := {}) -> Dictionary:
	var d: Dictionary = ARCHETYPES.get(archetype_name, ARCHETYPES.average).duplicate()
	d["archetype"] = archetype_name
	for k in overrides:
		d[k] = overrides[k]
	return d

func _compute() -> void:
	var H: float = p.get("height", 1.74)
	var s := H / 1.74
	var head_h: float = 0.235 * s * p.get("head", 1.2)
	# dwarfism/child proportions: big head relative to height
	if p.get("archetype", "") in ["dwarf", "child"]:
		head_h = 0.235 * p.get("head", 1.3) * (0.62 + 0.38 * s)
	var leg: float = H * p.get("leg", 0.47)
	var ankle := 0.075 * s
	var thigh := (leg - ankle) * 0.515
	var shin := (leg - ankle) * 0.485
	var neck_len := 0.05 * s * (0.7 if p.get("archetype", "") == "brute" else 1.0)
	var torso := H - leg - head_h - neck_len
	var arm: float = H * p.get("arm", 0.33)
	var upper := arm * 0.47
	var fore := arm * 0.40
	var hand := arm * 0.17
	var sw: float = H * p.get("shoulder", 0.4) * 0.5 * 0.55 + 0.05 * s
	var hw: float = H * p.get("hip", 0.3) * 0.5 * 0.4 + 0.035 * s
	leg_length = leg
	pos.resize(BONES.size())
	var hip_y := leg
	hips_height = hip_y + 0.03 * s
	pos[ROOT] = Vector3.ZERO
	pos[HIPS] = Vector3(0, hips_height, 0)
	pos[SPINE] = Vector3(0, hip_y + torso * 0.16, 0)
	pos[CHEST] = Vector3(0, hip_y + torso * 0.5, 0)
	pos[NECK] = Vector3(0, hip_y + torso, 0)
	pos[HEAD] = Vector3(0, hip_y + torso + neck_len, 0)
	var sh_y := hip_y + torso - 0.085 * s
	pos[CLAV_L] = Vector3(-0.04 * s, sh_y, 0)
	pos[UARM_L] = Vector3(-sw, sh_y, 0)
	pos[FARM_L] = Vector3(-sw - 0.01, sh_y - upper, 0)
	pos[HAND_L] = Vector3(-sw - 0.015, sh_y - upper - fore, 0)
	pos[CLAV_R] = Vector3(0.04 * s, sh_y, 0)
	pos[UARM_R] = Vector3(sw, sh_y, 0)
	pos[FARM_R] = Vector3(sw + 0.01, sh_y - upper, 0)
	pos[HAND_R] = Vector3(sw + 0.015, sh_y - upper - fore, 0)
	for side in [-1.0, 1.0]:
		var t := THIGH_L if side < 0.0 else THIGH_R
		pos[t] = Vector3(side * hw, hip_y, 0)
		pos[t + 1] = Vector3(side * hw, hip_y - thigh, 0)
		pos[t + 2] = Vector3(side * hw, ankle, 0)
		pos[t + 3] = Vector3(side * hw, 0.02 * s, -0.13 * s)
	lengths = {"thigh": thigh, "shin": shin, "upper": upper, "fore": fore, "hand": hand,
		"head_h": head_h, "torso": torso, "neck": neck_len, "ankle": ankle, "scale": s,
		"shoulder_w": sw, "hip_w": hw, "foot": 0.16 * s}

func bone_rest_offset(i: int) -> Vector3:
	var par: int = BONES[i][1]
	if par < 0:
		return pos[i]
	return pos[i] - pos[par]

func bone_end(i: int) -> Vector3:
	## Model-space end point of a bone segment (used for skin weights).
	match i:
		HEAD: return pos[HEAD] + Vector3(0, lengths.head_h, 0)
		HAND_L: return pos[HAND_L] + Vector3(-0.005, -lengths.hand, 0)
		HAND_R: return pos[HAND_R] + Vector3(0.005, -lengths.hand, 0)
		TOE_L, TOE_R: return pos[i] + Vector3(0, 0, -0.06 * lengths.scale)
		HIPS: return pos[SPINE]
		SPINE: return pos[CHEST]
		CHEST: return pos[NECK]
		NECK: return pos[HEAD]
		CLAV_L: return pos[UARM_L]
		CLAV_R: return pos[UARM_R]
		UARM_L, UARM_R, FARM_L, FARM_R, THIGH_L, THIGH_R, SHIN_L, SHIN_R, FOOT_L, FOOT_R:
			return pos[i + 1]
		ROOT: return pos[HIPS]
	return pos[i]

func build_skeleton() -> Skeleton3D:
	var sk := Skeleton3D.new()
	sk.name = "Skeleton3D"
	for i in BONES.size():
		sk.add_bone(BONES[i][0])
	for i in BONES.size():
		var par: int = BONES[i][1]
		if par >= 0:
			sk.set_bone_parent(i, par)
		sk.set_bone_rest(i, Transform3D(Basis.IDENTITY, bone_rest_offset(i)))
	sk.reset_bone_poses()
	# motion scale makes hips position tracks proportional to leg length
	sk.motion_scale = hips_height / ref_rig().hips_height
	return sk

func build_skin() -> Skin:
	var sk := Skin.new()
	for i in BONES.size():
		sk.add_named_bind(BONES[i][0], Transform3D(Basis.IDENTITY, -pos[i]))
	return sk

## Reference proportions used when baking the shared animation library.
static var _reference: HumanoidRig
static func ref_rig() -> HumanoidRig:
	if _reference == null:
		_reference = make(archetype("average"))
	return _reference

# -----------------------------------------------------------------------------
# Two-bone IK (analytic). Works in model space with identity-rest bones.
# -----------------------------------------------------------------------------
static func solve_two_bone(hip: Vector3, target: Vector3, l1: float, l2: float, pole: Vector3, parent_global: Basis) -> Array:
	## Returns [thigh_local: Basis, shin_local: Basis, thigh_global: Basis, shin_global: Basis].
	## Bones point along -Y at rest; the joint hinge is local X (positive bend moves the
	## child toward -Z), knee/elbow points toward `pole`.
	var to := target - hip
	var d := clampf(to.length(), absf(l1 - l2) + 0.001, l1 + l2 - 0.0005)
	var dir := to.normalized() if to.length_squared() > 1e-10 else Vector3.DOWN
	var cos_a := clampf((l1 * l1 + d * d - l2 * l2) / (2.0 * l1 * d), -1.0, 1.0)
	var a := acos(cos_a)
	var pp := pole - dir * pole.dot(dir)
	if pp.length_squared() < 1e-8:
		pp = Vector3.FORWARD - dir * Vector3.FORWARD.dot(dir)
	pp = pp.normalized()
	var knee := hip + dir * (l1 * cos(a)) + pp * (l1 * sin(a))
	var tdir := (knee - hip).normalized()
	var sdir := (hip + dir * d - knee).normalized()
	var tpp := pp - tdir * pp.dot(tdir)
	if tpp.length_squared() < 1e-8:
		tpp = pp
	tpp = tpp.normalized()
	var x := tdir.cross(tpp).normalized()
	var y := -tdir
	var z := x.cross(y).normalized()
	var thigh_g := Basis(x, y, z)
	# shin rotation about local X
	var ang := tdir.signed_angle_to(sdir, x)
	var shin_l := Basis(Vector3.RIGHT, ang)
	var thigh_l := parent_global.inverse() * thigh_g
	return [thigh_l.orthonormalized(), shin_l, thigh_g, thigh_g * shin_l]
