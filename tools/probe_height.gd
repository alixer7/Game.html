extends SceneTree
## Debug: print terrain heights on a grid.  godot --headless -s res://tools/probe_height.gd -- x0,z0,x1,z1,step
func _init() -> void:
	Terrain.load_maps()
	var a := OS.get_cmdline_user_args()
	var f := (a[0] if a.size() > 0 else "-200,300,200,460,40").split_floats(",")
	var z := f[1]
	while z <= f[3]:
		var line := "z=%5.0f:" % z
		var x := f[0]
		while x <= f[2]:
			line += " %6.1f" % Terrain.height(x, z)
			x += f[4]
		print(line)
		z += f[4]
	quit()
