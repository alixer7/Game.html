extends SceneTree
## Debug: list layout entries inside a rectangle.  -- x0,z0,x1,z1
func _init() -> void:
	Terrain.load_maps()
	var a := OS.get_cmdline_user_args()
	var f := (a[0] if a.size() > 0 else "-300,420,-150,520").split_floats(",")
	var layout := CityLayout.new()
	layout.generate()
	var n := 0
	for e in layout.buildings:
		var p: Vector3 = e.p
		if p.x >= f[0] and p.x <= f[2] and p.z >= f[1] and p.z <= f[3]:
			n += 1
			if n < 40:
				print(e.kind, " ", e.get("id", ""), " ", p, " ground ", Terrain.height(p.x, p.z))
	print("total ", n)
	quit()
