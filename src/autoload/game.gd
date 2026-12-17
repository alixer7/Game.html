extends Node
## Global game state: input map, progression (reputation, money, unlocks),
## save/load, pause, and references to the active world/player.

const SAVE_PATH := "user://savegame.json"

var world: Node = null
var player: Node = null
var camera_rig: Node = null
var hud: Node = null

var reputation := 0
var dinars := 30
var unlocked_swords: Array[String] = ["scimitar"]
var unlocked_shields: Array[String] = ["round_wood"]
var equipped_sword := "scimitar"
var equipped_shield := "round_wood"
var skill_points := 0
var skills: Array[String] = []
var discovered: Array[String] = []
var completed_missions: Array[String] = []
var mission_state := {}
var stats := {"arrests": 0, "defeated": 0, "parries": 0, "thieves_caught": 0, "rescued": 0}
var cli_args := {}

func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS
	_parse_cli()
	_setup_input()

func _parse_cli() -> void:
	for a in OS.get_cmdline_user_args():
		if a.begins_with("--"):
			var kv := a.substr(2).split("=", true, 1)
			cli_args[kv[0]] = kv[1] if kv.size() > 1 else "true"

func arg(key: String, default_value: Variant = null) -> Variant:
	return cli_args.get(key, default_value)

# -----------------------------------------------------------------------------
# Input map (defined in code so it is easy to read and extend)
# -----------------------------------------------------------------------------
func _setup_input() -> void:
	_action("move_forward", [KEY_W, KEY_UP], [], [[JOY_AXIS_LEFT_Y, -1.0]])
	_action("move_back", [KEY_S, KEY_DOWN], [], [[JOY_AXIS_LEFT_Y, 1.0]])
	_action("move_left", [KEY_A, KEY_LEFT], [], [[JOY_AXIS_LEFT_X, -1.0]])
	_action("move_right", [KEY_D, KEY_RIGHT], [], [[JOY_AXIS_LEFT_X, 1.0]])
	_action("cam_left", [], [], [[JOY_AXIS_RIGHT_X, -1.0]])
	_action("cam_right", [], [], [[JOY_AXIS_RIGHT_X, 1.0]])
	_action("cam_up", [], [], [[JOY_AXIS_RIGHT_Y, -1.0]])
	_action("cam_down", [], [], [[JOY_AXIS_RIGHT_Y, 1.0]])
	_action("attack_light", [KEY_J], [JOY_BUTTON_X], [], [MOUSE_BUTTON_LEFT])
	_action("attack_heavy", [KEY_K], [JOY_BUTTON_Y], [], [MOUSE_BUTTON_RIGHT])
	_action("block", [KEY_L, KEY_Q], [JOY_BUTTON_RIGHT_SHOULDER], [[JOY_AXIS_TRIGGER_LEFT, 1.0]])
	_action("dodge", [KEY_SPACE], [JOY_BUTTON_B], [])
	_action("kick", [KEY_F], [JOY_BUTTON_LEFT_SHOULDER], [])
	_action("lock_on", [KEY_TAB], [JOY_BUTTON_RIGHT_STICK], [], [MOUSE_BUTTON_MIDDLE])
	_action("interact", [KEY_E], [JOY_BUTTON_A], [])
	_action("sprint", [KEY_SHIFT], [JOY_BUTTON_LEFT_STICK], [[JOY_AXIS_TRIGGER_RIGHT, 1.0]])
	_action("call_mount", [KEY_H], [JOY_BUTTON_DPAD_UP], [])
	_action("pause", [KEY_ESCAPE, KEY_P], [JOY_BUTTON_START], [])
	_action("map", [KEY_M], [JOY_BUTTON_BACK], [])
	_action("target_next", [KEY_R], [JOY_BUTTON_DPAD_RIGHT], [])
	_action("debug_time", [KEY_F2], [], [])
	_action("debug_fps", [KEY_F3], [], [])

func _action(action: String, keys: Array, buttons: Array, axes: Array, mouse: Array = []) -> void:
	if not InputMap.has_action(action):
		InputMap.add_action(action, 0.3)
	for k in keys:
		var e := InputEventKey.new()
		e.physical_keycode = k
		InputMap.action_add_event(action, e)
	for b in buttons:
		var e := InputEventJoypadButton.new()
		e.button_index = b
		InputMap.action_add_event(action, e)
	for ax in axes:
		var e := InputEventJoypadMotion.new()
		e.axis = ax[0]
		e.axis_value = ax[1]
		InputMap.action_add_event(action, e)
	for m in mouse:
		var e := InputEventMouseButton.new()
		e.button_index = m
		InputMap.action_add_event(action, e)

# -----------------------------------------------------------------------------
# Progression
# -----------------------------------------------------------------------------
func add_reputation(delta: int) -> void:
	var before := reputation
	reputation = maxi(0, reputation + delta)
	# every 100 reputation grants a skill point
	var gained := reputation / 100 - before / 100
	if gained > 0:
		skill_points += gained
		Events.notify.emit("Skill point earned! (%d available)" % skill_points, "reward")
	Events.reputation_changed.emit(reputation, delta)

func add_dinars(amount: int) -> void:
	dinars = maxi(0, dinars + amount)

func has_skill(s: String) -> bool:
	return skills.has(s)

func unlock_skill(s: String) -> bool:
	if skill_points <= 0 or skills.has(s):
		return false
	skill_points -= 1
	skills.append(s)
	return true

func rank_name() -> String:
	if reputation >= 900: return "Shield of the Caliph"
	if reputation >= 600: return "Captain of the Guard"
	if reputation >= 350: return "Sergeant"
	if reputation >= 150: return "Guardsman"
	return "Recruit"

# -----------------------------------------------------------------------------
# Save / load
# -----------------------------------------------------------------------------
func save_game() -> void:
	var d := {
		"reputation": reputation, "dinars": dinars,
		"unlocked_swords": unlocked_swords, "unlocked_shields": unlocked_shields,
		"equipped_sword": equipped_sword, "equipped_shield": equipped_shield,
		"skill_points": skill_points, "skills": skills, "discovered": discovered,
		"completed_missions": completed_missions, "mission_state": mission_state,
		"stats": stats, "clock": WorldClock.save_state(),
	}
	if player and player.has_method("save_state"):
		d["player"] = player.save_state()
	var f := FileAccess.open(SAVE_PATH, FileAccess.WRITE)
	if f:
		f.store_string(JSON.stringify(d))

func has_save() -> bool:
	return FileAccess.file_exists(SAVE_PATH)

func load_game() -> Dictionary:
	if not has_save():
		return {}
	var f := FileAccess.open(SAVE_PATH, FileAccess.READ)
	if f == null:
		return {}
	var d = JSON.parse_string(f.get_as_text())
	if typeof(d) != TYPE_DICTIONARY:
		return {}
	reputation = int(d.get("reputation", 0))
	dinars = int(d.get("dinars", 30))
	unlocked_swords.assign(d.get("unlocked_swords", ["scimitar"]))
	unlocked_shields.assign(d.get("unlocked_shields", ["round_wood"]))
	equipped_sword = d.get("equipped_sword", "scimitar")
	equipped_shield = d.get("equipped_shield", "round_wood")
	skill_points = int(d.get("skill_points", 0))
	skills.assign(d.get("skills", []))
	discovered.assign(d.get("discovered", []))
	completed_missions.assign(d.get("completed_missions", []))
	mission_state = d.get("mission_state", {})
	stats = d.get("stats", stats)
	WorldClock.load_state(d.get("clock", {}))
	return d

func new_game() -> void:
	reputation = 0
	dinars = 30
	unlocked_swords.assign(["scimitar"])
	unlocked_shields.assign(["round_wood"])
	equipped_sword = "scimitar"
	equipped_shield = "round_wood"
	skill_points = 0
	skills.clear()
	discovered.clear()
	completed_missions.clear()
	mission_state = {}
	WorldClock.set_hours(16.4)
	WorldClock.set_weather("clear", true)

var _ui_block := 0

func ui_block(delta: int) -> void:
	## Menus count themselves in/out; while > 0 gameplay touch controls ignore input.
	_ui_block = maxi(0, _ui_block + delta)

func ui_blocked() -> bool:
	return _ui_block > 0

func _process(_dt: float) -> void:
	# polled (not event-based) so the touch "II" button works the same as Esc / Start
	if Input.is_action_just_pressed("pause") and world != null and player != null:
		if PauseMenu.instance and is_instance_valid(PauseMenu.instance):
			PauseMenu.instance.close()
		elif not ui_blocked():
			PauseMenu.toggle(get_tree())

func set_paused(p: bool) -> void:
	get_tree().paused = p
	Events.game_paused.emit(p)
