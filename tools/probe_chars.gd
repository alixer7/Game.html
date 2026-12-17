extends RefCounted
static func run(n: Node) -> void:
	var roles := ["citizen_m", "citizen_f", "child", "elder", "merchant", "guard", "farmer", "scholar"]
	for lod in [0, 1, 2]:
		var t0 := Time.get_ticks_usec()
		var verts := 0
		for i in 8:
			var cv := CharacterVisual.new()
			n.add_child(cv)
			cv.setup(CharacterLooks.make(roles[i], 500 + i * 13 + lod * 1000), lod, false)
			var m := cv.mesh_instance.mesh
			for s in m.get_surface_count():
				verts += m.surface_get_array_len(s)
		print("lod %d: avg %.1f ms per character, avg %d verts" % [lod, (Time.get_ticks_usec() - t0) / 8000.0, verts / 8])
