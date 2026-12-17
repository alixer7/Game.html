class_name CombatDirector
extends RefCounted
## Fairness layer for group fights: limits how many enemies may attack the same
## target at once (attack tokens), enforces a minimum gap between attack starts
## from different enemies, and prefers attackers the player can see on screen.

static var _tokens := {}          # target instance id -> Array[Fighter]
static var _last_start := {}      # target instance id -> time (msec)
static var max_attackers := 2

static func _list(target: Fighter) -> Array:
	var k := target.get_instance_id()
	if not _tokens.has(k):
		_tokens[k] = []
	var arr: Array = _tokens[k]
	# drop stale holders
	for f in arr.duplicate():
		if not is_instance_valid(f) or not (f as Fighter).is_alive() or (f as Fighter).state == Fighter.S.SURRENDER:
			arr.erase(f)
	return arr

static func request_token(att: Fighter, target: Fighter) -> bool:
	var arr := _list(target)
	if arr.has(att):
		return true
	var limit := max_attackers
	if target == Game.player:
		if not _on_screen(att):
			return false
		# fewer simultaneous attackers while the player is reeling
		if target.state == Fighter.S.REACT or target.state == Fighter.S.DOWN:
			limit = 1
	if arr.size() >= limit:
		return false
	arr.append(att)
	return true

static func has_token(att: Fighter, target: Fighter) -> bool:
	return target != null and _list(target).has(att)

static func release_token(att: Fighter, target: Fighter) -> void:
	if target == null:
		return
	_list(target).erase(att)

static func may_start_attack(att: Fighter, target: Fighter) -> bool:
	## Minimum spacing between attack starts by *different* enemies on one target.
	var k := target.get_instance_id()
	var now := Time.get_ticks_msec()
	var last: Array = _last_start.get(k, [null, -100000])
	if last[0] != att and now - int(last[1]) < 650:
		return false
	return true

static func note_attack(att: Fighter, target: Fighter) -> void:
	_last_start[target.get_instance_id()] = [att, Time.get_ticks_msec()]

static func _on_screen(f: Fighter) -> bool:
	var cam := f.get_viewport().get_camera_3d() if f.is_inside_tree() else null
	if cam == null:
		return true
	var p := f.global_position + Vector3(0, 1.0, 0)
	if cam.is_position_behind(p):
		return false
	var sp := cam.unproject_position(p)
	var vs := f.get_viewport().get_visible_rect().size
	return sp.x > -vs.x * 0.05 and sp.x < vs.x * 1.05 and sp.y > -vs.y * 0.1 and sp.y < vs.y * 1.1

static func attackers_of(target: Fighter) -> int:
	return _list(target).size()
