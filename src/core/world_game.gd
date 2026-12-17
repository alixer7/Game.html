class_name WorldGame
extends Node3D
## The playable open world: realistic sky and day/night, the streamed city of
## Al-Qamar and its outskirts, the hero with camera, HUD and touch controls,
## plus the systems that bring it to life (population, mounts, missions).
## Loading is asynchronous: call start() and await `ready_to_play`.

const D = preload("res://src/world/world_def.gd")

signal load_progress(frac: float, text: String)
signal ready_to_play

const SPAWN := Vector2(3.0, 218.0)          # inside the Sea Gate, on the great avenue
const LANDMARK_NAMES := {
	"palace": "The Caliph's Citadel", "great_mosque": "The Great Mosque", "bazaar": "The Grand Bazaar",
	"library": "House of Wisdom", "barracks": "The Barracks", "falls_garden": "Garden of the Falls",
	"harbour": "The Harbour", "lighthouse": "The Lighthouse", "oasis": "Oasis of the Palms",
	"desert_village": "Desert Village", "farm_village_a": "River Farms", "farm_village_b": "Orchard Hamlet",
	"desert_ruins": "Ruins of the Old Fort", "mountain_ruins": "Mountain Ruins", "bandit_hideout": "Bandit Hideout",
	"invader_camp": "Invader War Camp", "watchtower_n": "Northern Watchtower",
}

var layout: CityLayout
var sky: SkyRig
var streamer: WorldStreamer
var player: Player
var cam: CameraRig
var hud: Hud
var touch: TouchControls
var fx: CombatFX
var driver: TestDriver
var focus: Node3D
var systems: Node3D            # population, mounts, missions live here
var walk: WalkGraph
var crowd: CrowdManager
var mounts: MountManager
var loaded := false
var _district := "?"
var _discover_t := 0.0
var _safety_t := 0.0

func start(spawn := SPAWN) -> void:
	Game.world = self
	load_progress.emit(0.02, "Reading the land")
	await get_tree().process_frame
	Terrain.load_maps()
	load_progress.emit(0.1, "Laying out the streets of Al-Qamar")
	await get_tree().process_frame
	layout = CityLayout.new()
	layout.generate()
	sky = SkyRig.new()
	sky.name = "Sky"
	add_child(sky)
	if Game.arg("hour") != null:
		WorldClock.set_hours(float(Game.arg("hour")))
	focus = Node3D.new()
	focus.name = "LoadFocus"
	add_child(focus)
	focus.global_position = Vector3(spawn.x, Terrain.height(spawn.x, spawn.y), spawn.y)
	streamer = WorldStreamer.new()
	streamer.name = "Streamer"
	streamer.focus = focus
	add_child(streamer)
	_apply_quality()
	var busy_tasks := streamer.max_tasks
	var busy_budget := streamer.budget_ms
	streamer.max_tasks = maxi(2, OS.get_processor_count() - 1)
	streamer.budget_ms = 40.0
	streamer.setup(layout)
	load_progress.emit(0.2, "Raising walls and domes")
	await Assets.wait_textures()
	var t0 := Time.get_ticks_msec()
	while not streamer.near_ready(spawn, 90.0) and Time.get_ticks_msec() - t0 < 120000:
		load_progress.emit(0.2 + 0.75 * streamer.progress(), "Raising walls and domes")
		await get_tree().process_frame
	print("[world] spawn area ready in %d ms (%d chunks)" % [Time.get_ticks_msec() - t0, streamer.chunks.size()])
	systems = Node3D.new()
	systems.name = "Systems"
	add_child(systems)
	load_progress.emit(0.95, "Waking the townsfolk")
	walk = WalkGraph.new()
	walk.build(layout)
	crowd = CrowdManager.new()
	crowd.name = "Crowd"
	systems.add_child(crowd)
	var pool := int(Game.arg("crowd", str(int(round(76 * float(Settings.q("npc_density")))))))
	var t1 := Time.get_ticks_msec()
	await crowd.setup(walk, pool)
	print("[world] crowd pool %d built in %d ms" % [pool, Time.get_ticks_msec() - t1])
	_spawn_player(spawn)
	crowd.player = player
	mounts = MountManager.new()
	mounts.name = "Mounts"
	systems.add_child(mounts)
	mounts.setup(layout, spawn)
	streamer.focus = player
	streamer.max_tasks = busy_tasks
	streamer.budget_ms = busy_budget
	load_progress.emit(1.0, "")
	loaded = true
	_district = D.district_at(spawn)
	ready_to_play.emit()
	if Game.arg("auto") != null:
		_start_driver()

func _apply_quality() -> void:
	var vd := float(Settings.q("view_distance"))
	streamer.r_content = clampf(vd * 1.9, 360.0, 900.0)
	streamer.r_terrain = clampf(vd * 0.85, 220.0, 340.0)
	streamer.max_tasks = 2 if Settings.get_value("quality") == "low" else 3
	Settings.apply_viewport(get_viewport())

func ground_at(x: float, z: float, from_y := 60.0) -> float:
	## Highest walkable surface (physics) under x,z, falling back to the terrain.
	var q := PhysicsRayQueryParameters3D.create(Vector3(x, from_y, z), Vector3(x, -40.0, z), 1)
	var hit := get_world_3d().direct_space_state.intersect_ray(q)
	if hit.is_empty():
		return Terrain.height(x, z)
	return (hit.position as Vector3).y

func _spawn_player(spawn: Vector2) -> void:
	fx = CombatFX.new()
	add_child(fx)
	player = Player.new()
	player.name = "Player"
	add_child(player)
	player.global_position = Vector3(spawn.x, ground_at(spawn.x, spawn.y, Terrain.height(spawn.x, spawn.y) + 3.0) + 0.05, spawn.y)
	player.face_instant(Vector3(0, 0, -1))
	var tr := SwordTrail.new()
	tr.fighter = player
	add_child(tr)
	cam = CameraRig.new()
	cam.name = "CameraRig"
	add_child(cam)
	cam.set_follow(player)
	player.cam = cam
	hud = Hud.new()
	hud.name = "Hud"
	add_child(hud)
	touch = TouchControls.new()
	touch.name = "TouchControls"
	add_child(touch)

func _start_driver() -> void:
	driver = TestDriver.new()
	driver.name = "TestDriver"
	add_child(driver)
	driver.setup(player, cam, String(Game.arg("auto", "")), String(Game.arg("out", "")))
	driver.extra_log = func() -> String:
		var hs := ""
		if mounts and mounts.player_horse:
			var h := mounts.player_horse
			hs = " horse %s ai %s gait %s spd %.1f d %.1f riding %s mounts %d" % [h.global_position, Mount.AI.keys()[h.ai], Mount.G.keys()[h.gait], h.speed,
				h.global_position.distance_to(player.global_position), player.mount != null, Mount.all.size()]
		return "chunks %d pending %d fighters %d crowd %d/%d %s%s" % [streamer.chunks.size(), streamer.pending(), Fighter.all.size(), crowd.active.size(), crowd.target_count, crowd.debug_summary(), hs]

func _process(dt: float) -> void:
	if not loaded or player == null:
		return
	var p := player.global_position
	var p2 := Vector2(p.x, p.z)
	# district names when walking between quarters
	var d := D.district_at(p2)
	if d != _district:
		_district = d
		Events.district_entered.emit(d)
		var dn := D.district_name(d)
		if dn != "":
			Events.notify.emit(dn, "district")
		elif d == "" and D.in_city(p2, -40.0) == false:
			Events.notify.emit("The open country", "district")
	# landmark discovery (cheap: checked a few times per second)
	_discover_t -= dt
	if _discover_t <= 0.0:
		_discover_t = 0.5
		for e in layout.landmarks:
			var id: String = e.get("id", "")
			if not LANDMARK_NAMES.has(id) or id in Game.discovered:
				continue
			var ep: Vector3 = e.p
			if Vector2(ep.x, ep.z).distance_to(p2) < 45.0:
				Game.discovered.append(id)
				Game.add_reputation(5)
				Events.landmark_discovered.emit(id)
				Events.notify.emit("Discovered: %s" % LANDMARK_NAMES[id], "discovery")
	# safety net: never fall through the world (e.g. collision not streamed yet)
	_safety_t -= dt
	if _safety_t <= 0.0:
		_safety_t = 0.25
		var g := Terrain.height(p.x, p.z)
		if p.y < g - 4.0:
			player.global_position = Vector3(p.x, ground_at(p.x, p.z, g + 40.0) + 0.3, p.z)
			player.velocity = Vector3.ZERO
