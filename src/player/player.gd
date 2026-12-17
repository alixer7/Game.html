class_name Player
extends Fighter
## The hero. Reads input (keyboard/mouse, gamepad or the touch controls, which
## all go through the InputMap) and turns it into Fighter intents. Handles
## lock-on, soft targeting (combat assist) and context interaction.
## A test bot can drive the player through `bot` (same intents, no real input).

var cam: CameraRig
var lock_on := false
var bot: Dictionary = {}          # scripted input for automated tests
var _interact_target: Node = null

func _init() -> void:
	role = "hero"
	team = 0
	max_hp = 160.0
	max_stamina = 110.0
	max_posture = 110.0
	sword_kind = "saif"
	display_name = "Zayd"

func _ready() -> void:
	super._ready()
	Game.player = self
	add_to_group("player")

func _think(_dt: float) -> void:
	var v := Vector2.ZERO
	var pressed := {}
	if bot.is_empty():
		v = Input.get_vector("move_left", "move_right", "move_forward", "move_back")
		sprint = Input.is_action_pressed("sprint")
		block_held = Input.is_action_pressed("block")
		for a in ["attack_light", "attack_heavy", "kick", "dodge", "lock_on", "target_next", "interact", "call_mount"]:
			if Input.is_action_just_pressed(a):
				pressed[a] = true
	else:
		v = bot.get("move", Vector2.ZERO)
		sprint = bot.get("sprint", false)
		block_held = bot.get("block", false)
		for a in bot.get("press", []):
			pressed[a] = true
		bot["press"] = []
	# camera-relative movement
	var fwd := Vector3(0, 0, -1)
	var right := Vector3(1, 0, 0)
	if cam:
		fwd = cam.forward_flat()
		right = cam.right_flat()
	move_input = right * v.x - fwd * v.y
	if move_input.length() > 1.0:
		move_input = move_input.normalized()
	free_aim = move_input if move_input.length() > 0.2 else Vector3.ZERO
	if pressed.has("lock_on"):
		_toggle_lock()
	if pressed.has("target_next"):
		_switch_target()
	_update_targeting()
	if pressed.has("attack_light"):
		request("light")
	if pressed.has("attack_heavy"):
		request("heavy")
	if pressed.has("kick"):
		request("kick")
	if pressed.has("dodge"):
		request("dodge")
	if pressed.has("interact"):
		_interact()
	if pressed.has("call_mount"):
		var mm: MountManager = Game.world.get("mounts") if Game.world else null
		if mm and mount == null:
			mm.call_player_horse(self)

# --- targeting ------------------------------------------------------------------
func _enemy_candidates(max_dist: float) -> Array[Fighter]:
	var out: Array[Fighter] = []
	for f in Fighter.all:
		if f == self or f.team == team or not f.is_alive() or f.state == S.SURRENDER:
			continue
		if f.global_position.distance_to(global_position) <= max_dist:
			out.append(f)
	return out

func _score(f: Fighter, dir: Vector3) -> float:
	var d := f.global_position - global_position
	d.y = 0.0
	var ang := dir.angle_to(d) if dir.length() > 0.1 else 0.0
	return d.length() + ang * 4.0

func _toggle_lock() -> void:
	if lock_on:
		lock_on = false
		target = null
	else:
		var best: Fighter = null
		var bs := INF
		var dir := cam.forward_flat() if cam else forward()
		for f in _enemy_candidates(16.0):
			var s := _score(f, dir)
			if s < bs:
				bs = s
				best = f
		if best:
			lock_on = true
			target = best
			draw_weapon()
	Events.lock_target_changed.emit(target if lock_on else null)

func _switch_target() -> void:
	if not lock_on:
		_toggle_lock()
		return
	var cands := _enemy_candidates(16.0)
	if cands.size() < 2:
		return
	cands.sort_custom(func(a: Fighter, b: Fighter) -> bool:
		return _yaw_to(a) < _yaw_to(b))
	var i := cands.find(target)
	target = cands[(i + 1) % cands.size()]
	Events.lock_target_changed.emit(target)

func _yaw_to(f: Fighter) -> float:
	var d := f.global_position - global_position
	return wrapf(atan2(-d.x, -d.z) - (cam.yaw if cam else 0.0), -PI, PI)

func _update_targeting() -> void:
	if lock_on:
		if target == null or not is_instance_valid(target) or not target.is_alive() or target.state == S.SURRENDER \
				or target.global_position.distance_to(global_position) > 22.0:
			# auto-switch to the next threat to keep group fights flowing
			var nxt: Fighter = null
			var bs := INF
			for f in _enemy_candidates(10.0):
				var s := _score(f, forward())
				if s < bs:
					bs = s
					nxt = f
			target = nxt
			lock_on = nxt != null
			Events.lock_target_changed.emit(target)
		strafe_lock = lock_on
	else:
		strafe_lock = false
		# soft target for attack aim (combat assist): best enemy toward the stick / facing
		var dir := move_input if move_input.length() > 0.2 else forward()
		var best: Fighter = null
		var bs := INF
		var assist := float(Settings.get_value("combat_assist", 0.5))
		var max_d := 2.6 + 2.4 * assist
		for f in _enemy_candidates(max_d):
			var d := f.global_position - global_position
			d.y = 0.0
			if dir.angle_to(d) > deg_to_rad(40.0 + 50.0 * assist):
				continue
			var s := _score(f, dir)
			if s < bs:
				bs = s
				best = f
		target = best
	if cam:
		cam.lock_target = target if lock_on else null

# --- interaction --------------------------------------------------------------------
func _free_mount_near() -> Mount:
	if mount or state != S.MOVE:
		return null
	var best: Mount = null
	var bd := 2.7
	for m in Mount.all:
		if not m.is_free() or m.ai == Mount.AI.SPOOK:
			continue
		var d := m.global_position.distance_to(global_position)
		if d < bd:
			bd = d
			best = m
	return best

func _interact() -> void:
	if mount:
		dismount()
		return
	var best: Fighter = null
	var bd := 2.4
	for f in Fighter.all:
		if f.state == S.SURRENDER:
			var d := f.global_position.distance_to(global_position)
			if d < bd:
				bd = d
				best = f
	if best == null:
		var m := _free_mount_near()
		if m:
			start_mount(m)
			return
		var crowd: CrowdManager = Game.world.get("crowd") if Game.world else null
		if crowd:
			var c := crowd.talkable_near(global_position)
			if c:
				face_instant((c.global_position - global_position).normalized())
				crowd.talk_to(c, global_position)
		return
	if best:
		face_instant((best.global_position - global_position).normalized())
		best.arrest(self)
		Game.add_reputation(25)
		Game.stats["arrests"] = int(Game.stats.get("arrests", 0)) + 1
		Events.notify.emit("Outlaw arrested  +25 reputation", "reward")

func interact_prompt() -> String:
	if mount:
		return "Dismount" if state == S.MOVE and mount.speed < 3.2 else ""
	for f in Fighter.all:
		if f.state == S.SURRENDER and f.global_position.distance_to(global_position) < 2.4:
			return "Arrest"
	if _free_mount_near():
		return "Ride"
	var crowd: CrowdManager = Game.world.get("crowd") if Game.world else null
	if crowd and state == S.MOVE and not visual.weapon_drawn and crowd.talkable_near(global_position) != null:
		return "Talk"
	return ""
