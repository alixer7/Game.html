class_name UIKit
extends RefCounted
## Shared look for menus and the in-match HUD: fonts, styled buttons, panels and
## labels. Arabic text uses Cairo (proper shaping / right-to-left), Latin text
## Oswald, and big titles Anton.

const ACCENT := Color(1.0, 0.82, 0.1)
const ACCENT_DARK := Color(0.85, 0.62, 0.0)
const BG := Color(0.03, 0.05, 0.09, 0.86)
const BG_LIGHT := Color(0.1, 0.14, 0.22, 0.92)
const TEXT := Color(0.96, 0.97, 1.0)
const TEXT_DIM := Color(0.7, 0.75, 0.84)

static var _fonts := {}


static func font(kind := "ui") -> Font:
	var key := kind
	if kind == "ui" and Game.is_ar():
		key = "ar"
	if not _fonts.has(key):
		var path := "res://assets/fonts/Oswald.ttf"
		match key:
			"ar":
				path = "res://assets/fonts/Cairo.ttf"
			"title":
				path = "res://assets/fonts/Anton.ttf"
			"num":
				path = "res://assets/fonts/Oswald.ttf"
		_fonts[key] = load(path)
	return _fonts[key]


static func flat(col: Color, radius := 14, border := 0, border_col := Color.TRANSPARENT) -> StyleBoxFlat:
	var sb := StyleBoxFlat.new()
	sb.bg_color = col
	sb.set_corner_radius_all(radius)
	if border > 0:
		sb.set_border_width_all(border)
		sb.border_color = border_col
	sb.content_margin_left = 22
	sb.content_margin_right = 22
	sb.content_margin_top = 8
	sb.content_margin_bottom = 8
	sb.anti_aliasing = true
	return sb


static func button(text: String, min_size := Vector2(300, 64), primary := false, font_size := 26) -> Button:
	var b := Button.new()
	b.text = text
	b.custom_minimum_size = min_size
	b.focus_mode = Control.FOCUS_NONE
	b.add_theme_font_override("font", font())
	b.add_theme_font_size_override("font_size", font_size)
	var base := ACCENT if primary else BG_LIGHT
	var txt := Color(0.08, 0.08, 0.1) if primary else TEXT
	b.add_theme_color_override("font_color", txt)
	b.add_theme_color_override("font_hover_color", txt)
	b.add_theme_color_override("font_pressed_color", txt)
	b.add_theme_stylebox_override("normal", flat(base, 16, 2, Color(1, 1, 1, 0.12)))
	b.add_theme_stylebox_override("hover", flat(base.lightened(0.12), 16, 2, Color(1, 1, 1, 0.3)))
	b.add_theme_stylebox_override("pressed", flat(base.darkened(0.2), 16, 2, ACCENT))
	b.add_theme_stylebox_override("focus", StyleBoxEmpty.new())
	return b


static func label(text: String, size := 24, col := TEXT, align := HORIZONTAL_ALIGNMENT_CENTER, kind := "ui") -> Label:
	var l := Label.new()
	l.text = text
	l.horizontal_alignment = align
	l.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	l.add_theme_font_override("font", font(kind))
	l.add_theme_font_size_override("font_size", size)
	l.add_theme_color_override("font_color", col)
	return l


static func outlined(l: Label, outline := 6, col := Color(0, 0, 0, 0.85)) -> Label:
	l.add_theme_constant_override("outline_size", outline)
	l.add_theme_color_override("font_outline_color", col)
	return l


static func panel(col := BG, radius := 22) -> PanelContainer:
	var p := PanelContainer.new()
	var sb := flat(col, radius, 2, Color(1, 1, 1, 0.08))
	sb.content_margin_left = 34
	sb.content_margin_right = 34
	sb.content_margin_top = 26
	sb.content_margin_bottom = 26
	p.add_theme_stylebox_override("panel", sb)
	return p


## a "< value >" selector row; returns the HBox, calls on_change(+1 / -1).
## Arrows keep their left-to-right meaning in Arabic too; the title sits on the
## reading side (right in Arabic, left in English).
static func stepper(title: String, value_text: String, on_change: Callable, width := 520.0) -> HBoxContainer:
	var ar := Game.is_ar()
	var row := HBoxContainer.new()
	row.layout_direction = Control.LAYOUT_DIRECTION_LTR
	row.custom_minimum_size = Vector2(width, 54)
	row.add_theme_constant_override("separation", 10)
	var t := label(title, 22, TEXT_DIM, HORIZONTAL_ALIGNMENT_RIGHT if ar else HORIZONTAL_ALIGNMENT_LEFT)
	t.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var left := button("<", Vector2(56, 50), false, 26)
	left.text_direction = Control.TEXT_DIRECTION_LTR
	var val := label(value_text, 23, TEXT)
	val.custom_minimum_size = Vector2(200, 50)
	val.name = "Value"
	var right := button(">", Vector2(56, 50), false, 26)
	right.text_direction = Control.TEXT_DIRECTION_LTR
	left.pressed.connect(func(): on_change.call(-1))
	right.pressed.connect(func(): on_change.call(1))
	if not ar:
		row.add_child(t)
	row.add_child(left)
	row.add_child(val)
	row.add_child(right)
	if ar:
		row.add_child(t)
	return row
