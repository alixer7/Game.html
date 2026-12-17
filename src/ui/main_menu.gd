class_name MainMenu
extends CanvasLayer
## Title screen over the live, streaming city: title, loading progress, and the
## Play / Settings / Controls / Quit buttons.

signal play_pressed

var root: Control
var title: Label
var sub: Label
var bar: ProgressBar
var status: Label
var play_btn: Button
var _buttons: VBoxContainer
var _fade := 0.0
var _leaving := false

func _ready() -> void:
	layer = 25
	Game.ui_block(1)
	root = Control.new()
	root.theme = UiTheme.theme()
	root.set_anchors_preset(Control.PRESET_FULL_RECT)
	add_child(root)
	var shade := ColorRect.new()
	shade.set_anchors_preset(Control.PRESET_FULL_RECT)
	shade.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var gm := ShaderMaterial.new()
	var sh := Shader.new()
	sh.code = "shader_type canvas_item;\nvoid fragment(){ float x = UV.x; COLOR = vec4(0.08,0.05,0.04, 0.78 * smoothstep(0.62, 0.0, x)); }"
	gm.shader = sh
	shade.material = gm
	root.add_child(shade)
	var box := VBoxContainer.new()
	box.position = Vector2(70, 90)
	box.size = Vector2(520, 560)
	box.add_theme_constant_override("separation", 10)
	root.add_child(box)
	title = Label.new()
	title.text = "Al-Qamar"
	UiTheme.style_label(title, 78, UiTheme.GOLD)
	box.add_child(title)
	sub = Label.new()
	sub.text = "Guardian of the Crescent City"
	UiTheme.style_label(sub, 26, UiTheme.CREAM)
	box.add_child(sub)
	var gap := Control.new()
	gap.custom_minimum_size = Vector2(0, 40)
	box.add_child(gap)
	_buttons = VBoxContainer.new()
	_buttons.add_theme_constant_override("separation", 12)
	box.add_child(_buttons)
	play_btn = _button("Loading...", _on_play)
	play_btn.disabled = true
	_button("Settings", func() -> void: SettingsPanel.open(root))
	_button("Touch layout", func() -> void: LayoutEditor.open(root))
	if not OS.has_feature("web"):
		_button("Quit", func() -> void: get_tree().quit())
	var gap2 := Control.new()
	gap2.custom_minimum_size = Vector2(0, 30)
	box.add_child(gap2)
	bar = ProgressBar.new()
	bar.custom_minimum_size = Vector2(380, 10)
	bar.show_percentage = false
	UiTheme.style_bar(bar)
	box.add_child(bar)
	status = Label.new()
	UiTheme.style_label(status, 18, UiTheme.CREAM.darkened(0.15))
	box.add_child(status)

func _button(text: String, cb: Callable) -> Button:
	var b := Button.new()
	b.text = text
	b.custom_minimum_size = Vector2(320, 64)
	b.alignment = HORIZONTAL_ALIGNMENT_LEFT
	UiTheme.style_button(b, 28)
	b.pressed.connect(cb)
	_buttons.add_child(b)
	return b

func set_progress(frac: float, text: String) -> void:
	bar.value = frac * 100.0
	if text != "":
		status.text = text + "..."

func set_ready() -> void:
	play_btn.disabled = false
	play_btn.text = "Continue" if FileAccess.file_exists(Game.SAVE_PATH) else "Begin"
	bar.visible = false
	status.text = ""
	play_btn.grab_focus()

func _on_play() -> void:
	if _leaving:
		return
	_leaving = true
	var tw := create_tween()
	tw.tween_property(root, "modulate:a", 0.0, 0.6)
	tw.tween_callback(func() -> void:
		play_pressed.emit()
		queue_free())

func _exit_tree() -> void:
	Game.ui_block(-1)
