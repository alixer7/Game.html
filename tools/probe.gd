extends Node
## Generic headless probe runner: godot --headless res://tools/probe.tscn -- --probe=res://tools/x.gd
## The probe script must define `static func run(args: Dictionary) -> void`.
func _ready() -> void:
	var path: String = Game.arg("probe", "")
	var s: GDScript = load(path)
	await s.run(self)
	get_tree().quit()
