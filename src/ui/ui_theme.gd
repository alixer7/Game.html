class_name UiTheme
extends RefCounted
## Shared look for all menus: warm parchment / clay colours, rounded panels and
## the bundled fonts (Cairo for UI text incl. Arabic, Marcellus for titles;
## both SIL Open Font License, see assets/fonts/LICENSES.md).

const GOLD := Color(0.96, 0.8, 0.45)
const CREAM := Color(0.99, 0.95, 0.86)
const TEAL := Color(0.22, 0.56, 0.56)
const INK := Color(0.12, 0.08, 0.06)
const PANEL := Color(0.13, 0.09, 0.07, 0.9)
const ACCENT := Color(0.85, 0.45, 0.25)

static var _ui_font: FontFile
static var _title_font: FontFile
static var _theme: Theme

static func ui_font() -> Font:
	if _ui_font == null:
		_ui_font = load("res://assets/fonts/Cairo-SemiBold.ttf")
	return _ui_font

static func title_font() -> Font:
	if _title_font == null:
		_title_font = load("res://assets/fonts/Marcellus-Regular.ttf")
	return _title_font

static func theme() -> Theme:
	if _theme:
		return _theme
	var t := Theme.new()
	t.default_font = ui_font()
	t.default_font_size = 22
	t.set_color("font_color", "Label", CREAM)
	t.set_color("font_color", "Button", CREAM)
	t.set_color("font_hover_color", "Button", GOLD)
	t.set_color("font_pressed_color", "Button", GOLD)
	t.set_color("font_focus_color", "Button", GOLD)
	t.set_color("font_disabled_color", "Button", CREAM.darkened(0.45))
	t.set_stylebox("normal", "Button", box(Color(0.2, 0.13, 0.09, 0.82), 14, Color(0.6, 0.45, 0.25, 0.5)))
	t.set_stylebox("hover", "Button", box(Color(0.3, 0.19, 0.12, 0.9), 14, GOLD))
	t.set_stylebox("pressed", "Button", box(Color(0.42, 0.26, 0.14, 0.95), 14, GOLD))
	t.set_stylebox("focus", "Button", box(Color(0, 0, 0, 0), 14, GOLD.darkened(0.1)))
	t.set_stylebox("disabled", "Button", box(Color(0.15, 0.11, 0.09, 0.6), 14, Color(0.4, 0.3, 0.2, 0.3)))
	t.set_stylebox("panel", "PanelContainer", box(PANEL, 22, Color(0.7, 0.52, 0.3, 0.6)))
	t.set_stylebox("panel", "Panel", box(PANEL, 22, Color(0.7, 0.52, 0.3, 0.6)))
	var slider_bg := box(Color(0.3, 0.22, 0.16, 0.9), 6)
	slider_bg.content_margin_top = 4
	slider_bg.content_margin_bottom = 4
	t.set_stylebox("slider", "HSlider", slider_bg)
	t.set_stylebox("grabber_area", "HSlider", box(TEAL, 6))
	t.set_stylebox("grabber_area_highlight", "HSlider", box(TEAL.lightened(0.15), 6))
	t.set_icon("grabber", "HSlider", _dot(26, GOLD))
	t.set_icon("grabber_highlight", "HSlider", _dot(28, GOLD.lightened(0.2)))
	t.set_color("font_color", "CheckButton", CREAM)
	t.set_color("font_hover_color", "CheckButton", GOLD)
	t.set_stylebox("normal", "CheckButton", box(Color(0, 0, 0, 0), 8))
	t.set_stylebox("hover", "CheckButton", box(Color(1, 1, 1, 0.05), 8))
	t.set_stylebox("pressed", "CheckButton", box(Color(1, 1, 1, 0.05), 8))
	t.set_stylebox("tab_selected", "TabContainer", box(Color(0.36, 0.22, 0.13, 0.95), 12))
	t.set_stylebox("tab_unselected", "TabContainer", box(Color(0.18, 0.12, 0.09, 0.8), 12))
	t.set_stylebox("tab_hovered", "TabContainer", box(Color(0.28, 0.18, 0.12, 0.9), 12))
	t.set_stylebox("panel", "TabContainer", box(Color(0.1, 0.07, 0.05, 0.6), 16))
	t.set_color("font_selected_color", "TabContainer", GOLD)
	t.set_color("font_unselected_color", "TabContainer", CREAM.darkened(0.2))
	t.set_color("font_hovered_color", "TabContainer", CREAM)
	t.set_stylebox("background", "ProgressBar", box(Color(0.2, 0.14, 0.1, 0.8), 6))
	t.set_stylebox("fill", "ProgressBar", box(GOLD, 6))
	_theme = t
	return t

static func box(col: Color, radius: int, border := Color(0, 0, 0, 0)) -> StyleBoxFlat:
	var s := StyleBoxFlat.new()
	s.bg_color = col
	s.set_corner_radius_all(radius)
	s.corner_detail = 6
	s.content_margin_left = 18
	s.content_margin_right = 18
	s.content_margin_top = 8
	s.content_margin_bottom = 8
	if border.a > 0.0:
		s.set_border_width_all(2)
		s.border_color = border
	s.shadow_color = Color(0, 0, 0, 0.25)
	s.shadow_size = 4
	return s

static func _dot(size: int, col: Color) -> ImageTexture:
	var img := Image.create(size, size, false, Image.FORMAT_RGBA8)
	var c := Vector2(size, size) * 0.5
	for y in size:
		for x in size:
			var d := Vector2(x + 0.5, y + 0.5).distance_to(c)
			img.set_pixel(x, y, Color(col, clampf(size * 0.5 - d, 0.0, 1.0)))
	return ImageTexture.create_from_image(img)

static func style_label(l: Label, size: int, col: Color, title := false) -> void:
	l.add_theme_font_size_override("font_size", size)
	l.add_theme_color_override("font_color", col)
	if title or size >= 48:
		l.add_theme_font_override("font", title_font())
	l.add_theme_color_override("font_shadow_color", Color(0, 0, 0, 0.45))
	l.add_theme_constant_override("shadow_offset_x", 2)
	l.add_theme_constant_override("shadow_offset_y", 2)

static func style_button(b: Button, size: int) -> void:
	b.add_theme_font_size_override("font_size", size)

static func style_bar(bar: ProgressBar) -> void:
	bar.add_theme_stylebox_override("background", box(Color(0.2, 0.14, 0.1, 0.8), 5))
	bar.add_theme_stylebox_override("fill", box(GOLD, 5))
