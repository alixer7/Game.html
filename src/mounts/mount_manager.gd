class_name MountManager
extends Node3D
## The player's own horse plus the animals kept around the world: the guard
## stables, caravans resting by the gates and at the harbour, the oasis and the
## villages. Ambient animals only exist near the player; the player's horse
## always exists and comes when called (whistle), appearing out of sight when
## it was left far away.

const D = preload("res://src/world/world_def.gd")
const SPAWN_R := 150.0
const DESPAWN_R := 210.0

var player_horse: Mount
var spots: Array = []          # {kind, p: Vector2, yaw, variant, couched, node: Mount}
var layout: CityLayout
var _t := 0.0

func setup(p_layout: CityLayout, spawn: Vector2) -> void:
	layout = p_layout
	_define_spots()
	player_horse = _make("horse", 1, "Barq")
	var hp := spawn + Vector2(0.0, -7.0)
	player_horse.place(Vector3(hp.x, _ground(hp, true) + 0.05, hp.y), 0.0)
	_maintain(true)

func _define_spots() -> void:
	# guard stables: horses waiting in the yard in front of the stalls
	for k: int in [0, 1, 3]:
		_spot("horse", Vector2(-247.0 + 13.0 * k, 220.0), PI, k + 2, false)
	# a resting caravan just outside the Sea Gate
	_spot("camel", Vector2(10.0, 270.0), PI * 0.92, 0, true)
	_spot("camel", Vector2(13.0, 274.0), PI * 1.05, 1, false)
	# harbour: camels waiting to be loaded
	_spot("camel", Vector2(-16.0, 404.0), PI * 0.5, 2, true)
	_spot("camel", Vector2(-20.0, 401.0), PI * 0.55, 3, false)
	# oasis
	var oc: Vector2 = D.SITES.oasis
	for k in 3:
		var a := 0.9 + k * 0.7
		_spot("camel", oc + Vector2(cos(a), sin(a)) * (D.OASIS_POND_R + 6.0 + k), a + PI * 0.5, k, k != 1)
	# desert village, where the road arrives
	var dv: Vector2 = D.SITES.desert_village
	_spot("camel", dv + Vector2(46.0, -12.0), -PI * 0.5, 1, true)
	_spot("camel", dv + Vector2(49.0, -8.0), -PI * 0.45, 2, false)
	# farm villages keep a horse each
	_spot("horse", (D.SITES.farm_village_a as Vector2) + Vector2(-46.0, 8.0), PI * 0.5, 4, false)
	_spot("horse", (D.SITES.farm_village_b as Vector2) + Vector2(-40.0, -14.0), PI * 0.3, 5, false)

func _spot(kind: String, p: Vector2, yaw: float, variant: int, couched: bool) -> void:
	spots.append({"kind": kind, "p": p, "yaw": yaw, "variant": variant, "couched": couched, "node": null})

func _make(kind: String, variant: int, nm := "") -> Mount:
	var m := Mount.new()
	m.setup(kind, variant, nm)
	m.name = "Mount_%s_%d" % [kind, get_child_count()]
	add_child(m)
	return m

func _ground(p: Vector2, physics := false) -> float:
	if physics and Game.world and Game.world.has_method("ground_at"):
		return Game.world.ground_at(p.x, p.y, Terrain.height(p.x, p.y) + 4.0)
	var walk: WalkGraph = Game.world.get("walk") if Game.world else null
	if walk:
		return walk.height_at(p)
	return Terrain.height(p.x, p.y)

func _process(dt: float) -> void:
	_t -= dt
	if _t <= 0.0:
		_t = 0.5
		_maintain(false)

func _maintain(_first: bool) -> void:
	var pl := Game.player
	if pl == null:
		return
	var pp := Vector2(pl.global_position.x, pl.global_position.z)
	for s: Dictionary in spots:
		var p: Vector2 = s.p
		var d := p.distance_to(pp)
		var n: Mount = s.node
		if n and not is_instance_valid(n):
			s.node = null
			n = null
		if n == null and d < SPAWN_R:
			n = _make(String(s.kind), int(s.variant))
			n.place(Vector3(p.x, _ground(p, d < 90.0) + 0.02, p.y), float(s.yaw))
			if s.couched:
				n.kneel = 1.0
				n.kneel_target = 1.0
			s.node = n
		elif n and n.rider == null and n.ai == Mount.AI.IDLE:
			var nd := Vector2(n.global_position.x, n.global_position.z).distance_to(pp)
			if nd > DESPAWN_R:
				n.queue_free()
				s.node = null

# -----------------------------------------------------------------------------
# Calling the player's horse
# -----------------------------------------------------------------------------
func call_player_horse(who: Fighter) -> void:
	var h := player_horse
	if h == null or h.rider == who:
		return
	if h.rider != null:
		Events.notify.emit("%s has another rider" % h.display_name, "info")
		return
	var d := h.global_position.distance_to(who.global_position)
	if d > 100.0:
		_bring_near(h, who)
	h.call_to(who)
	Events.notify.emit("You whistle for %s" % h.display_name, "info")

func _bring_near(h: Mount, who: Fighter) -> void:
	## Puts the horse out of sight 26-40 m away, on walkable ground, so it can
	## trot up to its rider instead of appearing next to them.
	var walk: WalkGraph = Game.world.get("walk") if Game.world else null
	var cam := get_viewport().get_camera_3d()
	var wp := who.global_position
	var back := Vector3(0, 0, 1)
	if cam:
		back = cam.global_basis.z
		back.y = 0.0
		back = back.normalized()
	var best := Vector3.INF
	for k in 18:
		var ang := (k % 6 - 2.5) * 0.45 + (0.0 if k < 6 else (PI * 0.5 if k < 12 else -PI * 0.5))
		var dir := Basis(Vector3.UP, ang) * back
		var p := wp + dir * (26.0 + (k / 6) * 6.0)
		var p2 := Vector2(p.x, p.z)
		var in_city := D.in_city(p2)
		if walk:
			if in_city:
				var nid := walk.nearest(p2, 10.0)
				if nid < 0:
					continue
				p2 = walk.pts[nid]
			elif not walk.walkable(p2, false):
				continue
		var gy := _ground(p2, true)
		var cand := Vector3(p2.x, gy + 0.05, p2.y)
		if absf(gy - wp.y) > 12.0:
			continue
		if cam and cam.is_position_in_frustum(cand + Vector3(0, 1.2, 0)):
			continue
		best = cand
		break
	if best == Vector3.INF:
		var p3 := wp - back * 6.0
		best = Vector3(p3.x, _ground(Vector2(p3.x, p3.z), true) + 0.05, p3.z)
	var to := wp - best
	h.place(best, atan2(-to.x, -to.z))

func mount_near(p: Vector3, max_d := 2.6) -> Mount:
	var best: Mount = null
	var bd := max_d
	for m in Mount.all:
		if not m.is_free():
			continue
		var d := m.global_position.distance_to(p)
		if d < bd:
			bd = d
			best = m
	return best
