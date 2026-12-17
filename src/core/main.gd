extends Node
## Entry point. Starts streaming the world immediately behind the title screen
## (a slow cinematic camera over the city), then hands control to the player.
##   --play        skip the title screen
##   --auto=...    scripted test run (implies --play), see TestDriver
##   --spawn=x,z   start position

var world: WorldGame
var menu: MainMenu
var menu_cam: Camera3D
var _orbit := 0.0
var _playing := false

func _ready() -> void:
	get_tree().root.theme = UiTheme.theme()
	world = WorldGame.new()
	world.name = "World"
	add_child(world)
	var spawn := WorldGame.SPAWN
	if Game.arg("spawn") != null:
		var f := String(Game.arg("spawn")).split_floats(",")
		spawn = Vector2(f[0], f[1])
	var skip := Game.arg("play") != null or Game.arg("auto") != null
	if not skip:
		menu_cam = Camera3D.new()
		menu_cam.fov = 55.0
		menu_cam.far = 3000.0
		add_child(menu_cam)
		menu_cam.current = true
		_place_menu_cam(0.0)
		menu = MainMenu.new()
		add_child(menu)
		world.load_progress.connect(menu.set_progress)
		menu.play_pressed.connect(_on_play)
	world.ready_to_play.connect(_on_world_ready)
	world.start(spawn)

func _on_world_ready() -> void:
	if menu:
		menu.set_ready()
		world.player.bot = {"move": Vector2.ZERO, "press": []}     # hold still behind the menu
		menu_cam.current = true
	else:
		_playing = true

func _on_play() -> void:
	_playing = true
	if world.player:
		world.player.bot = {}
	if world.cam:
		world.cam.cam.current = true
	if menu_cam:
		menu_cam.queue_free()
		menu_cam = null

func _place_menu_cam(t: float) -> void:
	var c := Vector3(-10, 0, 120)
	var a := 0.35 + t * 0.03
	var pos := c + Vector3(sin(a) * 150.0, 0, cos(a) * 150.0)
	pos.y = Terrain.height(pos.x, pos.z) + 48.0 if Terrain.loaded else 60.0
	menu_cam.look_at_from_position(pos, Vector3(-30, 18, -20))

func _process(dt: float) -> void:
	if menu_cam and not _playing:
		_orbit += dt
		_place_menu_cam(_orbit)
