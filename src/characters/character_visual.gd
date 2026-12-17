class_name CharacterVisual
extends Node3D
## Visual + animation side of any humanoid (player, NPCs, enemies).
##
## Builds skeleton, skinned clay mesh and an AnimationTree:
##   civilian locomotion (idle + 1D blend space, phase-synced, rate-scaled)
##   combat footwork    (guard idle + 2D strafe blend space)
##   upper-body layer   (block / carry / hands behind back ...)
##   action layer       (two alternating slots with cross-fade, root motion)
## The owner calls advance(dt) every physics frame (manual processing) and
## applies the returned root motion. Hitstop is done by advancing with dt = 0.

signal action_finished(action_name: String)
signal action_event(action_name: String)

const R = preload("res://src/characters/humanoid_rig.gd")

var rig: HumanoidRig
var look: Dictionary
var skeleton: Skeleton3D
var mesh_instance: MeshInstance3D
var tree: AnimationTree
var player: AnimationPlayer   # crowd mode (no tree)
var lib: AnimationLibrary
var motion_scale := 1.0
var leg_scale := 1.0

# action state
var action_name := ""
var action_t := 0.0
var action_len := 0.0
var action_speed := 1.0
var action_fade_out := 0.15
var _action_amount := 0.0
var _action_target := 0.0
var _action_fade_in := 0.08
var _slot := 0
var _event_fired := false
var _upper_amount := 0.0
var _upper_target := 0.0
var _combat_amount := 0.0
var _combat_target := 0.0
var _move_amount := 0.0
var upper_name := ""
var upper_t := 0.0
var upper_once := false
var upper_speed := 1.0
var _upper_event_fired := false

# attachments
var sword_kind := ""
var sword: MeshInstance3D
var scabbard: MeshInstance3D
var shield: MeshInstance3D
var _hand_att: BoneAttachment3D
var _hip_att: BoneAttachment3D
var _arm_att: BoneAttachment3D
var weapon_drawn := false
var riding := false            # seated on a mount: upper-body layer goes on top of the seat pose
var grip_offset := Vector3.ZERO
var blade_len := 0.85

func setup(p_look: Dictionary, lod := 0, use_tree := true) -> void:
	look = p_look
	rig = HumanoidRig.make(look.body)
	skeleton = rig.build_skeleton()
	add_child(skeleton)
	motion_scale = skeleton.motion_scale
	leg_scale = rig.leg_length / HumanoidRig.ref_rig().leg_length
	mesh_instance = MeshInstance3D.new()
	mesh_instance.mesh = CharacterCache.mesh(look, rig, lod)
	mesh_instance.skin = rig.build_skin()
	skeleton.add_child(mesh_instance)
	mesh_instance.skeleton = NodePath("..")
	grip_offset = Vector3(0, -0.45 * rig.lengths.hand, -0.006 * rig.lengths.scale)
	lib = HumanoidAnims.library()
	if use_tree:
		_build_tree()
	else:
		player = AnimationPlayer.new()
		add_child(player)
		player.add_animation_library("", lib)
		player.play("idle")
		player.seek(randf() * 3.0)

# -----------------------------------------------------------------------------
# AnimationTree
# -----------------------------------------------------------------------------
func _anim_node(anim: String) -> AnimationNodeAnimation:
	var n := AnimationNodeAnimation.new()
	n.animation = anim
	return n

func _build_tree() -> void:
	var bt := AnimationNodeBlendTree.new()
	# civilian locomotion
	var bs := AnimationNodeBlendSpace1D.new()
	bs.min_space = 0.0
	bs.max_space = 7.0
	bs.sync = true
	bs.add_blend_point(_anim_node(look.get("walk_anim", "walk")), 1.35, -1, "walk")
	bs.add_blend_point(_anim_node("jog"), 3.0, -1, "jog")
	bs.add_blend_point(_anim_node("run"), 4.6, -1, "run")
	bs.add_blend_point(_anim_node("sprint"), 6.4, -1, "sprint")
	bt.add_node("loco", bs)
	bt.add_node("loco_ts", AnimationNodeTimeScale.new())
	bt.connect_node("loco_ts", 0, "loco")
	bt.add_node("idle", _anim_node(look.get("idle_anim", "idle")))
	bt.add_node("move", AnimationNodeBlend2.new())
	bt.connect_node("move", 0, "idle")
	bt.connect_node("move", 1, "loco_ts")
	# combat footwork
	var bs2 := AnimationNodeBlendSpace2D.new()
	bs2.sync = true
	bs2.add_blend_point(_anim_node("guard_fwd"), Vector2(0, 1), -1, "guard_fwd")
	bs2.add_blend_point(_anim_node("guard_back"), Vector2(0, -1), -1, "guard_back")
	bs2.add_blend_point(_anim_node("strafe_r"), Vector2(1, 0), -1, "strafe_r")
	bs2.add_blend_point(_anim_node("strafe_l"), Vector2(-1, 0), -1, "strafe_l")
	bs2.add_blend_point(_anim_node("run_sword"), Vector2(0, 2.2), -1, "run_sword")
	bs2.max_space = Vector2(1, 2.2)
	bt.add_node("cloco", bs2)
	bt.add_node("cloco_ts", AnimationNodeTimeScale.new())
	bt.connect_node("cloco_ts", 0, "cloco")
	bt.add_node("cidle", _anim_node("guard_idle"))
	bt.add_node("cmove", AnimationNodeBlend2.new())
	bt.connect_node("cmove", 0, "cidle")
	bt.connect_node("cmove", 1, "cloco_ts")
	bt.add_node("combat", AnimationNodeBlend2.new())
	bt.connect_node("combat", 0, "move")
	bt.connect_node("combat", 1, "cmove")
	# upper body layer
	var up := AnimationNodeBlend2.new()
	up.filter_enabled = true
	for b in AnimBake.UPPER_BONES:
		up.set_filter_path(NodePath("Skeleton3D:" + b), true)
	bt.add_node("upper", up)
	bt.add_node("upper_a", _anim_node("block"))
	bt.add_node("upper_seek", AnimationNodeTimeSeek.new())
	bt.connect_node("upper_seek", 0, "upper_a")
	bt.connect_node("upper", 0, "combat")
	bt.connect_node("upper", 1, "upper_seek")
	# action layer: two alternating slots
	var xf := AnimationNodeTransition.new()
	xf.input_count = 2
	xf.set_input_reset(0, true)
	xf.set_input_reset(1, true)
	xf.xfade_time = 0.1
	bt.add_node("act_xf", xf)
	bt.add_node("act_a", _anim_node("guard_idle"))
	bt.add_node("act_b", _anim_node("guard_idle"))
	bt.connect_node("act_xf", 0, "act_a")
	bt.connect_node("act_xf", 1, "act_b")
	bt.add_node("act_ts", AnimationNodeTimeScale.new())
	bt.connect_node("act_ts", 0, "act_xf")
	bt.add_node("action", AnimationNodeBlend2.new())
	bt.connect_node("action", 0, "upper")
	bt.connect_node("action", 1, "act_ts")
	# riding: the seat pose lives in the action layer, so upper-body overrides
	# (block, draw, sheath) are layered again on top of it
	var post := AnimationNodeBlend2.new()
	post.filter_enabled = true
	for b in AnimBake.UPPER_BONES:
		post.set_filter_path(NodePath("Skeleton3D:" + b), true)
	bt.add_node("post_upper", post)
	bt.add_node("upper_b", _anim_node("block"))
	bt.add_node("upper_b_seek", AnimationNodeTimeSeek.new())
	bt.connect_node("upper_b_seek", 0, "upper_b")
	bt.connect_node("post_upper", 0, "action")
	bt.connect_node("post_upper", 1, "upper_b_seek")
	bt.connect_node("output", 0, "post_upper")
	tree = AnimationTree.new()
	tree.name = "AnimationTree"
	add_child(tree)
	tree.add_animation_library("", lib)
	tree.tree_root = bt
	tree.root_node = NodePath("..")
	tree.root_motion_track = NodePath("Skeleton3D:root")
	tree.callback_mode_process = AnimationMixer.ANIMATION_CALLBACK_MODE_PROCESS_MANUAL
	tree.active = true
	tree.set("parameters/loco_ts/scale", 1.0)
	tree.set("parameters/cloco_ts/scale", 1.0)
	tree.set("parameters/act_ts/scale", 1.0)

const _CIV_PTS := [[1.35, "walk"], [3.0, "jog"], [4.6, "run"], [6.4, "sprint"]]

func _civ_stride(ref_speed: float) -> float:
	## Stride (m per normalised cycle) of the blended civilian gait at a reference-body speed.
	if ref_speed <= 1.35:
		return HumanoidAnims.gait_stride(look.get("walk_anim", "walk"))
	for i in range(1, _CIV_PTS.size()):
		var hi: float = _CIV_PTS[i][0]
		if ref_speed <= hi:
			var lo: float = _CIV_PTS[i - 1][0]
			var a := HumanoidAnims.gait_stride(_CIV_PTS[i - 1][1] if i > 1 else look.get("walk_anim", "walk"))
			var b := HumanoidAnims.gait_stride(_CIV_PTS[i][1])
			return lerpf(a, b, (ref_speed - lo) / (hi - lo))
	return HumanoidAnims.gait_stride("sprint")

func _combat_stride(d: Vector2, run_amt: float) -> float:
	var fb := HumanoidAnims.gait_stride("guard_fwd") if d.y >= 0.0 else HumanoidAnims.gait_stride("guard_back")
	var side := HumanoidAnims.gait_stride("strafe_r")
	var ax := absf(d.x) / maxf(absf(d.x) + absf(d.y), 0.001)
	return lerpf(lerpf(fb, side, ax), HumanoidAnims.gait_stride("run"), run_amt)

func set_locomotion(speed: float, local_dir: Vector2, combat: bool, dt: float) -> void:
	## speed m/s; local_dir = movement direction in character space (x right, y forward).
	if tree == null:
		_crowd_locomotion(speed)
		return
	_combat_target = 1.0 if combat else 0.0
	var moving := clampf((speed - 0.08) / 0.3, 0.0, 1.0)
	_move_amount = move_toward(_move_amount, moving, dt * 5.0)
	# blend positions and strides are authored for the reference body
	var ref_speed := maxf(speed, 0.35) / leg_scale
	tree.set("parameters/loco/blend_position", clampf(ref_speed, 1.35, 6.4))
	tree.set("parameters/move/blend_amount", _move_amount)
	tree.set("parameters/cmove/blend_amount", _move_amount)
	tree.set("parameters/loco_ts/scale", ref_speed / _civ_stride(ref_speed))
	var d := local_dir.normalized() if local_dir.length_squared() > 0.0001 else Vector2(0, 1)
	var run_amt := clampf((ref_speed - 1.9) / 2.4, 0.0, 1.0) * clampf(d.y * 2.0, 0.0, 1.0)
	tree.set("parameters/cloco/blend_position", Vector2(d.x * (1.0 - run_amt), lerpf(d.y, 2.2, run_amt)))
	tree.set("parameters/cloco_ts/scale", ref_speed / _combat_stride(d, run_amt))

func _crowd_locomotion(speed: float) -> void:
	var want := "idle"
	var ref_speed := speed / leg_scale
	if ref_speed > 3.8:
		want = "run"
	elif ref_speed > 2.0:
		want = "jog"
	elif ref_speed > 0.25:
		want = look.get("walk_anim", "walk")
	else:
		want = look.get("idle_anim", "idle")
	if player.current_animation != want and action_name == "":
		player.play(want, 0.25)
	if want != "idle" and want != look.get("idle_anim", "idle"):
		player.speed_scale = maxf(ref_speed, 0.35) / _civ_stride(maxf(ref_speed, 0.35))
	else:
		player.speed_scale = 1.0

func set_upper(anim: String, amount: float, restart := false) -> void:
	## Upper-body layer (block hold, carry, gestures). restart = play from frame 0.
	if tree == null:
		return
	if upper_once and not restart:
		return  # a one-shot (draw / sheath) owns the upper body until it ends
	var bt := tree.tree_root as AnimationNodeBlendTree
	var node := bt.get_node("upper_a") as AnimationNodeAnimation
	if anim != "" and (node.animation != anim or restart):
		node.animation = anim
		(bt.get_node("upper_b") as AnimationNodeAnimation).animation = anim
		tree.set("parameters/upper_seek/seek_request", 0.0)
		tree.set("parameters/upper_b_seek/seek_request", 0.0)
		upper_name = anim
		upper_t = 0.0
	_upper_target = amount

func play_upper_once(anim: String, speed := 1.0) -> void:
	## One-shot on the upper body (draw / sheath) that fades out by itself.
	upper_once = false
	set_upper(anim, 1.0, true)
	upper_once = true
	upper_speed = speed
	_upper_event_fired = false

func play_action(anim: String, speed := 1.0, fade_in := 0.07, fade_out := 0.15, xfade := 0.09) -> void:
	if not lib.has_animation(anim):
		push_warning("missing animation " + anim)
		return
	action_name = anim
	action_t = 0.0
	action_speed = speed
	action_len = lib.get_animation(anim).length
	action_fade_out = fade_out
	_event_fired = false
	if tree == null:
		player.play(anim, fade_in, speed)
		return
	var bt := tree.tree_root as AnimationNodeBlendTree
	var chaining := _action_amount > 0.3
	_slot = 1 - _slot
	(bt.get_node("act_a" if _slot == 0 else "act_b") as AnimationNodeAnimation).animation = anim
	(bt.get_node("act_xf") as AnimationNodeTransition).xfade_time = xfade if chaining else 0.0
	tree.set("parameters/act_xf/transition_request", "state_%d" % _slot)
	tree.set("parameters/act_ts/scale", speed)
	_action_target = 1.0
	_action_fade_in = fade_in

func set_action_speed(speed: float) -> void:
	## Playback rate of the current action (gait-synced riding loops).
	action_speed = speed
	if tree:
		tree.set("parameters/act_ts/scale", speed)

func stop_action(fade := 0.15) -> void:
	_action_target = 0.0
	action_fade_out = fade
	action_name = ""

func is_acting() -> bool:
	return action_name != ""

func advance(dt: float) -> Vector3:
	## Advances animation by dt (0 = frozen, e.g. hitstop). Returns root motion (model space, metres).
	if action_name != "":
		action_t += dt * action_speed
		var meta: Dictionary = HumanoidAnims.META.get(action_name, {})
		if not _event_fired and meta.has("event") and action_t >= float(meta.event):
			_event_fired = true
			action_event.emit(action_name)
		if action_t >= action_len:
			var fin := action_name
			if not lib.get_animation(action_name).loop_mode:
				_action_target = 0.0
				action_name = ""
			else:
				action_t = fmod(action_t, maxf(action_len, 0.001))
			action_finished.emit(fin)
	if tree == null:
		if action_name == "" and player.current_animation in HumanoidAnims.META:
			player.play(look.get("idle_anim", "idle"), 0.2)
		return Vector3.ZERO
	if upper_once:
		upper_t += dt * upper_speed
		var um: Dictionary = HumanoidAnims.META.get(upper_name, {})
		if not _upper_event_fired and um.has("event") and upper_t >= float(um.event):
			_upper_event_fired = true
			action_event.emit(upper_name)
		if upper_t >= float(um.get("end", lib.get_animation(upper_name).length)) - 0.12:
			upper_once = false
			_upper_target = 0.0
			action_finished.emit(upper_name)
	var rate := 1.0 / maxf(_action_fade_in, 0.001) if _action_target > _action_amount else 1.0 / maxf(action_fade_out, 0.001)
	_action_amount = move_toward(_action_amount, _action_target, dt * rate)
	_upper_amount = move_toward(_upper_amount, _upper_target, dt * 8.0)
	_combat_amount = move_toward(_combat_amount, _combat_target, dt * 4.0)
	tree.set("parameters/action/blend_amount", _action_amount)
	tree.set("parameters/upper/blend_amount", _upper_amount)
	tree.set("parameters/post_upper/blend_amount", _upper_amount if riding else 0.0)
	tree.set("parameters/combat/blend_amount", _combat_amount)
	tree.advance(dt)
	return tree.get_root_motion_position() * motion_scale

# -----------------------------------------------------------------------------
# Weapons
# -----------------------------------------------------------------------------
func equip_sword(kind: String, drawn := false) -> void:
	sword_kind = kind
	blade_len = WeaponBuilder.blade_length(kind)
	if sword == null:
		sword = MeshInstance3D.new()
		sword.name = "Sword"
	sword.mesh = WeaponBuilder.sword(kind)
	if scabbard == null:
		scabbard = MeshInstance3D.new()
		scabbard.name = "Scabbard"
		_hip_att = BoneAttachment3D.new()
		_hip_att.bone_name = "hips"
		skeleton.add_child(_hip_att)
		_hip_att.add_child(scabbard)
	scabbard.mesh = WeaponBuilder.scabbard(kind)
	scabbard.transform = _scabbard_xf()
	if _hand_att == null:
		_hand_att = BoneAttachment3D.new()
		_hand_att.bone_name = "hand_R"
		skeleton.add_child(_hand_att)
	set_weapon_drawn(drawn)

func _scabbard_xf() -> Transform3D:
	var s: float = rig.lengths.scale
	var hip_r: float = rig.lengths.hip_w + 0.12 * s
	var blade_dir := Vector3(-0.14, -0.36, 0.92).normalized()
	var b := AnimBake.hand_basis(blade_dir, Vector3(0, 0.3, 1).cross(blade_dir).cross(blade_dir) * -1.0)
	return Transform3D(b, Vector3(-hip_r, -0.02 * s, -0.12 * s))

func set_weapon_drawn(drawn: bool) -> void:
	weapon_drawn = drawn
	if sword == null:
		return
	if sword.get_parent():
		sword.get_parent().remove_child(sword)
	if drawn:
		_hand_att.add_child(sword)
		sword.transform = Transform3D(Basis.IDENTITY, grip_offset)
	else:
		_hip_att.add_child(sword)
		sword.transform = _scabbard_xf()

func equip_shield(kind := "round") -> void:
	if shield == null:
		shield = MeshInstance3D.new()
		_arm_att = BoneAttachment3D.new()
		_arm_att.bone_name = "forearm_L"
		skeleton.add_child(_arm_att)
		_arm_att.add_child(shield)
	shield.mesh = WeaponBuilder.shield(kind)
	shield.transform = Transform3D(Basis.IDENTITY, Vector3(-0.05, -rig.lengths.fore * 0.5, 0.0))

func blade_segment() -> Array:
	## World-space [base, tip] of the drawn blade, computed from the live pose.
	var hand_i := R.HAND_R
	var gp := skeleton.global_transform * skeleton.get_bone_global_pose(hand_i)
	var grip := gp * grip_offset
	var b := gp.basis.orthonormalized()
	var base := grip + b * Vector3(0, 0, -0.08)
	var tip := grip + b * Vector3(0, 0.08, -blade_len)
	return [base, tip]

func bone_world(i: int) -> Vector3:
	return (skeleton.global_transform * skeleton.get_bone_global_pose(i)).origin

func head_world() -> Vector3:
	return bone_world(R.HEAD) + global_basis.y * rig.lengths.head_h * 0.5
