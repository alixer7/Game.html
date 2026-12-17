class_name Fighter
extends CharacterBody3D
## Shared locomotion + sword-combat core for the player, guards, outlaws and
## soldiers. Controllers (Player input, AI brains) only write *intents* in
## _think(): movement, facing target, block held and buffered requests. The
## same rules, costs and timings apply to everyone, so enemies can never do
## anything the player could not.

enum S { MOVE, ATTACK, DODGE, REACT, DOWN, DEAD, SURRENDER, ARRESTED, BUSY }

signal died(killer: Fighter)
signal damaged(amount: float, from: Fighter)
signal state_changed(old_state: int, new_state: int)
signal strike_result(victim: Fighter, result: String)

const R = preload("res://src/characters/humanoid_rig.gd")
const BUFFER_TIME := 0.32
const PARRY_WINDOW := 0.2
const PARRY_SPAM_GAP := 0.45
const GRAVITY := 22.0

static var all: Array[Fighter] = []

@export var role := "bandit"
@export var look_seed := 1
@export var team := 1                 # 0 city/player, 1 outlaws, 2 invaders
@export var max_hp := 100.0
@export var max_stamina := 100.0
@export var max_posture := 100.0
@export var sword_kind := "saif"
@export var power := 1.0              # damage multiplier
@export var attack_speed := 1.0
@export var can_surrender := false

var look: Dictionary
var visual: CharacterVisual
var hp := 100.0
var stamina := 100.0
var posture := 0.0
var state := S.MOVE
var state_t := 0.0
var display_name := ""

# --- intents (written by controllers) ---------------------------------------
var move_input := Vector3.ZERO        # world space, length 0..1
var sprint := false
var walk := false
var block_held := false
var target: Fighter = null            # focus / lock target (faces it in combat stance)
var free_aim := Vector3.ZERO          # preferred attack direction when no target
var strafe_lock := false              # face the target while moving (lock-on)

# --- internal -----------------------------------------------------------------
var move: Dictionary = {}
var move_name := ""
var hit_victims: Array[Fighter] = []
var _prev_seg: Array = []
var _buffer := ""
var _buffer_t := -10.0
var _block_prev := false
var _parry_from := -10.0
var _last_block_press := -10.0
var _stamina_delay := 0.0
var _posture_delay := 0.0
var _react_until := 0.0
var _react_cancel := 0.0
var _vulnerable := false
var _riposte_until := -10.0
var _armor := Vector2(-1, -1)
var _iframes := Vector2(-1, -1)
var _recent_hits: Array[float] = []
var _down_t := 0.0
var _sheath_timer := 0.0
var _turn_lean := 0.0
var _last_yaw := 0.0
var hitstop := 0.0
var speed_scale := 1.0                # body-size speed factor
var radius := 0.32
var height := 1.75
var now := 0.0
var last_attacker: Fighter
var last_hit_time := -10.0
var kills := 0
var debug := false

func _enter_tree() -> void:
	all.append(self)

func _exit_tree() -> void:
	all.erase(self)

func _ready() -> void:
	if visual == null:
		setup_fighter(CharacterLooks.make(role, look_seed))

func setup_fighter(p_look: Dictionary, lod := 0) -> void:
	look = p_look
	visual = CharacterVisual.new()
	visual.name = "Visual"
	add_child(visual)
	visual.setup(look, lod, true)
	visual.equip_sword(sword_kind, false)
	visual.action_event.connect(_on_anim_event)
	var rig := visual.rig
	speed_scale = clampf(visual.leg_scale, 0.6, 1.15)
	height = rig.pos[R.HEAD].y + rig.lengths.head_h * 0.9
	radius = clampf(0.24 * rig.lengths.scale + 0.12 * float(look.get("girth", 0.3)), 0.2, 0.42)
	var cs := CollisionShape3D.new()
	var cap := CapsuleShape3D.new()
	cap.radius = radius
	cap.height = maxf(height, radius * 2.0 + 0.1)
	cs.shape = cap
	cs.position.y = cap.height * 0.5
	add_child(cs)
	collision_layer = 2
	collision_mask = 1 | 2
	floor_snap_length = 0.4
	floor_max_angle = deg_to_rad(50.0)
	safe_margin = 0.02
	hp = max_hp
	stamina = max_stamina
	_last_yaw = rotation.y
	Events.fighter_spawned.emit(self)

# =============================================================================
# Main loop
# =============================================================================
func _physics_process(dt: float) -> void:
	if dt <= 0.0 or visual == null:
		return
	now += dt
	state_t += dt
	_think(dt)
	_tick_resources(dt)
	var adt := dt
	if hitstop > 0.0:
		hitstop -= dt
		adt = dt * 0.04
	_update_state(adt)
	_handle_block_input()
	var hv := Vector3.ZERO
	var rm := Vector3.ZERO
	if state == S.MOVE:
		hv = _locomotion(dt)
		rm = visual.advance(adt)
	else:
		visual.set_locomotion(0.0, Vector2.ZERO, visual.weapon_drawn, adt)
		rm = visual.advance(adt)
		hv = global_basis * rm / dt
		if state == S.ATTACK:
			_attack_tracking(dt)
			hv = _adjust_attack_motion(hv, dt)
		elif state == S.REACT or state == S.DODGE:
			hv = _limit_overlap(hv, dt)
	velocity.x = hv.x
	velocity.z = hv.z
	if is_on_floor():
		velocity.y = -0.5
	else:
		velocity.y -= GRAVITY * dt
	move_and_slide()
	_update_lean(dt)
	if state == S.ATTACK and adt > dt * 0.5:
		_strike_check()

func _think(_dt: float) -> void:
	pass  # overridden by Player / AI

# =============================================================================
# Requests (buffered)
# =============================================================================
func request(kind: String) -> void:
	_buffer = kind
	_buffer_t = now

func _take_buffer(kinds: Array) -> String:
	if _buffer != "" and now - _buffer_t <= BUFFER_TIME and kinds.has(_buffer):
		var b := _buffer
		_buffer = ""
		return b
	return ""

func _peek_buffer() -> String:
	return _buffer if now - _buffer_t <= BUFFER_TIME else ""

# =============================================================================
# Resources
# =============================================================================
func _tick_resources(dt: float) -> void:
	_stamina_delay -= dt
	_posture_delay -= dt
	if _stamina_delay <= 0.0:
		var rate := 30.0
		if is_blocking():
			rate = 12.0
		elif state == S.MOVE and sprint and velocity.length() > 4.0:
			rate = -9.0
		stamina = clampf(stamina + rate * dt, 0.0, max_stamina)
	if _posture_delay <= 0.0 and state != S.REACT:
		var pr := 10.0 + 14.0 * (hp / max_hp)
		if is_blocking():
			pr *= 0.5
		posture = maxf(posture - pr * dt, 0.0)

func use_stamina(v: float) -> void:
	stamina = maxf(stamina - v, 0.0)
	_stamina_delay = 0.65

func add_posture(v: float) -> void:
	posture = minf(posture + v, max_posture)
	_posture_delay = 1.1

# =============================================================================
# State machine
# =============================================================================
func set_state(s: int) -> void:
	if s == state:
		return
	var old := state
	state = s
	state_t = 0.0
	if old == S.ATTACK:
		move = {}
		move_name = ""
		_armor = Vector2(-1, -1)
	if s != S.DODGE:
		_iframes = Vector2(-1, -1)
	state_changed.emit(old, s)

func _update_state(_adt: float) -> void:
	match state:
		S.MOVE:
			_sheath_timer += _adt
			var b := _take_buffer(["light", "heavy", "kick", "dodge"])
			if b != "":
				_start_from_request(b)
		S.ATTACK:
			_update_attack()
		S.DODGE:
			if visual.action_t >= float(HumanoidAnims.META.get(visual.action_name, {}).get("end", 0.42)) or not visual.is_acting():
				_return_to_move(0.15)
			elif visual.action_t > 0.3:
				var b := _take_buffer(["light", "heavy"])
				if b != "":
					_start_from_request(b)
		S.REACT:
			if now >= _react_until:
				_vulnerable = false
				_return_to_move(0.2)
			elif now >= _react_cancel and not _vulnerable:
				var b := _take_buffer(["dodge"])
				if b == "dodge":
					_start_from_request(b)
				elif block_held and visual.weapon_drawn:
					# raise the guard out of a light hit reaction
					_return_to_move(0.1)
		S.DOWN:
			_down_t += _adt
			if _down_t > 1.35 and visual.action_name != "getup":
				visual.play_action("getup", 1.0, 0.12)
				_iframes = Vector2(now, now + 0.6)
			elif visual.action_name == "getup" and visual.action_t >= 0.95:
				posture = 0.0
				_return_to_move(0.2)
		S.SURRENDER, S.ARRESTED, S.DEAD, S.BUSY:
			pass

func _return_to_move(fade := 0.18) -> void:
	visual.stop_action(fade)
	set_state(S.MOVE)

func _start_from_request(b: String) -> void:
	match b:
		"light", "heavy":
			var mn := choose_attack(b == "heavy")
			if mn != "":
				start_attack(mn)
		"kick":
			if stamina > 1.0:
				start_attack("kick")
		"dodge":
			start_dodge()

func choose_attack(heavy: bool) -> String:
	## Picks the move for a light/heavy request: riposte on a vulnerable foe,
	## combo continuation, directional choice (lock-on) or sprint attacks.
	var t := best_target()
	if t and t.is_vulnerable() and _in_front(t, 2.4, 50.0):
		return "riposte"
	if now < _riposte_until and t and _in_front(t, 2.6, 60.0):
		return "riposte"
	var speed := Vector2(velocity.x, velocity.z).length()
	if sprint and speed > 4.0:
		return "atk_h2" if heavy else "atk_lt"
	if state == S.ATTACK and not move.is_empty():
		return String(move.get("heavy_next" if heavy else "next", "atk_l1"))
	if strafe_lock and move_input.length() > 0.5:
		var l := global_basis.inverse() * move_input
		if absf(l.x) > absf(l.z):
			if heavy:
				return "atk_h1"
			return "atk_l1" if l.x > 0.0 else "atk_l2"
		if l.z < 0.0:
			return "atk_h2" if heavy else "atk_lt"
		return "atk_h3" if heavy else "atk_l3"
	return "atk_h1" if heavy else "atk_l1"

# =============================================================================
# Attacks
# =============================================================================
func start_attack(mn: String) -> void:
	var mv := Moves.get_move(mn)
	if mv.is_empty():
		return
	var cost: float = mv.get("stamina", 10.0)
	if stamina < 1.0:
		return
	use_stamina(cost)
	if not visual.weapon_drawn and mn != "kick":
		visual.set_weapon_drawn(true)
	_sheath_timer = 0.0
	set_state(S.ATTACK)
	move = mv
	move_name = mn
	hit_victims.clear()
	_prev_seg = []
	var arm: Array = mv.get("armor", [])
	_armor = Vector2(arm[0], arm[1]) if arm.size() == 2 else Vector2(-1, -1)
	# snap facing toward the intended target at the start (combat assist)
	var aim := _attack_aim_dir()
	if aim != Vector3.ZERO:
		_face_dir(aim, 1.0, 0.35 + 0.5 * float(Settings.get_value("combat_assist", 0.5)))
	var spd := attack_speed * (0.85 if stamina <= 0.0 else 1.0)
	visual.play_action(mn, spd, 0.06, 0.18)
	Events.attack_started.emit(self, mn)

func _attack_aim_dir() -> Vector3:
	var t := best_target()
	if t:
		var d := t.global_position - global_position
		d.y = 0.0
		return d.normalized()
	if free_aim.length() > 0.1:
		return free_aim.normalized()
	return Vector3.ZERO

func _attack_tracking(dt: float) -> void:
	if move.is_empty():
		return
	var hit: Array = move.get("hit", [0.0, 0.0])
	if visual.action_t < float(hit[0]) - 0.03:
		var aim := _attack_aim_dir()
		if aim != Vector3.ZERO:
			_turn_towards(aim, deg_to_rad(float(move.get("track", 360.0))) * dt)

func _update_attack() -> void:
	var t := visual.action_t
	var hit: Array = move.get("hit", [0.0, 0.0])
	# feint: cancel a heavy windup with block
	if move.get("feint", false) and t < float(hit[0]) - 0.05 and block_held and not _block_prev:
		use_stamina(8.0)
		_return_to_move(0.12)
		return
	# combo / cancel windows
	if t >= float(move.get("combo", 9.0)):
		var b := _take_buffer(["light", "heavy", "kick"])
		if b != "":
			_start_from_request(b)
			return
	if t > float(hit[1]) + 0.04:
		var d := _take_buffer(["dodge"])
		if d != "" and stamina > 5.0:
			start_dodge()
			return
	if t >= float(move.get("end", visual.action_len)):
		_return_to_move(0.2)

func best_target() -> Fighter:
	if target and is_instance_valid(target) and target.is_alive():
		return target
	return null

func _in_front(f: Fighter, dist: float, half_angle_deg: float) -> bool:
	var d := f.global_position - global_position
	d.y = 0.0
	if d.length() > dist:
		return false
	return forward().angle_to(d) < deg_to_rad(half_angle_deg)

func _adjust_attack_motion(hv: Vector3, dt: float) -> Vector3:
	## Spacing for strikes: never step into the target's body, and during the
	## windup close a small gap so committed attacks land ("lunge assist").
	var t := best_target()
	if t == null:
		return hv
	var to := t.global_position - global_position
	to.y = 0.0
	var d := to.length()
	if d < 0.01:
		return hv
	var dir := to / d
	var gap := d - radius - t.radius
	var ideal := 0.45 if move_name == "kick" else 0.72
	var fwd := hv.dot(dir)
	var hit: Array = move.get("hit", [0.0, 0.0])
	var left := float(hit[0]) - visual.action_t
	if left > 0.0 and forward().angle_to(dir) < deg_to_rad(45.0) and gap > ideal and gap < ideal + 1.1:
		var assist := 0.4 + 0.6 * (float(Settings.get_value("combat_assist", 0.5)) if self is Player else 0.6)
		var extra := clampf((gap - ideal) / maxf(left, 0.08) - maxf(fwd, 0.0), 0.0, 3.5) * assist
		hv += dir * extra
		fwd = hv.dot(dir)
	var allowed := maxf(gap - 0.32, 0.0) / dt
	if fwd > allowed:
		hv -= dir * (fwd - allowed)
	return hv

func _limit_overlap(hv: Vector3, dt: float) -> Vector3:
	for f in all:
		if f == self or not f.is_alive():
			continue
		var to := f.global_position - global_position
		to.y = 0.0
		var d := to.length()
		if d > 2.0 or d < 0.01:
			continue
		var dir := to / d
		var fwd := hv.dot(dir)
		var allowed := maxf(d - radius - f.radius - 0.25, 0.0) / dt
		if fwd > allowed:
			hv -= dir * (fwd - allowed)
	return hv

# --- hit detection --------------------------------------------------------------------
func strike_segment() -> Array:
	if move_name == "kick":
		return [visual.bone_world(R.SHIN_R), visual.bone_world(R.TOE_R)]
	return visual.blade_segment()

func _strike_check() -> void:
	if move.is_empty():
		return
	var win: Array = move.get("hit", [])
	if win.size() < 2:
		return
	var seg := strike_segment()
	var t := visual.action_t
	if t < float(win[0]) or t > float(win[1]):
		_prev_seg = seg
		return
	var prev: Array = _prev_seg if not _prev_seg.is_empty() else seg
	_prev_seg = seg
	var reach: float = move.get("reach", 1.8) + 1.0
	for f in all:
		if f == self or f.team == team or not f.is_alive() or hit_victims.has(f):
			continue
		if f.global_position.distance_squared_to(global_position) > reach * reach:
			continue
		var p := f.sweep_test(prev, seg)
		if p.x == INF:
			continue
		hit_victims.append(f)
		var vel := ((seg[1] as Vector3) - (prev[1] as Vector3))
		var res := f.receive_strike(self, move, p, vel)
		strike_result.emit(f, res)
		if res == "parry":
			return

func sweep_test(prev: Array, cur: Array) -> Vector3:
	## Swept blade (prev -> cur) against this body's capsules. Returns the hit point or INF.
	if is_invulnerable():
		return Vector3(INF, INF, INF)
	var hips := visual.bone_world(R.HIPS)
	var neck := visual.bone_world(R.NECK)
	var head := visual.head_world()
	var feet := (visual.bone_world(R.FOOT_L) + visual.bone_world(R.FOOT_R)) * 0.5
	var s: float = visual.rig.lengths.scale
	var caps := [[hips + Vector3(0, -0.05, 0), neck, radius * 0.95], [head, head, 0.12 * s + 0.02], [hips, feet + Vector3(0, 0.15, 0), 0.16 * s]]
	var best := INF
	var best_p := Vector3(INF, INF, INF)
	for u: float in [0.12, 0.35, 0.6, 0.82, 1.0]:
		var a: Vector3 = (prev[0] as Vector3).lerp(prev[1], u)
		var b: Vector3 = (cur[0] as Vector3).lerp(cur[1], u)
		for c in caps:
			var pts := Geometry3D.get_closest_points_between_segments(a, b, c[0], c[1])
			var dd := pts[0].distance_to(pts[1])
			if dd < float(c[2]) + 0.03 and dd < best:
				best = dd
				best_p = pts[0]
	return best_p

# =============================================================================
# Receiving strikes
# =============================================================================
func is_alive() -> bool:
	return state != S.DEAD and state != S.ARRESTED

func is_invulnerable() -> bool:
	return now >= _iframes.x and now <= _iframes.y

func is_vulnerable() -> bool:
	return (state == S.REACT and _vulnerable) or state == S.DOWN

func is_blocking() -> bool:
	return state == S.MOVE and block_held and visual.weapon_drawn

func forward() -> Vector3:
	return -global_basis.z

func receive_strike(att: Fighter, mv: Dictionary, point: Vector3, blade_vel: Vector3) -> String:
	if not is_alive() or state == S.SURRENDER:
		return "none"
	if is_invulnerable():
		return "dodge"
	last_attacker = att
	var to_att := att.global_position - global_position
	to_att.y = 0.0
	var frontal := forward().angle_to(to_att) < deg_to_rad(80.0)
	var heavy := Moves.is_heavy(String(mv.name))
	if debug:
		print("%s struck by %s (%s): frontal %s blocking %s held %s state %s drawn %s parry_dt %.2f" % [name, att.name, mv.name, frontal, is_blocking(), block_held, S.keys()[state], visual.weapon_drawn, now - _parry_from])
	if frontal and is_blocking() or (frontal and state == S.REACT and visual.action_name == "block_hit"):
		if now - _parry_from <= PARRY_WINDOW and not mv.get("unblockable", false):
			_do_parry(att, point)
			return "parry"
		if mv.get("unblockable", false):
			_guard_break(point)
			Events.combat_blocked.emit(att, self, {"point": point, "kind": "guard_break"})
			return "guard_break"
		use_stamina(float(mv.blk_stamina))
		add_posture(float(mv.blk_posture))
		var chip: float = float(mv.dmg) * float(mv.chip) * att.power
		if chip > 0.0:
			_apply_damage(chip, att)
		if stamina <= 0.0 or posture >= max_posture:
			_guard_break(point)
			Events.combat_blocked.emit(att, self, {"point": point, "kind": "guard_break"})
			return "guard_break"
		visual.play_action("block_hit", 1.0, 0.03, 0.12)
		set_state(S.REACT)
		_react_until = now + 0.3
		_react_cancel = now + 0.12
		hitstop = 0.06
		att.hitstop = 0.06
		Events.combat_blocked.emit(att, self, {"point": point, "kind": "block", "heavy": heavy})
		return "block"
	# clean hit
	var dmg: float = float(mv.dmg) * att.power
	if mv.get("critical", false):
		dmg *= 1.0
	elif is_vulnerable():
		dmg *= 1.3
	var was_vulnerable := is_vulnerable()
	_apply_damage(dmg, att)
	add_posture(float(mv.posture))
	var info := {"point": point, "dmg": dmg, "heavy": heavy, "critical": mv.get("critical", false), "move": mv.name}
	Events.combat_hit.emit(att, self, info)
	var hs := 0.11 if heavy or mv.get("critical", false) else 0.07
	hitstop = hs
	att.hitstop = hs
	if hp <= 0.0:
		_on_lethal(att)
		return "kill"
	# hyper armour: keep attacking, only damage applies
	if state == S.ATTACK and visual.action_t >= _armor.x and visual.action_t <= _armor.y:
		return "armor"
	_recent_hits.append(now)
	while _recent_hits.size() > 0 and now - _recent_hits[0] > 2.2:
		_recent_hits.pop_front()
	var react: String = mv.get("react", "hit")
	if posture >= max_posture or (react == "knockdown") or _recent_hits.size() >= 4 or (was_vulnerable and mv.get("critical", false)):
		_knockdown(att)
	elif react == "stagger":
		_play_react("stagger", 0.9, 0.55, false)
	else:
		_play_react(_hit_dir_anim(att, blade_vel), 0.42, 0.2, false)
	return "hit"

func _hit_dir_anim(att: Fighter, blade_vel: Vector3) -> String:
	var push := (global_position - att.global_position)
	push.y = 0.0
	var bv := blade_vel
	bv.y = 0.0
	var imp := push.normalized() * 0.45 + bv.normalized() * 0.55
	var l := global_basis.inverse() * imp
	if absf(l.z) >= absf(l.x):
		return "hit_f" if l.z > 0.0 else "hit_b"
	return "hit_l" if l.x > 0.0 else "hit_r"

func _play_react(anim: String, dur: float, cancel_after: float, vulnerable: bool) -> void:
	visual.play_action(anim, 1.0, 0.04, 0.15)
	set_state(S.REACT)
	_react_until = now + dur
	_react_cancel = now + cancel_after
	_vulnerable = vulnerable

func _guard_break(_point: Vector3) -> void:
	posture = max_posture * 0.6
	_play_react("guard_break", 1.0, 0.85, true)
	hitstop = 0.08
	Events.posture_broken.emit(self)

func _do_parry(att: Fighter, point: Vector3) -> void:
	visual.play_action("parry", 1.0, 0.02, 0.12)
	set_state(S.REACT)
	_react_until = now + 0.3
	_react_cancel = now + 0.12
	_riposte_until = now + 0.9
	use_stamina(-8.0)
	att.on_parried(self)
	hitstop = 0.12
	att.hitstop = 0.12
	Events.combat_parried.emit(att, self, {"point": point})

func on_parried(_by: Fighter) -> void:
	add_posture(32.0)
	if posture >= max_posture:
		_guard_break(Vector3.ZERO)
	else:
		_play_react("parried", 0.85, 0.85, true)

func _knockdown(_att: Fighter) -> void:
	_recent_hits.clear()
	visual.play_action("knockdown", 1.0, 0.04, 0.2)
	set_state(S.DOWN)
	_down_t = 0.0
	_iframes = Vector2(now + 0.25, now + 0.9)

func _apply_damage(v: float, from: Fighter) -> void:
	hp = maxf(hp - v, 0.0)
	last_hit_time = now
	damaged.emit(v, from)

func _on_lethal(att: Fighter) -> void:
	if can_surrender and att and att.team == 0 and randf() < 0.55:
		hp = 1.0
		surrender(att)
		return
	die(att)

func die(killer: Fighter) -> void:
	set_state(S.DEAD)
	visual.play_action("death", 1.0, 0.05, 0.3)
	collision_layer = 0
	if killer:
		killer.kills += 1
	died.emit(killer)
	Events.combatant_died.emit(self, killer)

func surrender(to: Fighter) -> void:
	set_state(S.SURRENDER)
	visual.play_action("surrender", 1.0, 0.1)
	visual.set_weapon_drawn(false)
	Events.combatant_surrendered.emit(self, to)
	await get_tree().create_timer(1.0).timeout
	if state == S.SURRENDER:
		visual.play_action("surrender_loop", 1.0, 0.2)

func arrest(by: Fighter) -> void:
	if state != S.SURRENDER:
		return
	set_state(S.ARRESTED)
	visual.play_action("arrested", 1.0, 0.15)
	collision_layer = 0
	Events.combatant_arrested.emit(self, by)
	await get_tree().create_timer(1.2).timeout
	if state == S.ARRESTED:
		visual.play_action("arrested_loop", 1.0, 0.2)

# =============================================================================
# Dodge / block
# =============================================================================
func start_dodge() -> void:
	if stamina < 4.0:
		return
	use_stamina(18.0)
	var l := global_basis.inverse() * move_input
	var anim := "dodge_b"
	if move_input.length() > 0.3:
		if absf(l.x) > absf(l.z) * 1.1:
			anim = "dodge_r" if l.x > 0.0 else "dodge_l"
		elif l.z < 0.0:
			anim = "dodge_f"
	if anim == "dodge_f" and not strafe_lock:
		# free mode: roll toward the input direction
		_face_dir(move_input.normalized(), 1.0, 1.0)
	var meta: Dictionary = HumanoidAnims.META.get(anim, {})
	var fr: Array = meta.get("iframes", [0.0, 0.2])
	set_state(S.DODGE)
	_iframes = Vector2(now + float(fr[0]), now + float(fr[1]))
	visual.play_action(anim, 1.0, 0.04, 0.15)

func _handle_block_input() -> void:
	var pressed := block_held and not _block_prev
	_block_prev = block_held
	if pressed:
		if now - _last_block_press > PARRY_SPAM_GAP:
			_parry_from = now
		_last_block_press = now
		if not visual.weapon_drawn and state == S.MOVE:
			draw_weapon()
	var want := 1.0 if is_blocking() else 0.0
	visual.set_upper("block", want)

func draw_weapon() -> void:
	if visual.weapon_drawn:
		return
	_sheath_timer = 0.0
	visual.play_upper_once("draw", 1.5)

func sheath_weapon() -> void:
	if not visual.weapon_drawn:
		return
	visual.play_upper_once("sheath", 1.3)

func _on_anim_event(anim: String) -> void:
	if anim == "draw":
		visual.set_weapon_drawn(true)
	elif anim == "sheath":
		visual.set_weapon_drawn(false)

# =============================================================================
# Locomotion
# =============================================================================
func combat_stance() -> bool:
	return visual.weapon_drawn and strafe_lock and best_target() != null and not (sprint and move_input.length() > 0.5)

func max_speed() -> float:
	var inp := move_input.length()
	var spd: float
	if is_blocking():
		spd = 1.25
	elif combat_stance():
		spd = 1.75
	elif sprint:
		spd = 6.2
	elif walk or inp < 0.55:
		spd = 1.55
	else:
		spd = 4.3
	return spd * speed_scale

func _locomotion(dt: float) -> Vector3:
	var inp := move_input
	if inp.length() > 1.0:
		inp = inp.normalized()
	var want := inp * max_speed()
	if inp.length() < 0.55 and inp.length() > 0.05 and not is_blocking() and not combat_stance():
		want = inp.normalized() * lerpf(0.6, 1.55, inp.length() / 0.55) * speed_scale
	var hv := Vector3(velocity.x, 0, velocity.z)
	var accel := 16.0 if want.length() > hv.length() else 20.0
	hv = hv.move_toward(want, accel * dt)
	var stance := combat_stance()
	if stance:
		var td := best_target().global_position - global_position
		td.y = 0.0
		if td.length() > 0.05:
			_turn_towards(td.normalized(), 9.0 * dt)
	elif hv.length() > 0.15:
		var rate := 11.0 if hv.length() < 5.0 else 7.0
		_turn_towards(want.normalized() if want.length() > 0.1 else hv.normalized(), rate * dt)
	var local := global_basis.inverse() * hv
	var spd := hv.length()
	visual.set_locomotion(spd, Vector2(local.x, -local.z), visual.weapon_drawn and (stance or is_blocking() or spd < 3.0), dt)
	if visual.weapon_drawn and not stance and _sheath_timer > 9.0 and not is_blocking() and state == S.MOVE and not visual.upper_once:
		sheath_weapon()
		_sheath_timer = -100.0
	return hv

func _face_dir(dir: Vector3, _blend: float, max_angle: float) -> void:
	## Instantly rotates toward dir by at most max_angle (radians).
	_turn_towards(dir, max_angle)

func _turn_towards(dir: Vector3, max_step: float) -> void:
	if dir.length_squared() < 0.0001:
		return
	var want := atan2(-dir.x, -dir.z)
	var diff := wrapf(want - rotation.y, -PI, PI)
	rotation.y += clampf(diff, -max_step, max_step)

func _update_lean(dt: float) -> void:
	var yaw_rate := wrapf(rotation.y - _last_yaw, -PI, PI) / dt
	_last_yaw = rotation.y
	var spd := Vector2(velocity.x, velocity.z).length()
	var target_lean := clampf(yaw_rate * spd * 0.012, -0.22, 0.22) if state == S.MOVE else 0.0
	_turn_lean = lerpf(_turn_lean, target_lean, 1.0 - exp(-8.0 * dt))
	visual.rotation.z = _turn_lean

func face_instant(dir: Vector3) -> void:
	_turn_towards(dir, PI)
