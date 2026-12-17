class_name EnemyFighter
extends Fighter
## AI swordsman. Uses exactly the player's move set and rules; difficulty comes
## from decisions: reading attacks (reaction time, parry timing error), spacing,
## stamina management, punishing openings, feints, guard breaks, retreating to
## regroup, coordination through the CombatDirector (no unfair swarming),
## morale (flee / surrender when beaten).

const STYLES := {
	# parry: chance to attempt a parry on a seen attack, block: chance to block,
	# dodge: chance to dodge, aggr: attack eagerness, combo: max attacks per turn,
	# heavy: share of heavy attacks, kick: chance to kick a turtling foe, feint: heavy->feint chance
	"thief": {"skill": 0.35, "parry": 0.05, "block": 0.25, "dodge": 0.45, "aggr": 0.55, "combo": 2, "heavy": 0.1, "kick": 0.1, "feint": 0.0, "hp": 60.0, "posture": 80.0},
	"bandit": {"skill": 0.45, "parry": 0.15, "block": 0.5, "dodge": 0.15, "aggr": 0.6, "combo": 3, "heavy": 0.25, "kick": 0.25, "feint": 0.05, "hp": 85.0, "posture": 95.0},
	"brute": {"skill": 0.4, "parry": 0.05, "block": 0.45, "dodge": 0.05, "aggr": 0.7, "combo": 2, "heavy": 0.6, "kick": 0.45, "feint": 0.0, "hp": 130.0, "posture": 150.0},
	"soldier": {"skill": 0.6, "parry": 0.3, "block": 0.6, "dodge": 0.1, "aggr": 0.45, "combo": 3, "heavy": 0.3, "kick": 0.3, "feint": 0.1, "hp": 105.0, "posture": 110.0},
	"invader": {"skill": 0.55, "parry": 0.2, "block": 0.5, "dodge": 0.12, "aggr": 0.65, "combo": 3, "heavy": 0.35, "kick": 0.3, "feint": 0.1, "hp": 110.0, "posture": 110.0},
	"elite": {"skill": 0.8, "parry": 0.5, "block": 0.45, "dodge": 0.25, "aggr": 0.6, "combo": 4, "heavy": 0.35, "kick": 0.35, "feint": 0.35, "hp": 170.0, "posture": 140.0},
	"commander": {"skill": 0.9, "parry": 0.6, "block": 0.4, "dodge": 0.2, "aggr": 0.65, "combo": 4, "heavy": 0.4, "kick": 0.4, "feint": 0.4, "hp": 240.0, "posture": 170.0},
}

var foe: Fighter
var style := "bandit"
var st: Dictionary
var skill := 0.5
var morale := 1.0
var difficulty := 1.0             # global scaler on skill (settings)
var brain := "approach"
var _next_decide := 0.0
var _circle_dir := 1.0
var _circle_dist := 3.6
var _plan: Array[String] = []
var _plan_t := 0.0
var _def_kind := ""
var _def_at := -1.0
var _def_until := -1.0
var _retreat_until := 0.0
var _feint_at := -1.0
var _foe_block_time := 0.0
var _foe_seen_time := 0.0
var _rng := RandomNumberGenerator.new()
var _hold_block_until := 0.0
var alerted := true

func _ready() -> void:
	_rng.randomize()
	if style == "bandit":
		style = _style_for_role(role)
	st = STYLES.get(style, STYLES.bandit)
	max_hp = float(st.hp)
	max_posture = float(st.posture)
	skill = clampf(float(st.skill) * difficulty, 0.05, 0.97)
	super._ready()
	if look.get("archetype", "") == "brute" and style != "commander" and style != "elite":
		st = STYLES.brute
		max_hp = float(st.hp)
		max_posture = float(st.posture)
		power = 1.25
		attack_speed = 0.9
	elif look.get("archetype", "") == "slender" or look.get("archetype", "") == "dwarf":
		attack_speed = 1.06
	hp = max_hp
	_circle_dir = 1.0 if _rng.randf() < 0.5 else -1.0
	_circle_dist = _rng.randf_range(3.2, 4.4)
	Events.attack_started.connect(_on_attack_started)
	damaged.connect(_on_damaged)
	Events.combatant_died.connect(_on_someone_died)
	can_surrender = style in ["thief", "bandit"]

func _style_for_role(r: String) -> String:
	match r:
		"thief": return "thief"
		"guard", "soldier": return "soldier"
		"invader": return "invader"
		"elite": return "elite"
		"commander": return "commander"
	return "bandit"

# =============================================================================
func _think(dt: float) -> void:
	move_input = Vector3.ZERO
	sprint = false
	if not is_alive() or state == S.SURRENDER:
		block_held = false
		_release()
		return
	if foe == null or not is_instance_valid(foe) or not foe.is_alive() or foe.state == S.SURRENDER:
		foe = _find_foe()
		if foe == null:
			target = null
			strafe_lock = false
			block_held = false
			return
	target = foe
	strafe_lock = true
	var to := foe.global_position - global_position
	to.y = 0.0
	var d := to.length()
	var dir := to / maxf(d, 0.001)
	if foe.is_blocking():
		_foe_block_time += dt
	else:
		_foe_block_time = maxf(_foe_block_time - dt * 0.5, 0.0)
	_defend(dt, d)
	if state != S.MOVE and state != S.ATTACK:
		return
	# morale check
	if hp < max_hp * 0.3 and morale < 0.45 and can_surrender and _rng.randf() < 0.004:
		_release()
		surrender(foe)
		return
	if now >= _next_decide:
		_decide(d)
		_next_decide = now + _rng.randf_range(0.12, 0.3) * (1.4 - skill * 0.6)
	_act(d, dir)
	# keep spacing from allies
	move_input += _separation() * 0.8
	if move_input.length() > 1.0:
		move_input = move_input.normalized()

func _find_foe() -> Fighter:
	var best: Fighter = null
	var bd := 30.0
	for f in Fighter.all:
		if f.team == team or not f.is_alive() or f.state == S.SURRENDER or f.team < 0:
			continue
		var dd := f.global_position.distance_to(global_position)
		if dd < bd:
			bd = dd
			best = f
	return best

func _decide(d: float) -> void:
	var has_tok := CombatDirector.has_token(self, foe)
	if now < _retreat_until:
		brain = "retreat"
		return
	if stamina < max_stamina * 0.22:
		brain = "retreat"
		_retreat_until = now + _rng.randf_range(1.2, 2.2)
		_release()
		return
	# punish openings
	if foe.is_vulnerable() and d < 3.2:
		if CombatDirector.request_token(self, foe):
			brain = "attack"
			_plan = ["light"]
			return
	if brain == "attack" and has_tok:
		if _plan.is_empty() and state == S.MOVE:
			_release()
			brain = "circle"
			if _rng.randf() < 0.5:
				_retreat_until = now + _rng.randf_range(0.4, 1.0)
		return
	if d > 9.0:
		brain = "approach"
		return
	var eager := float(st.aggr) * (0.6 + 0.4 * stamina / max_stamina)
	if _rng.randf() < eager * 0.5 and CombatDirector.request_token(self, foe):
		brain = "attack"
		_build_plan()
		return
	brain = "circle"
	if _rng.randf() < 0.08:
		_circle_dir = -_circle_dir
	if _rng.randf() < 0.1:
		_circle_dist = _rng.randf_range(2.8, 4.6)

func _build_plan() -> void:
	_plan.clear()
	var n := _rng.randi_range(1, int(st.combo))
	# guard breaker vs a turtling foe
	if _foe_block_time > 0.8 and _rng.randf() < float(st.kick):
		_plan.append("kick")
		_plan.append("light")
		return
	for i in n:
		if _rng.randf() < float(st.heavy):
			_plan.append("heavy")
			break
		_plan.append("light")
	if _rng.randf() < float(st.feint) and not _plan.has("heavy"):
		_plan.push_front("feint")

func _act(d: float, dir: Vector3) -> void:
	var right := Vector3(-dir.z, 0, dir.x)
	if _def_kind != "" and now <= _def_until:
		# committed to defending this attack: hold ground, no new swings
		move_input = right * _circle_dir * 0.25
		return
	match brain:
		"approach":
			move_input = dir
			sprint = d > 8.0
			strafe_lock = d < 6.0
		"circle":
			var radial := clampf((d - _circle_dist) * 0.8, -1.0, 1.0)
			move_input = dir * radial + right * _circle_dir * 0.55
			if not visual.weapon_drawn and d < 8.0:
				draw_weapon()
		"retreat":
			move_input = -dir * (0.8 if d < 5.0 else 0.0) + right * _circle_dir * 0.3
		"attack":
			var want_gap := 0.75
			if not _plan.is_empty():
				var nxt := _plan[0]
				if nxt == "heavy":
					want_gap = 0.95
				elif nxt == "kick":
					want_gap = 0.45
			var gap := d - radius - foe.radius
			if state == S.MOVE:
				if gap > want_gap + 0.3:
					move_input = dir * clampf((gap - want_gap) / 1.2, 0.35, 1.0)
					sprint = gap > 5.0
				elif not _plan.is_empty() and CombatDirector.may_start_attack(self, foe):
					_issue(_plan.pop_front())
				elif gap < 0.3:
					move_input = -dir * 0.5
			elif state == S.ATTACK and not _plan.is_empty():
				var combo_t := float(move.get("combo", 9.0))
				if visual.action_t >= combo_t - 0.12 and gap < 1.6:
					_issue(_plan.pop_front())
			if _feint_at > 0.0 and now >= _feint_at and state == S.ATTACK:
				block_held = true
				_feint_at = -1.0

func _issue(a: String) -> void:
	CombatDirector.note_attack(self, foe)
	match a:
		"light":
			request("light")
		"heavy":
			request("heavy")
		"kick":
			request("kick")
		"feint":
			request("heavy")
			_feint_at = now + _rng.randf_range(0.18, 0.28)
			_plan.push_front("light")

func _release() -> void:
	if foe:
		CombatDirector.release_token(self, foe)
	_plan.clear()

func _separation() -> Vector3:
	var push := Vector3.ZERO
	for f in Fighter.all:
		if f == self or f.team != team or not f.is_alive():
			continue
		var o := global_position - f.global_position
		o.y = 0.0
		var dd := o.length()
		if dd < 1.8 and dd > 0.01:
			push += o / dd * (1.8 - dd)
	return push

# --- defence --------------------------------------------------------------------------------
func _on_attack_started(att: Node, mn: String) -> void:
	if att == self or not (att is Fighter) or not is_alive():
		return
	var a := att as Fighter
	if a.team == team or a.target != self and a.global_position.distance_to(global_position) > 3.0:
		return
	if a.global_position.distance_to(global_position) > 4.5:
		return
	# perception: does the AI read the attack?
	if _rng.randf() > 0.45 + 0.55 * skill:
		return
	var mv := Moves.get_move(mn)
	var hit: Array = mv.get("hit", [0.3, 0.4])
	var t_hit: float = float(hit[0]) / maxf(a.attack_speed, 0.1)
	var react := lerpf(0.34, 0.11, skill) + _rng.randf() * 0.06
	var heavy := Moves.is_heavy(mn)
	var r := _rng.randf()
	var p_parry := float(st.parry) * (1.3 if heavy else 1.0)
	var p_dodge := float(st.dodge) * (1.6 if heavy or mn == "kick" else 1.0)
	var p_block := float(st.block)
	if mn == "kick":
		p_parry = 0.0
		p_block = 0.0
	# trade: if our own attack lands first, keep swinging
	if state == S.ATTACK and not move.is_empty():
		var my_hit: Array = move.get("hit", [0.0, 0.0])
		if visual.action_t + 0.05 >= float(my_hit[0]) - 0.1:
			return
	if r < p_parry:
		_def_kind = "parry"
		# aim the press so the parry window covers the strike, with skill-based error
		var err := (_rng.randf() * 2.0 - 1.0) * lerpf(0.14, 0.03, skill)
		_def_at = now + maxf(react, t_hit - 0.09 + err)
		_def_until = now + t_hit + 0.25
	elif r < p_parry + p_dodge:
		_def_kind = "dodge"
		_def_at = now + maxf(react, t_hit - 0.22)
		_def_until = _def_at + 0.1
	elif r < p_parry + p_dodge + p_block:
		_def_kind = "block"
		_def_at = now + react
		_def_until = now + t_hit + 0.4 + (0.3 if heavy else 0.0)
	else:
		_def_kind = ""
	if debug:
		print("%s sees %s (%s) t_hit %.2f -> %s at +%.2f until +%.2f  my state %s" % [name, a.name, mn, t_hit, _def_kind, _def_at - now, _def_until - now, S.keys()[state]])

func _defend(_dt: float, _d: float) -> void:
	var want_block := false
	if _def_kind != "" and now >= _def_at:
		match _def_kind:
			"parry", "block":
				want_block = now <= _def_until
			"dodge":
				if state == S.MOVE or (state == S.ATTACK and visual.action_t > 0.3):
					var side := 1.0 if _rng.randf() < 0.5 else -1.0
					var dirv := global_basis * Vector3(side, 0, 0.6 if _rng.randf() < 0.5 else 0.0)
					move_input = dirv.normalized()
					request("dodge")
				_def_kind = ""
		if now > _def_until:
			_def_kind = ""
	if brain == "retreat" and foe and foe.state == S.ATTACK:
		want_block = true
	if now < _hold_block_until:
		want_block = true
	if state == S.ATTACK:
		want_block = false
	block_held = want_block

func _on_damaged(_amount: float, _from: Fighter) -> void:
	morale -= 0.08
	if hp < max_hp * 0.35:
		morale -= 0.1
	_release()
	brain = "circle"
	if _rng.randf() < 0.4:
		_retreat_until = now + _rng.randf_range(0.6, 1.4)
		_hold_block_until = now + _rng.randf_range(0.3, 0.9) * skill

func _on_someone_died(who: Node, _killer: Node) -> void:
	if who is Fighter and (who as Fighter).team == team and who != self:
		if (who as Node3D).global_position.distance_to(global_position) < 25.0:
			morale -= 0.25
