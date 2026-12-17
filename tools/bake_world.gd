extends SceneTree
## Bakes the terrain height/colour maps: godot --headless --path . -s res://tools/bake_world.gd

func _init() -> void:
	TerrainBake.bake()
	quit()
