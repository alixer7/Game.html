class_name PauseMenu
extends CanvasLayer
## Pause screen: resume, journal (missions & progress), settings, touch layout,
## save. Pauses the tree; this layer keeps processing.

var root: Control
var _box: VBoxContainer
var _info: Label

static var instance: PauseMenu

static func toggle(tree: SceneTree) -> void:
	if instance and is_instance_valid(instance):
		instance.close()
	else:
		var m := PauseMenu.new()
		tree.root.add_child(m)

func _ready() -> void:
	instance = self
	layer = 30
	process_mode = Node.PROCESS_MODE_ALWAYS
	get_tree().paused = true
	Game.ui_block(1)
	Events.game_paused.emit(true)
	root = Control.new()
	root.theme = UiTheme.theme()
	root.set_anchors_preset(Control.PRESET_FULL_RECT)
	add_child(root)
	var shade := ColorRect.new()
	shade.color = Color(0.06, 0.04, 0.03, 0.6)
	shade.set_anchors_preset(Control.PRESET_FULL_RECT)
	root.add_child(shade)
	var panel := PanelContainer.new()
	panel.position = Vector2(60, 60)
	panel.custom_minimum_size = Vector2(420, 0)
	root.add_child(panel)
	_box = VBoxContainer.new()
	_box.add_theme_constant_override("separation", 12)
	panel.add_child(_box)
	var t := Label.new()
	t.text = "Paused"
	UiTheme.style_label(t, 40, UiTheme.GOLD, true)
	_box.add_child(t)
	_button("Resume", close)
	_button("Settings", func() -> void: SettingsPanel.open(root))
	_button("Touch layout", func() -> void: LayoutEditor.open(root))
	_button("Save game", func() -> void:
		Game.save_game()
		Events.notify.emit("Game saved", "info"))
	_button("Quit", func() -> void:
		Game.save_game()
		get_tree().quit())
	var jp := PanelContainer.new()
	jp.position = Vector2(520, 60)
	jp.custom_minimum_size = Vector2(620, 0)
	root.add_child(jp)
	_info = Label.new()
	_info.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_info.custom_minimum_size = Vector2(580, 0)
	UiTheme.style_label(_info, 20, UiTheme.CREAM)
	jp.add_child(_info)
	_info.text = _journal_text()

func _journal_text() -> String:
	var s := "Journal\n\n"
	var md: Node = Game.world.get("missions") if Game.world else null
	if md and md.has_method("journal_lines"):
		for l: String in md.journal_lines():
			s += l + "\n"
		s += "\n"
	s += "Reputation: %d    Dinars: %d    Skill points: %d\n" % [Game.reputation, Game.dinars, Game.skill_points]
	s += "Arrests: %d   Outlaws defeated: %d   Parries: %d   Civilians rescued: %d\n" % [int(Game.stats.get("arrests", 0)), int(Game.stats.get("defeated", 0)), int(Game.stats.get("parries", 0)), int(Game.stats.get("rescued", 0))]
	s += "Places discovered: %d" % Game.discovered.size()
	return s

func _button(text: String, cb: Callable) -> void:
	var b := Button.new()
	b.text = text
	b.custom_minimum_size = Vector2(360, 60)
	b.add_theme_font_size_override("font_size", 26)
	b.pressed.connect(cb)
	_box.add_child(b)

func close() -> void:
	get_tree().paused = false
	Events.game_paused.emit(false)
	queue_free()

func _exit_tree() -> void:
	Game.ui_block(-1)
	if instance == self:
		instance = null
