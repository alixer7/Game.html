class_name CrowdManager
extends Node3D
## The population of Al-Qamar around the player. A fixed pool of pre-built,
## varied townspeople (all body types, ages, roles) is recycled as the player
## moves: people step out of their doors, walk to the bazaar, rest at
## fountains and benches, gather in the mosque courtyard at prayer times, work at
## stalls, children play, everyone heads home at night and hurries in the rain.
## Danger (fights, crimes) makes them flee or cower. Simulation and animation
## are distance- and visibility-scaled; nothing is simulated far from the player.

const D = preload("res://src/world/world_def.gd")
const SPAWN_MIN := 16.0
const SPAWN_MAX := 70.0
const DESPAWN := 82.0
const CELL := 3.0

## pool composition (role, share)
const ROLE_MIX := [["citizen_m", 0.27], ["citizen_f", 0.25], ["child", 0.11], ["elder", 0.1], ["merchant", 0.19], ["scholar", 0.03], ["farmer", 0.05]]
const KEEP_RANGE := 46.0

const LINES := {
	"any": ["Peace be upon you, guardsman.", "May God keep you, friend.", "A fine day in Al-Qamar.", "The bazaar is busy today.",
		"They say the Caliph walks his garden at dusk.", "Have you tried the bread by the Sea Gate?", "Mind the canal steps, they are slippery."],
	"merchant": ["Fresh dates from the oasis! Best price in the city.", "Saffron, cumin, cardamom: come and smell!", "Mind your purse, friend. A thief was here yesterday.",
		"Copper pots, hammered by my own hands.", "Carpets from the mountain villages, every knot by hand."],
	"elder": ["In my youth these walls were half as tall.", "God protect you, young one.", "Bandits on the desert road again, they say.",
		"The falls were louder in the old days.", "Patience is the key to every lock."],
	"child": ["Are you a real guard?", "Race you to the fountain!", "My father says you fought ten bandits!", "Can I see your sword? Just once?"],
	"scholar": ["The House of Wisdom received new manuscripts from the east.", "Have you seen the stars from the observatory?", "Knowledge is a lamp, guardsman."],
	"farmer": ["The canal water is good this season.", "Raiders came near the farms last week.", "The orange trees are heavy with fruit."],
	"night": ["Late to be walking, isn't it?", "The lanterns make the old city beautiful.", "Stay safe, the alleys are dark tonight."],
	"rain": ["Rain at last! The gardens will be glad.", "Quickly, before we are soaked!"],
}

var graph: WalkGraph
var player: Node3D
var rng := RandomNumberGenerator.new()
var agents: Array[Civilian] = []
var active: Array[Civilian] = []
var target_count := 50
var max_pool := 60
var rain := false
var _maint_t := 0.0
var _grid := {}
var _frame := 0
var _cam: Camera3D
var _occ := {}                 # poi id -> Civilian (shopkeepers)
var stats := {"spawned": 0, "released": 0}

func setup(g: WalkGraph, pool_size: int, progress: Callable = Callable()) -> void:
	graph = g
	max_pool = pool_size
	rng.seed = 4242
	var roles := []
	for rm in ROLE_MIX:
		for k in int(round(float(rm[1]) * pool_size)):
			roles.append(rm[0])
	while roles.size() < pool_size:
		roles.append("citizen_m")
	for i in pool_size:
		var c := Civilian.new()
		c.name = "Civ%d" % i
		add_child(c)
		c.setup(self, roles[i], 9000 + i * 37)
		agents.append(c)
		if i % 4 == 3:
			if progress.is_valid():
				progress.call(float(i) / pool_size)
			await get_tree().process_frame
	Events.attack_started.connect(func(att: Node, _m: String) -> void:
		if att is Node3D:
			alarm((att as Node3D).global_position, 16.0))
	Events.combat_hit.connect(func(_a: Node, v: Node, _i: Dictionary) -> void:
		if v is Node3D:
			alarm((v as Node3D).global_position, 26.0))
	Events.crime_committed.connect(func(_c: Node, _k: String, p: Vector3) -> void: alarm(p, 14.0))
	Events.alarm_raised.connect(func(p: Vector3, r: float) -> void: alarm(p, r))

func _density() -> float:
	return float(Settings.q("npc_density"))

func _local_factor(p: Vector2) -> float:
	## How busy this part of the world is (and the time of day).
	var f := 0.12
	if D.in_city(p, -10.0):
		var dist := D.district_at(p)
		f = 1.0
		if dist == "bazaar":
			f = 1.4
		elif dist == "citadel" or dist == "barracks":
			f = 0.55
	else:
		for kind in ["village", "oasis", "harbour"]:
			if not graph.pick_poi(kind, p, 120.0, rng).is_empty():
				f = 0.55
				break
	var h := WorldClock.hours()
	if h >= 22.0 or h < 5.0:
		f *= 0.25
	elif h >= 20.5 or h < 6.0:
		f *= 0.55
	if WorldClock.rain > 0.35:
		f *= 0.5
	return f

# -----------------------------------------------------------------------------
var cpu_ms := 0.0

func _process(dt: float) -> void:
	if graph == null or player == null:
		return
	var t0 := Time.get_ticks_usec()
	_frame += 1
	_cam = get_viewport().get_camera_3d()
	rain = WorldClock.rain > 0.3
	var pp := player.global_position
	var p2 := Vector2(pp.x, pp.z)
	_maint_t -= dt
	if _maint_t <= 0.0:
		_maint_t = 0.35
		_maintain(p2)
	_build_grid()
	var pvel := Vector2.ZERO
	if player is CharacterBody3D:
		var v := (player as CharacterBody3D).velocity
		pvel = Vector2(v.x, v.z)
	# riding: people make way for the whole animal, earlier when it comes fast
	_ride_seg = []
	var rider := player as Fighter
	if rider and rider.mount:
		var m := rider.mount
		var f := -m.global_basis.z
		var c3 := m.global_position
		var half := float(m.HD.half_len) + 0.45
		_ride_seg = [Vector2(c3.x - f.x * half, c3.z - f.z * half), Vector2(c3.x + f.x * (half + 0.2), c3.z + f.z * (half + 0.2))]
	for c in active:
		if not c.active:
			continue
		var d := c.pos2.distance_to(p2)
		c.dist_to_player = d
		# simulation rate by distance
		var step := 1 if d < 45.0 else (2 if d < 70.0 else 4)
		if (_frame + c._frame) % step != 0:
			continue
		var sdt := dt * step
		_separate(c, p2, pvel)
		c.tick(sdt)
		# animation rate by distance and visibility
		var vis := _cam == null or _cam.is_position_in_frustum(c.position + Vector3(0, 1, 0))
		var arate := 1 if d < 22.0 else (2 if d < 45.0 else 3)
		if not vis:
			arate = 8
		c._anim_acc += sdt
		if (_frame + c._frame) % maxi(arate, step) == 0 or arate <= step:
			c.animate(c._anim_acc)
			c._anim_acc = 0.0
	cpu_ms = lerpf(cpu_ms, (Time.get_ticks_usec() - t0) / 1000.0, 0.1)

func _build_grid() -> void:
	_grid.clear()
	for c in active:
		var k := Vector2i(floori(c.pos2.x / CELL), floori(c.pos2.y / CELL))
		if not _grid.has(k):
			_grid[k] = [c]
		else:
			_grid[k].append(c)

var _ride_seg: Array = []

func _separate(c: Civilian, pp: Vector2, pvel: Vector2) -> void:
	var push := Vector2.ZERO
	var k := Vector2i(floori(c.pos2.x / CELL), floori(c.pos2.y / CELL))
	for dx in range(-1, 2):
		for dz in range(-1, 2):
			for o: Civilian in _grid.get(k + Vector2i(dx, dz), []):
				if o == c:
					continue
				var dv := c.pos2 - o.pos2
				var dd := dv.length()
				if dd < 0.75 and dd > 0.001:
					push += dv / dd * (0.75 - dd) * 3.0
	# make way for the player (or the player's horse)
	var near := pp
	var r_way := 1.5
	var r_bump := 0.8
	if not _ride_seg.is_empty():
		var a: Vector2 = _ride_seg[0]
		var b: Vector2 = _ride_seg[1]
		var ab := b - a
		var u := clampf((c.pos2 - a).dot(ab) / maxf(ab.length_squared(), 0.001), 0.0, 1.0)
		near = a + ab * u
		var spd := pvel.length()
		r_way = 1.7 + clampf(spd * 0.25, 0.0, 2.2)
		r_bump = 1.0
		# step aside well before a galloping horse arrives
		if spd > 3.0:
			var ahead := b + pvel.normalized() * spd * 0.6
			var dq := Geometry2D.get_closest_point_to_segment(c.pos2, b, ahead)
			if c.pos2.distance_to(dq) < 1.6:
				near = dq
	var dp := c.pos2 - near
	var dl := dp.length()
	if dl < r_way and dl > 0.001:
		var perp := Vector2(-pvel.y, pvel.x).normalized()
		if perp.dot(dp) < 0.0:
			perp = -perp
		push += (dp / dl * 0.6 + perp * 0.8) * (r_way - dl) * 4.0
		if pvel.length() > 4.5 and dl < r_bump:
			c.stumble(pp)
			if rng.randf() < 0.5 and Game.hud and Game.hud.has_method("bubble"):
				Game.hud.bubble(c, ["Watch it!", "Hey!", "Careful!"][rng.randi() % 3], 1.6)
	c._push = push

# -----------------------------------------------------------------------------
# Population maintenance
# -----------------------------------------------------------------------------
func _maintain(p2: Vector2) -> void:
	# release people who are far away (shopkeepers sooner: they are respawned at any shop)
	var h := WorldClock.hours()
	for c in active.duplicate():
		var lim := KEEP_RANGE + 14.0 if not c.keeper.is_empty() else DESPAWN
		if c.pos2.distance_to(p2) > lim:
			release(c)
		elif not c.keeper.is_empty() and (h < 7.0 or h > 19.6) and c.state == Civilian.A.WORK:
			_free_keeper(c)
			next_activity(c)      # closing time: walk home
	target_count = int(round(max_pool * _density() * clampf(_local_factor(p2), 0.0, 1.0)))
	_keepers(p2, h)
	var spawned := 0
	while active.size() < target_count and spawned < 3:
		if not _spawn_one(p2):
			break
		spawned += 1

func _free_keeper(c: Civilian) -> void:
	if not c.keeper.is_empty():
		_occ.erase(int(c.keeper.id))
		c.keeper = {}

func _keepers(p2: Vector2, h: float) -> void:
	## Shopkeepers at every stall and shopfront near the player during trading hours.
	if h < 7.0 or h > 19.5:
		return
	var cap := int(max_pool * 0.38)
	var n_keep := 0
	for c in active:
		if not c.keeper.is_empty():
			n_keep += 1
	var added := 0
	for kind in ["stall", "shop"]:
		for q in graph.pois_near(kind, p2, KEEP_RANGE):
			if n_keep >= cap or added >= 4:
				return
			if _occ.has(int(q.id)) or _visible_near(q.p, 14.0):
				continue
			var c := _pick_role(["merchant", "merchant", "merchant", "citizen_f"])
			if c == null:
				return
			_place(c, q.p, float(q.yaw))
			c.keeper = q
			_occ[int(q.id)] = c
			c.goal = {"act": "work", "dur": 1.0e9, "yaw": q.yaw}
			c.start_activity()
			n_keep += 1
			added += 1

func _pick_role(roles: Array) -> Civilian:
	var cands: Array[Civilian] = []
	for c in agents:
		if not c.active and c.role in roles:
			cands.append(c)
	if cands.is_empty():
		return null
	return cands[rng.randi() % cands.size()]

func release(c: Civilian) -> void:
	_free_keeper(c)
	c.deactivate()
	active.erase(c)
	stats.released += 1

func _pick_inactive(p2: Vector2) -> Civilian:
	var outside := not D.in_city(p2, -20.0)
	var near_lib := not graph.pick_poi("library", p2, 90.0, rng).is_empty()
	var cands: Array[Civilian] = []
	for c in agents:
		if c.active:
			continue
		if outside and c.role == "scholar":
			continue
		if not outside and c.role == "farmer" and rng.randf() < 0.8:
			continue
		if c.role == "scholar" and not near_lib and rng.randf() < 0.7:
			continue
		cands.append(c)
	if cands.is_empty():
		return null
	return cands[rng.randi() % cands.size()]

func _visible_near(p: Vector2, near: float) -> bool:
	if _cam == null:
		return false
	var y := graph.height_at(p)
	var q := Vector3(p.x, y + 1.0, p.y)
	return _cam.is_position_in_frustum(q) and q.distance_to(_cam.global_position) < near

func _spawn_one(p2: Vector2) -> bool:
	var c := _pick_inactive(p2)
	if c == null:
		return false
	var h := WorldClock.hours()
	var r := rng.randf()
	# shoppers already at a stall
	if r < 0.2 and h > 7.0 and h < 19.5:
		var m := graph.pick_poi("stall_buyer", p2, SPAWN_MAX, rng)
		if not m.is_empty() and not _visible_near(m.p, 16.0):
			_place(c, (m.p as Vector2) + Vector2(rng.randf_range(-0.6, 0.6), rng.randf_range(-0.3, 0.3)), float(m.yaw))
			c.goal = {"act": "talk", "dur": rng.randf_range(8.0, 25.0), "yaw": m.yaw}
			c.start_activity()
			return true
	# some people are already busy at a nearby fountain / bench / square
	if r < 0.45:
		var kind: String = ["fountain", "bench", "square", "market", "market", "garden", "harbour", "village"][rng.randi() % 8]
		var q := graph.pick_poi(kind, p2, SPAWN_MAX, rng)
		if not q.is_empty() and (q.p as Vector2).distance_to(p2) > 10.0 and not _visible_near(q.p, 18.0):
			var off := Vector2.RIGHT.rotated(rng.randf() * TAU) * rng.randf_range(1.6, 3.0)
			_place(c, (q.p as Vector2) + off, 0.0)
			var act := "sit" if kind == "bench" else ("play" if c.role == "child" else ("talk" if rng.randf() < 0.6 else "idle"))
			c.goal = {"act": act, "dur": rng.randf_range(10.0, 40.0), "yaw": atan2(off.x, off.y)}
			c.start_activity()
			return true
	# step out of a house door
	if r < 0.65 and D.in_city(p2, -30.0):
		var hm := graph.pick_home(p2, SPAWN_MAX, rng, 16.0)
		if not hm.is_empty() and not _visible_near(hm.p, 12.0):
			_place(c, hm.p, float(hm.yaw) + PI)
			next_activity(c)
			return true
	# appear on a street out of sight (biased towards the near ring)
	for attempt in 6:
		var n := graph.random_node_near(p2, SPAWN_MIN, lerpf(SPAWN_MIN + 10.0, SPAWN_MAX, rng.randf() * rng.randf() + 0.2), rng)
		if n < 0:
			continue
		var q2 := graph.pts[n]
		if _visible_near(q2, 32.0):
			continue
		_place(c, q2, rng.randf() * TAU)
		next_activity(c)
		return true
	return false

func _place(c: Civilian, p: Vector2, facing: float) -> void:
	c.activate(p, facing)
	active.append(c)
	stats.spawned += 1

# -----------------------------------------------------------------------------
# Routines
# -----------------------------------------------------------------------------
func next_activity(c: Civilian) -> void:
	var h := WorldClock.hours()
	var w := {}       # activity -> weight
	match c.role:
		"merchant":
			w = {"market_work": 6.0, "home": 1.0} if h > 7.0 and h < 19.5 else {"home": 5.0, "wander": 1.0}
		"child":
			w = {"play": 4.0, "fountain": 2.0, "wander": 2.0, "home": 1.0}
		"elder":
			w = {"bench": 3.5, "fountain": 2.0, "mosque": 2.0, "wander": 1.5, "home": 1.0}
		"scholar":
			w = {"library": 6.0, "wander": 2.0, "home": 1.0}
		"farmer":
			w = {"village": 4.0, "wander": 2.0, "market": 1.5, "home": 0.5}
		_:
			w = {"market": 2.0, "shopping": 2.5, "fountain": 1.5, "square": 1.0, "bench": 0.8, "wander": 2.5, "home": 1.0, "garden": 0.8, "harbour": 0.6, "mosque": 0.6}
	# time of day
	if h >= 21.5 or h < 5.5:
		w["home"] = float(w.get("home", 1.0)) * 6.0
		w.erase("play")
		w.erase("market")
		w.erase("market_work")
		w.erase("shopping")
	elif (h > 12.2 and h < 13.4) or (h > 15.4 and h < 16.3) or (h > 18.3 and h < 19.2) or (h > 5.3 and h < 6.2):
		# prayer times: many walk to the mosque courtyard
		w["mosque"] = float(w.get("mosque", 0.3)) + 4.0
	if rain:
		w["home"] = float(w.get("home", 1.0)) * 5.0
	var act := _weighted(w)
	var p2 := c.pos2
	var ok := false
	match act:
		"home":
			var hm := graph.pick_home(p2, 120.0, rng, 6.0)
			if not hm.is_empty():
				ok = c.go(int(hm.node), {"act": "enter", "p": hm.p})
		"wander":
			var n := graph.random_node_near(p2, 25.0, 90.0, rng)
			if n >= 0:
				ok = c.go(n, {"act": "idle" if rng.randf() < 0.6 else "talk", "dur": rng.randf_range(4.0, 14.0)})
		"shopping":
			var spots := graph.pois_near("stall_buyer", p2, 140.0)
			for q in graph.pois_near("shop", p2, 90.0):
				if _occ.has(int(q.id)):
					spots.append(q)
			if not spots.is_empty():
				var q: Dictionary = spots[rng.randi() % spots.size()]
				var spot: Vector2 = q.p
				var face := float(q.yaw)
				if q.kind == "shop":
					# stand in front of the shopkeeper, facing them
					var out := Vector2(-sin(face), -cos(face))
					spot += out * 1.4 + Vector2(-out.y, out.x) * rng.randf_range(-0.6, 0.6)
					face += PI
				ok = c.go(int(q.node), {"act": "talk", "p": spot, "yaw": face, "dur": rng.randf_range(8.0, 22.0)})
		"play":
			var q := graph.pick_poi("fountain" if rng.randf() < 0.5 else "square", p2, 140.0, rng)
			if not q.is_empty():
				ok = c.go(int(q.node), {"act": "play", "p": (q.p as Vector2) + Vector2(2.5, 0).rotated(rng.randf() * TAU), "dur": rng.randf_range(15.0, 40.0)})
		_:
			var kind: String = {"market_work": "market", "bench": "bench", "fountain": "fountain", "square": "square", "garden": "garden",
				"harbour": "harbour", "mosque": "mosque", "library": "library", "village": "village", "market": "market"}.get(act, "square")
			var q := graph.pick_poi(kind, p2, 160.0, rng)
			if not q.is_empty():
				var a := "idle"
				var spot: Vector2 = q.p
				match kind:
					"bench":
						a = "sit"
					"market":
						a = "work" if act == "market_work" else ("talk" if rng.randf() < 0.5 else "idle")
						spot += Vector2(rng.randf_range(-1.5, 1.5), rng.randf_range(0.8, 1.8)).rotated(float(q.yaw))
					"fountain":
						a = "talk" if rng.randf() < 0.5 else ("sit" if c.role == "elder" else "idle")
						spot += Vector2(rng.randf_range(2.0, 2.8), 0).rotated(rng.randf() * TAU)
					"mosque":
						a = "pray"
						spot += Vector2(rng.randf_range(-3.0, 3.0), rng.randf_range(-1.0, 1.0))
					"village":
						a = "work" if c.role == "farmer" else "idle"
					_:
						a = "talk" if rng.randf() < 0.4 else "idle"
						spot += Vector2(rng.randf_range(-3, 3), rng.randf_range(-3, 3))
				var face := float(q.yaw)
				if kind == "fountain":
					var to: Vector2 = (q.p as Vector2) - spot
					face = atan2(-to.x, -to.y)
				ok = c.go(int(q.node), {"act": a, "p": spot, "yaw": face, "dur": rng.randf_range(12.0, 45.0) if a != "work" else rng.randf_range(40.0, 120.0)})
	if not ok:
		var n2 := graph.random_node_near(p2, 15.0, 60.0, rng)
		if n2 < 0 or not c.go(n2, {"act": "idle", "dur": rng.randf_range(3.0, 8.0)}):
			c.goal = {"act": "idle", "dur": rng.randf_range(4.0, 10.0)}
			c.start_activity()

func _weighted(w: Dictionary) -> String:
	var total := 0.0
	for k in w:
		total += float(w[k])
	var r := rng.randf() * total
	for k: String in w:
		r -= float(w[k])
		if r <= 0.0:
			return k
	return w.keys()[0]

# -----------------------------------------------------------------------------
# Reactions & interaction
# -----------------------------------------------------------------------------
func alarm(pos: Vector3, radius: float) -> void:
	var p := Vector2(pos.x, pos.z)
	for c in active:
		var d := c.pos2.distance_to(p)
		if d < radius:
			c.alarm(p, d < 6.0)

func talkable_near(pos: Vector3, max_d := 2.3) -> Civilian:
	var p := Vector2(pos.x, pos.z)
	var best: Civilian = null
	var bd := max_d
	for c in active:
		if not c.can_chat():
			continue
		var d := c.pos2.distance_to(p)
		if d < bd:
			bd = d
			best = c
	return best

func line_for(c: Civilian) -> String:
	var pool: Array = []
	var h := WorldClock.hours()
	if rain:
		pool += LINES.rain
	if h >= 20.5 or h < 5.5:
		pool += LINES.night
	pool += LINES.get(c.role, [])
	pool += LINES.any
	var md: Node = Game.world.get("missions") if Game.world else null
	if md and md.has_method("rumor") and rng.randf() < 0.35:
		var rmr: String = md.rumor()
		if rmr != "":
			return rmr
	return pool[rng.randi() % pool.size()]

func talk_to(c: Civilian, from: Vector3) -> void:
	c.chat(Vector2(from.x, from.z), line_for(c))

func debug_summary() -> String:
	var by := {}
	var dsum := 0.0
	var dmin := INF
	for c in active:
		var k: String = Civilian.A.keys()[c.state]
		by[k] = int(by.get(k, 0)) + 1
		dsum += c.dist_to_player
		dmin = minf(dmin, c.dist_to_player)
	var inview := 0
	for c in active:
		if _cam and _cam.is_position_in_frustum(c.position + Vector3.UP):
			inview += 1
	var s := "states %s avg_d %.0f min_d %.1f inview %d cpu %.2f ms" % [by, dsum / maxf(active.size(), 1), dmin, inview, cpu_ms]
	if not active.is_empty():
		var c := active[0]
		s += " | c0 %s vis %s pos %s y %.2f anim %s" % [c.role, c.visible, c.global_position, c._y, c._cur_anim]
	return s
