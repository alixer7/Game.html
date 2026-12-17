extends Node3D
## Automated AI-vs-AI duels (headless). Validates that the combat rules produce
## sensible fights: durations, hit/block/parry rates, no stalemates or stuck states.
##   godot --headless --fixed-fps 60 --path . res://tests/duel_test.tscn -- --rounds=6 --a=soldier --b=bandit

var rounds := 6
var round_i := 0
var a: EnemyFighter
var b: EnemyFighter
var t := 0.0
var stats := {}
var results: Array = []
var _stuck_t := 0.0
var _last_hp_sum := 0.0

func _ready() -> void:
	rounds = int(Game.arg("rounds", "6"))
	var body := StaticBody3D.new()
	var cs := CollisionShape3D.new()
	var sh := BoxShape3D.new()
	sh.size = Vector3(80, 0.5, 80)
	cs.shape = sh
	cs.position.y = -0.25
	body.add_child(cs)
	add_child(body)
	Events.combat_hit.connect(func(_x: Node, _v: Node, _i: Dictionary) -> void: _bump("hits"))
	Events.combat_blocked.connect(func(_x: Node, _v: Node, i: Dictionary) -> void: _bump(String(i.get("kind", "block"))))
	Events.combat_parried.connect(func(_x: Node, _v: Node, _i: Dictionary) -> void: _bump("parries"))
	Events.attack_started.connect(func(_x: Node, _m: String) -> void: _bump("attacks"))
	_start_round()

func _bump(k: String) -> void:
	stats[k] = int(stats.get(k, 0)) + 1

func _start_round() -> void:
	t = 0.0
	stats = {}
	a = EnemyFighter.new()
	a.role = "soldier"
	a.style = String(Game.arg("a", "soldier"))
	a.look_seed = 11 + round_i
	a.team = 0
	a.position = Vector3(0, 0.05, 3)
	a.name = "A"
	b = EnemyFighter.new()
	b.role = "bandit"
	b.style = String(Game.arg("b", "bandit"))
	b.look_seed = 51 + round_i * 3
	b.team = 1
	b.position = Vector3(0, 0.05, -3)
	b.name = "B"
	add_child(a)
	add_child(b)
	a.debug = Game.arg("dbg") != null
	b.debug = Game.arg("dbg") != null
	a.can_surrender = false
	b.can_surrender = false

func _physics_process(dt: float) -> void:
	if a == null:
		return
	t += dt
	var done := not a.is_alive() or not b.is_alive() or t > 90.0
	var hs := a.hp + b.hp
	if absf(hs - _last_hp_sum) < 0.01:
		_stuck_t += dt
	else:
		_stuck_t = 0.0
	_last_hp_sum = hs
	if done:
		var w := "draw"
		if not a.is_alive():
			w = "B(%s)" % b.style
		elif not b.is_alive():
			w = "A(%s)" % a.style
		var line := "round %d: winner %s in %.1fs  A hp %.0f B hp %.0f  %s" % [round_i, w, t, a.hp, b.hp, stats]
		print(line)
		results.append([w, t])
		a.queue_free()
		b.queue_free()
		a = null
		b = null
		round_i += 1
		if round_i >= rounds:
			var wins := {}
			var tot := 0.0
			for r in results:
				wins[r[0]] = int(wins.get(r[0], 0)) + 1
				tot += float(r[1])
			print("SUMMARY wins %s  mean duration %.1fs" % [wins, tot / results.size()])
			get_tree().quit()
		else:
			await get_tree().create_timer(0.2).timeout
			_start_round()
	elif _stuck_t > 20.0:
		print("STALL at %.1fs: A %s %s  B %s %s d %.2f" % [t, Fighter.S.keys()[a.state], a.brain, Fighter.S.keys()[b.state], b.brain, a.global_position.distance_to(b.global_position)])
		_stuck_t = 0.0
